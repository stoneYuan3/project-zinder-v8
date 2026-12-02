using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>
/// Staff room (CDD V5.2 II.I / III.C3). One scene per staff member: their full-body art and station on the left, the
/// upgrade folder on the right (name, level, current and next effect, price, Upgrade / MAX / shortfall), five portrait
/// frames top-right (Edgar, Maggie, then three "?" placeholders). Switch staff by clicking an unlocked portrait, the
/// side arrows, the screen edges, or a drag-swipe; the scene slides and input is ignored meanwhile. It never loops and
/// never switches to a locked member (a locked portrait is greyscale and shows "Not unlocked yet"; "?" says
/// "Coming soon"). Upgrades check the balance and save immediately. Mouse is enabled here; clickables glow on hover.
/// </summary>
public partial class StaffRoom : Control
{
    static GameRoot G => GameRoot.I;
    static SaveData Save => G.Save;
    static readonly StaffId[] Order = { StaffId.Edgar, StaffId.Maggie };

    private Control _scene = null!, _ui = null!, _frames = null!;
    private Label _flesh = null!, _toast = null!;
    private Button _back = null!;
    private Painter _arrowL = null!, _arrowR = null!;
    private TaskCompletionSource? _tcs;
    private int _index;
    private bool _sliding, _interactive;
    private string? _flash;
    private (StaffId id, int level)? _justUpgraded;
    private Vector2? _dragFrom;
    private float _toastLeft;
    private string? _highlight;   // "edgar" / "maggie": recruit tutorial highlight on the portrait and ability text

    public bool Open => _tcs != null;
    public Button? DevBack => _back;
    public readonly Dictionary<StaffId, Button> DevUpgrade = new();
    public StaffId DevCurrent => Order[_index];
    public bool DevSliding => _sliding;
    public string DevToast => _toastLeft > 0 ? _toast.Text : "";

    static readonly Dictionary<Texture2D, Texture2D> GreyCache = new();

    /// <summary>A locked staff portrait: the head crop converted to greyscale once (CDD III.C3 黑白头像).</summary>
    static Texture2D GreyHead(Texture2D tex, Rect2 region)
    {
        if (GreyCache.TryGetValue(tex, out var cached)) return cached;
        var img = tex.GetImage();
        if (img.IsCompressed()) img.Decompress();
        var r = new Rect2I((int)region.Position.X, (int)region.Position.Y, (int)region.Size.X, (int)region.Size.Y).Intersection(new Rect2I(0, 0, img.GetWidth(), img.GetHeight()));
        img = img.GetRegion(r);
        img.Convert(Image.Format.Rgba8);
        for (int y = 0; y < img.GetHeight(); y++)
            for (int x = 0; x < img.GetWidth(); x++)
            {
                var c = img.GetPixel(x, y);
                float g = (c.R * 0.3f + c.G * 0.59f + c.B * 0.11f) * 0.85f;
                img.SetPixel(x, y, new Color(g, g, g, c.A));
            }
        var t = ImageTexture.CreateFromImage(img);
        GreyCache[tex] = t;
        return t;
    }

    /// <summary>A staff member's head crop from their full-body art (portrait frames, results NEW!). Null without art.</summary>
    public static Texture2D? Head(string key, bool grey = false)
    {
        if (V52.Character(key) is not { } tex) return null;
        var ts = tex.GetSize();
        var region = new Rect2(ts.X * 0.22f, ts.Y * 0.02f, ts.X * 0.56f, ts.X * 0.56f * 1.15f);
        return grey ? GreyHead(tex, region) : new AtlasTexture { Atlas = tex, Region = region };
    }

