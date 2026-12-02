using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>
/// The in-level screen, laid out after the designer's UI (ui-overhaul/layout-examples/layout_reference.png):
/// - top-left: heart + main time
/// - left: client portrait (+ speech bubble) and the Today Service card (Edgar / Maggie)
/// - center: the card in the designer's frame (the streak fills the mat; a ring shows the 3 s answer window), the
///   three arrows with their rule labels and keys, streak dots + combo time bar, the current rule line
/// - right: Flesh, archive folders, goal, Chaos brains
/// Gameplay is keyboard only (CDD V5.2 II.C): ←/A = FEWER, ↑/W = EQUAL, →/D = MORE; L3 holds / releases Space; archiving
/// taps Space. The mouse does nothing here. Rules live in <see cref="RoundSession"/>; this class routes input and animates.
/// Tutorials drive the same screen through the Tut* methods (Mode.Tutorial, no session).
/// </summary>
public partial class GameplayView : Control
{
    static GameRoot G => GameRoot.I;
    enum Mode { Idle, Round, Tutorial }

    // Layout (1920x1080 base), after layout-examples/layout_reference.png
    public static readonly Vector2 CardTopLeft = new(750, 236);        // photo 750..1170 x 236..816; frame ~697..1234 x 185..874
    static readonly Rect2 FleshPanel = new(1405, 56, 472, 214);
    const float FolderX = 1405, FolderY = 330, FolderSize = 112, FolderStep = 118;
    static readonly Rect2 FolderSlot = new(0.139f, 0.345f, 0.389f, 0.31f);
    static readonly Rect2 GoalRect = new(1405, 506, 468, 171);
    const float BrainY = 748, BrainSize = 132;
    static readonly Rect2 ProgressRect = new(700, 884, 520, 112);
    static readonly Rect2 ServiceRect = new(36, 758, 424, 286);
    const float TrueCardScale = 0.85f;
    const double ComboFullHoldSeconds = 0.3;
    /// <summary>L3: how long the stopped marker stays on the card before it files itself.</summary>
    const double AutoFileShowSeconds = 0.45;

    static readonly Color HudInk = new(0.84f, 0.83f, 0.9f);
    static readonly Color HeartPink = new(0.96f, 0.36f, 0.63f);
    static readonly Color Lime = new(0.83f, 0.93f, 0.2f);
    static readonly Color HudBlue = new(0.22f, 0.22f, 0.93f);
    static readonly Color PanelInk = new(0.08f, 0.06f, 0.1f);
    static readonly Color GoalInk = new(0.25f, 0.15f, 0.45f);

    private Mode _mode = Mode.Idle;
    private LevelDef _level = Levels.Get(1);
    private RoundSession? _s;
    private TaskCompletionSource<RoundResult>? _roundTcs;
    private Action<LogEvent>? _log;

    // nodes
    private Control _stage = null!;
    private Painter _heart = null!, _progress = null!, _folders = null!, _goal = null!, _brains = null!, _service = null!;
    private Label _time = null!, _flesh = null!, _fleshPop = null!, _feedback = null!, _rule = null!, _pauseHint = null!, _tcTitle = null!, _oneMore = null!;
    private Label _fleshTitle = null!, _folderTitle = null!, _goalTitle = null!, _chaosTitle = null!, _serviceText = null!;
    private Label _goalNumber = null!, _goalUnit = null!, _goalRange = null!;
    private NpcView _client = null!;
    private Control _fx = null!;
    private readonly Dictionary<SwipeDir, Label> _indicators = new();
    private readonly Dictionary<SwipeDir, Label> _keyLabels = new();
    private readonly Dictionary<SwipeDir, Control> _arrows = new();
    private readonly Dictionary<SwipeDir, double> _arrowFlash = new();
    private ChaosOverlay _chaos = null!;
    private CardView? _card;
    private CardView? _tcCard;
    private readonly List<Control> _thumbs = new();
    private int _fleshPopSum;
    private double _fleshPopLeft;

    // speech bubble (client / staff lines during play) and tutorial instruction panel
    private PanelContainer _bubble = null!;
    private Label _bubbleName = null!, _bubbleText = null!;
    private readonly Queue<(string speaker, string text)> _sayQueue = new();
    private double _sayLeft;
    private PanelContainer _tutPanel = null!, _bubblePlate = null!, _tutPlate = null!;
    private Label _tutName = null!, _tutText = null!, _tutPrompt = null!;

    // state
    private bool _cardReady;
    private bool _menuOpen;
    private bool _paused;
    private int _lastStreak;
    private int _brokenPlates;
    private double _plateBreakAt = -10;
    private double _hammerLeft;
    private double _lastSecondTick = -1;
    private int _markerBucket = -1;
    private float _keyPressAt = -10;
    private SwipeDir? _guide;
    /// <summary>Set after TUT200 so Edgar's run-start line is skipped once (CDD II.I).</summary>
    public bool SuppressEdgarLineOnce { get; set; }
    private int _maggieLineToggle;
    private float _edgarFlashAt = -10;
    // L3: tombstone column beside the card, space-key hint, tutorial stack / sweep animation
    private Painter _column = null!, _spaceHint = null!;
    private Label _spaceHintText = null!;
    private float _stackShown = 5f;
    // tutorial spotlight (CDD II.L): everything dims except the tutorial panel and one UI rect
    private Painter _spot = null!;
    private DialogBoxView _tutBox = null!;
    const float TutBoxK = 0.72f;
    static float TutBoxY => 1080 - DialogBoxView.ArtSize.Y * TutBoxK + 8;

    /// <summary>The room behind the screen; RushOrder Chaos shakes it (never the card or the scale).</summary>
    public Control? Room { get; set; }

    private bool ReduceMotion => G.ReduceMotion;

    public override void _Ready()
    {
        Size = new Vector2(1920, 1080);
        MouseFilter = MouseFilterEnum.Ignore;
        Build();
    }

    // ------------------------------------------------------------------ build

    private void Build()
    {
        _stage = UiKit.Place(new Control { MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 1080);
        AddChild(_stage);

        _heart = new Painter { Paint = PaintHeart, Animated = true };
        UiKit.Place(_heart, 36, 24, 116, 100);
        _stage.AddChild(_heart);
        _time = AddLabel(_stage, 162, 0, 380, 140, 104, HeartPink, HorizontalAlignment.Left, true);
        Outline(_time, 10);

        // ---- left: client + Today Service card (Edgar / Maggie)
        _client = new NpcView { Framed = false, ShowName = false, PlayArt = true };
        UiKit.Place(_client, 50, 330, 400, 560);   // below the speech bubble so it never covers the face
        _stage.AddChild(_client);
        var serviceTex = Art.Ui("service_card.png");
        _service = new Painter
        {
            Paint = p =>
            {
                if (serviceTex != null) p.DrawTextureRect(serviceTex, new Rect2(Vector2.Zero, p.Size), false);
                else PanelBg(p);
                PaintService(p);
            },
            Animated = true,
        };
        UiKit.Place(_service, ServiceRect.Position.X, ServiceRect.Position.Y, ServiceRect.Size.X, ServiceRect.Size.Y);
        _stage.AddChild(_service);
        _serviceText = AddLabel(_service, 198, 100, 210, 110, 21, new Color(0.18f, 0.2f, 0.18f), HorizontalAlignment.Left, true);
        _serviceText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _serviceText.VerticalAlignment = VerticalAlignment.Top;

        // ---- center
        _chaos = new ChaosOverlay();
        UiKit.Place(_chaos, CardTopLeft.X, CardTopLeft.Y, Art.CardSize.X, Art.CardSize.Y);
        _stage.AddChild(_chaos);
        _fx = UiKit.Place(new Control { MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 1080);
        _stage.AddChild(_fx);

        // L3 (CDD III.C5): the tombstone column left of the card shares the card's ground line and cm scale
        _column = new Painter { Paint = PaintColumn, Animated = true, Visible = false };
        UiKit.Place(_column, 0, 0, 1920, 1080);
        _stage.AddChild(_column);
        var spaceTex = Art.Ui("card_combo_space_key.png");
        _spaceHint = new Painter
        {
            Paint = p =>
            {
                bool pressed = p.Time - _keyPressAt < 0.15f;   // the keycaps dip briefly on a press
                DrawKeycaps(p, new Vector2(p.Size.X / 2, 40), pressed);
            },
            Animated = true, Visible = false,
        };
        UiKit.Place(_spaceHint, 700, 6, 520, 176);   // top centre: L3 has no direction arrows (CDD III.C5)
        _stage.AddChild(_spaceHint);
        _spaceHintText = AddLabel(_spaceHint, 0, 82, 520, 90, 26, Colors.White, HorizontalAlignment.Center, true);
        _spaceHintText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Outline(_spaceHintText, 8);

        // CDD V5.2 II.D: FEWER <- left, EQUAL ^ up, MORE -> right. Arrows are a legend only (keyboard play).
        Arrow(SwipeDir.Up, "up_arrow.png", new Vector2(960, 56), new Vector2(960, 140));
        Arrow(SwipeDir.Left, "left_arrow.png", new Vector2(610, 440), new Vector2(600, 540));
        Arrow(SwipeDir.Right, "right_arrow.png", new Vector2(1316, 440), new Vector2(1326, 540));

        _progress = new Painter { Paint = PaintProgress, Animated = true };
        UiKit.Place(_progress, ProgressRect.Position.X, ProgressRect.Position.Y, ProgressRect.Size.X, ProgressRect.Size.Y);
        _stage.AddChild(_progress);
        _oneMore = AddLabel(_stage, 760, 838, 400, 50, 40, Lime, HorizontalAlignment.Center, true);
        Outline(_oneMore, 10);
        _rule = AddLabel(_stage, 420, 996, 1080, 40, 28, UiKit.Gold, HorizontalAlignment.Center, true);
        Outline(_rule, 6);
        _feedback = AddLabel(_stage, 420, 1036, 1080, 40, 28, UiKit.Bad, HorizontalAlignment.Center, true);
        Outline(_feedback, 8);
        _pauseHint = AddLabel(_stage, 1500, 1040, 400, 32, 20, new Color(HudInk, 0.6f), HorizontalAlignment.Right);
        _tcTitle = AddLabel(_stage, 470, 40, 920, 100, 46, UiKit.Gold, HorizontalAlignment.Center, true);
        Outline(_tcTitle, 12);

        // ---- right: Flesh, archive folders, goal, chaos
        _fleshTitle = AddLabel(_stage, 1415, 2, 460, 52, 34, HudInk, HorizontalAlignment.Left, true);
        // v8.5: just the number followed by the Flesh icon (no word, no banner); the +2 / −1 / +10 pops stay
        var fleshRow = UiKit.IconText("0", UiKit.FleshIcon, 108, Colors.White, bold: true, iconScale: 0.85f);
        fleshRow.Alignment = BoxContainer.AlignmentMode.Center;
        UiKit.Place(fleshRow, FleshPanel.Position.X, FleshPanel.Position.Y, FleshPanel.Size.X, FleshPanel.Size.Y);
        _stage.AddChild(fleshRow);
        _flesh = (Label)fleshRow.GetChild(0);
        Outline(_flesh, 14);
        if (UiKit.FleshIcon == null) fleshRow.AddChild(new Painter { CustomMinimumSize = new Vector2(90, 90), Paint = p => Art.DrawFleshIcon(p, p.Size / 2, 40) });
        _fleshPop = AddLabel(_stage, 1730, 18, 170, 64, 52, Lime, HorizontalAlignment.Left, true);
        Outline(_fleshPop, 8);

        _folderTitle = AddLabel(_stage, 1415, 278, 460, 48, 34, HudInk, HorizontalAlignment.Left, true);
        _folders = new Painter { Paint = PaintFolders };
        UiKit.Place(_folders, FolderX, FolderY, 472, FolderSize);
        _stage.AddChild(_folders);

        _goalTitle = AddLabel(_stage, 1415, 456, 460, 48, 34, HudInk, HorizontalAlignment.Left, true);
        _goal = new Painter { Paint = PaintGoal };
        UiKit.Place(_goal, GoalRect.Position.X, GoalRect.Position.Y, GoalRect.Size.X, GoalRect.Size.Y);
        _stage.AddChild(_goal);
        _goalNumber = AddLabel(_goal, 150, 0, 140, 171, 124, GoalInk, HorizontalAlignment.Center, true);
        _goalUnit = AddLabel(_goal, 282, 56, 180, 100, 46, GoalInk, HorizontalAlignment.Left, true);
        _goalRange = AddLabel(_goal, 140, 20, 310, 131, 36, GoalInk, HorizontalAlignment.Center, true);

        _chaosTitle = AddLabel(_stage, 1415, 696, 460, 48, 34, HudInk, HorizontalAlignment.Left, true);
        _brains = new Painter { Paint = PaintBrains, Animated = true };
        UiKit.Place(_brains, 1405, BrainY, 472, BrainSize);
        _stage.AddChild(_brains);

        // ---- speech bubble over the client, tutorial panel over the left column
        _bubble = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _bubble.AddThemeStyleboxOverride("panel", UiKit.Box(new Color(UiKit.Cream, 0.97f), 20, UiKit.Wine, 3, 18));
        UiKit.Place(_bubble, 40, 150, 430, 0);
        var bv = new VBoxContainer();
        _bubble.AddChild(bv);
        _bubblePlate = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        _bubbleName = UiKit.Label("", 22, Colors.White, bold: true);
        _bubblePlate.AddChild(_bubbleName);
        bv.AddChild(_bubblePlate);
        _bubbleText = UiKit.Wrapped("", 26, UiKit.PhoneInk);
        _bubbleText.CustomMinimumSize = new Vector2(390, 0);
        bv.AddChild(_bubbleText);
        _stage.AddChild(_bubble);

        _tutPanel = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _tutPanel.AddThemeStyleboxOverride("panel", UiKit.Box(new Color(UiKit.Cream, 0.98f), 22, UiKit.Gold, 4, 22));
        UiKit.Place(_tutPanel, 24, 140, 460, 0);
        var tv = new VBoxContainer();
        tv.AddThemeConstantOverride("separation", 10);
        _tutPanel.AddChild(tv);
        _tutPlate = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        _tutName = UiKit.Label("", 24, Colors.White, bold: true);
        _tutPlate.AddChild(_tutName);
        tv.AddChild(_tutPlate);
        _tutText = UiKit.Wrapped("", 30, UiKit.PhoneInk);
        _tutText.CustomMinimumSize = new Vector2(410, 0);
        tv.AddChild(_tutText);
        _tutPrompt = UiKit.Label("", 22, UiKit.PhoneDim, HorizontalAlignment.Right, bold: true);
        tv.AddChild(_tutPrompt);
        _tutPanel.Modulate = new Color(1, 1, 1, 0);   // v8.3: the text is in the dialog box; the panel is only a flag
        _stage.AddChild(_tutPanel);

        _tutBox = new DialogBoxView(TutBoxK) { Visible = false };
        _tutBox.Position = new Vector2((1920 - DialogBoxView.ArtSize.X * TutBoxK) / 2, 1100);
        _tutBox.OnAdvanceClick = () =>
        {
            if (_tutKey != null && _tutKeyFilter != null && _tutKeyFilter(Key.Enter)) { var t = _tutKey; _tutKey = null; t.TrySetResult(Key.Enter); }
        };
        _stage.AddChild(_tutBox);

        _spot = new Painter { Paint = PaintSpot, Animated = true, Visible = false };
        UiKit.Place(_spot, 0, 0, 1920, 1080);
        _stage.AddChild(_spot);
        _stage.MoveChild(_spot, _tutPanel.GetIndex());   // under the tutorial panel, over everything else
    }

    private static Label AddLabel(Control parent, float x, float y, float w, float h, int size, Color color,
        HorizontalAlignment align = HorizontalAlignment.Left, bool bold = false)
    {
        var l = UiKit.Label("", size, color, align, bold);
        UiKit.Place(l, x, y, w, h);
        l.ClipText = false;
        parent.AddChild(l);
        return l;
    }

    private static void Outline(Label l, int size)
    {
        l.AddThemeConstantOverride("outline_size", size);
        l.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.04f, 0.1f));
    }

