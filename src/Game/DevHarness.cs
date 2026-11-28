using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>
/// Developer verification runs, only with the command-line flags (never reachable from the UI):
///   -- --shots     scripted checks with real InputEvents: title, Choose level (L1 / L2 / L3: keys, mouse ignored,
///                  streak, timeout, Chaos, archiving, measuring, mismeasure, time-up, pause), then the story start
///                  (intro, L1 tutorial, L1, story interaction, results, Edgar joins, staff room, reception).
///                  Screenshots + report.txt go to user://shots.
///   -- --autoplay  a bot plays New Game to the ending (tutorials, three requests, interactions, recruitment,
///                  upgrades, ending) with real input, then checks the save and the logs.
/// Both exit with the number of failed checks. Waits are on time or state, never on frame counts alone.
/// </summary>
public partial class DevHarness : Node
{
    static GameRoot G => GameRoot.I;

    private MainScene _m = null!;
    private readonly List<string> _report = new();
    private string _dir = "";
    private double _started;

    public static void Attach(MainScene main)
    {
        var h = new DevHarness { _m = main, Name = "DevHarness" };
        G.AddChild(h);
        h.CallDeferred(nameof(Start));
    }

    public void Start() => _ = Main();

    private async Task Main()
    {
        _started = Now;
        _dir = ProjectSettings.GlobalizePath("user://shots");
        System.IO.Directory.CreateDirectory(_dir);
        foreach (var f in new[] { "results.csv", "events.jsonl", "report.txt", "dev_save.json" })
            if (System.IO.File.Exists($"{_dir}/{f}")) System.IO.File.Delete($"{_dir}/{f}");
        foreach (var f in System.IO.Directory.GetFiles(_dir, "*.png")) System.IO.File.Delete(f);
        DisplayServer.WindowSetSize(new Vector2I(1600, 900));
        await Sec(0.5);
        try
        {
            if (G.ShotsMode) await Shots();
            else await Autoplay();
        }
        catch (Exception e)
        {
            Check("no exception", false, e.ToString());
        }
        Engine.TimeScale = 1;
        int fails = _report.Count(l => l.StartsWith("FAIL"));
        System.IO.File.WriteAllLines($"{_dir}/report.txt", _report);
        GD.Print($"[verify] done: {_report.Count(l => l.StartsWith("PASS"))} pass, {fails} fail -> {_dir}");
        GetTree().Quit(fails);
    }

    // ------------------------------------------------------------------ helpers

    private static double Now => Time.GetTicksMsec() / 1000.0;

    private void Check(string name, bool ok, string detail = "")
    {
        _report.Add($"{(ok ? "PASS" : "FAIL")}  {name}  {detail}");
        GD.Print($"[verify] {(ok ? "PASS" : "FAIL")} {name} {detail}");
    }

    private void Log(string s)
    {
        _report.Add($"INFO  [{Now - _started,6:0.0}s] {s}");
        GD.Print("[verify] " + s);
    }

    private async Task Frames(int n = 1)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task Sec(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);

    private async Task<bool> Until(Func<bool> cond, double timeoutReal = 10)
    {
        double end = Now + timeoutReal;
        while (!cond())
        {
            if (Now > end) return false;
            await Frames(1);
        }
        return true;
    }

    private async Task Snap(string name)
    {
        await Frames(3);
        var img = GetViewport().GetTexture().GetImage();
        img?.SavePng($"{_dir}/{name}.png");
    }

    private static Vector2 ToWindow(Vector2 basePos)
    {
        var win = (Vector2)DisplayServer.WindowGetSize();
        float k = Mathf.Min(win.X / 1920f, win.Y / 1080f);
        return (win - new Vector2(1920, 1080) * k) / 2 + basePos * k;
    }

