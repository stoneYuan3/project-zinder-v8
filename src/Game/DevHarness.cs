using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>
/// Developer verification runs, only with the command-line flags (never reachable from the UI):
///   -- --shots     scripted checks with real InputEvents: title (CLOSED / OPEN), Choose level (L1 / L2 / L3: keys,
///                  mouse ignored, streak, timeout, Chaos, archiving, tombstone measuring, time-up, pause, results
///                  board), then the story start (intro + props, door gap, L1 tutorial, L1, WIN scenes, results,
///                  Edgar joins, staff room portraits / swipe, front desk).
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
        // v8.5: wait until the moving line is well inside the zone, then one press
        await Until(() => S == null || S.CurrentCard != c || Math.Abs(S.MarkerCm - c.HeightCm) <= c.ZoneCm / 2.0 - 2, 5);
        if (S?.CurrentCard == c) await Tap(wasd ? Key.W : Key.Up);
        await Frames(2);
    }

    private async Task Wrong()
    {
        if (!await WaitReady()) return;
        var c = S!.CurrentCard!;
        if (!c.Measures) { await Tap(KeyFor(WrongOf(c.CorrectDir))); return; }
        // the line starts 30-90 cm from the zone: pressing at once is always a mismeasure
        await Until(() => S == null || S.CurrentCard != c || Math.Abs(S.MarkerCm - c.HeightCm) > c.ZoneCm / 2.0 + 3, 5);
        if (S?.CurrentCard == c) await Tap(Key.Up);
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

    /// <summary>The objective card shows before every countdown (CDD III.C4); Enter starts.</summary>
    private async Task PassObjective()
    {
        await Until(() => Modals.AnyOpen, 5);
        await Sec(0.2);
        await Tap(Key.Enter);
    }

    private async Task Shots()
    {
        // ---- title (CLOSED) + level picker
        await Until(() => _m.OnTitle, 5);
        await Snap("01_title_closed");
        Check("title: LOAD GAME disabled without a save", _m.ContinueButton.Disabled);
        Check("title: sign starts CLOSED", !_m.SignOpen);
        Mouse(_m.NewGameButton.GetGlobalRect().GetCenter(), null);
        await Frames(3);
        await Snap("01b_title_hover");
        await ClickButton(_m.ChooseLevelButton);
        await Until(() => _m.LevelSelectOpen, 3);
        await Snap("02_level_select");
        await Tap(Key.Escape);
        Check("level picker: Esc goes back to the title", await Until(() => _m.OnTitle, 3));

        // ---- Level 1 (quick play)
        await ClickButton(_m.ChooseLevelButton);
        await Until(() => _m.LevelSelectOpen, 3);
        await ClickButton(_m.LevelButtons[0]);
        Check("L1: objective before the countdown (no story / tutorial)", await Until(() => Modals.AnyOpen, 10) && !_m.Dialogue.Visible);
        await Snap("09_objective");
        await PassObjective();
        Check("L1: countdown", await Until(() => _m.InCountdown, 3));
        Check("L1: round starts", await WaitRound());
        await Snap("10_l1_play");
        Check("L1: arrow labels follow CDD V5.2 (left = fewer, right = more)", V.DevIndicatorText(SwipeDir.Left) == "<3" && V.DevIndicatorText(SwipeDir.Up) == "=3" && V.DevIndicatorText(SwipeDir.Right) == ">3",
            $"{V.DevIndicatorText(SwipeDir.Left)} {V.DevIndicatorText(SwipeDir.Up)} {V.DevIndicatorText(SwipeDir.Right)}");
        Check("L1: no rule text under the play area (v8.4)", V.DevRuleText == "", V.DevRuleText);
        Check("L1: timer 80 s, quota 3", S!.Level.MainSeconds == 80 && S.Level.ArchiveGoal == 3);
        Check("L1: cards use the 4 face sockets only", S.CurrentCard!.Items.Count == 4 && S.CurrentCard.Items.All(i => i.Slot < 4));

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
        Check("L1: streak target reached -> Undead Soulmate Time", S.Phase == RoundPhase.Archive);
        Check("L1: the first Undead Soulmate is S1", S.ArchiveCard is { Partner: true });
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
        Check("L1: results board", await Until(() => _m.ResultsOpen, 8));
        await Snap("16_l1_results_new");
        Check("L1: result is a win, paid with first clear", _m.LastResult is { Won: true } && _m.LastReport is { FirstClear: true, FirstClearFlesh: 30, ClearFlesh: 20 });
        Check("results: NEW! shown when something unlocked", _m.ResultsShowNew);
        Check("quick play still recruits Edgar on first clear", G.Save.EdgarLevel == 1);
        Check("results.csv row written", CsvRows() == 1);
        Check("events.jsonl written", EventLines() > 20, $"{EventLines()} lines");

        // ---- Level 2 via Next level (Edgar Lv1 is now active)
        await ClickButton(_m.ResultButtons[AfterResult.Next]);
        await PassObjective();
        Check("L2: round starts", await WaitRound());
        Check("L2: Edgar lowers the target to 9", S!.StreakTarget == 9, $"{S.StreakTarget}");
        Check("L2: target is exactly 5 ribs (<5 =5 >5)", S.Level.TargetCount == 5 && V.DevIndicatorText(SwipeDir.Left) == "<5" && V.DevIndicatorText(SwipeDir.Right) == ">5");
        Check("L2: X-ray cards show 4 / 5 / 6 ribs", S.CurrentCard!.TargetCount is >= 4 and <= 6);
        await Snap("20_l2_play");
        await Correct();
        await WaitReady();
        await Snap("21_l2_xray");
        for (int i = 0; i < 3; i++) await Wrong();
        await Frames(12);
        await Snap("22_l2_chaos_blood");
        Check("L2: Encore blood for 4 s", S.Chaos == ChaosState.Active && S.Level.ChaosSeconds == 4 && V.DevChaosVisible);
        await PauseAndQuit();
        Check("L2: quit from pause returns to the title (run Flesh lost)", await Until(() => _m.OnTitle, 5));
        Check("quit logged with no payout", CsvRows() == 2);

        // ---- Level 3 (quick play): tombstones and bands
        await ClickButton(_m.ChooseLevelButton);
        await Until(() => _m.LevelSelectOpen, 3);
        await ClickButton(_m.LevelButtons[2]);
        await PassObjective();
        Check("L3: round starts", await WaitRound());
        await Snap("30_l3_play");
        Check("L3: line bounces 0-220 at 130 cm/s, zones 16-24 cm, timer 90 s", S!.Level.MarkerMinCm == 0 && S.Level.MarkerMaxCm == 220 && S.Level.MarkerSpeedCmPerSec == 130 && S.Level.ZoneHeightsCm.SequenceEqual(new[] { 16, 18, 20, 22, 24 }) && S.Level.MainSeconds == 90);
        await WaitReady();
        var c0 = S.CurrentCard!;
        var (zlo, zhi) = HeightRules.Zone(c0.HeightCm, c0.ZoneCm);
        double gap = c0.MarkerStartDir > 0 ? zlo - c0.MarkerStartCm : c0.MarkerStartCm - zhi;
        Check("L3: the line starts 30-90 cm from the zone, heading for it", gap >= 30 - 1e-6 && gap <= 90 + 1e-6, $"start {c0.MarkerStartCm:0.0} dir {c0.MarkerStartDir} zone {zlo}-{zhi}");
        await Tap(Key.Left);
        await Tap(Key.Right);
        await Tap(Key.Space);
        Check("L3: left / right / space do nothing", S.Correct + S.Wrong == 0);
        await Snap("31_l3_measuring");
        await Correct();
        Check("L3: press in their zone = correct, auto-filed", S.Correct == 1 && S.LastMeasurement is { Correct: true });
        await Wrong();
        await Snap("32_l3_mismeasured");
        Check("L3: press outside the zone = mismeasure", S.LastMeasurement is { Correct: false });
        await Wrong();
        await Wrong();
        Check("L3: mismeasures are errors (Chaos)", S.Mismeasures >= 3 && S.ChaosTriggers >= 1, $"mis {S.Mismeasures} chaos {S.Chaos}");
        if (S.Chaos == ChaosState.Active) Check("L3: Rush Order about 195 cm/s", Math.Abs(S.MarkerSpeed - 195) < 0.5, $"{S.MarkerSpeed}");
        await Snap("33_l3_rush_order");
        // natural failure: let the clock run out fast
        Engine.TimeScale = 25;
        Check("L3: time-up ends the level", await Until(() => _m.ResultsOpen, 30));
        Engine.TimeScale = 1;
        await Snap("34_l3_timeup_results");
        Check("L3: time-up keeps run Flesh, no clear bonus", _m.LastResult is { Reason: EndReason.TimeUp } && _m.LastReport is { Granted: true, ClearFlesh: 0 });
        Check("results: no NEW! without an unlock", !_m.ResultsShowNew);
        await ClickButton(_m.ResultButtons[AfterResult.Title]);
        await Until(() => _m.OnTitle, 5);

        // ---- story start: NEW GAME -> sign OPEN -> intro -> door gap -> L1 story -> tutorial -> L1 -> win scenes
        Check("title: quick play alone does not create a story save (LOAD GAME stays off)", _m.ContinueButton.Disabled);
        await ClickButton(_m.NewGameButton);
        Check("NEW GAME flips the sign to OPEN", await Until(() => _m.SignOpen, 2));
        await Snap("39_title_open");
        Check("intro waits for the folder stack (no caption, no dialog box)", await Until(() => _m.Dialogue.WaitingForFolderStack, 5) && !_m.Dialogue.Active);
        await Snap("40_intro_folder_stack");
        Mouse(DialogueOverlay.FolderStack.GetCenter(), null);
        await Sec(0.15);
        await Snap("40a_intro_stack_hover");
        await Click(DialogueOverlay.FolderStack.GetCenter());
        Check("clicking the stack starts the intro", await Until(() => _m.Dialogue.Active, 5));
        await Snap("40_intro");
        Check("intro starts with INTRO01", _m.Dialogue.Current?.Id == "INTRO01", _m.Dialogue.Current?.Id ?? "");
        await DialogueUntil(id => id == "INTRO10");
        await Snap("40b_intro10_desk_folders");
        Check("INTRO10: no ring / prop frame in the intro (v8.4)", _m.Dialogue.CurrentProp == null, _m.Dialogue.CurrentProp ?? "");
        await BotUntil(() => _m.Interaction.Running, 20);
        Check("L1 opens with the door-gap interaction", _m.Interaction.Kind == "door");
        await Snap("41_interaction_door");
        await BotUntil(() => _m.Dialogue.Current?.Id == "L1OPEN08A", 30);
        await Snap("41b_folder_open");
        Check("the request folder opens on the desk (no prop frame)", _m.Dialogue.DeskFolder == "folder_open:1" && _m.Dialogue.CurrentProp == null);
        Check("L1 tutorial starts after the story", await BotUntilTrue(() => V.DevInTutorial, 40));
        Check("tutorial intro board shows", await Until(() => V.DevTutIntro, 2));
        await Sec(0.9);
        await Snap("42_tutorial_intro");
        Check("tutorial intro board leaves", await Until(() => !V.DevTutIntro, 3));
        await Sec(0.4);
        await Snap("42b_tutorial_teacher_slot");
        await BotUntil(() => V.DevSpotlightOn, 20);
        await Snap("42c_tutorial_tut100_spotlight");
        Check("TUT100 is spotlit (Morta, box, goal)", V.DevTutLine == "TUT100" && V.DevSpotlightOn, V.DevTutLine ?? "");
        await BotUntil(() => V.DevTutLine == "TUT101" && V.DevSpotlightOn, 20);
        await Snap("42d_tut101_pupils_spotlight");
        Check("TUT101: only the pupils, Morta and the box are lit", V.DevTutLine == "TUT101" && V.DevSpotlightOn);
        await BotUntil(() => V.DevTutArchiving, 90);
        await Snap("43_tutorial_archive");
        await BotUntil(() => !V.DevInTutorial, 120);
        Check("tutorial done flag saved", G.Save.TutorialDone[0]);
        await PassObjective();
        Check("L1 story round starts", await WaitRound());
        await PlayToWin();
        Check("win dialogue", await Until(() => _m.Dialogue.Active, 8));
        await Snap("45_win_dialogue");
        await BotUntil(() => _m.Interaction.Running, 15);
        Check("handkerchief interaction between the WIN lines", _m.Interaction.Kind == "handkerchief");
        await Snap("46_interaction_handkerchief");
        await BotUntil(() => _m.Dialogue.Current?.Id == "L1WIN06A", 20);
        await Snap("46b_partner_s1");
        Check("S1 speaks from the portrait slot (not the prop frame)", _m.Dialogue.Current?.Speaker == "s1" && _m.Dialogue.CurrentProp == null);
        await BotUntil(() => _m.Dialogue.Current?.Id == "L1STAMP", 20);
        await Snap("46c_folder_stamped");
        await BotUntil(() => _m.ResultsOpen, 20);
        await Snap("47_story_results");
        await BotUntil(() => _m.Dialogue.Current?.Id == "JOIN102", 20);
        await Snap("48a_edgar_joins");
        await BotUntil(() => _m.Staff.Open, 30);
        await Snap("48_staff_room_edgar");
        Check("Edgar recruited and staff room unlocked", G.Save.EdgarLevel == 1 && G.Save.StaffRoomUnlocked && G.Save.EdgarIntroSeen);
        // locked Maggie: greyscale portrait, toast, no switch
        await Click(new Vector2(1890 - 5 * 140 - 4 * 14 + 154 + 70, 130));
        await Frames(3);
        Check("staff room: a locked portrait only shows a hint", _m.Staff.DevToast != "" && _m.Staff.DevCurrent == StaffId.Edgar, _m.Staff.DevToast);
        await Snap("48b_staff_locked_toast");
        await Click(new Vector2(1890 - 140 / 2f, 130));
        await Frames(3);
        Check("staff room: a ? frame says coming soon", _m.Staff.DevToast == G.T("staff.coming_soon"));
        if (_m.Staff.DevBack != null) await ClickButton(_m.Staff.DevBack);
        Check("front desk after the staff room", await Until(() => _m.HubOpen, 10));
        await Sec(0.3);
        Mouse(_m.HubFolderRect.GetCenter(), null);
        await Frames(4);
        await Snap("49_front_desk_folders_hover");
        Check("save file written", System.IO.File.Exists(G.SavePath));
        // grant Maggie and Flesh to show the swipe between two staff members
        G.Save.MaggieLevel = 1;
        G.Save.Flesh = 400;
        await ClickButton(FindButton(G.T("hub.staff"))!);
        await Until(() => _m.Staff.Open, 5);
        await Drag(new Vector2(700, 600), new Vector2(300, 600));
        await Until(() => !_m.Staff.DevSliding && _m.Staff.DevCurrent == StaffId.Maggie, 3);
        Check("staff room: drag-swipe switches to Maggie", _m.Staff.DevCurrent == StaffId.Maggie);
        await Snap("50_staff_room_maggie");
        await Tap(Key.Left);
        await Until(() => !_m.Staff.DevSliding && _m.Staff.DevCurrent == StaffId.Edgar, 3);
        Check("staff room: arrow switches back to Edgar (no loop past the ends)", _m.Staff.DevCurrent == StaffId.Edgar);
    }

    /// <summary>Advances dialogue with Enter until the current line matches.</summary>
    private async Task DialogueUntil(Func<string, bool> id, double timeout = 20)
    {
        double end = Now + timeout;
        while (Now < end && !(id(_m.Dialogue.Current?.Id ?? "")))
        {
            if (_m.Dialogue.Visible) { await Sec(0.18); await Tap(Key.Enter); }
            else await Frames(1);
        }
    }

    private async Task<bool> BotUntilTrue(Func<bool> done, double timeoutReal)
    {
        await BotUntil(done, timeoutReal);
        return done();
    }
    // ------------------------------------------------------------------ generic bot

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
        if (_m.Dialogue.WaitingForFolderStack)
        {
            await Sec(0.3);
            await Click(DialogueOverlay.FolderStack.GetCenter());
            return;
        }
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
        if (_m.ResultsOpen)
        {
            await Sec(0.3);
            await Tap(Key.Enter);
            return;
        }
        if (_m.Interaction.Running)
        {
            var it = _m.Interaction;
            await Sec(0.3);
            if (it.IsDrag) await Drag(it.DevGrabPoint, it.DevTarget.GetCenter());
            else await Click(it.DevGrabPoint);
            await Sec(0.3);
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
        // v8.5 checks: one screenshot of each spotlight / demo step, taken while it is on screen
        if (await SnapTutorialStep()) return;
        if (V.DevNewRules) { await Sec(0.3); await Tap(Key.Space); return; }
        if (V.DevTutArchiving) { await Tap(Key.Space); return; }
        if (V.Level.Measures && card != null && V.DevTutMeasuring)
        {
            if (Math.Abs(V.DevTutMarker - card.Spec.HeightCm) <= card.Spec.ZoneCm / 2.0 - 2) await Tap(Key.Up);
            else await Frames(1);
            return;
        }
        if (card != null && !V.Level.Measures) await Tap(KeyFor(card.Spec.CorrectDir));
        await Sec(0.15);
        if (await SnapTutorialStep()) return;   // a new step may have appeared during the wait
        await Tap(Key.Enter);
    }

    /// <summary>v8.5 checks: one screenshot of each spotlight / demo step while it is on screen. True if it took one.</summary>
    private async Task<bool> SnapTutorialStep()
    {
        string? name = V.DevNewRules ? "t_new_rules"
            : V.DevTutLine is { } tl && tl is "TUT100" or "TUT101" or "TUT104C" or "TUT106A" or "TUT105C" or "TUT200" or "TUT201" or "TUT202" or "TUT302" or "TUT304" or "TUT306" ? "t_" + tl : null;
        if (name == null || !_shots.Add(name)) return false;
        await Sec(name is "t_TUT201" or "t_TUT106A" ? 1.4 : 0.2);   // let the count / toss play out
        await Snap(name);
        return true;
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
                "L2OPEN04" => "a1_l2_story", "L2OPEN12A" => "a1b_l2_folder", "JOIN203" => "a2_maggie_joins", "L3OPEN01" => "a3_l3_story",
                "L3OPEN12" => "a3b_l3_sketch", "L2WIN01A" => "a3c_partner_s2", "L3WIN04A" => "a3d_partner_s3",
                "END00" => "a6_caption", "END02" => "a6b_photo", "END06" => "a6c_staff", "END07A" => "a6d_sign", "END10" => "a6e_ring",
                "END16" => "a7_epilogue_end16",
                "INTRO10" => "a0_intro10_nudge", "L1OPEN05C" => "p1_invitation", "L1POST02" => "p2_reject_card", "L2OPEN09" => "p3_tuning_fork",
                "L3OPEN10" => "p4_notice", "L3WIN01" => "p4b_notice_win", "END02A" => "p5_photo_back", _ => null,
            };
            if (_m.Interaction.Running) shot = "a4_interaction_" + _m.Interaction.Kind;
            if (V.DevInTutorial && V.Level.Number > 1) shot = $"a5_tutorial_l{V.Level.Number}";
            if (V.DevNewRules) shot = "a5b_l3_new_rules";
            if (V.DevInTutorial && V.Level.Measures && V.DevTutMeasuring) shot = "a5c_l3_tutorial_measure";
            if (V.DevInRound && V.Level.Number == 3 && S is { MarkerMoving: true }) shot = "a5d_l3_round_measure";
            if (shot != null && _shots.Add(shot))
            {
                if (shot is "t_TUT201" or "t_TUT106A") await Sec(1.3);   // let the rib count / bouquet toss play out (2x speed)
                await Snap(shot);
            }
            await BotStep();
        }
        Engine.TimeScale = 1;
        var s = G.Save;
        Check("autoplay: all three requests cleared", s.FirstCleared.All(x => x), string.Join(",", s.FirstCleared));
        Check("autoplay: ending seen and sign replaced", s.EndingDone && _m.PermanentSign);
        Check("autoplay: epilogue postcard reached", _shots.Contains("a4_interaction_postcard") && _shots.Contains("a7_epilogue_end16"));
        Check("autoplay: Edgar and Maggie recruited", s.EdgarLevel >= 1 && s.MaggieLevel >= 1, $"E{s.EdgarLevel} M{s.MaggieLevel}");
        Check("autoplay: all tutorials done once", s.TutorialDone.All(x => x));
        Check("autoplay: Flesh banked / spent", s.Flesh >= 0, $"flesh {s.Flesh} edgar {s.EdgarLevel} maggie {s.MaggieLevel}");
        Check("autoplay: one CSV row per run", CsvRows() == _m.RunsStarted, $"{CsvRows()} rows / {_m.RunsStarted} runs");
        Check("autoplay: reception reached", hubVisits > 0);
    }
}