    /// <summary>A designer arrow with its rule label (arrow_condition_indicator.png) and the key legend below it.
    /// Never clickable: it flashes when its key is pressed and pulses as a tutorial guide.</summary>
    private void Arrow(SwipeDir dir, string file, Vector2 arrowCenter, Vector2 labelCenter)
    {
        var arrowR = new Rect2(arrowCenter - new Vector2(52, 50), new Vector2(104, 100));
        var labelR = new Rect2(labelCenter - new Vector2(74, 37), new Vector2(148, 74));
        var r = arrowR.Merge(labelR);
        var root = UiKit.Place(new Control { MouseFilter = MouseFilterEnum.Ignore }, r.Position.X, r.Position.Y, r.Size.X, r.Size.Y + 40);
        var arrowTex = Art.Ui(file);
        string glyph = dir switch { SwipeDir.Left => "←", SwipeDir.Up => "↑", _ => "→" };
        _arrowFlash[dir] = -10;
        var arrow = new Painter
        {
            Paint = p =>
            {
                double since = p.Time - _arrowFlash[dir];
                float k = since < 0.15 ? 1.15f : 1f;
                if (_guide == dir) k *= 1f + 0.12f * (0.5f + 0.5f * Mathf.Sin(p.Time * 8));
                var rr = new Rect2(p.Size * (1 - k) / 2, p.Size * k);
                var mod = _guide.HasValue && _guide != dir ? new Color(1, 1, 1, 0.35f) : Colors.White;
                if (arrowTex != null) Art.DrawFit(p, arrowTex, rr, mod);
                else p.DrawString(G.Theme.GetFont("bold", "Fonts"), new Vector2(0, p.Size.Y * 0.8f), glyph, HorizontalAlignment.Center, p.Size.X, 90, Lime);
                // v8.5: the guided arrow pulses (no gold ring)
            },
            Animated = true,
        };
        UiKit.Place(arrow, arrowR.Position.X - r.Position.X, arrowR.Position.Y - r.Position.Y, arrowR.Size.X, arrowR.Size.Y);
        root.AddChild(arrow);

        var labelTex = Art.Ui("arrow_condition_indicator.png");
        var label = new Painter
        {
            Paint = p =>
            {
                if (labelTex != null) p.DrawTextureRect(labelTex, new Rect2(Vector2.Zero, p.Size), false);
                else Art.Fill(p, Art.RoundRect(4, 4, p.Size.X - 4, p.Size.Y - 4, 10), new Color(0.06f, 0.05f, 0.07f), HeartPink, 6);
            },
        };
        UiKit.Place(label, labelR.Position.X - r.Position.X, labelR.Position.Y - r.Position.Y, labelR.Size.X, labelR.Size.Y);
        root.AddChild(label);
        _indicators[dir] = AddLabel(label, 12, 4, labelR.Size.X - 24, labelR.Size.Y - 8, 32, HeartPink, HorizontalAlignment.Center, true);
        var keys = AddLabel(root, labelR.Position.X - r.Position.X - 30, labelR.End.Y - r.Position.Y + 2, labelR.Size.X + 60, 36, 24, Colors.White, HorizontalAlignment.Center, true);
        Outline(keys, 6);
        _keyLabels[dir] = keys;
        _arrows[dir] = root;
        _stage.AddChild(root);
    }

    // ------------------------------------------------------------------ public API (round)

    /// <summary>Static layout for a level (client, rule, legend, goal, folders).</summary>
    public void SetupLevel(LevelDef level, StaffLevels staff)
    {
        _level = level;
        _staffPreview = staff;
        _fleshPopSum = 0;
        _fleshPopLeft = 0;
        _fleshPop.Visible = false;
        _chaos.Effect = level.Chaos;
        _chaos.Visible = false;
        _guide = null;
        _brokenPlates = 0;
        _sayQueue.Clear();
        _sayLeft = 0;
        _bubble.Visible = false;
        _tutPanel.Visible = false;
        if (!_teacherUntilStart) _client.Npc = level.ClientId;
        _column.Visible = level.Measures;   // v8.4: the tombstones are back (background only, see PaintColumn)
        _service.Visible = staff.Edgar > 0 || staff.Maggie > 0;
        _spaceHint.Visible = level.Measures;
        _stackShown = 5f;
        _spot.Visible = false;
        ClearThumbs();
        RemoveCard(ref _card);
        RemoveCard(ref _tcCard);
        foreach (Node n in _fx.GetChildren()) n.QueueFree();
        _feedback.Text = "";
        RefreshTexts();
    }

    private StaffLevels _staffPreview;

    public async Task<RoundResult> RunRound(LevelDef level, int seed, StaffLevels staff, bool assist, Action<LogEvent>? log)
    {
        SetupLevel(level, staff);
        _mode = Mode.Round;
        _paused = false;
        _lastStreak = 0;
        _lastLost = 0;
        _lastFill = 0;
        _s = new RoundSession(level, seed, staff, assist);
        _teacherUntilStart = false;
        _client.Npc = level.ClientId;   // the real round starts: the client takes the slot
        _s.OnEvent += OnRoundEvent;
        _log = log;
        _s.OnLog += ForwardLog;
        _log?.Invoke(new LogEvent("run_start", 0, new Dictionary<string, object?>
        {
            ["level"] = level.Number, ["seed"] = seed, ["streak_target"] = _s.StreakTarget, ["edgar"] = staff.Edgar,
            ["maggie"] = staff.Maggie, ["maggie_charges"] = _s.MaggieChargesMax, ["assist"] = assist,
        }));
        _roundTcs = new TaskCompletionSource<RoundResult>();
        if (staff.Edgar > 0)
        {
            FlashEdgar();
            G.Sfx.Play(SfxEvent.EdgarReady);   // v8.5: no EDGAR_START bubble (not in the 2026-12-02 script)
            SuppressEdgarLineOnce = false;
        }
        DealNext();
        var result = await _roundTcs.Task;
        _s.OnEvent -= OnRoundEvent;
        _s.OnLog -= ForwardLog;
        _mode = Mode.Idle;
        _chaos.Visible = false;
        if (Room != null) Room.Position = Vector2.Zero;
        UpdateHud();
        return result;
    }

    private void ForwardLog(LogEvent e) => _log?.Invoke(e);

    public RoundSession? Session => _s;
    public LevelDef Level => _level;
    public CardView? CurrentCardView => _card;
    public CardView? DevTrueCard => _tcCard;
    public bool DevCardReady => _cardReady;
    public bool DevPaused => _menuOpen;
    public int DevFolderThumbs => _thumbs.Count;
    public string DevIndicatorText(SwipeDir d) => _indicators[d].Text;
    public string DevRuleText => _rule.Text;
    public bool DevChaosVisible => _chaos.Visible;
    public void DevAbort() => Finish(EndReason.Quit);
    public bool DevInRound => _mode == Mode.Round;
    public bool DevInTutorial => _mode == Mode.Tutorial;
    public bool DevTutMeasureWaiting => _tutMeasureTcs != null;
    public bool DevTutMeasuring => _tutMeasuring;
    public double DevTutMarker => _tutMarker;
    public bool DevTutArchiving => _tutArchiveRunning;
    public string DevKeyLegend(SwipeDir d) => _keyLabels[d].Text;

    private void Finish(EndReason reason)
    {
        if (_s == null || _roundTcs == null) return;
        _roundTcs.TrySetResult(_s.BuildResult(reason));
    }

    private void DealNext()
    {
        if (_s == null || _s.Phase != RoundPhase.Normal || _mode != Mode.Round) return;
        var spec = _s.DrawCard();
        if (spec == null) return;
        ShowCard(spec, () => _s?.MarkCardReady());
    }

