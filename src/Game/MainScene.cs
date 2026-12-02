using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>What the player picked on a results screen.</summary>
public enum AfterResult { Continue, Retry, StaffRoom, Reception, Next, Title }

/// <summary>
/// The only scene; every location is a layer (CDD V5.2 II.A complete flow):
///   Title (CLOSED sign) -> NEW GAME (sign flips to OPEN) -> intro -> L1 story (door gap) -> L1 tutorial -> objective +
///   countdown -> L1 -> WIN lines + handkerchief + S1 + stamp + Morta's stock -> results -> staff room: Edgar joins
///   -> front desk -> L2 ... Maggie joins -> L3 ... nameplate + nail -> results -> ending -> epilogue -> front desk.
///   LOAD GAME flips the sign and opens the front desk (next request / replay / staff room / settings / title).
///   Choose level (dev, from V7C): straight to the countdown; no story, tutorial, interaction, recruitment or ending.
/// Draw order is tree order: room, title, level picker, front desk, gameplay, results, interaction, staff room,
/// dialogue, countdown, flash; modals go on top.
/// </summary>
public partial class MainScene : Control
{
    static GameRoot G => GameRoot.I;
    static SaveData Save => G.Save;

    private Control _room = null!;
    private Control _title = null!, _levels = null!, _hub = null!, _results = null!;
    private GameplayView _game = null!;
    private StoryInteraction _interaction = null!;
    private StaffRoom _staff = null!;
    private DialogueOverlay _dialogue = null!;
    private Label _countdown = null!;
    private ColorRect _flash = null!;

    // title
    private Label _logo = null!, _tagline = null!, _variant = null!;
    private Button _new = null!, _load = null!, _choose = null!, _settings = null!, _quit = null!;
    // level picker
    private Label _levelsTitle = null!;
    private readonly List<(Button button, Label name, Label desc)> _levelButtons = new();
    private Button _levelsBack = null!;
    // front desk (office.png): the folder stack is the request entry
    private Label _hubFlesh = null!, _hubStatus = null!;
    private Painter _hubFolders = null!;
    private VBoxContainer _hubButtons = null!;
    private TaskCompletionSource<string>? _hubTcs;
    private bool _folderHover;
    static readonly Rect2 FolderStack = new(520, 660, 860, 400);   // the cream folders on the office desk

    private bool _busy;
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
    public Button ContinueButton => _load;
    public Button ChooseLevelButton => _choose;
    public IReadOnlyList<Button> LevelButtons => _levelButtons.Select(b => b.button).ToList();
    public IEnumerable<Button> HubButtons => _hubButtons.GetChildren().OfType<Button>();
    public Rect2 HubFolderRect => FolderStack;
    public Dictionary<AfterResult, Button> ResultButtons { get; } = new();
    public bool ResultsOpen => _resultsTcs != null;
    public bool ResultsShowNew { get; private set; }
    public string? ResultsNewPortrait { get; private set; }
    public bool PermanentSign => _permanentSign;
    public bool SignOpen { get; private set; }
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

        BuildTitle();
        BuildLevelSelect();
        BuildHub();

        _game = new GameplayView { Visible = false, Room = _room };
        AddChild(_game);
        _results = UiKit.Place(new Control { MouseFilter = MouseFilterEnum.Stop, Visible = false }, 0, 0, 1920, 1080);
        AddChild(_results);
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