    public override void _Ready()
    {
        Size = new Vector2(1920, 1080);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        var bg = V52.Tex("bg/staff_room.png");
        if (bg != null) AddChild(UiKit.Place(new TextureRect { Texture = bg, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 1080));
        else AddChild(UiKit.Place(new ColorRect { Color = new Color(0.06f, 0.2f, 0.2f), MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 1080));
        _scene = UiKit.Place(new Control { MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 1080);
        AddChild(_scene);

        _frames = UiKit.Place(new Control { MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 1080);
        AddChild(_frames);

        var leftTex = Art.Ui("left_arrow.png");
        var rightTex = Art.Ui("right_arrow.png");
        _arrowL = ArrowButton(leftTex, "←", new Rect2(20, 470, 110, 110), () => Switch(-1));
        _arrowR = ArrowButton(rightTex, "→", new Rect2(1790, 470, 110, 110), () => Switch(+1));

        _back = UiKit.Button("", () => { if (_interactive) _tcs?.TrySetResult(); }, 30, new Vector2(300, 84));
        UiKit.Place(_back, 24, 20, 300, 84);
        AddChild(_back);
        _flesh = UiKit.Label("", 40, UiKit.Gold, HorizontalAlignment.Left, bold: true);
        _flesh.AddThemeConstantOverride("outline_size", 8);
        _flesh.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.04f, 0.1f));
        UiKit.Place(_flesh, 350, 28, 560, 70);
        AddChild(_flesh);
        _toast = UiKit.Label("", 36, Colors.White, HorizontalAlignment.Center, bold: true);
        _toast.AddThemeConstantOverride("outline_size", 10);
        _toast.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.04f, 0.1f));
        UiKit.Place(_toast, 0, 230, 1920, 60);
        AddChild(_toast);
        G.LanguageChanged += () => { if (Visible) Build(); };
    }