    private void OnRoundEvent(RoundEvent e)
    {
        switch (e)
        {
            case RoundEvent.Correct:
                G.Sfx.Play(SfxEvent.Correct);
                G.Sfx.Play(SfxEvent.StreakStep, 1f + 0.06f * (_s?.Streak ?? 0));
                FleshGain(GameConfig.FleshPerCorrect, false);
                CheckTier();
                break;
            case RoundEvent.Wrong:
            case RoundEvent.Mismeasure:
                G.Sfx.Play(e == RoundEvent.Mismeasure ? SfxEvent.Mismeasure : SfxEvent.Wrong);
                break;
            case RoundEvent.StreakReset:
                G.Sfx.Play(SfxEvent.StreakReset);
                _lastStreak = 0;
                break;
            case RoundEvent.CardTimeout:
                G.Sfx.Play(SfxEvent.Timeout);
                Callable.From(OnCardTimeout).CallDeferred();
                break;
            case RoundEvent.MaggieSaved:
                G.Sfx.Play(SfxEvent.MaggieSave);
                _brokenPlates++;
                _plateBreakAt = _progress.Time;
                SayLine(_maggieLineToggle++ % 2 == 0 ? "MAG_INS00" : $"MAG_INS0{_level.Number}");
                break;
            case RoundEvent.ChaosStarted:
                G.Sfx.Play(SfxEvent.ChaosStart);
                G.Sfx.Play(_level.Chaos switch { ChaosEffect.Petals => SfxEvent.ChaosBouquet, ChaosEffect.BloodSplatter => SfxEvent.ChaosHum, _ => SfxEvent.ChaosHammer });
                _chaos.Restart();
                SayLine($"L{_level.Number}CHAOS01");
                SayLine($"L{_level.Number}CHAOS02");
                break;
            case RoundEvent.ChaosEnded: G.Sfx.Play(SfxEvent.ChaosEnd); break;
            case RoundEvent.ArchiveStarted:
                G.Sfx.Play(SfxEvent.ArchiveEnter);
                _ = PresentArchive();
                break;
            case RoundEvent.ArchiveTap:
                G.Sfx.Play(SfxEvent.ArchiveTap);
                if (_tcCard != null) { _tcCard.ComboTaps = _s?.ArchiveTaps ?? 0; _tcCard.OnComboTap(); }
                break;
            case RoundEvent.ArchiveSuccess:
                G.Sfx.Play(SfxEvent.ArchiveSuccess);
                FleshGain(GameConfig.FleshPerArchive, true);
                _lastStreak = 0;
                _ = FileCardToFolder();
                break;
            case RoundEvent.ArchiveTimeout:
                G.Sfx.Play(SfxEvent.ArchiveTimeout);
                _lastStreak = 0;
                Flash(G.T("feedback.archive_timeout"), UiKit.Chaos);
                _ = ArchiveCardLeaves();
                Callable.From(DealNext).CallDeferred();
                break;
            case RoundEvent.Won:
                G.Sfx.Play(SfxEvent.Clear);
                _ = FinishLater(EndReason.Won, 1.1);
                break;
            case RoundEvent.Lost:
                G.Sfx.Play(SfxEvent.Fail);
                _cardReady = false;
                _ = FinishLater(EndReason.TimeUp, 0.8);
                break;
        }
    }

    /// <summary>Sound at 30 / 60 / 90 % of the streak target.</summary>
    private void CheckTier()
    {
        if (_s == null) return;
        int before = TierOf(_lastStreak, _s.StreakTarget), after = TierOf(_s.Streak, _s.StreakTarget);
        if (after > before) G.Sfx.Play(SfxEvent.StreakTier, 1f + 0.15f * after);
        _lastStreak = _s.Streak;
    }

    private static int TierOf(int streak, int target)
    {
        double f = target == 0 ? 0 : (double)streak / target;
        return f >= 0.9 ? 3 : f >= 0.6 ? 2 : f >= 0.3 ? 1 : 0;
    }

    private async Task FinishLater(EndReason r, double delay)
    {
        await UiKit.Wait(this, delay);
        Finish(r);
    }

    private void OnCardTimeout()
    {
        if (_card != null)
        {
            var c = _card;
            _card = null;
            _cardReady = false;
            c.Dimmed = true;
            FlyOut(c, SwipeDir.Down, false);
        }
        Flash(G.T("feedback.timeout"), UiKit.Chaos);
        DealNext();
    }

    // ------------------------------------------------------------------ cards

    private void ShowCard(CardSpec spec, Action? onReady)
    {
        float start = _card?.ShownFill ?? _lastFill;
        RemoveCard(ref _card);
        var card = new CardView(spec, start) { ReduceMotion = ReduceMotion };
        card.Position = CardTopLeft;
        _stage.AddChild(card);
        _stage.MoveChild(card, _chaos.GetIndex());   // under the chaos layer
        _card = card;
        _cardReady = false;
        card.Scale = new Vector2(0.88f, 0.88f);
        card.Modulate = new Color(1, 1, 1, 0);
        var tw = card.CreateTween().SetParallel();
        tw.TweenProperty(card, "scale", Vector2.One, GameConfig.CardEnterSeconds);
        tw.TweenProperty(card, "modulate:a", 1f, GameConfig.CardEnterSeconds);
        tw.Chain().TweenCallback(Callable.From(() =>
        {
            if (_card != card) return;
            _cardReady = true;
            onReady?.Invoke();   // the answer window starts only now
        }));
    }

    private float _lastFill;

    private void RemoveCard(ref CardView? c)
    {
        if (c != null && IsInstanceValid(c))
        {
            _lastFill = c.ShownFill;
            c.QueueFree();
        }
        c = null;
    }

    private void FlyOut(CardView card, SwipeDir dir, bool wrong, double delay = 0)
    {
        _lastFill = card.ShownFill;
        Vector2 to = card.Position + dir switch
        {
            SwipeDir.Left => new Vector2(-900, 0),
            SwipeDir.Right => new Vector2(900, 0),
            SwipeDir.Down => new Vector2(0, 1100),
            _ => new Vector2(0, -1100),
        };
        var tw = card.CreateTween();
        if (delay > 0) tw.TweenInterval(delay);
        if (wrong)
        {
            card.Shake = ReduceMotion ? 0 : 1;
            card.Modulate = new Color(1, 0.7f, 0.7f);
            tw.TweenInterval(0.12);
        }
        tw.TweenProperty(card, "position", to, 0.25).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tw.TweenCallback(Callable.From(card.QueueFree));
        G.Sfx.Play(SfxEvent.CardExit);
    }

    /// <summary>count_classify: one direction key. The card exits in that direction and is judged.</summary>
    private void TrySubmit(SwipeDir dir)
    {
        _arrowFlash[dir] = _progress.Time;
        if (_mode != Mode.Round || _s == null || _level.Measures) return;
        if (_paused || _menuOpen || !_cardReady || _card == null) return;   // no buffering of early input
        var card = _card;
        var spec = card.Spec;
        _card = null;   // detach first: a streak-completing correct opens the archive phase inside Submit
        _cardReady = false;
        var outcome = _s.Submit(dir);
        if (outcome is SubmitOutcome.Rejected or SubmitOutcome.Ignored)
        {
            _card = card;
            _cardReady = true;
            return;
        }
        bool wrong = outcome == SubmitOutcome.Wrong;
        FlyOut(card, dir, wrong);
        if (wrong)
        {
            FleshLoss();
            Flash(G.F("feedback.wrong", DirName(spec.CorrectDir)) + "   " + G.T("feedback.streak_reset"), UiKit.Bad);
        }
        if (_s.Phase == RoundPhase.Normal) DealNext();
    }

    // ------------------------------------------------------------------ measuring (range_measure)

    /// <summary>Space: archive taps only (Undead Soulmate Time).</summary>
    private void SpacePressed()
    {
        if (_mode != Mode.Round || _s == null || _paused || _menuOpen) return;
        if (_s.Phase == RoundPhase.Archive) _s.ArchiveTap();
    }

    /// <summary>L3 (v8.5): one W / Up press judges the card where the moving line is right now.</summary>
    private void MeasurePressed()
    {
        _keyPressAt = _progress.Time;
        if (_mode != Mode.Round || _s == null || _paused || _menuOpen || _s.Phase != RoundPhase.Normal) return;
        if (!_level.Measures || !_cardReady || _card == null) return;
        var card = _card;
        var outcome = _s.PressMeasure();
        if (outcome == SubmitOutcome.Rejected || _s.LastMeasurement is not { } m) return;
        _card = null;
        _cardReady = false;
        G.Sfx.Play(SfxEvent.MarkerStop);
        card.MarkerCm = m.MeasuredCm;
        card.MarkerColor = m.Correct ? UiKit.GoodDark : UiKit.BadDark;
        if (!m.Correct)
        {
            card.Stamp = G.T("stamp.mismeasured");
            FleshLoss();
            Flash(G.T("feedback.mismeasure") + "   " + G.T("feedback.streak_reset"), UiKit.Bad);
        }
        bool archive = _s.Phase == RoundPhase.Archive;
        // the card files itself to its true side (the same direction meaning as the counting levels)
        FlyOut(card, m.FiledDir, false, archive ? 0 : AutoFileShowSeconds);
        if (!archive) _ = DealAfter(AutoFileShowSeconds + 0.1);
    }

    private async Task DealAfter(double s)
    {
        await UiKit.Wait(this, s);
        DealNext();
    }

    // ------------------------------------------------------------------ feedback

    public static string BandName(int band) => band == 0 ? G.T("band.none") : G.F("band.n", band);

    private string DirName(SwipeDir d) => G.T(d switch { SwipeDir.Left => "dir.left", SwipeDir.Up => "dir.up", _ => "dir.right" });

    private async void Flash(string text, Color color)
    {
        _feedback.Text = text;
        _feedback.AddThemeColorOverride("font_color", color);
        await UiKit.Wait(this, 1.4);
        if (_feedback.Text == text) _feedback.Text = "";
    }

    private int _lastLost;

    private void FleshLoss()
    {
        if (_s == null) return;
        int lost = _s.FleshLost - _lastLost;
        _lastLost = _s.FleshLost;
        if (lost > 0) FleshGain(-lost, false);
    }

    /// <summary>A meat token "+n" flies from the card to the Flesh panel (archive: a bigger gold pop); losses show a red "-n".</summary>
    private void FleshGain(int amount, bool big)
    {
        if (amount > 0)
        {
            G.Sfx.Play(SfxEvent.FleshGain);
            _fleshPopSum += amount;
            _fleshPopLeft = 1.2;
            _fleshPop.Text = "+" + _fleshPopSum;
            _fleshPop.Visible = true;
        }
        var target = FleshPanel.Position + new Vector2(170, FleshPanel.Size.Y / 2);
        var start = CardTopLeft + Art.CardSize * new Vector2(0.5f, big ? 0.42f : 0.3f);
        float iconX = big ? 34 : 18;
        var token = new Painter { Paint = p => Art.DrawFleshIcon(p, new Vector2(iconX, p.Size.Y / 2), big ? 30 : 15) };
        var label = UiKit.Label((amount > 0 ? "+" : "−") + Math.Abs(amount), big ? 76 : 36, amount < 0 ? UiKit.Bad : big ? UiKit.Gold : Lime, HorizontalAlignment.Left, bold: true);
        label.AddThemeConstantOverride("outline_size", big ? 12 : 8);
        label.AddThemeColorOverride("font_outline_color", new Color(0.12f, 0.08f, 0.12f));
        UiKit.Place(label, big ? 72 : 38, 0, big ? 200 : 100, big ? 90 : 44);
        token.AddChild(label);
        var size = big ? new Vector2(280, 90) : new Vector2(140, 44);
        if (amount < 0)
        {
            // a loss drops from the Flesh panel instead
            UiKit.Place(token, target.X - 40, target.Y - 20, size.X, size.Y);
            _fx.AddChild(token);
            var t2 = token.CreateTween();
            t2.TweenProperty(token, "position", token.Position + new Vector2(0, 70), 0.6);
            t2.Parallel().TweenProperty(token, "modulate:a", 0f, 0.6);
            t2.TweenCallback(Callable.From(token.QueueFree));
            return;
        }
        UiKit.Place(token, start.X - size.X / 2, start.Y - size.Y / 2, size.X, size.Y);
        token.PivotOffset = new Vector2(iconX, size.Y / 2);
        _fx.AddChild(token);
        var to = target - new Vector2(iconX, size.Y / 2);
        var tw = token.CreateTween();
        if (big)
        {
            token.Scale = new Vector2(0.4f, 0.4f);
            tw.TweenProperty(token, "scale", Vector2.One, ReduceMotion ? 0.05 : 0.25).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            tw.TweenInterval(0.55);
        }
        if (ReduceMotion)
        {
            token.Position = to + new Vector2(-60, 50);
            tw.TweenInterval(big ? 0.1 : 0.35);
            tw.TweenProperty(token, "modulate:a", 0f, 0.25);
        }
        else
        {
            double t = big ? 0.45 : 0.4;
            tw.TweenProperty(token, "position", to, t).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            tw.Parallel().TweenProperty(token, "scale", new Vector2(0.5f, 0.5f), t);
            tw.TweenProperty(token, "modulate:a", 0f, 0.12);
        }
        tw.TweenCallback(Callable.From(() =>
        {
            token.QueueFree();
            _flesh.PivotOffset = _flesh.Size / 2;
            var pulse = _flesh.CreateTween();
            pulse.TweenProperty(_flesh, "scale", new Vector2(1.12f, 1.12f), 0.06);
            pulse.TweenProperty(_flesh, "scale", Vector2.One, 0.1);
        }));
    }