    /// <summary>Title (CDD III.C2): the agency door with the CLOSED sign; tape buttons on the left, top to bottom
    /// NEW GAME / LOAD GAME / SETTINGS / QUIT (button text rendered by the UI), plus the dev Choose level.</summary>
    private void BuildTitle()
    {
        _title = UiKit.Place(new Control { MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 1080);
        AddChild(_title);
        _logo = UiKit.Label("", 190, new Color(0.96f, 0.36f, 0.6f), HorizontalAlignment.Center, bold: true);
        _logo.AddThemeConstantOverride("outline_size", 14);
        _logo.AddThemeColorOverride("font_outline_color", new Color(0.12f, 0.04f, 0.16f));
        _title.AddChild(_logo);
        // v8.5: logo, tagline, the four tape buttons and the dev button form one column, centred vertically on the screen
        // (the gap between the tagline and the buttons is kept small)
        const float taglineH = 60, gapToButtons = 12, btnH = 120, btnGap = 20, gapToChoose = 40, chooseH = 74;
        float logoH = 200, logoW = 0;
        AtlasTexture? logoArt = null;
        // v8.4: the artist's ZINDER logo replaces the text title (never both). The PNG has a wide transparent margin,
        // so only its visible area is drawn, scaled with its aspect kept; the file itself is untouched.
        if (V52.Tex("ui/logo.png") is { } logoTex)
        {
            var used = logoTex.GetImage()?.GetUsedRect() ?? new Rect2I(0, 0, logoTex.GetWidth(), logoTex.GetHeight());
            logoArt = new AtlasTexture { Atlas = logoTex, Region = new Rect2(used.Position, used.Size) };
            logoW = logoH * used.Size.X / Mathf.Max(1, used.Size.Y);
            if (logoW > 640) { logoH *= 640 / logoW; logoW = 640; }
        }
        float total = logoH + 4 + taglineH + gapToButtons + 4 * btnH + 3 * btnGap + gapToChoose + chooseH;
        float top = (1080 - total) / 2;
        if (logoArt != null)
        {
            var logo = new TextureRect
            {
                Texture = logoArt, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspect,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            _logoW = logoW;
            _title.AddChild(UiKit.Place(logo, ButtonsCx - logoW / 2, top, logoW, logoH));
            _logo.Visible = false;
        }
        else UiKit.Place(_logo, ButtonsCx - 450, top, 900, logoH);
        _taglineY = top + logoH + 4;
        // v8.5: Creepster (SIL OFL, assets/fonts/creepster/OFL.txt), corpse green with a dark ink-green outline
        _tagline = UiKit.Label("", 40, TaglineColor, _logoW > 0 ? HorizontalAlignment.Center : HorizontalAlignment.Left);
        if (GD.Load<FontFile>("res://assets/fonts/creepster/Creepster-Regular.ttf") is { } creepster)
            _tagline.AddThemeFontOverride("font", creepster);
        _tagline.AddThemeConstantOverride("outline_size", TaglineOutline);
        _tagline.AddThemeColorOverride("font_outline_color", TaglineOutlineColor);
        if (_logoW > 0) UiKit.Place(_tagline, ButtonsCx - _logoW / 2 - 20, _taglineY, _logoW + 40, taglineH);
        else UiKit.Place(_tagline, ButtonsCx - 400, _taglineY, 800, taglineH);
        _title.AddChild(_tagline);

        float y = _taglineY + taglineH + gapToButtons;
        Button Add(Action a)
        {
            var b = UiKit.Button("", a, 46, new Vector2(420, btnH));
            UiKit.Place(b, ButtonsCx - 210, y, 420, btnH);
            _title.AddChild(b);
            y += btnH + btnGap;
            return b;
        }
        _new = Add(() => _ = NewGame());
        _load = Add(() => _ = LoadGame());
        _settings = Add(() => _ = TitleSettings());
        _quit = Add(() => GetTree().Quit());
        _choose = UiKit.Button("", ShowLevelSelect, 26, new Vector2(300, chooseH));
        UiKit.Place(_choose, ButtonsCx - 150, y - btnGap + gapToChoose, 300, chooseH);
        _title.AddChild(_choose);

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
            var b = Flat(UiKit.Button("", () => _ = QuickPlay(level), 30, new Vector2(pw - 160, btnH)));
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
        _levelsBack = Flat(UiKit.Button("", ShowTitle, 30, new Vector2(260, 84)));
        UiKit.Place(_levelsBack, px + (pw - 260) / 2, py + panelH - 112, 260, 84);
        _levels.AddChild(_levelsBack);
    }

    /// <summary>The previous flat button look (the tape art stretches badly at this size).</summary>
    private static Button Flat(Button b)
    {
        b.AddThemeStyleboxOverride("normal", UiKit.Box(new Color(0.3f, 0.18f, 0.26f), 14, UiKit.Frame, 2));
        b.AddThemeStyleboxOverride("hover", UiKit.Box(new Color(0.42f, 0.25f, 0.35f), 14, UiKit.Accent, 3));
        b.AddThemeStyleboxOverride("pressed", UiKit.Box(new Color(0.55f, 0.2f, 0.36f), 14, UiKit.Accent, 3));
        b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        return b;
    }

    /// <summary>Front desk between chapters (office.png): click the folder stack for the next request (it glows on
    /// hover); Morta's magenta folder at the bottom stays shut. Tape buttons for replay, staff room, settings, title.</summary>
    private void BuildHub()
    {
        _hub = UiKit.Place(new Control { MouseFilter = MouseFilterEnum.Ignore, Visible = false }, 0, 0, 1920, 1080);
        AddChild(_hub);
        _hubFolders = new Painter { Paint = PaintHubFolders, Animated = true, MouseFilter = MouseFilterEnum.Stop };
        UiKit.Place(_hubFolders, FolderStack.Position.X, FolderStack.Position.Y, FolderStack.Size.X, FolderStack.Size.Y);
        _hubFolders.MouseEntered += () => { _folderHover = NextRequest() != null || Save.FirstCleared.Any(x => x); UpdateFolderCursor(); };
        _hubFolders.MouseExited += () => _folderHover = false;
        _hubFolders.GuiInput += ev =>
        {
            if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
            {
                if (NextRequest() != null) _hubTcs?.TrySetResult("next");
                else if (Save.FirstCleared.Any(x => x)) _hubTcs?.TrySetResult("replay");
            }
        };
        _hub.AddChild(_hubFolders);
        _hubStatus = UiKit.Wrapped("", 36, Colors.White, HorizontalAlignment.Center);
        _hubStatus.AddThemeFontOverride("font", G.Theme.GetFont("bold", "Fonts"));
        _hubStatus.AddThemeConstantOverride("outline_size", 10);
        _hubStatus.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.04f, 0.1f));
        UiKit.Place(_hubStatus, 360, 24, 1000, 110);
        _hub.AddChild(_hubStatus);
        _hubFlesh = UiKit.Label("", 44, UiKit.Gold, HorizontalAlignment.Right, bold: true);
        _hubFlesh.AddThemeConstantOverride("outline_size", 10);
        _hubFlesh.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.04f, 0.1f));
        UiKit.Place(_hubFlesh, 1300, 24, 590, 70);
        _hub.AddChild(_hubFlesh);
        _hubButtons = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        _hubButtons.AddThemeConstantOverride("separation", 6);
        UiKit.Place(_hubButtons, 1500, 600, 390, 460);
        _hub.AddChild(_hubButtons);
    }

    private void UpdateFolderCursor() =>
        _hubFolders.MouseDefaultCursorShape = _folderHover ? CursorShape.PointingHand : CursorShape.Arrow;

    /// <summary>Hover = the folder stack (painted into office.png) bobs a little; no outline glow.</summary>
    private void PaintHubFolders(Painter p)
    {
        if (!_folderHover) return;
        var tex = V52.Tex("bg/office.png");
        if (tex == null) return;
        // the backdrop covers (-20,-20)-(1940,1100) keeping aspect: map this rect back into the texture
        float k = Mathf.Max(1960f / tex.GetWidth(), 1120f / tex.GetHeight());
        var origin = new Vector2(-20 + (1960 - tex.GetWidth() * k) / 2, -20 + (1120 - tex.GetHeight() * k) / 2);
        var src = new Rect2((FolderStack.Position - origin) / k, FolderStack.Size / k);
        float bob = -Mathf.Abs(Mathf.Sin(p.Time * 9)) * 7;
        p.DrawTextureRectRegion(tex, new Rect2(new Vector2(0, bob), p.Size), src);
    }

    const float ButtonsCx = 240 + 420 / 2f;   // centre of the title button column
    static readonly Color TaglineColor = new("#9BCB3C"), TaglineOutlineColor = new("#1E3A2B");
    const int TaglineOutline = 3;   // px, provisional (spec A)
    private float _logoW, _taglineY;

    /// <summary>Sizes the tagline font so the text is exactly as wide as the logo (any language).</summary>
    private void FitTagline()
    {
        if (_logoW <= 0 || _tagline.Text == "") return;
        var font = _tagline.GetThemeFont("font");
        float tw = font.GetStringSize(_tagline.Text, HorizontalAlignment.Left, -1, 40).X;
        if (tw <= 0) return;
        int size = Mathf.Clamp((int)(40 * _logoW / tw), 18, 64);   // capped so it stays inside its 70 px row above the buttons
        _tagline.AddThemeFontSizeOverride("font_size", size);
    }

    private void RefreshTexts()
    {
        _logo.Text = G.T("title.logo");
        _tagline.Text = G.T("title.tagline");
        FitTagline();
        _new.Text = G.T("title.new");
        _load.Text = G.T("title.load");
        _choose.Text = G.T("title.choose");
        _settings.Text = G.T("title.settings");
        _quit.Text = G.T("title.quit");
        _variant.Text = G.F("title.variant", G.Variant);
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
        _title.Visible = _levels.Visible = _hub.Visible = _results.Visible = false;
        _game.Visible = false;
        _countdown.Visible = false;
    }

    /// <summary>Which picture is behind everything: the title door, the front desk, the play room or the results board.</summary>
    private void Room(string which)
    {
        switch (which)
        {
            case "title": Backdrop.Set(_room, SignOpen ? "bg/title_open.png" : "bg/title_closed.png", 0f); break;
            case "play": Backdrop.Set(_room, "bg/play.png", 0.08f); break;
            case "results": Backdrop.Set(_room, "bg/results.png", 0f); break;
            default: Backdrop.Set(_room, "bg/office.png", 0.04f); break;
        }
    }

    private void ShowTitle()
    {
        HideAll();
        SignOpen = false;
        Room("title");
        _title.Visible = true;
        _load.Disabled = !Save.HasGame;
        RefreshTexts();
    }

    private void ShowLevelSelect()
    {
        if (_busy) return;
        HideAll();
        Room("office");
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

    // ------------------------------------------------------------------ cues

    private void OnCue(string cue)
    {
        switch (cue)
        {
            case "doorbell": G.Sfx.Play(SfxEvent.Doorbell); break;
            case "door_crash": G.Sfx.Play(SfxEvent.DoorCrash); _ = Flash(0.3f); break;
            case "stamp": G.Sfx.Play(SfxEvent.Stamp); break;
            case "knuckle": G.Sfx.Play(SfxEvent.Knuckle); break;
            case "pure_tone": G.Sfx.Play(SfxEvent.PureTone); break;
            case "tape_measure": G.Sfx.Play(SfxEvent.TapeMeasure); break;
            case "cough": G.Sfx.Play(SfxEvent.Cough); break;
            case "bark": G.Sfx.Play(SfxEvent.Bark); break;
            case "hum": _ = Hum(); break;
            case "folder4_nudge": _dialogue.NudgeFourthFolder(); break;
            case "sign":
                _permanentSign = true;
                G.Sfx.Play(SfxEvent.SignSlap);
                _ = Flash(0.4f);
                break;
            default:
                if (cue.StartsWith("staff_highlight:")) _staff.SetHighlight(cue["staff_highlight:".Length..]);
                break;
        }
    }

    private async Task Hum()
    {
        G.Sfx.Play(SfxEvent.Hum1);
        await UiKit.Wait(this, 0.5);
        G.Sfx.Play(SfxEvent.Hum2);
    }

    private async Task Flash(float strength)
    {
        _flash.Color = new Color(1, 1, 1, strength);
        var tw = _flash.CreateTween();
        tw.TweenProperty(_flash, "color:a", 0f, G.ReduceMotion ? 0.05 : 0.3);
        await ToSignal(tw, Tween.SignalName.Finished);
    }

    /// <summary>CLOSED -> OPEN with one quick flash and the board-slap sound; only then the game starts (III.C2).</summary>
    private async Task OpenSign()
    {
        SignOpen = true;
        G.Sfx.Play(SfxEvent.SignSlap);
        Room("title");
        await Flash(0.6f);
        await UiKit.Wait(this, 0.5);
    }

    // ------------------------------------------------------------------ title -> story

    private async Task NewGame()
    {
        if (_busy) return;
        if (Save.HasGame && !await Modals.Confirm(this, G.T("title.confirm_new"))) return;   // confirm before the sign flips
        _busy = true;
        try
        {
            await OpenSign();
            G.StartNewSave();
            _openSeen.Clear();
            _permanentSign = false;
            HideAll();
            Room("office");
            _dialogue.ResetStage();
            // v8.5: no scene caption; the folder stack sits on the desk until the player clicks it, then Morta appears
            await _dialogue.WaitForFolderStack();
            await _dialogue.Play("intro");
            // after INTRO11 Morta turns guilty without a word, then the doorbell rings
            await _dialogue.Beat("morta", "guilty", 0.5);
            G.Sfx.Play(SfxEvent.Doorbell);
            Save.IntroDone = true;
            G.Persist();
            await RunRequest(1);
            await HubLoop();
        }
        finally { _busy = false; ShowTitle(); }
    }

    private async Task LoadGame()
    {
        if (_busy || !Save.HasGame) return;
        _busy = true;
        try
        {
            await OpenSign();
            await HubLoop();
        }
        finally { _busy = false; ShowTitle(); }
    }

    /// <summary>The first level that is unlocked and not yet cleared, or null when all are cleared.</summary>
    private static int? NextRequest()
    {
        for (int i = 0; i < SaveData.LevelCount; i++)
            if (Save.Unlocked[i] && !Save.FirstCleared[i]) return i + 1;
        return null;
    }

    // ------------------------------------------------------------------ front desk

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
                    await OpenStaffRoom();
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
        Room("office");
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
        _hubFlesh.Text = G.F("hub.flesh", Save.Flesh);
        var next = NextRequest();
        _hubStatus.Text = next is { } n
            ? G.F("hub.next_desc", G.T($"speaker.{Levels.Get(n).ClientId}"), G.T($"request.l{n}"))
            : G.T("hub.all_done");
        foreach (Node c in _hubButtons.GetChildren()) c.QueueFree();
        void Add(string text, string action, bool enabled = true)
        {
            var b = UiKit.Button(text, () => _hubTcs?.TrySetResult(action), 28, new Vector2(390, 84));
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
        if (Save.FirstCleared[1] && !Save.MaggieIntroSeen) await MaggieJoins();
        if (Save.FirstCleared[2] && !Save.EndingDone && Save.FirstCleared[0] && Save.FirstCleared[1]) await RunEnding();
    }

    private async Task OpenStaffRoom(StaffId? start = null)
    {
        HideAll();
        await _staff.Show(start);
    }

    /// <summary>Edgar joins in the staff room (his scene behind the lines), then the staff-room lesson.</summary>
    private async Task EdgarJoins()
    {
        HideAll();
        _staff.ShowScene(StaffId.Edgar);
        _dialogue.ResetStage();
        _dialogue.StaffScene = true; _staff.SetDialogueMode(true);
        await _dialogue.Play("l1_join");
        Save.EdgarIntroSeen = true;
        Save.StaffRoomTutorialDone = true;   // v8.5: the staff-room lesson is JOIN106 itself (STAFF01 is not in the script)
        _dialogue.StaffScene = false; _staff.SetDialogueMode(false);
        G.Persist();
        _staff.SetHighlight(null);
        await OpenStaffRoom(StaffId.Edgar);
    }

    /// <summary>Maggie joins (insurance lesson on the plates), then the optional upgrade in the staff room.</summary>
    private async Task MaggieJoins()
    {
        HideAll();
        _staff.ShowScene(StaffId.Maggie);
        _dialogue.ResetStage();
        _dialogue.StaffScene = true; _staff.SetDialogueMode(true);
        await _dialogue.Play("l2_join");
        _dialogue.StaffScene = false; _staff.SetDialogueMode(false);
        Save.MaggieIntroSeen = true;
        G.Persist();
        _staff.SetHighlight(null);
        await OpenStaffRoom(StaffId.Maggie);
    }

    /// <summary>Ending (CDD N5): client replies (photo flip, tape, postcard), staff closing lines, the sign, Morta's
    /// request, then the epilogue postcard. Return to the agency / credits.</summary>
    private async Task RunEnding()
    {
        HideAll();
        Room("office");
        _dialogue.ResetStage();
        await _dialogue.Play("ending_a");
        await _dialogue.Play("ending_b");
        await _interaction.Run("photo");
        await _dialogue.Play("ending_b2");
        await _interaction.Run("tape");
        await _dialogue.Play("ending_c");
        _permanentSign = true;
        Save.EndingDone = true;
        G.Persist();
        await _dialogue.Play("epilogue_a");
        // v8.4: Morta's postcard is shown large in the middle (no prop frame); click flips it; END15 is laid out on the
        // back by the UI (no dialog box); continue puts it away, then END16
        await _interaction.Run("postcard");
        await _dialogue.Play("epilogue_b");
        _dialogue.ResetStage();
        _hub.Visible = true;   // the front desk behind the box
        while (await Modals.Choice(this, G.T("ending.title"), G.T("ending.body"), G.T("ending.return"), G.T("ending.credits")) == 1)
            await Modals.Info(this, G.T("ending.credits"), G.T("credits.body"), G.T("common.back"));
        _hub.Visible = false;
    }

    // ------------------------------------------------------------------ requests

    /// <summary>Story mode: one client request from story to results (and recruitment / ending on a first clear).</summary>
    private async Task RunRequest(int n)
    {
        HideAll();
        Room("office");
        if (!Save.FirstCleared[n - 1] && _openSeen.Add(n))
        {
            _dialogue.ResetStage();
            if (n == 1)
            {
                await _dialogue.Play("l1_open_a");
                await _interaction.Run("door");
                await _dialogue.Play("l1_open_b");
            }
            else await _dialogue.Play($"l{n}_open");
        }
        if (!Save.TutorialDone[n - 1])
        {
            G.ApplyVariant(n);
            Room("play");
            _game.Visible = true;
            await Tutorials.Run(_game, Levels.ForPlay(n), Save.Staff, Save.Settings.AssistArchive);
            Save.TutorialDone[n - 1] = true;
            G.Persist();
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
        while (true)
        {
            G.ApplyVariant(n);
            var level = Levels.ForPlay(n);
            HideAll();
            Room("play");
            _game.Visible = true;
            _game.SetupLevel(level, Save.Staff);
            // the objective shows before every countdown, retries and replays included (CDD III.C4)
            string body = G.F("objective.body", level.ArchiveGoal, (int)level.MainSeconds, _game.DevRuleText);
            if (level.Measures) body += "\n\n" + G.T("hint.measure");
            await Modals.Info(this, G.T($"level.{n}.name"), body, G.T("objective.start"));
            await Countdown();
            var (r, report) = await PlayRun(level, story ? "story" : "quick");
            if (r.Reason == EndReason.Retry) continue;          // reshuffled, straight back to the objective
            if (r.Reason == EndReason.Quit) return;

            AfterResult choice;
            if (story)
            {
                _game.Visible = false;
                Room("office");
                _dialogue.ResetStage();
                if (r.Won) await WinScenes(n, report.FirstClear, level.ClientId);
                else await _dialogue.Play($"l{n}_fail");
                choice = await Results(r, report, story: true);
                if (r.Won && report.FirstClear)
                {
                    if (n == 1) await EdgarJoins();
                    else if (n == 2) await MaggieJoins();
                    else await RunEnding();
                    return;
                }
            }
            else choice = await Results(r, report, story: false);

            switch (choice)
            {
                case AfterResult.Retry: continue;
                case AfterResult.Next when Levels.Next(n) is { } next: n = next; continue;
                case AfterResult.StaffRoom: await OpenStaffRoom(); return;
                default: return;
            }
        }
    }

    /// <summary>Post-level scenes in script order (CDD II.A / N): WIN lines with the interaction between them, the
    /// final partner (S1-S3), the stamped folder; Morta's foreshadowing only on the first clear.</summary>
    private async Task WinScenes(int n, bool firstClear, string client)
    {
        switch (n)
        {
            case 1:
                await _dialogue.Play("l1_win_a");
                await _interaction.Run("handkerchief", client);
                await _dialogue.Play("l1_win_b");
                if (firstClear) await _dialogue.Play("l1_post");
                break;
            case 2:
                await _dialogue.Play("l2_win_a");
                await _interaction.Run("xylophone", client);
                await _dialogue.Play("l2_win_b");
                break;
            default:
                await _dialogue.Play("l3_win_a");
                await _interaction.Run("nameplate", client);
                await _dialogue.Play("l3_win_b");
                await _interaction.Run("nail", client);
                await _dialogue.Play("l3_win_c");
                await _dialogue.Play("l3_stamp");
                break;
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

    // ------------------------------------------------------------------ results (CDD II.J / III.C6)

    private TaskCompletionSource<AfterResult>? _resultsTcs;

    /// <summary>The results board: stats on the navy board (left), the Flesh breakdown and balance on the pinned paper
    /// (right), NEW! bottom-left only when something unlocked; buttons below.</summary>
    private async Task<AfterResult> Results(RoundResult r, SettlementReport rep, bool story)
    {
        HideAll();
        Room("results");
        foreach (Node c in _results.GetChildren()) c.QueueFree();
        _results.Visible = true;
        var tcs = new TaskCompletionSource<AfterResult>();
        _resultsTcs = tcs;
        ResultButtons.Clear();
        ResultsShowNew = rep.UnlockKeys.Count > 0;
        ResultsNewPortrait = null;

        var board = new Color(39 / 255f, 32 / 255f, 79 / 255f);
        var paperInk = new Color(0.16f, 0.12f, 0.2f);
        Label L(string text, int size, Color col, float x, float y, float w, float h, HorizontalAlignment a = HorizontalAlignment.Left, bool bold = false)
        {
            var l = UiKit.Label(text, size, col, a, bold);
            UiKit.Place(l, x, y, w, h);
            l.ClipText = false;
            _results.AddChild(l);
            return l;
        }
        if (!ResultsShowNew)
            _results.AddChild(UiKit.Place(new ColorRect { Color = board, MouseFilter = MouseFilterEnum.Ignore }, 225, 740, 290, 175));   // the NEW! burst is painted in

        // left: headline + stats on the board, large, in two columns
        L(G.T(r.Won ? "results.won" : "results.failed"), 84, r.Won ? UiKit.Gold : UiKit.Bad, 260, 290, 940, 100, bold: true);
        L(G.T($"level.{r.LevelNumber}.name"), 38, UiKit.Accent, 266, 392, 940, 54, bold: true);
        if (!r.Won) L(G.T("results.fail_line"), 32, UiKit.Ink, 266, 446, 940, 48);
        // v8.5: each number is followed by its icon (folder, fire, heart, tombstone); no "Flesh kept" line
        var folderIcon = UiKit.Trimmed(Art.Ui("archive_frame_filled.png"));
        var fireIcon = UiKit.Trimmed(Art.Ui("combo_time_bar_fire.png"));
        var heartIcon = UiKit.Trimmed(Art.Ui("time_icon.png"));
        var stoneIcon = UiKit.Trimmed(V52.Tex("l3/tombstone.png"));
        var stats = new List<(string text, Texture2D? icon)>
        {
            (G.F("results.archived", r.ArchivedCount, r.ArchiveGoal), folderIcon),
        };
        if (r.Won) stats.Add((G.F("results.accuracy", r.Accuracy * 100), stoneIcon));
        stats.Add((G.F("results.best_streak", r.BestStreak, r.StreakTarget), fireIcon));
        if (r.Won)
        {
            stats.Add((G.F("results.attempts", r.ArchiveAttempts), folderIcon));
            stats.Add((G.F("results.time_left", r.TimeLeft), heartIcon));
            stats.Add((G.F("results.timeouts", r.Timeouts), heartIcon));
        }
        float sy = r.Won ? 480 : 520;
        for (int i = 0; i < stats.Count; i++)
            _results.AddChild(UiKit.Place(UiKit.IconText(stats[i].text, stats[i].icon, 44, UiKit.Ink, bold: i == 0), 280 + (i % 2) * 440, sy + (i / 2) * 82, 430, 64));
        if (ResultsShowNew)
        {
            // NEW!: the unlock lines, plus the new staff member's portrait when Edgar / Maggie joins
            float uy = 770, ux = 520;
            string? joined = rep.UnlockKeys.Contains("unlock.edgar") ? "edgar" : rep.UnlockKeys.Contains("unlock.maggie") ? "maggie" : null;
            if (joined != null && StaffRoom.Head(joined) is { } head)
            {
                ux = 670;
                var face = new Panel { MouseFilter = MouseFilterEnum.Ignore, ClipContents = true };
                face.AddThemeStyleboxOverride("panel", UiKit.Box(UiKit.LoungeGreen, 10, UiKit.Good, 4, 0));
                UiKit.Place(face, 528, 752, 128, 148);
                face.AddChild(UiKit.Place(new TextureRect { Texture = head, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = MouseFilterEnum.Ignore }, 4, 4, 120, 140));
                _results.AddChild(face);
                ResultsNewPortrait = joined;
            }
            foreach (var k in rep.UnlockKeys) { L(G.T(k), 34, UiKit.Good, ux, uy, 1160 - ux, 48, bold: true); uy += 50; }
        }

        // right: the pinned paper: total, the breakdown and the balance; every amount is followed by the Flesh icon
        float px = 1290, pw = 310, py = 340;
        var flesh = UiKit.FleshIcon;
        void Centered(HBoxContainer row, float y, float h)
        {
            row.Alignment = BoxContainer.AlignmentMode.Center;
            _results.AddChild(UiKit.Place(row, px, y, pw, h));
        }
        Centered(UiKit.IconText("+" + rep.Total, flesh, 76, UiKit.Wine, bold: true, iconScale: 0.9f), py, 110); py += 130;
        // each entry on two lines (label, then the amount + icon) so nothing runs past the paper
        void P(string label, string amount, Color c)
        {
            L(label, 24, new Color(c, 0.8f), px, py, pw, 32, HorizontalAlignment.Center);
            Centered(UiKit.IconText(amount, flesh, 28, c, bold: true), py + 30, 36);
            py += 70;
        }
        P(G.F("results.correct", r.Correct), "+" + r.FleshFromCorrect, paperInk);
        if (r.FleshLost > 0) P(G.F("results.errors", r.Wrong), "−" + r.FleshLost, UiKit.BadDark);
        P(G.F("results.archives", r.ArchivedCount), "+" + r.FleshFromArchives, paperInk);
        if (rep.ClearFlesh > 0) P(G.T("results.clear"), "+" + rep.ClearFlesh, UiKit.GoodDark);
        if (rep.FirstClearFlesh > 0) P(G.T("results.first_clear"), "+" + rep.FirstClearFlesh, UiKit.GoodDark);
        py += 12;
        Centered(UiKit.IconText(G.F("results.balance", rep.Balance), flesh, 32, paperInk, bold: true), py, 48);
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 24);
        UiKit.Place(row, 0, 960, 1920, 100);
        void Btn(AfterResult a, string key)
        {
            var b = UiKit.Button(G.T(key), () => tcs.TrySetResult(a), 32, new Vector2(360, 96));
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
        _results.AddChild(row);
        var first = ResultButtons.Values.First();
        var keys = new ResultKeys { OnEnter = () => first.EmitSignal(BaseButton.SignalName.Pressed) };
        _results.AddChild(keys);
        var choice = await tcs.Task;
        _resultsTcs = null;
        ResultButtons.Clear();
        _results.Visible = false;
        foreach (Node c in _results.GetChildren()) c.QueueFree();
        return choice;
    }

    /// <summary>Enter presses the first results button (keyboard players).</summary>
    private partial class ResultKeys : Node
    {
        public Action? OnEnter;
        public override void _Input(InputEvent ev)
        {
            if (Modals.AnyOpen) return;
            if (ev is InputEventKey { Pressed: true, Echo: false } k && k.Keycode is Key.Enter or Key.KpEnter)
            {
                GetViewport()?.SetInputAsHandled();
                OnEnter?.Invoke();
            }
        }
    }
}