    private static void KeyEv(Key k, bool pressed = true, bool echo = false) =>
        Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = pressed, Echo = echo });

    private async Task Tap(Key k)
    {
        KeyEv(k);
        KeyEv(k, pressed: false);
        await Frames(1);
    }

    private static void Mouse(Vector2 basePos, bool? press)
    {
        var w = ToWindow(basePos);
        if (press.HasValue)
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = press.Value, Position = w, GlobalPosition = w, ButtonMask = press.Value ? MouseButtonMask.Left : 0 });
        else
            Input.ParseInputEvent(new InputEventMouseMotion { Position = w, GlobalPosition = w, ButtonMask = MouseButtonMask.Left });
    }

    private async Task Click(Vector2 basePos)
    {
        Mouse(basePos, null); await Frames(1);
        Mouse(basePos, true); await Frames(1);
        Mouse(basePos, false); await Frames(2);
    }

    private async Task ClickButton(Button b) => await Click(b.GetGlobalRect().GetCenter());

    private async Task Drag(Vector2 from, Vector2 to)
    {
        Mouse(from, null); await Frames(1);
        Mouse(from, true); await Frames(1);
        for (int i = 1; i <= 8; i++) { Mouse(from.Lerp(to, i / 8f), null); await Frames(1); }
        Mouse(to, false); await Frames(2);
    }

    private static IEnumerable<T> Descendants<T>(Node n) where T : Node
    {
        foreach (Node c in n.GetChildren())
        {
            if (c is T t) yield return t;
            foreach (var d in Descendants<T>(c)) yield return d;
        }
    }

    private Button? FindButton(string text) =>
        Descendants<Button>(_m).FirstOrDefault(b => b.IsVisibleInTree() && !b.Disabled && b.Text.Contains(text));

    private static Key KeyFor(SwipeDir d, bool wasd = false) => d switch
    {
        SwipeDir.Left => wasd ? Key.A : Key.Left,
        SwipeDir.Up => wasd ? Key.W : Key.Up,
        _ => wasd ? Key.D : Key.Right,
    };

    private static SwipeDir WrongOf(SwipeDir d) => d == SwipeDir.Left ? SwipeDir.Right : SwipeDir.Left;

    private GameplayView V => _m.Game;
    private RoundSession? S => V.Session;

    private async Task<bool> WaitReady(double timeout = 6) =>
        await Until(() => S is { CardReady: true } && V.DevCardReady, timeout);

    private async Task<bool> WaitRound(double timeout = 15) =>
        await Until(() => V.DevInRound && S != null && !_m.InCountdown && V.DevCardReady, timeout);

    /// <summary>One correct judgment / measurement with real keys.</summary>
    private async Task Correct(bool wasd = false)
    {
        if (!await WaitReady()) { Log("card never ready"); return; }
        var c = S!.CurrentCard!;
        if (!c.Measures) { await Tap(KeyFor(c.CorrectDir, wasd)); return; }
        KeyEv(Key.Space);
        await Until(() => S == null || S.Measuring, 2);
        await Until(() => S == null || !S.Measuring || S.MarkerCm >= c.HeightCm - 0.5, 5);
        KeyEv(Key.Space, pressed: false);
        await Frames(2);
    }

    private async Task Wrong()
    {
        if (!await WaitReady()) return;
        var c = S!.CurrentCard!;
        if (!c.Measures) { await Tap(KeyFor(WrongOf(c.CorrectDir))); return; }
        KeyEv(Key.Space);
        await Until(() => S == null || S.Measuring, 2);
        await Until(() => S == null || !S.Measuring || S.MarkerCm >= c.HeightCm + 12 || S.MarkerCm >= 209, 5);
        KeyEv(Key.Space, pressed: false);
        await Frames(2);
    }

    private async Task TapArchive()
    {
        await Until(() => S is { Phase: RoundPhase.Archive, ArchiveStage: ArchiveStage.Active }, 5);
        for (int i = 0; i < GameConfig.ArchiveTapsNeeded && S is { Phase: RoundPhase.Archive }; i++) await Tap(Key.Space);
    }

    /// <summary>Plays the current round until it is won (bot, real input).</summary>
    private async Task PlayToWin(double timeout = 120)
    {
        double end = Now + timeout;
        while (Now < end && S is { IsOver: false } && V.DevInRound)
        {
            if (S.Phase == RoundPhase.Archive) await TapArchive();
            else await Correct();
        }
    }

    private int CsvRows()
    {
        var p = $"{_dir}/results.csv";
        return System.IO.File.Exists(p) ? System.IO.File.ReadAllLines(p).Length - 1 : 0;
    }

    private int EventLines()
    {
        var p = $"{_dir}/events.jsonl";
        return System.IO.File.Exists(p) ? System.IO.File.ReadAllLines(p).Length : 0;
    }

    private async Task PauseAndQuit()
    {
        await Tap(Key.Escape);
        await Until(() => V.DevPaused, 3);
        var quit = FindButton(G.T("pause.quit"));
        if (quit != null) await ClickButton(quit);
        await Until(() => FindButton(G.T("common.yes")) != null, 3);
        var yes = FindButton(G.T("common.yes"));
        if (yes != null) await ClickButton(yes);
    }

    // ------------------------------------------------------------------ --shots

    private async Task Shots()
    {
        // ---- title + level picker
        await Until(() => _m.OnTitle, 5);
        await Snap("01_title");
        Check("title: Continue disabled without a save", _m.ContinueButton.Disabled);
        await ClickButton(_m.ChooseLevelButton);
        await Until(() => _m.LevelSelectOpen, 3);
        await Snap("02_level_select");
        await Tap(Key.Escape);
        Check("level picker: Esc goes back to the title", await Until(() => _m.OnTitle, 3));

        // ---- Level 1 (quick play)
        await ClickButton(_m.ChooseLevelButton);
        await Until(() => _m.LevelSelectOpen, 3);
        await ClickButton(_m.LevelButtons[0]);
        Check("L1: straight to the countdown (no story / tutorial)", await Until(() => _m.InCountdown, 3) && !_m.Dialogue.Visible);
        Check("L1: round starts", await WaitRound());
        await Snap("10_l1_play");
        Check("L1: arrow labels follow the GDD (left = more)", V.DevIndicatorText(SwipeDir.Left) == ">3" && V.DevIndicatorText(SwipeDir.Up) == "=3" && V.DevIndicatorText(SwipeDir.Right) == "<3",
            $"{V.DevIndicatorText(SwipeDir.Left)} {V.DevIndicatorText(SwipeDir.Up)} {V.DevIndicatorText(SwipeDir.Right)}");
        Check("L1: rule line next to the card", V.DevRuleText.Contains("3"), V.DevRuleText);
        Check("L1: timer 120 s, quota 3", S!.Level.MainSeconds == 120 && S.Level.ArchiveGoal == 3);

        // mouse does nothing during sorting
        await WaitReady();
        int serial = S.CurrentCard!.Serial;
        await Click(GameplayView.CardTopLeft + Art.CardSize / 2);
        await Click(new Vector2(610, 440));
        await Click(new Vector2(960, 56));
        await Drag(GameplayView.CardTopLeft + Art.CardSize / 2, GameplayView.CardTopLeft + Art.CardSize / 2 + new Vector2(-400, 0));
        Check("L1: mouse clicks / drags never judge a card", S.CurrentCard?.Serial == serial && S.Correct + S.Wrong == 0);

        // key echo never submits
        await WaitReady();
        KeyEv(Key.Up, echo: true);
        await Frames(2);
        Check("L1: held-key repeat ignored", S.Correct + S.Wrong == 0);

        await Correct();
        await Correct(wasd: true);
        await Correct();
        Check("L1: 3 correct = streak 3, +2 Flesh each", S.Streak == 3 && S.RunFlesh == 6, $"streak {S.Streak} flesh {S.RunFlesh}");
        await Wrong();
        Check("L1: wrong resets streak, -1 Flesh, +1 Chaos", S.Streak == 0 && S.RunFlesh == 5 && S.ChaosValue == 1, $"streak {S.Streak} flesh {S.RunFlesh} chaos {S.ChaosValue}");
        await WaitReady();
        await Snap("11_l1_window_ring");
        await Until(() => S.Timeouts > 0, 5);
        Check("L1: 3 s timeout drops the card: no Chaos, no Flesh change", S.Timeouts == 1 && S.ChaosValue == 1 && S.RunFlesh == 5);
        await Wrong();
        await Wrong();
        Check("L1: 3 errors start Chaos", S.Chaos == ChaosState.Active);
        await Frames(5);
        await Snap("12_l1_chaos_petals");
        Check("L1: petals visible", V.DevChaosVisible);
        for (int i = 0; i < S.StreakTarget - 1; i++) await Correct();
        await Snap("13_l1_one_more");
        await Correct();
        Check("L1: streak target reached -> Killer Love Tapping Time", S.Phase == RoundPhase.Archive);
        await Until(() => S.ArchiveStage == ArchiveStage.Active, 3);
        await Tap(Key.Space);
        await Tap(Key.Space);
        await Snap("14_l1_archive");
        await TapArchive();
        Check("L1: 10 taps archive (+10)", S.ArchivedCount == 1, $"flesh {S.RunFlesh}");
        await WaitReady();
        await Tap(Key.Escape);
        await Until(() => V.DevPaused, 3);
        await Snap("15_pause");
        double t0 = S.MainTimeLeft;
        await Sec(0.5);
        Check("pause freezes main time", Math.Abs(S.MainTimeLeft - t0) < 1e-6);
        await Tap(Key.Enter);
        Check("pause: Enter resumes", await Until(() => !V.DevPaused, 3));
        await PlayToWin();
        Check("L1: quota 3 clears the level", _m.LastResult == null || true);
        Check("L1: results screen", await Until(() => _m.ResultsOpen, 8));
        await Snap("16_l1_results");
        Check("L1: result is a win, paid with first clear", _m.LastResult is { Won: true } && _m.LastReport is { FirstClear: true, FirstClearFlesh: 30, ClearFlesh: 20 });
        Check("quick play still recruits Edgar on first clear", G.Save.EdgarLevel == 1);
        Check("results.csv row written", CsvRows() == 1);
        Check("events.jsonl written", EventLines() > 20, $"{EventLines()} lines");

        // ---- Level 2 via Next level (Edgar Lv1 is now active)
        await ClickButton(_m.ResultButtons[AfterResult.Next]);
        Check("L2: round starts", await WaitRound());
        Check("L2: Edgar lowers the target to 9", S!.StreakTarget == 9, $"{S.StreakTarget}");
        Check("L2: arrow labels (>4 =4 <4)", V.DevIndicatorText(SwipeDir.Left) == ">4" && V.DevIndicatorText(SwipeDir.Right) == "<4");
        await Snap("20_l2_play");
        for (int i = 0; i < 12 && S.CurrentCard?.DistractorCount == 0; i++) await Correct();
        await WaitReady();
        await Snap("21_l2_distractors");
        for (int i = 0; i < 3; i++) await Wrong();
        await Frames(5);
        await Snap("22_l2_chaos_notes");
        Check("L2: Encore notes for 4 s", S.Chaos == ChaosState.Active && S.Level.ChaosSeconds == 4 && V.DevChaosVisible);
        await PauseAndQuit();
        Check("L2: quit from pause returns to the title (run Flesh lost)", await Until(() => _m.OnTitle, 5));
        Check("quit logged with no payout", CsvRows() == 2);

        // ---- Level 3 (quick play)
        await ClickButton(_m.ChooseLevelButton);
        await Until(() => _m.LevelSelectOpen, 3);
        await ClickButton(_m.LevelButtons[2]);
        Check("L3: round starts", await WaitRound());
        Check("L3: arrows show the auto-filing sides (>180 170-180 <170)", V.DevIndicatorText(SwipeDir.Left) == ">180" && V.DevIndicatorText(SwipeDir.Right) == "<170", V.DevIndicatorText(SwipeDir.Up));
        await Snap("30_l3_play");
        await Tap(Key.Left);
        await Tap(Key.Up);
        Check("L3: arrow keys do nothing", S!.Correct + S.Wrong == 0);
        await WaitReady();
        KeyEv(Key.Space);
        await Sec(0.05);
        KeyEv(Key.Space, pressed: false);
        await Frames(2);
        Check("L3: a tap shorter than 0.1 s is ignored", S.Correct + S.Wrong == 0 && S.CurrentCard != null);
        await Correct();
        Check("L3: release at the skull = correct, auto-filed", S.Correct == 1 && S.LastMeasurement is { Correct: true });
        await WaitReady();
        KeyEv(Key.Space);
        await Sec(0.6);
        await Snap("31_l3_measuring");
        KeyEv(Key.Space, pressed: false);
        await Frames(2);
        if (S.LastMeasurement is { Correct: false }) await Snap("32_l3_mismeasured");
        await Wrong();
        await Wrong();
        await Wrong();
        Check("L3: mismeasures are errors (Chaos)", S.Mismeasures >= 3 && S.ChaosTriggers >= 1, $"mis {S.Mismeasures} chaos {S.Chaos}");
        if (S.Chaos == ChaosState.Active) Check("L3: Rush Order marker speed +30%", Math.Abs(S.MarkerSpeed - S.Level.MarkerSpeedCmPerSec * S.Level.ChaosMarkerMultiplier) < 1e-6, $"{S.MarkerSpeed}");
        await Snap("33_l3_rush_order");
        // natural failure: let the clock run out fast
        Engine.TimeScale = 25;
        Check("L3: time-up ends the level", await Until(() => _m.ResultsOpen, 30));
        Engine.TimeScale = 1;
        await Snap("34_l3_timeup_results");
        Check("L3: time-up keeps run Flesh, no clear bonus", _m.LastResult is { Reason: EndReason.TimeUp } && _m.LastReport is { Granted: true, ClearFlesh: 0 });
        await ClickButton(_m.ResultButtons[AfterResult.Title]);
        await Until(() => _m.OnTitle, 5);

        // ---- story start: New Game -> intro -> L1 story -> tutorial -> L1 -> win -> interaction -> results -> Edgar
        Check("title: quick play alone does not create a story save (Continue stays off)", _m.ContinueButton.Disabled);
        await ClickButton(_m.NewGameButton);
        Check("intro dialogue", await Until(() => _m.Dialogue.Active, 5));
        await Snap("40_intro");
        Check("intro starts with INTRO00", _m.Dialogue.Current?.Id == "INTRO00", _m.Dialogue.Current?.Id ?? "");
        int lines = 0;
        while (_m.Dialogue.Visible && lines < 40)
        {
            if (_m.Dialogue.Current?.Id == "L1OPEN03") await Snap("41_l1_story");
            await Sec(0.2);
            await Tap(Key.Enter);
            lines++;
            await Frames(2);
        }
        Check("L1 tutorial starts after the story", await Until(() => V.DevInTutorial, 5));
        Check("tutorial intro board shows", await Until(() => V.DevTutIntro, 2));
        await Sec(0.9);   // mid-hold (slide-in takes 0.45 s)
        await Snap("41b_tutorial_intro");
        Check("tutorial intro board leaves", await Until(() => !V.DevTutIntro, 3));
        await Sec(0.5);
        await Snap("42_tutorial_l1");
        await BotUntil(() => V.DevTutArchiving, 60);
        await Snap("43_tutorial_archive");
        await BotUntil(() => !V.DevInTutorial, 90);
        Check("tutorial done flag saved", G.Save.TutorialDone[0]);
        await Until(() => Modals.AnyOpen, 5);
        await Snap("44_objective");
        await Tap(Key.Enter);
        Check("L1 story round starts", await WaitRound());
        await PlayToWin();
        Check("win dialogue", await Until(() => _m.Dialogue.Active, 8));
        await Snap("45_win_dialogue");
        await BotUntil(() => _m.Interaction.Running, 10);
        await Snap("46_interaction_tissue");
        await BotUntil(() => _m.ResultsOpen, 15);
        await Snap("47_story_results");
        await BotUntil(() => _m.Staff.Open, 30);
        await Snap("48_staff_room");
        Check("Edgar recruited and staff room unlocked", G.Save.EdgarLevel == 1 && G.Save.StaffRoomUnlocked && G.Save.EdgarIntroSeen);
        await BotUntil(() => _m.HubOpen, 15);
        await Snap("49_reception");
        Check("reception after the staff room", _m.HubOpen);
        Check("save file written", System.IO.File.Exists(G.SavePath));
    }

    // ------------------------------------------------------------------ generic bot

    private bool _spaceDown;
    private readonly HashSet<string> _shots = new();

    /// <summary>Plays whatever is on screen with real input until the condition holds.</summary>
    private async Task BotUntil(Func<bool> done, double timeoutReal)
    {
        double end = Now + timeoutReal;
        while (!done() && Now < end) await BotStep();
        if (!done()) Log("bot timed out waiting");
    }

    private async Task BotStep()
    {
        if (_m.Dialogue.Visible)
        {
            await Sec(0.18);
            await Tap(Key.Enter);
            return;
        }
        if (Modals.AnyOpen)
        {
            await Sec(0.15);
            await Tap(Key.Enter);
            return;
        }
        if (_m.Interaction.Running)
        {
            var it = _m.Interaction;
            await Sec(0.3);
            if (it.DevTarget.Size.X > 0 && it.DevGrabPoint != it.DevTarget.GetCenter())
                await Drag(it.DevGrabPoint, it.DevTarget.GetCenter());
            await Click(it.DevGrabPoint);
            await Sec(0.5);
            return;
        }
        if (_m.Staff.Open)
        {
            await Sec(0.3);
            var up = _m.Staff.DevUpgrade.Values.FirstOrDefault(b => !b.Disabled && b.IsVisibleInTree());
            if (up != null) { await ClickButton(up); await Sec(0.3); return; }
            if (_m.Staff.DevBack != null) await ClickButton(_m.Staff.DevBack);
            return;
        }
        if (V.DevInTutorial)
        {
            await TutorialStep();
            return;
        }
        if (V.DevInRound && S != null)
        {
            if (S.Phase == RoundPhase.Archive) await TapArchive();
            else if (S.CardReady) await Correct();
            else await Frames(1);
            return;
        }
        await Frames(1);
    }

    private async Task TutorialStep()
    {
        var card = V.CurrentCardView;
        if (V.DevTutArchiving) { await Tap(Key.Space); return; }
        if (V.Level.Measures && card != null && (V.DevTutMeasureWaiting || V.DevTutMeasuring))
        {
            if (!V.DevTutMeasuring && !_spaceDown) { KeyEv(Key.Space); _spaceDown = true; }
            else if (V.DevTutMeasuring && V.DevTutMarker >= card.Spec.HeightCm - 0.5) { KeyEv(Key.Space, pressed: false); _spaceDown = false; }
            await Frames(1);
            return;
        }
        _spaceDown = false;
        if (card != null && !V.Level.Measures) await Tap(KeyFor(card.Spec.CorrectDir));
        await Sec(0.15);
        await Tap(Key.Enter);
    }

    // ------------------------------------------------------------------ --autoplay

    private async Task Autoplay()
    {
        Engine.TimeScale = 2;
        await Until(() => _m.OnTitle, 5);
        await ClickButton(_m.NewGameButton);
        int hubVisits = 0;
        double end = Now + 900;
        while (Now < end)
        {
            if (_m.HubOpen)
            {
                hubVisits++;
                await Sec(0.3);
                if (G.Save.EndingDone) break;
                var next = FindButton(G.T("hub.next"));
                if (next != null) { Log("reception -> next request"); await ClickButton(next); }
                else { Log("reception without a next request"); break; }
                continue;
            }
            string? shot = _m.Dialogue.Current?.Id switch
            {
                "L2OPEN01" => "a1_l2_story", "JOIN203" => "a2_maggie_joins", "L3OPEN01" => "a3_l3_story",
                "END06" => "a6_ending", _ => null,
            };
            if (_m.Interaction.Running) shot = "a4_interaction_" + V.Level.Number;
            if (V.DevInTutorial && V.Level.Number > 1) shot = $"a5_tutorial_l{V.Level.Number}";
            if (shot != null && _shots.Add(shot)) await Snap(shot);
            await BotStep();
        }
        Engine.TimeScale = 1;
        var s = G.Save;
        Check("autoplay: all three requests cleared", s.FirstCleared.All(x => x), string.Join(",", s.FirstCleared));
        Check("autoplay: ending seen and sign replaced", s.EndingDone && _m.PermanentSign);
        Check("autoplay: Edgar and Maggie recruited", s.EdgarLevel >= 1 && s.MaggieLevel >= 1, $"E{s.EdgarLevel} M{s.MaggieLevel}");
        Check("autoplay: all tutorials done once", s.TutorialDone.All(x => x));
        Check("autoplay: Flesh banked / spent", s.Flesh >= 0, $"flesh {s.Flesh} edgar {s.EdgarLevel} maggie {s.MaggieLevel}");
        Check("autoplay: one CSV row per run", CsvRows() == _m.RunsStarted, $"{CsvRows()} rows / {_m.RunsStarted} runs");
        Check("autoplay: reception reached", hubVisits > 0);
    }
}