    /// <summary>Queues a scripted line (by script ID) in the speech bubble over the client. Never blocks play.</summary>
    public void SayLine(string lineId)
    {
        var line = G.Story.Line(lineId);
        if (line == null) return;
        _sayQueue.Enqueue((line.Speaker, line.Text(G.Lang)));
        if (_sayLeft <= 0) NextSay();
    }

    private void NextSay()
    {
        if (_sayQueue.Count == 0) { _bubble.Visible = false; _sayLeft = 0; return; }
        var (speaker, text) = _sayQueue.Dequeue();
        _bubbleName.Text = G.T("speaker." + speaker);
        _bubblePlate.AddThemeStyleboxOverride("panel", UiKit.SpeakerPlate(speaker, 12));
        _bubbleText.Text = text;
        _bubble.Size = new Vector2(430, 0);
        _bubble.Visible = !_tutPanel.Visible;
        _sayLeft = 2.8;
    }

    // ------------------------------------------------------------------ input (keyboard only)

    public override void _Input(InputEvent ev)
    {
        if (_mode == Mode.Idle || ev is not InputEventKey k || k.Echo) return;   // held keys never repeat
        if (Modals.AnyOpen) return;
        var vp = GetViewport();
        if (_mode == Mode.Tutorial)
        {
            TutorialKey(k);
            return;
        }
        if (k.Keycode == Key.Space)
        {
            if (k.Pressed) SpacePressed();
            vp?.SetInputAsHandled();
            return;
        }
        if (_level.Measures && k.Keycode is Key.W or Key.Up)
        {
            if (k.Pressed) MeasurePressed();   // releasing does nothing (v8.5: one press = one measurement)
            vp?.SetInputAsHandled();
            return;
        }
        if (!k.Pressed) return;
        switch (k.Keycode)
        {
            case Key.Left: case Key.A: case Key.Up: case Key.W: case Key.Right: case Key.D:
                if (_level.Measures) { NotThisLevel(); vp?.SetInputAsHandled(); break; }
                TrySubmit(DirOf(k.Keycode));
                vp?.SetInputAsHandled();
                break;
            case Key.Down: case Key.S: vp?.SetInputAsHandled(); break;   // does nothing
            case Key.Escape:
                if (_mode == Mode.Round && !_menuOpen && _s is { IsOver: false }) _ = PauseMenu();
                vp?.SetInputAsHandled();
                break;
        }
    }

    // ------------------------------------------------------------------ archive

    private async Task PresentArchive()
    {
        if (_s == null) return;
        _chaos.Visible = false;
        if (_card != null && IsInstanceValid(_card))
        {
            var c = _card;
            _card = null;
            FlyOut(c, SwipeDir.Up, false);
        }
        _cardReady = false;
        _edgarFlashAt = _progress.Time;   // Edgar highlights each time the target is reached
        await ShowTrueCard(_s.ArchiveCard!, "");
        if (_s.Phase == RoundPhase.Archive) _s.OpenArchiveInput();   // the tap timer starts only now
    }

    private async Task ShowTrueCard(CardSpec spec, string name)
    {
        RemoveCard(ref _tcCard);
        var tc = new CardView(spec) { TrueName = name, ReduceMotion = ReduceMotion, ComboNeeded = GameConfig.ArchiveTapsNeeded };
        tc.Position = CardTopLeft + new Vector2(0, -10);
        _stage.AddChild(tc);
        _tcCard = tc;
        tc.Scale = new Vector2(0.5f, 0.5f);
        tc.Modulate = new Color(1, 1, 1, 0);
        var tw = tc.CreateTween().SetParallel();
        tw.TweenProperty(tc, "scale", new Vector2(TrueCardScale, TrueCardScale), 0.45).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        tw.TweenProperty(tc, "modulate:a", 1f, 0.3);
        await ToSignal(tw, Tween.SignalName.Finished);
    }

    private async Task FileCardToFolder()
    {
        var tc = _tcCard;
        if (tc != null && IsInstanceValid(tc))
        {
            await UiKit.Wait(this, ComboFullHoldSeconds);
            if (_tcCard == tc) _tcCard = null;
            if (_mode == Mode.Round) DealNext();
            if (!IsInstanceValid(tc)) return;
            var global = tc.GlobalPosition;
            tc.Reparent(this);
            tc.GlobalPosition = global;
            var tw = tc.CreateTween().SetParallel();
            var slot = FolderSlotRect(_thumbs.Count);
            tw.TweenProperty(tc, "global_position", slot.GetCenter() - Art.CardSize * 0.06f, 0.45).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            tw.TweenProperty(tc, "scale", new Vector2(0.12f, 0.12f), 0.45);
            await ToSignal(tw, Tween.SignalName.Finished);
            tc.QueueFree();
        }
        else if (_mode == Mode.Round) DealNext();
        if (_mode == Mode.Round && _s != null) SyncThumbs();
    }

    private async Task ArchiveCardLeaves()
    {
        var tc = _tcCard;
        _tcCard = null;
        if (tc != null && IsInstanceValid(tc))
        {
            tc.Dimmed = true;
            var tw = tc.CreateTween().SetParallel();
            tw.TweenProperty(tc, "position", tc.Position + new Vector2(0, 700), 0.5).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            tw.TweenProperty(tc, "modulate:a", 0f, 0.5);
            await ToSignal(tw, Tween.SignalName.Finished);
            tc.QueueFree();
        }
    }

    private void SyncThumbs()
    {
        if (_s == null) return;
        while (_thumbs.Count < _s.ArchivedCount) AddThumb(_s.ArchivedCards[_thumbs.Count]);
    }

    private static Rect2 FolderSlotRect(int i) =>
        new(FolderX + i * FolderStep + FolderSlot.Position.X * FolderSize, FolderY + FolderSlot.Position.Y * FolderSize,
            FolderSlot.Size.X * FolderSize, FolderSlot.Size.Y * FolderSize);

    private void AddThumb(CardSpec spec)
    {
        var slot = FolderSlotRect(_thumbs.Count);
        var clip = new Control { ClipContents = true, MouseFilter = MouseFilterEnum.Ignore, Rotation = -0.04f };
        UiKit.Place(clip, slot.Position.X - FolderX, slot.Position.Y - FolderY, slot.Size.X, slot.Size.Y);
        const float k = 0.15f;
        var th = new CardView(spec) { Framed = false, Scale = new Vector2(k, k), PivotOffset = Vector2.Zero };
        th.Position = (slot.Size - Art.CardSize * k) / 2;
        clip.AddChild(th);
        _folders.AddChild(clip);
        _thumbs.Add(clip);
        _folders.QueueRedraw();
    }

    private void ClearThumbs()
    {
        foreach (var t in _thumbs) t.QueueFree();
        _thumbs.Clear();
        _folders?.QueueRedraw();
    }

    // ------------------------------------------------------------------ pause

    private async Task PauseMenu()
    {
        if (_s == null) return;
        _menuOpen = true;
        _paused = true;
        _s.Paused = true;   // the L3 line stops where it is and carries on after the menu
        while (true)
        {
            int choice = await Modals.Menu(this, G.T("pause.title"), new List<(string, bool)>
            {
                (G.T("pause.resume"), true), (G.T("pause.settings"), true), (G.T("pause.retry"), true), (G.T("pause.quit"), true),
            });
            if (choice == 1)
            {
                await Modals.Settings(this, allowReset: false);
                RefreshTexts();
                continue;
            }
            if (choice == 2 && !await Modals.Confirm(this, G.F("pause.confirm_retry", _s.RunFlesh))) continue;
            if (choice == 3 && !await Modals.Confirm(this, G.F("pause.confirm_quit", _s.RunFlesh))) continue;
            _menuOpen = false;
            _paused = false;
            if (_s != null) _s.Paused = false;
            if (choice == 2) Finish(EndReason.Retry);
            if (choice == 3) Finish(EndReason.Quit);
            return;
        }
    }

    // ------------------------------------------------------------------ frame

    public override void _Process(double delta)
    {
        if (_mode == Mode.Round && _s != null && !_paused)
        {
            int timeoutsBefore = _s.Timeouts;
            _s.Tick(delta);
            if (_level.Measures && _card != null && _s.CurrentCard is { } cur && ReferenceEquals(cur, _card.Spec))
            {
                _card.MarkerCm = _s.MarkerCm;
                _card.MarkerColor = UiKit.Wine;
                MarkerTickSound(_s.MarkerCm);
            }
            // last-second warning tick
            if (_s.CardTimerArmed && _s.CardTimeLeft <= 1.0 && _lastSecondTick != _s.CurrentCard?.Serial)
            {
                _lastSecondTick = _s.CurrentCard?.Serial ?? -1;
                G.Sfx.Play(SfxEvent.LastSecond);
            }
            // RushOrder: the room shakes (never the card or the scale), with a hammering sound
            if (_level.Chaos == ChaosEffect.RushOrder && _s.DisturbanceVisible)
            {
                if (Room != null) Room.Position = ReduceMotion ? Vector2.Zero : new Vector2(Mathf.Sin(_progress.Time * 47) * 9, Mathf.Sin(_progress.Time * 31) * 5);
                _hammerLeft -= delta;
                if (_hammerLeft <= 0) { _hammerLeft = 0.45; G.Sfx.Play(SfxEvent.ChaosHammer); }
            }
            else if (Room != null) Room.Position = Vector2.Zero;
        }
        if (_mode == Mode.Tutorial) TutProcess(delta);
        if (_sayLeft > 0)
        {
            _sayLeft -= delta;
            if (_sayLeft <= 0) NextSay();
        }
        if (_fleshPopLeft > 0)
        {
            _fleshPopLeft -= delta;
            _fleshPop.Modulate = new Color(1, 1, 1, (float)Math.Clamp(_fleshPopLeft / 0.4, 0, 1));
            if (_fleshPopLeft <= 0) { _fleshPop.Visible = false; _fleshPopSum = 0; }
        }
        UpdateHud();
    }