    private Painter ArrowButton(Texture2D? tex, string glyph, Rect2 r, Action onClick)
    {
        bool hover = false;
        var p = new Painter { MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand, Animated = true };
        p.Paint = q =>
        {
            q.DrawSetTransform(q.Size / 2, hover ? Mathf.Sin(q.Time * 18) * 0.1f : 0, Vector2.One);
            var rr = new Rect2(-q.Size / 2, q.Size);
            if (tex != null) Art.DrawFit(q, tex, rr);
            else q.DrawString(G.Theme.GetFont("bold", "Fonts"), new Vector2(rr.Position.X, q.Size.Y * 0.3f), glyph, HorizontalAlignment.Center, q.Size.X, 90, UiKit.Gold);
            q.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        };
        p.MouseEntered += () => hover = true;
        p.MouseExited += () => hover = false;
        p.GuiInput += ev => { if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) { p.AcceptEvent(); onClick(); } };
        UiKit.Place(p, r.Position.X, r.Position.Y, r.Size.X, r.Size.Y);
        AddChild(p);
        return p;
    }

    /// <summary>Shows one staff member's scene without the controls (recruit dialogue plays on top).</summary>
    public void ShowScene(StaffId id, string? highlight = null)
    {
        _index = Array.IndexOf(Order, id);
        _highlight = highlight;
        _interactive = false;
        Visible = true;
        Build();
    }

    public void SetHighlight(string? who)
    {
        _highlight = who;
        if (Visible) Build();
        if (_dialogueMode) _frames.Visible = who != null;   // the lesson shows the portrait row (never over the face)
    }

    private bool _dialogueMode;

    /// <summary>v8.4: while recruit dialogue plays, only the staff-room background shows: the staff art, desk, folder,
    /// frames and controls are hidden so the speaker (drawn by the dialogue) never appears twice.</summary>
    public void SetDialogueMode(bool on)
    {
        _dialogueMode = on;
        _scene.Visible = !on;
        _frames.Visible = !on || _highlight != null;
        _back.Visible = !on && _interactive;
        _flesh.Visible = !on;
        _arrowL.Visible = _arrowR.Visible = false;
        if (!on && Visible) Build();
    }

    /// <summary>Shows the room until Back. Starts on <paramref name="start"/> (or the first unlocked member).</summary>
    public async Task Show(StaffId? start = null)
    {
        if (start is { } s && Unlocked(s)) _index = Array.IndexOf(Order, s);
        else if (!Unlocked(Order[_index])) _index = 0;
        _interactive = true;
        Visible = true;
        Build();
        _tcs = new TaskCompletionSource();
        await _tcs.Task;
        _tcs = null;
        _interactive = false;
        _highlight = null;
        Visible = false;
    }

    static bool Unlocked(StaffId id) => Economy.Level(Save, id) > 0;

    public override void _Process(double delta)
    {
        if (_toastLeft > 0)
        {
            _toastLeft -= (float)delta;
            _toast.Modulate = new Color(1, 1, 1, Mathf.Clamp(_toastLeft / 0.3f, 0, 1));
        }
    }

    public override void _Input(InputEvent ev)
    {
        if (!Visible || _tcs == null || Modals.AnyOpen) return;
        if (ev is InputEventKey { Pressed: true, Echo: false } k)
        {
            if (k.Keycode == Key.Escape) { GetViewport()?.SetInputAsHandled(); _tcs.TrySetResult(); }
            else if (k.Keycode is Key.Left or Key.A) { GetViewport()?.SetInputAsHandled(); Switch(-1); }
            else if (k.Keycode is Key.Right or Key.D) { GetViewport()?.SetInputAsHandled(); Switch(+1); }
        }
    }

    /// <summary>Screen edges and drag-swipes switch staff (clicks on the folder, buttons or frames never do).</summary>
    public override void _GuiInput(InputEvent ev)
    {
        if (!_interactive) return;
        if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left } mb)
        {
            if (mb.Pressed) _dragFrom = mb.Position;
            else if (_dragFrom is { } from)
            {
                _dragFrom = null;
                float dx = mb.Position.X - from.X;
                if (Mathf.Abs(dx) > 120) Switch(dx < 0 ? +1 : -1);
                else if (mb.Position.X < 140) Switch(-1);
                else if (mb.Position.X > 1780) Switch(+1);
            }
        }
    }

    private void Toast(string text)
    {
        _toast.Text = text;
        _toastLeft = 1.6f;
        G.Sfx.Play(SfxEvent.Popup);
    }

    /// <summary>Moves to the next / previous unlocked member, if any (no looping).</summary>
    public void Switch(int dir)
    {
        if (_sliding || !_interactive) return;
        int to = _index + dir;
        if (to < 0 || to >= Order.Length || !Unlocked(Order[to])) return;
        _ = SlideTo(to, dir);
    }

    public void SelectPortrait(int slot)
    {
        if (_sliding || !_interactive) return;
        if (slot >= Order.Length) { Toast(G.T("staff.coming_soon")); return; }
        if (!Unlocked(Order[slot])) { Toast(G.T("staff.not_unlocked")); return; }
        if (slot != _index) _ = SlideTo(slot, slot > _index ? 1 : -1);
    }

    private async Task SlideTo(int to, int dir)
    {
        _sliding = true;
        G.Sfx.Play(SfxEvent.StaffSlide);
        float d = G.ReduceMotion ? 0.05f : 0.32f;
        var tw = _scene.CreateTween();
        tw.TweenProperty(_scene, "position:x", -dir * 1920f, d).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
        await ToSignal(tw, Tween.SignalName.Finished);
        _index = to;
        Build();
        _scene.Position = new Vector2(dir * 1920f, 0);
        var tw2 = _scene.CreateTween();
        tw2.TweenProperty(_scene, "position:x", 0f, d).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        await ToSignal(tw2, Tween.SignalName.Finished);
        _sliding = false;
    }

    private void Build()
    {
        foreach (Node c in _scene.GetChildren()) c.QueueFree();
        foreach (Node c in _frames.GetChildren()) c.QueueFree();
        DevUpgrade.Clear();
        var id = Order[_index];
        string key = id == StaffId.Edgar ? "edgar" : "maggie";
        int lv = Economy.Level(Save, id);

        _back.Text = G.T("staff.back");
        _back.Visible = _interactive;
        _flesh.Text = G.F("staff.flesh", Save.Flesh);
        _arrowL.Visible = _interactive && _index > 0 && Unlocked(Order[_index - 1]);
        _arrowR.Visible = _interactive && _index < Order.Length - 1 && Unlocked(Order[_index + 1]);

        // station + full-body art (left)
        var desk = V52.Tex($"staff/{key}_desk.png");
        if (desk != null) _scene.AddChild(UiKit.Place(new TextureRect { Texture = desk, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspect, MouseFilter = MouseFilterEnum.Ignore }, 250, 600, 760, 430));
        var body = V52.Character(key);
        if (body != null)
        {
            var art = new TextureRect { Texture = body, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore };
            _scene.AddChild(UiKit.Place(art, 80, 150, 560, 920));
        }
        else
        {
            var npc = new NpcView { Framed = true, Npc = key, ShowName = false };
            _scene.AddChild(UiKit.Place(npc, 120, 200, 460, 700));
        }

        // upgrade folder (right)
        var folderTex = V52.Tex("ui/folder.png");
        var folderR = new Rect2(1000, 300, 860, 678);
        if (folderTex != null) _scene.AddChild(UiKit.Place(new TextureRect { Texture = folderTex, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = MouseFilterEnum.Stop }, folderR.Position.X, folderR.Position.Y, folderR.Size.X, folderR.Size.Y));
        else _scene.AddChild(UiKit.Place(new Panel { MouseFilter = MouseFilterEnum.Ignore }, folderR.Position.X, folderR.Position.Y, folderR.Size.X, folderR.Size.Y));
        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        col.AddThemeConstantOverride("separation", 10);
        UiKit.Place(col, folderR.Position.X + 60, folderR.Position.Y + 96, folderR.Size.X - 120, folderR.Size.Y - 120);
        _scene.AddChild(col);
        var ink = UiKit.PhoneInk;
        // name + level badge on one row
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 28);
        head.AddChild(UiKit.Label(G.T($"speaker.{key}"), 52, UiKit.Wine, bold: true));
        var badge = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        badge.AddThemeStyleboxOverride("panel", UiKit.Box(UiKit.Wine, 16, Colors.White, 3, 18));
        badge.AddChild(UiKit.Label(G.F("staff.level", lv, GameConfig.StaffMaxLevel), 40, Colors.White, bold: true));
        head.AddChild(badge);
        col.AddChild(head);
        col.AddChild(Wrap(G.T($"staff.role_{key}"), 26, UiKit.PhoneDim));
        // v8.5: one framed box per level (Lv1-Lv3). The current level has the highlight outline, the next and higher
        // levels a grey frame. Right after an upgrade the new level's box flashes once, then settles as current.
        bool tutorialHighlight = _highlight == key;
        for (int n = 1; n <= GameConfig.StaffMaxLevel; n++)
        {
            bool isCurrent = n == Math.Max(1, lv), reached = n <= lv;
            var box = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
            var style = isCurrent
                ? UiKit.Box(new Color(0.83f, 0.93f, 0.2f, tutorialHighlight ? 0.95f : 0.75f), 12, UiKit.Wine, 5, 14)
                : UiKit.Box(new Color(1, 1, 1, reached ? 0.35f : 0.18f), 12, reached ? UiKit.PhoneDim : UiKit.Locked, 3, 14);
            box.AddThemeStyleboxOverride("panel", style);
            var text = Wrap(G.F("staff.lv_row", n, Effect(id, n)), isCurrent ? 32 : 28, isCurrent ? ink : reached ? UiKit.PhoneDim : UiKit.Locked, bold: isCurrent);
            text.CustomMinimumSize = new Vector2(700, 0);
            box.AddChild(text);
            col.AddChild(box);
            if (_justUpgraded is { } j && j.id == id && j.level == n && !G.ReduceMotion)
            {
                box.Modulate = new Color(2.2f, 2.2f, 1.6f);
                box.CreateTween().TweenProperty(box, "modulate", Colors.White, GameConfig.UpgradeFlashSeconds);
            }
        }
        _justUpgraded = null;
        if (lv < GameConfig.StaffMaxLevel)
        {
            int cost = Economy.NextCost(Save, id);
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 30);
            var btn = UiKit.Button(G.T("staff.upgrade"), () => Upgrade(id), 36, new Vector2(360, 88));
            btn.Disabled = Save.Flesh < cost || !_interactive;
            row.AddChild(btn);
            DevUpgrade[id] = btn;
            var price = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
            price.AddChild(UiKit.Label(G.F("staff.cost", cost), 36, UiKit.Wine, bold: true));
            if (Save.Flesh < cost) price.AddChild(UiKit.Label(G.F("staff.short", cost - Save.Flesh), 28, UiKit.BadDark, bold: true));
            row.AddChild(price);
            col.AddChild(row);
        }
        else col.AddChild(UiKit.Label(G.T("staff.max"), 60, UiKit.GoodDark, HorizontalAlignment.Left, bold: true));
        if (_flash != null) col.AddChild(UiKit.Label(_flash, 34, UiKit.GoodDark, bold: true));
        BuildFrames();
    }

    /// <summary>Five polaroid frames top-right: Edgar, Maggie (colour when unlocked, greyscale when not), then "?".</summary>
    private void BuildFrames()
    {
        var polaroid = V52.Tex("ui/polaroid.png");
        const float w = FrameW, h = FrameH, gap = 14, y = 50;
        float x0 = 1890 - 5 * w - 4 * gap;
        for (int i = 0; i < 5; i++)
        {
            int slot = i;
            var r = new Rect2(x0 + i * (w + gap), y, w, h);
            bool staff = i < Order.Length;
            bool unlocked = staff && Unlocked(Order[i]);
            bool current = staff && i == _index;
            bool hover = false;
            var frame = new Painter { MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand, Animated = true };
            frame.Paint = q =>
            {
                var rr = new Rect2(Vector2.Zero, q.Size);
                bool hl = staff && _highlight == (Order[slot] == StaffId.Edgar ? "edgar" : "maggie");
                if (hl) q.DrawRect(rr.Grow(6), new Color(0.83f, 0.93f, 0.2f, 0.6f + 0.4f * Mathf.Sin(q.Time * 6)), false, 6);
                frame.Rotation = hover ? Mathf.Sin(q.Time * 18) * 0.05f : 0;   // hover = a small wiggle
                if (current) q.DrawRect(rr.Grow(3), UiKit.Accent, false, 4);
                if (polaroid != null) q.DrawTextureRect(polaroid, rr, false);
                else q.DrawRect(rr, new Color(0.85f, 0.85f, 0.85f));
                // v8.5: every frame's inside (unlocked, locked or "?") is the floor's ink green
                q.DrawRect(PhotoArea, UiKit.LoungeGreen);
                if (!staff) q.DrawString(G.Theme.GetFont("bold", "Fonts"), new Vector2(0, q.Size.Y * 0.6f), "?", HorizontalAlignment.Center, q.Size.X, 70, new Color(0.83f, 0.93f, 0.2f));
            };
            frame.MouseEntered += () => hover = true;
            frame.MouseExited += () => hover = false;
            frame.GuiInput += ev => { if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) { frame.AcceptEvent(); SelectPortrait(slot); } };
            UiKit.Place(frame, r.Position.X, r.Position.Y, r.Size.X, r.Size.Y);
            frame.PivotOffset = r.Size / 2;
            _frames.AddChild(frame);
            if (staff && Head(Order[i] == StaffId.Edgar ? "edgar" : "maggie", grey: !unlocked) is { } head)
            {
                var pic = new TextureRect { Texture = head, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = MouseFilterEnum.Ignore, ClipContents = true };
                frame.AddChild(UiKit.Place(pic, PhotoArea.Position.X, PhotoArea.Position.Y, PhotoArea.Size.X, PhotoArea.Size.Y));
            }
        }
    }

    const float FrameW = 140, FrameH = 164;
    /// <summary>The photo window inside a polaroid frame.</summary>
    static readonly Rect2 PhotoArea = new(FrameW * 0.12f, FrameH * 0.08f, FrameW * 0.76f, FrameH * 0.7f);

    private static Label Wrap(string text, int size, Color color, bool bold = false)
    {
        var l = UiKit.Wrapped(text, size, color);
        if (bold) l.AddThemeFontOverride("font", G.Theme.GetFont("bold", "Fonts"));
        l.CustomMinimumSize = new Vector2(720, 0);
        return l;
    }

    public static string Effect(StaffId id, int level) => id == StaffId.Edgar
        ? G.F("effect.edgar", GameConfig.EdgarBonus(level), Math.Max(GameConfig.StreakMin, 10 - GameConfig.EdgarBonus(level)))
        : G.T($"effect.maggie.{Math.Clamp(GameConfig.MaggieChargesFor(level), 1, 3)}");

    private void Upgrade(StaffId id)
    {
        if (!_interactive) return;
        var r = Economy.TryUpgrade(Save, id);   // checks the balance first
        if (r == UpgradeResult.Ok)
        {
            G.Persist();                         // save immediately
            G.Sfx.Play(SfxEvent.Upgrade);
            _justUpgraded = (id, Economy.Level(Save, id));
            _flash = G.T("staff.upgraded");
            GetTree().CreateTimer(1.6).Timeout += () => { _flash = null; if (IsInsideTree() && Visible) Build(); };
        }
        Build();
    }
}
