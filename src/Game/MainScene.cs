using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>What the player picked on a results screen.</summary>
public enum AfterResult { Continue, Retry, StaffRoom, Reception, Next, Title }

/// <summary>
/// The only scene; every location is a layer (GDD II.A complete flow):
///   Title -> New Game -> Intro -> L1 story -> L1 tutorial -> objective + countdown -> L1 -> results -> Edgar joins
///   -> staff room tutorial -> reception -> L2 ... -> L3 -> results -> ending -> reception.
///   Continue opens reception (next request / replay / staff room).
///   Choose level (from V7C, for quick testing): straight to the countdown and the level; no story, tutorial,
///   interaction, recruitment scene or ending; results offer Play again / Next level / Title.
/// Draw order is tree order (no z-index): room, desk, title, level picker, reception, gameplay, interaction,
/// staff room, dialogue, countdown, flash; modals go on top.
/// </summary>
public partial class MainScene : Control
{
    static GameRoot G => GameRoot.I;
    static SaveData Save => G.Save;

    private Control _room = null!;
    private Painter _desk = null!;
    private Control _title = null!, _levels = null!, _hub = null!;
    private GameplayView _game = null!;
    private StoryInteraction _interaction = null!;
    private StaffRoom _staff = null!;
    private DialogueOverlay _dialogue = null!;
    private Label _countdown = null!;
    private ColorRect _flash = null!;

    // title
    private Label _logo = null!, _tagline = null!, _subtitle = null!, _variant = null!;
    private Button _new = null!, _continue = null!, _choose = null!, _settings = null!, _quit = null!;
    private NpcView _titleMorta = null!;
    // level picker
    private Label _levelsTitle = null!;
    private readonly List<(Button button, Label name, Label desc)> _levelButtons = new();
    private Button _levelsBack = null!;
    // reception
    private Label _hubTitle = null!, _hubFlesh = null!, _hubStatus = null!;
    private VBoxContainer _hubButtons = null!;
    private NpcView _hubMorta = null!;
    private TaskCompletionSource<string>? _hubTcs;

    private bool _busy;
    private bool _propsOnDesk;
    private bool _permanentSign;
    private readonly HashSet<int> _openSeen = new();

    // ---- dev hooks (never reachable from the player UI)
    public GameplayView Game => _game;
    public DialogueOverlay Dialogue => _dialogue;
    public StoryInteraction Interaction => _interaction;
    public StaffRoom Staff => _staff;
    public bool OnTitle => _title.Visible && !_busy;
    public bool LevelSelectOpen => _levels.Visible;
    public bool HubOpen => _hubTcs != null;
    public bool InCountdown => _countdown.Visible;
    public RoundResult? LastResult { get; private set; }
    public SettlementReport? LastReport { get; private set; }
    public Button NewGameButton => _new;
    public Button ContinueButton => _continue;
    public Button ChooseLevelButton => _choose;
    public IReadOnlyList<Button> LevelButtons => _levelButtons.Select(b => b.button).ToList();
    public IEnumerable<Button> HubButtons => _hubButtons.GetChildren().OfType<Button>();
    public Dictionary<AfterResult, Button> ResultButtons { get; } = new();
    public bool ResultsOpen => _resultsTcs != null;
    public bool PermanentSign => _permanentSign;
    public int RunsStarted { get; private set; }

    public override void _Ready()
    {
        Size = new Vector2(1920, 1080);
        Theme = G.Theme;
        Build();
        G.LanguageChanged += RefreshTexts;
        RefreshTexts();
        ShowTitle();
        if (G.DevMode) DevHarness.Attach(this);
    }

    public override void _ExitTree() => G.LanguageChanged -= RefreshTexts;

    // ------------------------------------------------------------------ build