    // HUD values come from the live session, or from the tutorial's demo state.
    private int HudStreak => _s != null && _mode == Mode.Round ? _s.Streak : _tut.Streak;
    private int HudTarget => _s != null && _mode == Mode.Round ? _s.StreakTarget : _tut.Target;
    private bool HudArchive => _s != null && _mode == Mode.Round ? _s.Phase == RoundPhase.Archive : _tut.Archive;
    private int HudTaps => _s != null && _mode == Mode.Round ? _s.ArchiveTaps : _tut.Taps;
    private float HudArchiveFrac => _s != null && _mode == Mode.Round
        ? (_s.ArchiveStage == ArchiveStage.Active ? (float)Math.Clamp(_s.ArchiveTimeLeft / _s.ArchiveDuration, 0, 1) : 1f)
        : _tut.ArchiveFrac;
    private float HudWindow => _s != null && _mode == Mode.Round
        ? (_s.CardTimerArmed ? (float)Math.Clamp(_s.CardTimeLeft / _level.AnswerWindowSeconds, 0, 1) : -1f)
        : _tut.Window;

    private void UpdateHud()
    {
        bool archive = (HudArchive && _mode != Mode.Idle) || _tcCard != null;
        bool arrows = !archive && _mode != Mode.Idle && !Modals.AnyOpen && !_level.Measures;
        _spaceHint.Visible = _level.Measures && !archive && _mode != Mode.Idle;
        foreach (var a in _arrows.Values) a.Visible = arrows;
        _tcTitle.Visible = archive;
        bool round = _mode == Mode.Round && _s != null;
        if (round)
        {
            _time.Text = G.F("hud.seconds", Mathf.CeilToInt((float)_s!.MainTimeLeft));
            _flesh.Text = _s.RunFlesh.ToString();
            bool dist = _s.DisturbanceVisible;
            _chaos.Visible = dist && !_menuOpen;
            _chaos.ReduceMotion = ReduceMotion;
        }
        else if (_mode == Mode.Tutorial)
        {
            _time.Text = G.F("hud.seconds", Mathf.CeilToInt((float)_level.MainSeconds));
            _flesh.Text = "0";
            _chaos.Visible = _tut.ChaosActive;
        }
        else if (_s == null)
        {
            _time.Text = G.F("hud.seconds", Mathf.CeilToInt((float)_level.MainSeconds));
            _flesh.Text = "0";
        }
        if (_card != null)
        {
            int target = Math.Max(1, HudTarget);
            _card.StreakFill = Mathf.Clamp((float)HudStreak / target, 0, 1);
            _card.WindowFrac = HudWindow;
        }
        _oneMore.Text = !archive && _mode != Mode.Idle && HudTarget > 0 && HudStreak == HudTarget - 1 ? G.T("streak.one_more") : "";
        _pauseHint.Text = _mode == Mode.Round ? G.T("pause.hint") : "";
        if (archive && _mode != Mode.Idle)
        {
            double left = round ? (_s!.ArchiveStage == ArchiveStage.Active ? Math.Max(0, _s.ArchiveTimeLeft) : _s.ArchiveDuration) : _tut.ArchiveLeft;
            _rule.Text = G.F("tc.taps", HudTaps, GameConfig.ArchiveTapsNeeded) + "     " + G.F("tc.time", left) + "     " + G.T("tc.hint");
        }
        else _rule.Text = "";   // v8.4: no rule text under the play area (arrows + tags stay)
        _rule.Visible = !(_mode == Mode.Tutorial && _tutPanel.Visible);   // hidden behind the tutorial dialog box
    }

    private string _ruleText = "";

    public void RefreshTexts()
    {
        int n = _level.Number;
        _tcTitle.Text = "♥ " + G.T("tc.title") + " ♥";
        _fleshTitle.Text = "";   // v8.4: only the word goes; panel, icon, number and pops stay
        _folderTitle.Text = G.T("hud.archive");
        _goalTitle.Text = G.T("hud.goal");
        _chaosTitle.Text = G.T("hud.chaos");
        _client.Refresh();
        _spaceHintText.Text = G.T("hint.measure");
        if (_level.Measures)
        {
            _indicators[SwipeDir.Left].Text = G.F("ind.below", _level.RangeMin);
            _indicators[SwipeDir.Up].Text = G.F("ind.range", _level.RangeMin, _level.RangeMax);
            _indicators[SwipeDir.Right].Text = G.F("ind.above", _level.RangeMax);
            foreach (var d in _keyLabels.Keys) _keyLabels[d].Text = G.T("keys.auto");
            _ruleText = G.F("rule.l3", _level.RangeMin, _level.RangeMax);
        }
        else
        {
            // CDD V5.2: left = fewer, up = equal, right = more; the tags read <N / =N / >N
            _indicators[SwipeDir.Left].Text = G.F("ind.fewer", _level.TargetCount);
            _indicators[SwipeDir.Up].Text = G.F("ind.equal", _level.TargetCount);
            _indicators[SwipeDir.Right].Text = G.F("ind.more", _level.TargetCount);
            _keyLabels[SwipeDir.Left].Text = G.T("keys.left");
            _keyLabels[SwipeDir.Up].Text = G.T("keys.up");
            _keyLabels[SwipeDir.Right].Text = G.T("keys.right");
            _ruleText = G.F($"rule.l{n}", _level.TargetCount);
        }
        foreach (var l in _indicators.Values) l.AddThemeFontSizeOverride("font_size", l.Text.Length > 5 ? 24 : 32);
        _goalNumber.Visible = _goalUnit.Visible = !_level.Measures;
        _goalRange.Visible = _level.Measures;
        _goalNumber.Text = _level.TargetCount.ToString();
        _goalUnit.Text = G.T(n == 1 ? "hud.eyes" : "hud.ribs");
        _goalRange.Text = G.T("goal.l3");   // v8.4: "4.4 tombstones", no cm (still 170-180 inside)
        _goal.QueueRedraw();
        _folders.QueueRedraw();
        UpdateHud();
    }

    /// <summary>W and ↑ keycaps (L3 measuring key); they press down while held.</summary>
    private static void DrawKeycaps(CanvasItem p, Vector2 centre, bool held, float size = 64)
    {
        var bold = G.Theme.GetFont("bold", "Fonts");
        string[] keys = { "W", "↑" };
        for (int i = 0; i < 2; i++)
        {
            var c = centre + new Vector2((i - 0.5f) * (size + 24), held ? 5 : 0);
            var r = new Rect2(c - new Vector2(size, size) / 2, new Vector2(size, size));
            Art.Fill(p, Art.RoundRect(r.Position.X, r.Position.Y + 6, r.End.X, r.End.Y + 6, 12), new Color(0.2f, 0.2f, 0.25f));
            Art.Fill(p, Art.RoundRect(r.Position.X, r.Position.Y, r.End.X, r.End.Y, 12), held ? Lime : new Color(0.93f, 0.93f, 0.88f), new Color(0.1f, 0.08f, 0.12f), 4);
            p.DrawString(bold, new Vector2(r.Position.X, r.End.Y - size * 0.25f), keys[i], HorizontalAlignment.Center, size, (int)(size * 0.6f), new Color(0.1f, 0.08f, 0.12f));
        }
    }

    /// <summary>A soft tick each time the moving line crosses a 20 cm step (either direction).</summary>
    private void MarkerTickSound(double cm)
    {
        int bucket = (int)(cm / 20);
        if (_markerBucket >= 0 && bucket != _markerBucket) G.Sfx.Play(SfxEvent.MarkerTick);
        _markerBucket = bucket;
    }

    /// <summary>L3: an arrow key only shows "Not this level" (never an error, CDD II.L).</summary>
    private void NotThisLevel()
    {
        if (_mode == Mode.Idle) return;
        Flash(G.T("tut.not_this_level"), UiKit.Chaos);
    }

    // ------------------------------------------------------------------ painters

    /// <summary>Screen x / width of the tombstone column and the card's ground line in screen pixels.</summary>
    public const float ColumnX = 578, ColumnW = 112;
    public static float GroundScreenY => CardTopLeft.Y + HeightRules.FloorY;

    /// <summary>L3 (v8.4): five tombstones stacked from the ground to 200 cm beside the card, 40 cm each, slightly
    /// overlapping. Background only: no scale ticks, numbers, bands or glow. Same ground line and cm scale as the card.</summary>
    private void PaintColumn(Painter p)
    {
        if (!_level.Measures) return;
        var tex = V52.Tex("l3/tombstone.png");
        float y(double cm) => GroundScreenY - (float)cm * HeightRules.PxPerCm;
        for (int i = 0; i < _level.TombstoneCount; i++)
        {
            float vis = Mathf.Clamp(_stackShown - i, 0, 1);   // TUT302 stacks them one by one
            if (vis <= 0) break;
            float bottom = y(i * _level.TombstoneCm) + 6, top = y((i + 1) * _level.TombstoneCm) - 14;
            var r = new Rect2(ColumnX, top - (1 - vis) * 60, ColumnW, bottom - top);
            var mod = new Color(1, 1, 1, vis);
            if (tex != null) p.DrawTextureRect(tex, r, false, mod);
            else Art.Fill(p, Art.RoundRect(r.Position.X, r.Position.Y, r.End.X, r.End.Y, 18), new Color(0.45f, 0.3f, 0.55f, vis), new Color(0.08f, 0.06f, 0.1f), 3);
        }
    }