    private void Build()
    {
        _room = Backdrop.Create();
        AddChild(_room);
        _desk = new Painter { Paint = PaintDesk, Animated = true };
        UiKit.Place(_desk, 0, 0, 1920, 1080);
        AddChild(_desk);

        BuildTitle();
        BuildLevelSelect();
        BuildHub();

        _game = new GameplayView { Visible = false, Room = _room };
        AddChild(_game);
        _interaction = new StoryInteraction();
        AddChild(_interaction);
        _staff = new StaffRoom();
        AddChild(_staff);
        _dialogue = new DialogueOverlay { OnCue = OnCue };
        AddChild(_dialogue);

        _countdown = UiKit.Label("", 260, UiKit.Gold, HorizontalAlignment.Center, bold: true);
        _countdown.AddThemeConstantOverride("outline_size", 24);
        _countdown.AddThemeColorOverride("font_outline_color", new Color(0.1f, 0.06f, 0.1f));
        UiKit.Place(_countdown, 0, 340, 1920, 400);
        _countdown.Visible = false;
        AddChild(_countdown);
        _flash = UiKit.Place(new ColorRect { Color = new Color(1, 1, 1, 0), MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 1080);
        AddChild(_flash);
    }

    private void BuildTitle()
    {
        _title = UiKit.Place(new Control { MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 1080);
        AddChild(_title);
        _titleMorta = new NpcView { Framed = true, ShowName = true };
        UiKit.Place(_titleMorta, 90, 60, 600, 960);
        _title.AddChild(_titleMorta);
        _titleMorta.Npc = "morta";
        const float px = 800, pw = 820;
        _title.AddChild(UiKit.Place(new Painter { Paint = p => Art.Fill(p, Art.RoundRect(0, 0, p.Size.X, p.Size.Y, 36), UiKit.Panel, UiKit.Frame, 3) }, px, 110, pw, 860));
        _logo = UiKit.Label("", 130, UiKit.Gold, HorizontalAlignment.Center, bold: true);
        UiKit.Place(_logo, px, 140, pw, 150);
        _title.AddChild(_logo);
        _tagline = UiKit.Label("", 42, UiKit.Accent, HorizontalAlignment.Center, bold: true);
        UiKit.Place(_tagline, px, 286, pw, 56);
        _title.AddChild(_tagline);
        _subtitle = UiKit.Label("", 28, UiKit.InkDim, HorizontalAlignment.Center);
        UiKit.Place(_subtitle, px, 344, pw, 44);
        _title.AddChild(_subtitle);

        float cx = px + pw / 2, y = 420;
        Button Add(Action a, float h, int size)
        {
            var b = UiKit.Button("", a, size, new Vector2(480, h));
            UiKit.Place(b, cx - 240, y, 480, h);
            _title.AddChild(b);
            y += h + 18;
            return b;
        }
        _new = Add(() => _ = NewGame(), 100, 46);
        _continue = Add(() => _ = ContinueGame(), 84, 36);
        _choose = Add(ShowLevelSelect, 76, 32);
        _settings = Add(() => _ = TitleSettings(), 70, 30);
        _quit = Add(() => GetTree().Quit(), 70, 30);

        _variant = UiKit.Label("", 20, new Color(1, 1, 1, 0.35f), HorizontalAlignment.Right);
        UiKit.Place(_variant, 1500, 1036, 400, 34);
        _title.AddChild(_variant);
    }

    /// <summary>Choose level (from V7C): one big button per level plus Back (Esc also goes back).</summary>
    private void BuildLevelSelect()
    {
        _levels = UiKit.Place(new Control { MouseFilter = MouseFilterEnum.Ignore, Visible = false }, 0, 0, 1920, 1080);
        AddChild(_levels);
        const float pw = 1100, px = (1920 - pw) / 2;
        int n = Levels.Count;
        float btnH = 168, gap = 24;
        float panelH = 200 + n * btnH + (n - 1) * gap + 150;
        float py = (1080 - panelH) / 2;
        _levels.AddChild(UiKit.Place(new Painter { Paint = p => Art.Fill(p, Art.RoundRect(0, 0, p.Size.X, p.Size.Y, 36), UiKit.Panel, UiKit.Frame, 3) }, px, py, pw, panelH));
        _levelsTitle = UiKit.Wrapped("", 30, UiKit.InkDim, HorizontalAlignment.Center);
        UiKit.Place(_levelsTitle, px + 40, py + 30, pw - 80, 140);
        _levels.AddChild(_levelsTitle);
        for (int i = 0; i < n; i++)
        {
            int level = Levels.All[i].Number;
            float by = py + 200 + i * (btnH + gap);
            var b = UiKit.Button("", () => _ = QuickPlay(level), 30, new Vector2(pw - 160, btnH));
            UiKit.Place(b, px + 80, by, pw - 160, btnH);
            _levels.AddChild(b);
            var name = UiKit.Label("", 50, UiKit.Ink, HorizontalAlignment.Center, bold: true);
            UiKit.Place(name, 0, btnH / 2 - 71, pw - 160, 76);
            b.AddChild(name);
            var desc = UiKit.Label("", 28, UiKit.InkDim, HorizontalAlignment.Center);
            UiKit.Place(desc, 0, btnH / 2 + 13, pw - 160, 50);
            b.AddChild(desc);
            _levelButtons.Add((b, name, desc));
        }
        _levelsBack = UiKit.Button("", ShowTitle, 30, new Vector2(260, 76));
        UiKit.Place(_levelsBack, px + (pw - 260) / 2, py + panelH - 112, 260, 76);
        _levels.AddChild(_levelsBack);
    }

    private void BuildHub()
    {
        _hub = UiKit.Place(new Control { MouseFilter = MouseFilterEnum.Ignore, Visible = false }, 0, 0, 1920, 1080);
        AddChild(_hub);
        _hubMorta = new NpcView { Framed = true, ShowName = true };
        UiKit.Place(_hubMorta, 90, 120, 560, 860);
        _hub.AddChild(_hubMorta);
        _hubMorta.Npc = "morta";
        const float px = 760, pw = 1060;
        _hub.AddChild(UiKit.Place(new Painter { Paint = p => Art.Fill(p, Art.RoundRect(0, 0, p.Size.X, p.Size.Y, 36), UiKit.Panel, UiKit.Frame, 3) }, px, 150, pw, 760));
        _hubTitle = UiKit.Label("", 60, UiKit.Gold, HorizontalAlignment.Center, bold: true);
        UiKit.Place(_hubTitle, px, 165, pw, 80);
        _hub.AddChild(_hubTitle);
        _hubFlesh = UiKit.Label("", 34, UiKit.Gold, HorizontalAlignment.Center, bold: true);
        UiKit.Place(_hubFlesh, px, 240, pw, 50);
        _hub.AddChild(_hubFlesh);
        _hubStatus = UiKit.Wrapped("", 28, UiKit.Ink, HorizontalAlignment.Center);
        UiKit.Place(_hubStatus, px + 40, 292, pw - 80, 90);
        _hub.AddChild(_hubStatus);
        _hubButtons = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Begin };
        _hubButtons.AddThemeConstantOverride("separation", 14);
        UiKit.Place(_hubButtons, px + 190, 390, pw - 380, 500);
        _hub.AddChild(_hubButtons);
    }

    private void RefreshTexts()
    {
        _logo.Text = G.T("title.logo");
        _tagline.Text = G.T("title.tagline");
        _subtitle.Text = G.T("title.subtitle");
        _new.Text = G.T("title.new");
        _continue.Text = G.T("title.continue");
        _choose.Text = G.T("title.choose");
        _settings.Text = G.T("title.settings");
        _quit.Text = G.T("title.quit");
        _variant.Text = G.F("title.variant", G.Variant);
        _titleMorta.Refresh();
        _hubMorta.Refresh();
        _levelsTitle.Text = G.T("levels.title");
        for (int i = 0; i < _levelButtons.Count; i++)
        {
            int level = Levels.All[i].Number;
            _levelButtons[i].name.Text = G.T($"level.{level}.name");
            _levelButtons[i].desc.Text = G.T($"level.{level}.desc");
        }
        _levelsBack.Text = G.T("levels.back");
        _game.RefreshTexts();
        if (_hub.Visible) RefreshHub();
    }

    private void HideAll()
    {
        _title.Visible = _levels.Visible = _hub.Visible = false;
        _game.Visible = false;
        _countdown.Visible = false;
    }

    private void ShowTitle()
    {
        HideAll();
        _title.Visible = true;
        _continue.Disabled = !Save.HasGame;
        RefreshTexts();
    }

    private void ShowLevelSelect()
    {
        if (_busy) return;
        HideAll();
        _levels.Visible = true;
    }

    private async Task TitleSettings()
    {
        await Modals.Settings(this, allowReset: true, onReset: ShowTitle);
        ShowTitle();
    }

    public override void _Input(InputEvent ev)
    {
        if (_levels.Visible && !_busy && ev is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            ShowTitle();
            GetViewport()?.SetInputAsHandled();
        }
    }

    // ------------------------------------------------------------------ cues and desk

    private void OnCue(string cue)
    {
        switch (cue)
        {
            case "props": _propsOnDesk = true; break;
            case "knock":
                G.Sfx.Play(SfxEvent.Knock);
                _ = Knock();
                break;
            case "sign":
                _permanentSign = true;
                G.Sfx.Play(SfxEvent.Ending);
                break;
        }
    }

    private async Task Knock()
    {
        for (int i = 0; i < 2; i++)
        {
            _flash.Color = new Color(1, 1, 1, 0.25f);
            await UiKit.Wait(this, 0.08);
            _flash.Color = new Color(1, 1, 1, 0);
            await UiKit.Wait(this, 0.12);
            G.Sfx.Play(SfxEvent.Knock);
        }
    }

    /// <summary>Reception desk props (placeholders): the agency sign and, after the intro, the three request folders.</summary>
    private void PaintDesk(Painter p)
    {
        if (_game.Visible) return;
        var bold = G.Theme.GetFont("bold", "Fonts");
        bool permanent = _permanentSign || Save.EndingDone;
        var sign = new Rect2(700, 22, 680, 76);
        if (_hub.Visible || _dialogue.Visible)
        {
            Art.DrawSign(p, sign, permanent);
            p.DrawString(bold, sign.Position + new Vector2(0, 54), G.T(permanent ? "sign.permanent" : "sign.trial"), HorizontalAlignment.Center, sign.Size.X, 40, permanent ? UiKit.Gold : UiKit.PhoneInk);
        }
        if ((_propsOnDesk || Save.IntroDone) && (_hub.Visible || _dialogue.Visible))
        {
            for (int i = 0; i < 3; i++)
            {
                var r = new Rect2(780 + i * 120, 950, 110, 90);
                bool done = Save.FirstCleared[i];
                Art.DrawFolder(p, r, done ? new Color(0.6f, 0.75f, 0.45f) : null);
                if (done) p.DrawString(bold, r.Position + new Vector2(0, 74), "✓", HorizontalAlignment.Center, r.Size.X, 40, UiKit.PhoneInk);
            }
        }
    }

    // ------------------------------------------------------------------ title -> story

    private async Task NewGame()
    {
        if (_busy) return;
        if (Save.HasGame && !await Modals.Confirm(this, G.T("title.confirm_new"))) return;
        _busy = true;
        try
        {
            G.StartNewSave();
            _openSeen.Clear();
            _permanentSign = false;
            _propsOnDesk = false;
            HideAll();
            await _dialogue.Play("intro");
            Save.IntroDone = true;
            G.Persist();
            await RunRequest(1);
            await HubLoop();
        }
        finally { _busy = false; ShowTitle(); }
    }

    private async Task ContinueGame()
    {
        if (_busy || !Save.HasGame) return;
        _busy = true;
        try { await HubLoop(); }
        finally { _busy = false; ShowTitle(); }
    }

    /// <summary>The first level that is unlocked and not yet cleared, or null when all are cleared.</summary>
    private static int? NextRequest()
    {
        for (int i = 0; i < SaveData.LevelCount; i++)
            if (Save.Unlocked[i] && !Save.FirstCleared[i]) return i + 1;
        return null;
    }

    // ------------------------------------------------------------------ reception

    private async Task HubLoop()
    {
        while (true)
        {
            await CheckPending();
            string action = await ShowHub();
            switch (action)
            {
                case "next":
                    if (NextRequest() is { } n) await RunRequest(n);
                    break;
                case "replay":
                {
                    var cleared = Enumerable.Range(1, 3).Where(i => Save.FirstCleared[i - 1]).ToList();
                    var items = cleared.Select(i => (G.T($"level.{i}.name") + "   " + G.F("hub.best_streak", Save.BestStreak[i - 1][Save.Settings.AssistArchive ? 1 : 0]), true)).ToList();
                    items.Add((G.T("common.back"), true));
                    int pick = await Modals.Menu(this, G.T("hub.replay"), items);
                    if (pick < cleared.Count) await RunRequest(cleared[pick]);
                    break;
                }
                case "staff":
                    await OpenStaffRoom(false);
                    break;
                case "settings":
                    await Modals.Settings(this, allowReset: true);
                    if (!Save.HasGame) return;   // progress was reset
                    break;
                default:
                    return;
            }
        }
    }

    private async Task<string> ShowHub()
    {
        HideAll();
        _hub.Visible = true;
        RefreshHub();
        _hubTcs = new TaskCompletionSource<string>();
        var r = await _hubTcs.Task;
        _hubTcs = null;
        _hub.Visible = false;
        return r;
    }

    private void RefreshHub()
    {
        _hubTitle.Text = G.T("hub.title");
        _hubFlesh.Text = G.F("hub.flesh", Save.Flesh);
        var next = NextRequest();
        _hubStatus.Text = next is { } n ? G.F("hub.next_desc", G.T($"level.{n}.name"), G.T($"speaker.{Levels.Get(n).ClientId}")) : G.T("hub.all_done");
        foreach (Node c in _hubButtons.GetChildren()) c.QueueFree();
        void Add(string text, string action, bool enabled = true)
        {
            var b = UiKit.Button(text, () => _hubTcs?.TrySetResult(action), 32, new Vector2(680, 70));
            b.Disabled = !enabled;
            _hubButtons.AddChild(b);
        }
        if (next.HasValue) Add(G.T("hub.next"), "next");
        if (Save.FirstCleared.Any(x => x)) Add(G.T("hub.replay"), "replay");
        Add(Save.StaffRoomUnlocked ? G.T("hub.staff") : G.T("hub.staff_locked"), "staff", Save.StaffRoomUnlocked);
        Add(G.T("hub.settings"), "settings");
        Add(G.T("hub.title_screen"), "title");
    }

    /// <summary>Recruitment scenes and the ending that were earned but not seen (e.g. cleared via Choose level).</summary>
    private async Task CheckPending()
    {
        if (Save.FirstCleared[0] && !Save.EdgarIntroSeen) await EdgarJoins();
        if (Save.FirstCleared[1] && !Save.MaggieIntroSeen) await MaggieJoins(false);
        if (Save.FirstCleared[2] && !Save.EndingDone && Save.FirstCleared[0] && Save.FirstCleared[1]) await RunEnding();
    }

    private async Task OpenStaffRoom(bool tutorial)
    {
        HideAll();
        await _staff.Show(_dialogue, tutorial && !Save.StaffRoomTutorialDone);
    }

    private async Task EdgarJoins()
    {
        HideAll();
        await _dialogue.Play("l1_join");
        Save.EdgarIntroSeen = true;
        G.Persist();
        await OpenStaffRoom(true);
    }

    private async Task MaggieJoins(bool offerStaffRoom)
    {
        HideAll();
        await _dialogue.Play("l2_join");
        Save.MaggieIntroSeen = true;
        G.Persist();
        if (offerStaffRoom && await Modals.Choice(this, "", G.T("join.maggie_choice"), G.T("hub.staff"), G.T("results.reception")) == 0)
            await OpenStaffRoom(false);
    }

    private async Task RunEnding()
    {
        HideAll();
        await _dialogue.Play("ending_a");
        _permanentSign = true;
        await _dialogue.Play("ending_b");
        Save.EndingDone = true;
        G.Persist();
        _hub.Visible = true;   // the reception with the new sign behind the box
        while (await Modals.Choice(this, G.T("ending.title"), G.T("ending.body"), G.T("ending.return"), G.T("ending.credits")) == 1)
            await Modals.Info(this, G.T("ending.credits"), G.T("credits.body"), G.T("common.back"));
        _hub.Visible = false;
    }

    // ------------------------------------------------------------------ requests

    /// <summary>Story mode: one client request from story to results (and recruitment / ending on a first clear).</summary>
    private async Task RunRequest(int n)
    {
        var def = Levels.Get(n);
        HideAll();
        if (!Save.FirstCleared[n - 1] && _openSeen.Add(n)) await _dialogue.Play($"l{n}_open");
        if (!Save.TutorialDone[n - 1])
        {
            G.ApplyVariant(n);
            _game.Visible = true;
            await Tutorials.Run(_game, Levels.ForPlay(n), Save.Staff, Save.Settings.AssistArchive);
            Save.TutorialDone[n - 1] = true;
            G.Persist();
            if (G.Story.Has($"l{n}_tut_after")) { _game.Visible = false; await _dialogue.Play($"l{n}_tut_after"); }
        }
        await PlayLoop(n, story: true);
    }

    /// <summary>Choose level: straight to the countdown; Play again / Next level / Title.</summary>
    private async Task QuickPlay(int level)
    {
        if (_busy) return;
        _busy = true;
        try { await PlayLoop(level, story: false); }
        finally { _busy = false; ShowTitle(); }
    }

    private async Task PlayLoop(int n, bool story)
    {
        bool briefed = !story;
        while (true)
        {
            G.ApplyVariant(n);
            var level = Levels.ForPlay(n);
            HideAll();
            _game.Visible = true;
            _game.SetupLevel(level, Save.Staff);
            if (!briefed)
            {
                briefed = true;
                await Modals.Info(this, G.T($"level.{n}.name"), G.F("objective.body", level.ArchiveGoal, (int)level.MainSeconds, _game.DevRuleText), G.T("objective.start"));
            }
            await Countdown();
            var (r, report) = await PlayRun(level, story ? "story" : "quick");
            if (r.Reason == EndReason.Retry) continue;          // reshuffled, straight back to the countdown
            if (r.Reason == EndReason.Quit) return;

            AfterResult choice;
            if (story)
            {
                if (r.Won)
                {
                    // the story interaction sits between the WIN lines (script order), then results
                    _game.Visible = false;
                    await _dialogue.Play($"l{n}_win_a");
                    await _interaction.Run(n, level.ClientId);
                    await _dialogue.Play($"l{n}_win_b");
                }
                else
                {
                    await _dialogue.Play($"l{n}_fail");
                }
                choice = await Results(r, report, story: true);
                if (r.Won && report.FirstClear)
                {
                    if (n == 1) await EdgarJoins();
                    else if (n == 2) await MaggieJoins(true);
                    else await RunEnding();
                    return;
                }
            }
            else choice = await Results(r, report, story: false);

            switch (choice)
            {
                case AfterResult.Retry: continue;
                case AfterResult.Next when Levels.Next(n) is { } next: n = next; continue;
                case AfterResult.StaffRoom: await OpenStaffRoom(false); return;
                default: return;
            }
        }
    }

    private async Task<(RoundResult, SettlementReport)> PlayRun(LevelDef level, string mode)
    {
        RunsStarted++;
        var staff = Save.Staff;
        var events = new EventLog(level.Number, mode);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var r = await _game.RunRound(level, G.NewSeed(), staff, Save.Settings.AssistArchive, events.Add);
        clock.Stop();
        LastResult = r;
        var report = Economy.Settle(Save, r);   // pays exactly once; abandoned runs pay nothing
        if (report.Granted) G.Persist();        // save right after results
        LastReport = report;
        ResultLog.Append(r, mode, staff, report.Granted ? report.Total : 0, clock.Elapsed.TotalSeconds);
        events.Flush(r.RoundId);
        return (r, report);
    }

    private async Task Countdown()
    {
        _countdown.Visible = true;
        for (int i = (int)GameConfig.CountdownSeconds; i >= 1; i--)
        {
            _countdown.Text = i.ToString();
            G.Sfx.Play(SfxEvent.Countdown);
            await UiKit.Wait(this, 1.0);
        }
        _countdown.Visible = false;
    }

    // ------------------------------------------------------------------ results (GDD II.J)

    private TaskCompletionSource<AfterResult>? _resultsTcs;

    private async Task<AfterResult> Results(RoundResult r, SettlementReport rep, bool story)
    {
        _game.Visible = true;
        var tcs = new TaskCompletionSource<AfterResult>();
        _resultsTcs = tcs;
        ResultButtons.Clear();
        var h = Modals.Open(this, G.T(r.Won ? "results.won" : "results.failed"), 1240);
        h.Box.AddChild(UiKit.Label(G.T($"level.{r.LevelNumber}.name"), 30, UiKit.Accent, HorizontalAlignment.Center, bold: true));
        if (!r.Won) h.Box.AddChild(UiKit.Label(G.T("results.fail_line"), 30, UiKit.Ink, HorizontalAlignment.Center));
        h.Box.AddChild(UiKit.Label(G.F("results.flesh_total", rep.Total), 70, UiKit.Gold, HorizontalAlignment.Center, bold: true));

        var breakdown = new VBoxContainer();
        breakdown.AddThemeConstantOverride("separation", 0);
        void Line(string text, Color c) => breakdown.AddChild(UiKit.Label(text, 28, c, HorizontalAlignment.Center));
        Line(G.F("results.correct", r.Correct, r.FleshFromCorrect), UiKit.Ink);
        if (r.FleshLost > 0) Line(G.F("results.errors", r.Wrong, r.FleshLost), UiKit.Bad);
        Line(G.F("results.archives", r.ArchivedCount, r.FleshFromArchives), UiKit.Ink);
        if (rep.ClearFlesh > 0) Line(G.F("results.clear", rep.ClearFlesh), UiKit.Good);
        if (rep.FirstClearFlesh > 0) Line(G.F("results.first_clear", rep.FirstClearFlesh), UiKit.Good);
        h.Box.AddChild(breakdown);

        var stats = new GridContainer { Columns = 3 };
        stats.AddThemeConstantOverride("h_separation", 50);
        stats.AddThemeConstantOverride("v_separation", 4);
        string[] cells =
        {
            G.F("results.archived", r.ArchivedCount, r.ArchiveGoal),
            G.F("results.accuracy", r.Accuracy * 100),
            G.F("results.best_streak", r.BestStreak, r.StreakTarget),
            G.F("results.attempts", r.ArchiveAttempts),
            G.F("results.time_left", r.TimeLeft),
            G.F("results.timeouts", r.Timeouts),
        };
        foreach (var c in cells) stats.AddChild(UiKit.Label(c, 26, UiKit.InkDim));
        var statsRow = new CenterContainer();
        statsRow.AddChild(stats);
        h.Box.AddChild(statsRow);
        h.Box.AddChild(UiKit.Label(G.F("results.balance", rep.Balance), 32, UiKit.Gold, HorizontalAlignment.Center, bold: true));
        foreach (var k in rep.UnlockKeys) h.Box.AddChild(UiKit.Label("★ " + G.T(k), 28, UiKit.Good, HorizontalAlignment.Center, bold: true));

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 24);
        void Btn(AfterResult a, string key)
        {
            var b = UiKit.Button(G.T(key), () => { h.Close(); tcs.TrySetResult(a); }, 30, new Vector2(300, 76));
            ResultButtons[a] = b;
            row.AddChild(b);
        }
        if (story)
        {
            if (r.Won) Btn(AfterResult.Continue, "results.continue");
            else
            {
                Btn(AfterResult.Retry, "results.retry");
                if (Save.StaffRoomUnlocked) Btn(AfterResult.StaffRoom, "hub.staff");
                Btn(AfterResult.Reception, "results.reception");
            }
        }
        else
        {
            Btn(AfterResult.Retry, "results.again");
            if (Levels.Next(r.LevelNumber).HasValue) Btn(AfterResult.Next, "results.next");
            Btn(AfterResult.Title, "results.title");
        }
        h.Box.AddChild(row);
        var first = ResultButtons.Values.First();
        ModalKeys.Attach(h.Root, k => { if (k is Key.Enter or Key.KpEnter) first.EmitSignal(BaseButton.SignalName.Pressed); });
        var choice = await tcs.Task;
        _resultsTcs = null;
        ResultButtons.Clear();
        return choice;
    }
}