    /// <summary>Tutorial spotlight (v8.5: no frames or rings): dims the screen except the dialog box and the holes.
    /// Rect holes are cut as strips; oval holes are cut as their bounding rect, then the rect's corners outside the
    /// oval are dimmed again. A hole can glow once when it lights up, and count numbers pop up in the highlight colour.</summary>
    private void PaintSpot(Painter p)
    {
        if (_spotHoles.Count == 0 && _spotOvals.Count == 0) return;
        var holes = _spotHoles.Concat(_spotOvals).ToList();
        var dim = SpotDim;
        var ys = holes.SelectMany(h => new[] { h.Position.Y, h.End.Y }).Append(0).Append(p.Size.Y).Select(y => Mathf.Clamp(y, 0, p.Size.Y)).Distinct().OrderBy(y => y).ToList();
        for (int i = 0; i + 1 < ys.Count; i++)
        {
            float y0 = ys[i], y1 = ys[i + 1], mid = (y0 + y1) / 2;
            var cover = holes.Where(h => h.Position.Y <= mid && h.End.Y >= mid).Select(h => (h.Position.X, h.End.X)).OrderBy(c => c.Item1).ToList();
            float x = 0;
            foreach (var (a, b) in cover)
            {
                if (a > x) p.DrawRect(new Rect2(x, y0, a - x, y1 - y0), dim);
                x = Mathf.Max(x, b);
            }
            if (x < p.Size.X) p.DrawRect(new Rect2(x, y0, p.Size.X - x, y1 - y0), dim);
        }
        foreach (var o in _spotOvals)
        {
            // the four corners of the bounding rect that lie outside the oval
            var c = o.GetCenter();
            float rx = o.Size.X / 2, ry = o.Size.Y / 2;
            for (int q = 0; q < 4; q++)
            {
                float a0 = q * Mathf.Pi / 2;
                var corner = c + new Vector2(q is 0 or 3 ? rx : -rx, q < 2 ? ry : -ry);
                var pts = new List<Vector2> { corner };
                for (int i = 0; i <= 8; i++)
                {
                    float a = a0 + i * (Mathf.Pi / 2) / 8;
                    pts.Add(c + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry));
                }
                p.DrawColoredPolygon(pts.ToArray(), dim);
            }
        }
        // one-shot glow on a hole as it lights up (never loops)
        foreach (var (r, at) in _spotGlows)
        {
            float t = (p.Time - at) / SpotGlowSeconds;
            if (t is < 0 or >= 1) continue;
            p.DrawColoredPolygon(Art.Ellipse(r.GetCenter(), r.Size.X / 2, r.Size.Y / 2, 32), new Color(1, 1, 0.85f, 0.45f * (1 - t)));
        }
        var bold = G.Theme.GetFont("bold", "Fonts");
        foreach (var (pos, text, at) in _spotCounts)
        {
            float t = Mathf.Clamp((p.Time - at) / 0.25f, 0, 1);
            int size = (int)(64 * (1.5f - 0.5f * t));
            var at2 = pos + new Vector2(-60, size * 0.35f);
            p.DrawStringOutline(bold, at2, text, HorizontalAlignment.Center, 120, size, 12, new Color(0.08f, 0.04f, 0.1f));
            p.DrawString(bold, at2, text, HorizontalAlignment.Center, 120, size, UiKit.Highlight);
        }
    }

    static readonly Color SpotDim = new(0.02f, 0.01f, 0.04f, 0.72f);
    const float SpotGlowSeconds = 0.45f;

    private static void PanelBg(Painter p, Color? border = null) =>
        Art.Fill(p, Art.RoundRect(0, 0, p.Size.X, p.Size.Y, 20), UiKit.Panel, border ?? UiKit.Frame, 3);

    private void PaintHeart(Painter p)
    {
        var tex = Art.Ui("time_icon.png");
        double left = _s?.MainTimeLeft ?? _level.MainSeconds;
        bool running = _mode == Mode.Round && _s is { IsOver: false } && !_paused && _s.Phase == RoundPhase.Normal;
        float rate = left <= 10 ? 2f : 1f;
        float ph = running && !ReduceMotion ? (p.Time * rate) % 1f : 0.5f;
        float beat = ph < 0.12f ? ph / 0.12f : ph < 0.3f ? 1 - (ph - 0.12f) / 0.18f : 0;
        float k = 0.88f + 0.12f * beat;
        var r = new Rect2(p.Size * (1 - k) / 2, p.Size * k);
        if (tex != null) Art.DrawFit(p, tex, r);
        else p.DrawString(G.Theme.GetFont("bold", "Fonts"), new Vector2(0, p.Size.Y * 0.8f), "♥", HorizontalAlignment.Center, p.Size.X, (int)(90 * k), HeartPink);
    }

    /// <summary>Streak dots (one per step of the target, pink = done) + "n / target", and the combo time bar
    /// (normal play: the answer window; archiving: the tap timer, with taps as the dots).</summary>
    private void PaintProgress(Painter p)
    {
        var bold = G.Theme.GetFont("bold", "Fonts");
        bool archive = HudArchive && _mode != Mode.Idle;
        int total = Math.Max(1, archive ? GameConfig.ArchiveTapsNeeded : HudTarget);
        int done = archive ? HudTaps : HudStreak;
        float spacing = Mathf.Min(40, (p.Size.X - 140) / Math.Max(1, total - 1));
        float x0 = 24;
        if (!archive && _tcCard == null)
        {
            for (int i = 0; i < total; i++) p.DrawCircle(new Vector2(x0 + i * spacing, 18), 13, i < done ? HeartPink : HudBlue);
            p.DrawString(bold, new Vector2(p.Size.X - 110, 30), $"{done}/{total}", HorizontalAlignment.Right, 106, 32, Colors.White);
        }

        var fire = Art.Ui("combo_time_bar_fire.png");
        var fireR = new Rect2(0, 42, 46, 68);
        if (fire != null) Art.DrawFit(p, fire, fireR);
        else p.DrawCircle(fireR.GetCenter(), 18, new Color(0.6f, 0.2f, 0.6f));
        var bar = new Rect2(52, 70, p.Size.X - 60, 20);
        var track = Art.Ui("combo_time_bar_bg.png");
        if (track != null) p.DrawTextureRect(track, bar, false);
        else p.DrawRect(bar, HudBlue);
        float k = archive ? HudArchiveFrac : Math.Max(0, HudWindow);
        if (k <= 0) return;
        var fill = new Rect2(bar.Position, new Vector2(bar.Size.X * k, bar.Size.Y));
        p.DrawRect(fill, k < 1f / 3 ? UiKit.Bad : Lime);
        float mx = fill.End.X;
        p.DrawColoredPolygon(new[] { new Vector2(mx - 9, bar.Position.Y - 14), new Vector2(mx + 9, bar.Position.Y - 14), new Vector2(mx, bar.Position.Y - 2) }, HeartPink);
    }

    private void PaintFolders(Painter p)
    {
        var empty = Art.Ui("archive_frame_empty.png");
        var filled = Art.Ui("archive_frame_filled.png");
        int filedCount = _thumbs.Count;
        int n = _level.ArchiveGoal;
        float step = Math.Min(FolderStep, (472 - FolderSize) / Math.Max(1, n - 1));
        for (int i = 0; i < n; i++)
        {
            var r = new Rect2(i * step, 0, FolderSize, FolderSize);
            var tex = i < filedCount ? filled : empty;
            if (tex != null) { p.DrawTextureRect(tex, r, false); continue; }
            Art.DrawFolder(p, r.Grow(-8));
            if (i >= filedCount) p.DrawString(G.Theme.GetFont("bold", "Fonts"), r.Position + new Vector2(0, 70), "?", HorizontalAlignment.Center, FolderSize, 40, Lime);
        }
    }

    /// <summary>Goal (CDD III.C4): the eye jar banner for L1; the same torn banner with the X-ray plate (L2) or a
    /// tombstone (L3) as the icon.</summary>
    private void PaintGoal(Painter p)
    {
        var jar = Art.Ui("requirement_indicator.png");
        if (_level.Number == 1 && jar != null)
        {
            p.DrawTextureRect(jar, new Rect2(Vector2.Zero, p.Size), false);
            return;
        }
        // torn grey-green banner with a blue offset, like the jar banner
        var w = p.Size;
        Vector2[] Banner(Vector2 o) => new[]
        {
            o + new Vector2(14, 10), o + new Vector2(w.X - 30, 4), o + new Vector2(w.X - 6, 40), o + new Vector2(w.X - 22, w.Y * 0.55f),
            o + new Vector2(w.X - 8, w.Y - 18), o + new Vector2(30, w.Y - 8), o + new Vector2(6, w.Y * 0.5f), o + new Vector2(22, 36),
        };
        p.DrawColoredPolygon(Banner(new Vector2(-8, 8)), HudBlue);
        Art.Fill(p, Banner(Vector2.Zero), new Color(0.78f, 0.81f, 0.75f), new Color(0.1f, 0.08f, 0.12f), 4);
        var icon = V52.Tex(_level.Measures ? "l3/tombstone.png" : "hud/goal_l2.png");
        var ir = new Rect2(22, 10, 130, w.Y - 20);
        if (icon != null) Art.DrawFit(p, icon, ir);
        else if (!_level.Measures) Art.DrawItem(p, _level.Target, ir.GetCenter(), 0.85f);
    }

    /// <summary>Chaos brains: grey = no error, pink = one error each, all green once Chaos starts (draining).</summary>
    private void PaintBrains(Painter p)
    {
        int n = Math.Max(1, _level.ChaosThreshold);
        float size = Mathf.Min(BrainSize, (p.Size.X - (n - 1) * 10) / n);
        float gap = n > 1 ? (p.Size.X - size * n) / (n - 1) : 0;
        var (green, pink) = Brains();
        var texEmpty = Art.Ui("chaos_brain_empty.png");
        var texPink = Art.Ui("chaos_brain_filled.png");
        var texGreen = Art.Ui("chaos_brain_active.png");
        for (int i = 0; i < n; i++)
        {
            var r = new Rect2(i * (size + gap), (p.Size.Y - size) / 2, size, size);
            var tex = i < green ? texGreen : i < pink ? texPink : texEmpty;
            var col = i < green ? new Color(0.7f, 0.75f, 0.1f) : i < pink ? HeartPink : new Color(0.45f, 0.45f, 0.48f);
            if (tex != null) Art.DrawFit(p, tex, r);
            else p.DrawCircle(r.GetCenter(), size * 0.4f, col);
        }
    }

    public (int green, int pink) Brains()
    {
        int n = Math.Max(1, _level.ChaosThreshold);
        if (_mode == Mode.Tutorial) return _tut.ChaosActive ? (n, 0) : (0, _tut.ChaosPink);
        if (_mode != Mode.Round || _s == null) return (0, 0);
        if (_s.Chaos == ChaosState.Active)
            return (Math.Clamp((int)Math.Ceiling(_s.ChaosTimeLeft / Math.Max(0.01, _level.ChaosSeconds) * n - 1e-6), 0, n), 0);
        return _s.Chaos == ChaosState.Normal ? (0, Math.Clamp(_s.ChaosValue, 0, n)) : (0, 0);
    }

    /// <summary>Today's Service (CDD III.C4): hidden with no staff; one portrait per recruited staff member, each
    /// highlighting once when its ability fires; Maggie's plates break one per cancelled Chaos.</summary>
    private void PaintService(Painter p)
    {
        var staff = _s?.Staff ?? _staffPreview;
        var boxes = new List<(string id, Rect2 r, float flashAt)>();
        if (staff.Edgar > 0) boxes.Add(("edgar", new Rect2(74, 114, 108, 132), _edgarFlashAt));
        if (staff.Maggie > 0) boxes.Add(("maggie", boxes.Count == 0 ? new Rect2(74, 114, 108, 132) : new Rect2(196, 104, 92, 112), (float)_plateBreakAt));
        foreach (var (id, r, flashAt) in boxes)
        {
            p.DrawRect(r, new Color(0.95f, 0.95f, 0.92f));
            var tex = V52.Character(id);
            if (tex != null)
            {
                var ts = tex.GetSize();
                float w = ts.X * 0.5f;
                V52.DrawCropped(p, tex, new Rect2(ts.X * 0.25f, ts.Y * 0.03f, w, w * r.Size.Y / r.Size.X), r);
            }
            else Art.DrawNpc(p, id, r.GetCenter() + new Vector2(0, -16), 0.3f);
            float since = p.Time - flashAt;
            if (since >= 0 && since < 0.9f) p.DrawRect(r.Grow(5), new Color(Lime, 1 - since / 0.9f), false, 6);
            p.DrawRect(r, new Color(0.1f, 0.08f, 0.12f), false, 3);
        }
        if (staff.Maggie > 0)
        {
            int charges = GameConfig.MaggieChargesFor(staff.Maggie);
            int broken = _mode == Mode.Round ? Math.Min(charges, _s?.MaggieSaves ?? 0) : 0;
            for (int i = 0; i < charges; i++)
            {
                bool isBroken = i >= charges - broken;
                var c = staff.Edgar > 0 ? new Vector2(214 + i * 36, 236) : new Vector2(222 + i * 52, 236);
                float jolt = isBroken && i == charges - broken && p.Time - _plateBreakAt < 0.4 ? Mathf.Sin((float)(p.Time - _plateBreakAt) * 60) * 4 : 0;
                Art.DrawPlate(p, c + new Vector2(jolt, 0), staff.Edgar > 0 ? 16 : 22, isBroken);
            }
        }
        // v8.4: no names, levels or ability text on the card: title, portraits, highlight and plate icons only
        _serviceText.Text = "";
    }
    // ==================================================================
    // Tutorial hooks (GDD II.L). Keyboard only; no Flesh, Chaos or archives.
    // ==================================================================

    public sealed class TutState
    {
        public int Streak, Target = 10, Taps, ChaosPink;
        public float Window = -1, ArchiveFrac = 1;
        public double ArchiveLeft;
        public bool Archive, ChaosActive;
    }

    private TutState _tut = new();
    private TaskCompletionSource<Key>? _tutKey;
    private Func<Key, bool>? _tutKeyFilter;
    // tutorial measuring
    private bool _tutMeasuring;
    private double _tutMarker, _tutSpeed;
    private int _tutDir = 1;
    private TaskCompletionSource<double?>? _tutMeasureTcs;
    // tutorial window demo
    private double _tutWindowLeft, _tutWindowTotal;
    private TaskCompletionSource<bool>? _tutWindowTcs;
    // tutorial archive
    private TaskCompletionSource<bool>? _tutArchiveTcs;

    public TutState Tut => _tut;

    public void BeginTutorial(LevelDef level, StaffLevels staff)
    {
        _s = null;
        SetupLevel(level, staff);
        _mode = Mode.Tutorial;
        _tut = new TutState { Target = level.StreakTarget };
        _lastFill = 0;
        if (level.Measures) _stackShown = 0;   // the tombstones stack up during TUT302
        DevTutLine = null;
        // v8.4: the teacher stands in the client slot from the start (never both); the client returns at round start
        _client.Npc = level.Number == 1 ? "morta" : "edgar";
    }

    public void EndTutorial()
    {
        _mode = Mode.Idle;
        _guide = null;
        _tutPanel.Visible = false;
        TutBox(false);
        TutSpotlight();
        _teacherUntilStart = true;   // the teacher stays in the client slot through the objective and countdown
        _guide = null;
        _chaos.Visible = false;
        RemoveCard(ref _card);
        RemoveCard(ref _tcCard);
        _lastFill = 0;
        _tut = new TutState();
    }

    /// <summary>True while the "Tutorial" intro board is on screen (dev harness).</summary>
    public bool DevTutIntro { get; private set; }

    /// <summary>
    /// Tutorial start: the pinned intro board with "Tutorial" slides in from the left, stays 1 s, slides out to the
    /// right (designer ref: tutorial-ui-ref.png). Reduced motion fades it instead.
    /// </summary>
    public async Task TutIntro()
    {
        const float w = 960, h = 741, x = 480, y = 120;   // intro-board.png 1580x1219, aspect kept, centred on the phone
        var holder = new Control { MouseFilter = MouseFilterEnum.Ignore };
        UiKit.Place(holder, ReduceMotion ? x : -w, y, w, h);
        var tex = Art.TryTex("intro-board.png");
        if (tex != null)
            holder.AddChild(UiKit.Place(new TextureRect
            {
                Texture = tex, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore,
            }, 0, 0, w, h));
        else
        {
            var panel = new Panel { MouseFilter = MouseFilterEnum.Ignore };
            panel.AddThemeStyleboxOverride("panel", UiKit.Box(UiKit.Cream, 18, UiKit.Dark, 4));
            holder.AddChild(UiKit.Place(panel, 0, 60, w, h - 60));
        }
        // a little below centre: the tape and pins take the top of the art
        var label = UiKit.Label(G.T("tut.title"), 150, UiKit.Dark, HorizontalAlignment.Center, bold: true);
        label.VerticalAlignment = VerticalAlignment.Center;
        holder.AddChild(UiKit.Place(label, 0, 60, w, h - 60));
        _stage.AddChild(holder);   // last child: above the tutorial panel and card, below modals

        DevTutIntro = true;
        G.Sfx.Play(SfxEvent.Popup);
        var tw = holder.CreateTween();
        if (ReduceMotion)
        {
            holder.Modulate = new Color(1, 1, 1, 0);
            tw.TweenProperty(holder, "modulate:a", 1f, 0.15);
            tw.TweenInterval(1.0);
            tw.TweenProperty(holder, "modulate:a", 0f, 0.15);
        }
        else
        {
            tw.TweenProperty(holder, "position:x", x, 0.45).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            tw.TweenInterval(1.0);
            tw.TweenProperty(holder, "position:x", 1920f, 0.4).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
        }
        await ToSignal(tw, Tween.SignalName.Finished);
        holder.QueueFree();
        DevTutIntro = false;
    }

    /// <summary>Shows a tutorial line in the story dialog box at the bottom (same look as story dialogue).</summary>
    public void TutSay(string speaker, string text, string? hint = null)
    {
        if (speaker == "") _tutBox.SetTitle(G.T("tut.title"), text);
        else _tutBox.Set(speaker, text);
        _tutBox.SetHint(hint);   // v8.5: what to do now, right after the line
        // v8.4: the client slot shows whoever teaches (Morta / Edgar); the player and headings keep the last one
        if (speaker is not ("" or "player") && _client.Npc != speaker) _client.Npc = speaker;
        _tutBox.ShowHand = false;
        TutBox(true);
        _bubble.Visible = false;
    }

    /// <summary>Slides the tutorial dialog box out of the way while a step needs the strip under the card.</summary>
    public void TutBox(bool show)
    {
        float y = show ? TutBoxY : 1100;
        _tutPanel.Visible = show;   // kept as the "tutorial text is up" flag for the speech bubble
        if (Mathf.IsEqualApprox(_tutBox.Position.Y, y)) return;
        _tutBox.Visible = true;
        var tw = _tutBox.CreateTween();
        tw.TweenProperty(_tutBox, "position:y", y, ReduceMotion ? 0.05 : 0.2);
        if (!show) tw.TweenCallback(Callable.From(() => _tutBox.Visible = false));
    }

    /// <summary>The tutorial line on screen (dev harness).</summary>
    public string? DevTutLine { get; private set; }

    public void TutSayLine(string lineId, string? hint = null)
    {
        DevTutLine = lineId;
        var l = G.Story.Line(lineId);
        if (l != null) TutSay(l.Speaker, l.Text(G.Lang), hint);
    }

    public void TutGuide(SwipeDir? d) => _guide = d;

    public async Task TutShowCard(CardSpec spec)
    {
        var done = new TaskCompletionSource();
        ShowCard(spec, () => done.TrySetResult());
        await done.Task;
    }

    /// <summary>Waits for one of the accepted keys (non-echo press).</summary>
    public Task<Key> TutWaitKey(Func<Key, bool> accept)
    {
        _tutKey = new TaskCompletionSource<Key>();
        _tutKeyFilter = accept;
        return _tutKey.Task;
    }

    public async Task TutWaitContinue()
    {
        _tutBox.ShowHand = true;
        _tutBox.SetHint(G.T("tut.hint.continue"));
        await TutWaitKey(k => k is Key.Enter or Key.KpEnter or Key.Space);
        G.Sfx.Play(SfxEvent.DialogueAdvance);
        _tutBox.ShowHand = false;
    }

    public static SwipeDir DirOf(Key k) => k switch
    {
        Key.Left or Key.A => SwipeDir.Left,
        Key.Up or Key.W => SwipeDir.Up,
        Key.Right or Key.D => SwipeDir.Right,
        _ => SwipeDir.None,
    };

    /// <summary>Waits for a direction key on the shown card, then sends the card that way. Returns the direction.</summary>
    public async Task<SwipeDir> TutWaitDir()
    {
        var k = await TutWaitKey(x => DirOf(x) != SwipeDir.None);
        var d = DirOf(k);
        _arrowFlash[d] = _progress.Time;
        return d;
    }

    public void TutSendCard(SwipeDir d, bool wrong)
    {
        if (_card == null) return;
        var c = _card;
        _card = null;
        if (wrong) G.Sfx.Play(SfxEvent.Wrong);
        else G.Sfx.Play(SfxEvent.Correct);
        FlyOut(c, d, wrong);
    }

    public void TutFeedback(string text, bool bad) => Flash(text, bad ? UiKit.Bad : UiKit.Good);

    /// <summary>Runs the answer-window ring for <paramref name="seconds"/>; returns true if it ran out.</summary>
    public Task<bool> TutWindow(double seconds)
    {
        _tutWindowTotal = _tutWindowLeft = seconds;
        _tutWindowTcs = new TaskCompletionSource<bool>();
        return _tutWindowTcs.Task;
    }

    /// <summary>Stops a running answer-window demo without it counting as run out.</summary>
    public void TutStopWindow()
    {
        var t = _tutWindowTcs;
        _tutWindowTcs = null;
        _tut.Window = -1;
        t?.TrySetResult(false);
    }

    /// <summary>Drops an unfinished tutorial measurement (the window ran out while Space was held).</summary>
    public void TutCancelMeasure()
    {
        _tutMeasuring = false;
        var t = _tutMeasureTcs;
        _tutMeasureTcs = null;
        t?.TrySetResult(null);
        if (_card != null) _card.MarkerCm = null;
    }

    public void TutDropCard()
    {
        if (_card == null) return;
        var c = _card;
        _card = null;
        c.Dimmed = true;
        G.Sfx.Play(SfxEvent.Timeout);
        FlyOut(c, SwipeDir.Down, false);
    }

    /// <summary>Archive practice: verified card, 10 Space taps within the window. Returns true on success.</summary>
    public async Task<bool> TutArchive(CardSpec spec, string name, double seconds)
    {
        RemoveCard(ref _card);
        _tut.Archive = true;
        _tut.Taps = 0;
        _tut.ArchiveFrac = 1;
        _tut.ArchiveLeft = seconds;
        G.Sfx.Play(SfxEvent.ArchiveEnter);
        await ShowTrueCard(spec, name);
        _tutArchiveTcs = new TaskCompletionSource<bool>();
        _tutArchiveRunning = true;
        _tutArchiveTotal = seconds;
        bool ok = await _tutArchiveTcs.Task;
        _tutArchiveRunning = false;
        if (ok)
        {
            G.Sfx.Play(SfxEvent.ArchiveSuccess);
            await UiKit.Wait(this, ComboFullHoldSeconds);
            var tc = _tcCard;
            _tcCard = null;
            if (tc != null && IsInstanceValid(tc))
            {
                var tw = tc.CreateTween().SetParallel();
                tw.TweenProperty(tc, "global_position", FolderSlotRect(0).GetCenter() - Art.CardSize * 0.06f, 0.45);
                tw.TweenProperty(tc, "scale", new Vector2(0.12f, 0.12f), 0.45);
                await ToSignal(tw, Tween.SignalName.Finished);
                tc.QueueFree();
            }
        }
        else
        {
            G.Sfx.Play(SfxEvent.ArchiveTimeout);
            await ArchiveCardLeaves();
        }
        _tut.Archive = false;
        return ok;
    }

    private bool _tutArchiveRunning;
    private double _tutArchiveTotal;

    /// <summary>L3 practice (v8.5): the line starts on the current card as in play (30–90 cm from the zone, moving
    /// toward it) at <paramref name="cmPerSec"/> and bounces until W / ↑ is pressed. Returns where it was (null =
    /// cancelled by <see cref="TutCancelMeasure"/>).</summary>
    public Task<double?> TutMeasure(double cmPerSec)
    {
        _tutSpeed = cmPerSec;
        _tutMeasureTcs = new TaskCompletionSource<double?>();
        if (_card != null)
        {
            _tutMarker = _card.Spec.MarkerStartCm;
            _tutDir = _card.Spec.MarkerStartDir;
            _card.MarkerCm = _tutMarker;
            _card.MarkerColor = UiKit.Wine;
        }
        _markerBucket = -1;
        _tutMeasuring = true;
        return _tutMeasureTcs.Task;
    }

    /// <summary>TUT307: the line runs toward the zone and is "pressed" short of it, so the demo always mismeasures.
    /// Returns where it stopped.</summary>
    public async Task<double> TutAutoMeasure(double cmPerSec)
    {
        if (_card == null) return 0;
        var spec = _card.Spec;
        var (lo, hi) = HeightRules.Zone(spec.HeightCm, spec.ZoneCm);
        double start = spec.MarkerStartCm, edge = spec.MarkerStartDir > 0 ? lo : hi;
        double stopAt = edge - spec.MarkerStartDir * 12;   // 12 cm before the zone
        double cm = start;
        while ((stopAt - cm) * spec.MarkerStartDir > 0)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            cm += spec.MarkerStartDir * cmPerSec * GetProcessDeltaTime();
            if ((stopAt - cm) * spec.MarkerStartDir < 0) cm = stopAt;
            if (_card == null) return cm;
            _card.MarkerCm = cm;
            _card.MarkerColor = UiKit.Wine;
        }
        _keyPressAt = _progress.Time;
        return cm;
    }

    /// <summary>Shows the result of a measurement on the card (green / red marker, stamp) and files it to its true side.</summary>
    public async Task TutFileMeasured(double cm)
    {
        if (_card == null) return;
        var c = _card;
        var m = HeightRules.Judge(c.Spec, cm);
        G.Sfx.Play(m.Correct ? SfxEvent.Correct : SfxEvent.Mismeasure);
        c.MarkerCm = cm;
        c.MarkerColor = m.Correct ? UiKit.GoodDark : UiKit.BadDark;
        if (!m.Correct) c.Stamp = G.T("stamp.mismeasured");
        _card = null;
        FlyOut(c, m.FiledDir, false, AutoFileShowSeconds + 0.4);
        await UiKit.Wait(this, AutoFileShowSeconds + 0.8);
    }

    public void TutSkullLine(bool on)
    {
        if (_card != null) _card.ShowSkullLine = on;
    }

    /// <summary>
    /// Tutorial spotlight (v8.5: never a frame, box or ring): everything dims except the given areas; the tutorial
    /// dialog box is drawn above the dim, so it always stays bright. Areas:
    /// "arrow:Left|Up|Right" one arrow; "teacher" the client slot (Morta / Edgar); "goal"; "chaos" (title + brains);
    /// "dots" (streak dots + time bar); "archive" (title + folders); "pupils" the current card's eyes with pupils;
    /// "ribs" every bright rib on the current X-ray; "rib:i" one rib. No areas = off.
    /// </summary>
    public void TutSpotlight(params string[] areas)
    {
        _spotHoles.Clear();
        _spotOvals.Clear();
        _spotCounts.Clear();
        _spotGlows.Clear();
        foreach (var a in areas)
        {
            if (a.StartsWith("arrow:") && Enum.TryParse<SwipeDir>(a[6..], out var dir) && _arrows.TryGetValue(dir, out var arrow))
                _spotHoles.Add(new Rect2(arrow.Position, arrow.Size).Grow(6));
            else if (a == "teacher") _spotHoles.Add(new Rect2(_client.Position, _client.Size));
            else if (a == "goal") _spotHoles.Add(new Rect2(GoalRect.Position.X, GoalRect.Position.Y - 52, GoalRect.Size.X, GoalRect.Size.Y + 60).Grow(8));
            else if (a == "chaos") _spotHoles.Add(new Rect2(1405, BrainY - 54, 472, BrainSize + 60).Grow(8));
            else if (a == "dots") _spotHoles.Add(ProgressRect.Grow(10));
            else if (a == "archive") _spotHoles.Add(new Rect2(FolderX, FolderY - 56, 472, FolderSize + 64).Grow(14));
            else if (a == "pupils" && _card != null && _level.Number == 1)
                foreach (var it in _card.Spec.Items.Where(i => i.Kind == ItemKind.EyePupil))
                {
                    var (c, rx, ry) = V52.Socket(_card.Spec.LookId, it.Slot);
                    _spotOvals.Add(Oval(CardTopLeft + c, rx + 14, ry + 14));
                }
            else if (a == "ribs" && _card != null)
                for (int i = 0; i < Math.Min(_card.Spec.TargetCount, V52.RibCount); i++) _spotOvals.Add(RibOval(i));
            else if (a.StartsWith("rib:") && int.TryParse(a[4..], out int rib)) _spotOvals.Add(RibOval(rib));
        }
        _spot.Visible = _spotHoles.Count + _spotOvals.Count > 0;
    }

    static Rect2 Oval(Vector2 c, float rx, float ry) => new(c - new Vector2(rx, ry), new Vector2(rx, ry) * 2);

    static Rect2 RibOval(int i)
    {
        var (c, rx, ry) = V52.RibSpot(i);
        return Oval(CardTopLeft + c, rx + 8, ry + 8);
    }

    /// <summary>L2 tutorial (TUT201): the bright ribs light up one by one, left side first, then the right, each with
    /// its count number in the highlight colour beside it. The ribs stay lit; the rest of the screen stays dim.</summary>
    public async Task TutCountRibs()
    {
        if (_card == null) return;
        int n = Math.Min(_card.Spec.TargetCount, V52.RibCount);
        var order = Enumerable.Range(0, n).Where(i => V52.RibIsLeft(i)).Concat(Enumerable.Range(0, n).Where(i => !V52.RibIsLeft(i))).ToList();
        _spotHoles.Clear();
        _spotOvals.Clear();
        _spotCounts.Clear();
        _spot.Visible = true;
        int k = 0;
        foreach (int i in order)
        {
            var r = RibOval(i);
            _spotOvals.Add(r);
            _spotGlows.Add((r, _spot.Time));
            float side = V52.RibIsLeft(i) ? -1 : 1;
            _spotCounts.Add((new Vector2(side < 0 ? r.Position.X - 44 : r.End.X + 44, r.GetCenter().Y), (++k).ToString(), _spot.Time));
            G.Sfx.Play(SfxEvent.StreakStep, 1f + 0.06f * k);
            await UiKit.Wait(this, 0.5);
        }
    }

    private readonly List<Rect2> _spotHoles = new();
    private readonly List<Rect2> _spotOvals = new();
    private readonly List<(Rect2 r, float at)> _spotGlows = new();
    private readonly List<(Vector2 pos, string text, float at)> _spotCounts = new();
    private bool _teacherUntilStart;
    public bool DevSpotlightOn => _spot.Visible;

    /// <summary>Edgar's portrait on the Today's Service card highlights once (run start, target reached, TUT200).</summary>
    public void FlashEdgar() => _edgarFlashAt = _progress.Time;

    /// <summary>L3 tutorial (TUT302): the 5 tombstones stack up from the ground to 200 cm one by one, then the
    /// glowing zone appears at the candidate's skull top.</summary>
    public async Task TutStackStones()
    {
        if (_card != null) _card.ShowZone = false;
        _stackShown = 0;
        for (int i = 1; i <= _level.TombstoneCount; i++)
        {
            for (float t = 0; t < 1; t += (float)GetProcessDeltaTime() / 0.35f)
            {
                _stackShown = i - 1 + Mathf.Min(1, t);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            _stackShown = i;
            G.Sfx.Play(SfxEvent.MarkerTick);
        }
        await UiKit.Wait(this, 0.3);
        if (_card != null) _card.ShowZone = true;
        G.Sfx.Play(SfxEvent.StreakStep);
    }

    /// <summary>L3 tutorial step 1: full-screen "NEW RULES" card; ← / → greyed and struck out, W / ↑ highlighted.
    /// Continues on Space.</summary>
    public async Task TutNewRules()
    {
        var root = UiKit.Place(new Control { MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 1080);
        root.AddChild(UiKit.Place(new ColorRect { Color = new Color(0.05f, 0.03f, 0.08f, 0.92f), MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 1080));
        var title = UiKit.Label(G.T("tut.l3.new_rules"), 84, Lime, HorizontalAlignment.Center, bold: true);
        Outline(title, 14);
        root.AddChild(UiKit.Place(title, 0, 160, 1920, 120));
        var bold = G.Theme.GetFont("bold", "Fonts");
        var keys = new Painter
        {
            Paint = p =>
            {
                // ← and → greyed and struck out; W / ↑ highlighted (the L3 measuring key)
                string[] glyphs = { "←", "→" };
                for (int i = 0; i < 2; i++)
                {
                    var r = new Rect2(i * 150, 20, 120, 120);
                    Art.Fill(p, Art.RoundRect(r.Position.X, r.Position.Y, r.End.X, r.End.Y, 18), new Color(0.35f, 0.33f, 0.38f), new Color(0.2f, 0.2f, 0.22f), 4);
                    p.DrawString(bold, r.Position + new Vector2(0, 92), glyphs[i], HorizontalAlignment.Center, 120, 80, new Color(0.6f, 0.6f, 0.62f));
                }
                p.DrawLine(new Vector2(-10, 150), new Vector2(290, 10), UiKit.Bad, 12);
                // W / ↑ highlighted by a soft glow behind the keycaps (v8.5: no box)
                var sr = new Rect2(560, 0, 420, 160);
                float glow = Mathf.Clamp(p.Time / 0.4f, 0, 1);
                p.DrawColoredPolygon(Art.Ellipse(sr.GetCenter(), sr.Size.X * 0.55f, sr.Size.Y * 0.6f, 40), new Color(UiKit.Highlight, 0.22f * glow));
                DrawKeycaps(p, sr.GetCenter(), Mathf.Sin(p.Time * 6) > 0.6f, 120);
            },
            Animated = true,
        };
        root.AddChild(UiKit.Place(keys, 470, 380, 980, 170));
        var body = UiKit.Wrapped(G.T("hint.measure"), 40, Colors.White, HorizontalAlignment.Center);
        root.AddChild(UiKit.Place(body, 300, 600, 1320, 120));
        var prompt = UiKit.Label(G.T("tut.l3.press_space"), 30, UiKit.Gold, HorizontalAlignment.Center, bold: true);
        root.AddChild(UiKit.Place(prompt, 0, 760, 1920, 50));
        AddChild(root);
        DevNewRules = true;
        G.Sfx.Play(SfxEvent.Popup);
        await TutWaitKey(k => k is Key.Space or Key.Enter or Key.KpEnter);   // v8.5 script: Space continues
        DevNewRules = false;
        root.QueueFree();
    }

    public bool DevNewRules { get; private set; }

    public void TutChaos(bool active, int pink)
    {
        _tut.ChaosActive = active;
        _tut.ChaosPink = pink;
    }

    private void TutorialKey(InputEventKey k)
    {
        var vp = GetViewport();
        if (!k.Pressed) return;
        if (k.Keycode is Key.W or Key.Up && _level.Measures)
        {
            _keyPressAt = _progress.Time;
            // v8.5: one press measures where the line is right now
            if (_tutMeasuring)
            {
                _tutMeasuring = false;
                var tcs = _tutMeasureTcs;
                _tutMeasureTcs = null;
                G.Sfx.Play(SfxEvent.MarkerStop);
                tcs?.TrySetResult(_tutMarker);
            }
            vp?.SetInputAsHandled();
            return;
        }
        if (k.Keycode == Key.Space && _tutArchiveRunning)
        {
            _tut.Taps++;
            G.Sfx.Play(SfxEvent.ArchiveTap);
            if (_tcCard != null) { _tcCard.ComboTaps = _tut.Taps; _tcCard.OnComboTap(); }
            if (_tut.Taps >= GameConfig.ArchiveTapsNeeded) _tutArchiveTcs?.TrySetResult(true);
            vp?.SetInputAsHandled();
            return;
        }
        if (DirOf(k.Keycode) != SwipeDir.None)
        {
            _arrowFlash[DirOf(k.Keycode)] = _progress.Time;
            if (_level.Measures && k.Keycode is not (Key.W or Key.Up)) { NotThisLevel(); vp?.SetInputAsHandled(); return; }
        }
        if (_tutKey != null && _tutKeyFilter != null && _tutKeyFilter(k.Keycode))
        {
            var t = _tutKey;
            _tutKey = null;
            t.TrySetResult(k.Keycode);
            vp?.SetInputAsHandled();
        }
    }

    private void TutProcess(double delta)
    {
        if (_tutMeasuring && _card != null)
        {
            (_tutMarker, _tutDir) = HeightRules.Advance(_tutMarker, _tutDir, _tutSpeed * delta, _level.MarkerMinCm, _level.MarkerMaxCm);
            _card.MarkerCm = _tutMarker;
            _card.MarkerColor = UiKit.Wine;
            MarkerTickSound(_tutMarker);
        }
        if (_tutWindowTcs != null)
        {
            _tutWindowLeft -= delta;
            _tut.Window = (float)Math.Clamp(_tutWindowLeft / _tutWindowTotal, 0, 1);
            if (_tutWindowLeft <= 0)
            {
                var t = _tutWindowTcs;
                _tutWindowTcs = null;
                _tut.Window = -1;
                t.TrySetResult(true);
            }
        }
        if (_tutArchiveRunning)
        {
            _tut.ArchiveLeft -= delta;
            _tut.ArchiveFrac = (float)Math.Clamp(_tut.ArchiveLeft / _tutArchiveTotal, 0, 1);
            if (_tut.ArchiveLeft <= 0) _tutArchiveTcs?.TrySetResult(false);
        }
    }
}
