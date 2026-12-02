using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>
/// Story dialogue (CDD V5.2 II.N). One line at a time; only the current speaker is shown, half-body behind the front
/// desk (room layer, character, desk layer), with the name tab and the dialog box below. A player line keeps the
/// previous character on screen, dimmed, and tints the name tab. A line with a prop shows it in the prop display frame
/// instead of the portrait. Mouse click, the hand arrow, Enter or Space advances; Skip ends the sequence. The input
/// that advances the last line is swallowed so it never leaks into gameplay.
/// </summary>
public partial class DialogueOverlay : Control
{
    static GameRoot G => GameRoot.I;
    static readonly HashSet<string> Portraits = new() { "morta", "zombella", "calla", "mortimer", "edgar", "maggie", "s1", "s2", "s3" };

    static readonly Vector2 BoxPos = new(250, 560);
    const float BoxK = 1.07f;
    static readonly Rect2 NoteBase = new(520, 40, 880, 678);
    /// <summary>The prop frame, scaled about its centre by <see cref="GameConfig.PropFrameScale"/> (v8.4: 85 %).</summary>
    static Rect2 NoteRect
    {
        get
        {
            float k = GameConfig.PropFrameScale;
            return new Rect2(NoteBase.GetCenter() - NoteBase.Size * k / 2, NoteBase.Size * k);
        }
    }
    /// <summary>Where a request folder lies open on the desk (no prop frame, v8.4).</summary>
    static readonly Rect2 DeskFolderOpen = new(520, 440, 880, 620);
    /// <summary>v8.5: the closed stack of 4 folders lies in the middle of the desk (it is also the intro's click target).</summary>
    public static readonly Rect2 FolderStack = new(830, 596, 260, 206);
    static readonly Vector2 FolderSize = new(220, 174);
    const float StackWobbleSeconds = 0.45f, NudgeSeconds = 0.5f;

    private NpcView _npc = null!;
    private Painter _prop = null!, _deskProps = null!;
    private string? _deskFolder;
    private DialogBoxView _box = null!;
    private Control _room = null!, _desk = null!;
    private Label _caption = null!;
    private Button _skip = null!;
    private ColorRect _dim = null!;

    private TaskCompletionSource<bool>? _advanceTcs;   // true = skip
    private ulong _shownAt;
    private string? _propId;
    private Control _stackHit = null!;
    private TaskCompletionSource<bool>? _stackTcs;
    private float _wobbleAt = -10, _nudgeAt = -10;

    /// <summary>Stage cues embedded in story lines ("doorbell", "stamp", "caption:key", ...).</summary>
    public Action<string>? OnCue;
    /// <summary>The line currently shown (dev harness / tests).</summary>
    public StoryLine? Current { get; private set; }
    public string? CurrentProp => _propId;
    public bool Active => _advanceTcs != null;
    /// <summary>Staff-room scenes (v8.4): the staff-room background shows through (no office layers); the current
    /// speaker's portrait still shows above the box.</summary>
    public bool StaffScene { get; set; }
    public string? DeskFolder => _deskFolder;

    /// <summary>The front-desk layers (room behind, desk in front of the character), shared with story interactions.</summary>
    public static Control OfficeRoom() => UiKit.Place(new TextureRect
    {
        Texture = V52.Tex("bg/office_room.png") ?? V52.Tex("bg/office.png"), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = MouseFilterEnum.Ignore,
    }, 0, 0, 1920, 1080);

    public static Control OfficeDesk() => UiKit.Place(new TextureRect
    {
        Texture = V52.Tex("bg/office_desk.png"), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = MouseFilterEnum.Ignore,
    }, 0, 675, 1920, 405);

    /// <summary>Character rect: large and bottom-anchored so the desk (from y 675) hides the lower body.</summary>
    public static readonly Rect2 HalfBody = new(510, 30, 900, 1150);

    public override void _Ready()
    {
        Size = new Vector2(1920, 1080);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        _room = OfficeRoom();
        AddChild(_room);
        _dim = new ColorRect { Color = new Color(0, 0, 0, 0.15f), MouseFilter = MouseFilterEnum.Ignore };
        UiKit.Place(_dim, 0, 0, 1920, 1080);
        AddChild(_dim);

        _npc = new NpcView { Framed = false, ShowName = false };
        UiKit.Place(_npc, HalfBody.Position.X, HalfBody.Position.Y, HalfBody.Size.X, HalfBody.Size.Y);
        AddChild(_npc);
        _desk = OfficeDesk();
        AddChild(_desk);
        _deskProps = new Painter { Paint = PaintDeskProps, Animated = true };
        UiKit.Place(_deskProps, 0, 0, 1920, 1080);
        AddChild(_deskProps);
        // the intro's click target: fixed rect (the art wobbles, the hit area doesn't); one wobble per mouse entry
        _stackHit = new Control { MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand, Visible = false };
        UiKit.Place(_stackHit, FolderStack.Position.X, FolderStack.Position.Y, FolderStack.Size.X, FolderStack.Size.Y);
        _stackHit.MouseEntered += () => _wobbleAt = _deskProps.Time;
        _stackHit.GuiInput += ev =>
        {
            if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) _stackTcs?.TrySetResult(true);
        };
        AddChild(_stackHit);
        _prop = new Painter { Paint = PaintProp, Animated = true, Visible = false };
        UiKit.Place(_prop, 0, 0, 1920, 1080);
        AddChild(_prop);

        _box = new DialogBoxView(BoxK) { OnAdvanceClick = TryAdvance };
        _box.Position = BoxPos;
        AddChild(_box);

        _caption = UiKit.Label("", 72, UiKit.Ink, HorizontalAlignment.Center, bold: true);
        UiKit.Place(_caption, 0, 300, 1920, 200);
        _caption.Visible = false;
        AddChild(_caption);

        _skip = UiKit.Button("", () => _advanceTcs?.TrySetResult(true), 28, new Vector2(220, 74));
        UiKit.Place(_skip, 1670, 20, 220, 74);
        AddChild(_skip);
    }
    public override void _GuiInput(InputEvent ev)
    {
        if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) TryAdvance();
    }

    public override void _Input(InputEvent ev)
    {
        if (!Visible || Modals.AnyOpen) return;
        if (ev is InputEventKey { Echo: false } k && (k.Keycode is Key.Enter or Key.KpEnter or Key.Space))
        {
            GetViewport()?.SetInputAsHandled();   // never leaks into gameplay (press or release)
            if (k.Pressed) TryAdvance();
        }
        else if (ev is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && _skip.Visible)
        {
            GetViewport()?.SetInputAsHandled();
            _advanceTcs?.TrySetResult(true);
        }
    }

    private void TryAdvance()
    {
        if (_advanceTcs == null) return;
        if (Time.GetTicksMsec() - _shownAt < 150) return;   // swallow the input that opened the line
        G.Sfx.Play(SfxEvent.DialogueAdvance);
        _advanceTcs.TrySetResult(false);
    }

    /// <summary>Plays a story sequence. Returns true if the player skipped it. Cues still fire on skip
    /// (the result of skipping equals completing, CDD II.N).</summary>
    public async Task<bool> Play(string seqId, bool allowSkip = true)
    {
        var lines = G.Story.Get(seqId);
        Visible = true;
        _skip.Visible = allowSkip;
        _skip.Text = G.T("dialog.skip");
        var firstNpc = lines.FirstOrDefault(l => Portraits.Contains(l.Speaker))?.Speaker;
        if (firstNpc != null && _propId == null) _npc.Npc = firstNpc;
        bool skipped = false;
        int i = 0;
        for (; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.Cue != null) OnCue?.Invoke(line.Cue);
            Show(line);
            _advanceTcs = new TaskCompletionSource<bool>();
            if (await _advanceTcs.Task) { skipped = true; break; }
        }
        for (i++; skipped && i < lines.Count; i++)
            if (lines[i].Cue != null) OnCue?.Invoke(lines[i].Cue!);
        _advanceTcs = null;
        Current = null;
        _caption.Visible = false;
        Visible = false;
        return skipped;
    }

    /// <summary>Clears the prop frame and portrait between scenes.</summary>
    public void ResetStage()
    {
        _propId = null;
        _deskFolder = null;
        _prop.Visible = false;
        _npc.Npc = "";
    }

    /// <summary>v8.5 prologue: the front desk with only the folder stack, no character and no dialog box, until the
    /// player clicks the stack (it wobbles once each time the cursor enters it).</summary>
    public async Task WaitForFolderStack()
    {
        Visible = true;
        _room.Visible = _desk.Visible = _deskProps.Visible = true;
        _prop.Visible = _caption.Visible = _box.Visible = _skip.Visible = false;
        _npc.Visible = false;
        _dim.Color = new Color(0, 0, 0, 0.15f);
        _stackHit.Visible = true;
        _stackTcs = new TaskCompletionSource<bool>();
        await _stackTcs.Task;
        _stackTcs = null;
        _stackHit.Visible = false;
        G.Sfx.Play(SfxEvent.Button);
    }

    public bool WaitingForFolderStack => _stackTcs != null;
    public void DevClickFolderStack() => _stackTcs?.TrySetResult(true);

    /// <summary>INTRO10: the 4th (wine) folder in the stack moves a little.</summary>
    public void NudgeFourthFolder() => _nudgeAt = _deskProps.Time;

    /// <summary>A silent beat: the character on screen with no dialog box (e.g. Morta after INTRO10).</summary>
    public async Task Beat(string npc, string mood, double seconds)
    {
        Visible = true;
        _room.Visible = _desk.Visible = _deskProps.Visible = !StaffScene;
        _prop.Visible = false;
        _caption.Visible = false;
        _box.Visible = false;
        _skip.Visible = false;
        _npc.Mood = mood;
        _npc.Npc = npc;
        _npc.Modulate = Colors.White;
        _npc.Visible = true;
        await UiKit.Wait(this, seconds);
        _box.Visible = true;
        Visible = false;
    }

    private void Show(StoryLine line)
    {
        Current = line;
        _shownAt = Time.GetTicksMsec();
        // caption cards ("A few nights later") take the whole screen
        if (line.Cue is { } cue && cue.StartsWith("caption:"))
        {
            _caption.Text = G.T(cue["caption:".Length..]);
            _caption.Visible = true;
            _dim.Color = new Color(0, 0, 0, 0.92f);
        }
        else
        {
            _caption.Visible = false;
            _dim.Color = new Color(0, 0, 0, 0.3f);
        }

        _room.Visible = _desk.Visible = _deskProps.Visible = !StaffScene;
        // request folders open on the desk itself (no prop frame); the box steps aside for that line
        _deskFolder = line.Prop is { } fp && fp.StartsWith("folder") ? fp : null;
        _box.Visible = _deskFolder == null;
        if (line.Prop != null && _deskFolder == null) _propId = line.Prop;
        else if (Portraits.Contains(line.Speaker)) _propId = null;   // a character speaking without a prop takes the stage
        _prop.Visible = _propId != null;
        // the player's line: the character being spoken to stays, dimmed
        _npc.Modulate = line.Speaker == "player" ? new Color(0.45f, 0.45f, 0.5f) : Colors.White;
        if (Portraits.Contains(line.Speaker))
        {
            _npc.Mood = line.Mood ?? "neutral";
            _npc.Npc = line.Speaker;
        }
        _npc.Visible = _propId == null && !_caption.Visible;

        _box.Set(line.Speaker, line.Text(G.Lang), line.IsAction);
    }

    // ------------------------------------------------------------------ desk folders and prop display frame

    /// <summary>The four folders on the desk (3 requests + Morta's), and an opened / stamped one when a line shows it.</summary>
    private void PaintDeskProps(Painter p)
    {
        if (_deskFolder != null)
        {
            p.DrawRect(new Rect2(0, 0, 1920, 1080), new Color(0, 0, 0, 0.25f));
            PropView.Draw(p, _deskFolder, DeskFolderOpen);
            var caption = Current?.Text(G.Lang) ?? "";
            p.DrawString(G.Theme.GetFont("bold", "Fonts"), new Vector2(0, 1050), caption, HorizontalAlignment.Center, 1920, 34, UiKit.Ink);
            return;
        }
        // v8.5: the closed stack in the middle of the desk, the wine 4th folder at the back peeking out. Hover = the
        // whole stack sways left-right once; INTRO10 = only the 4th folder jiggles. Reduced motion skips both.
        float Decay(float at, float len, out float u) { u = (p.Time - at) / len; return u is >= 0 and < 1 && !G.ReduceMotion ? 1 - u : 0; }
        float sway = StackSway(p.Time - _wobbleAt);
        float nudgeK = Decay(_nudgeAt, NudgeSeconds, out float nu);
        var nudge = new Vector2(Mathf.Sin(nu * Mathf.Pi * 4) * 9, -Mathf.Abs(Mathf.Sin(nu * Mathf.Pi * 2)) * 8) * nudgeK;
        DrawFolderStack(p, FolderStack, sway, nudge);
    }

    /// <summary>
    /// The closed stack of 4 request folders (3× folder.png, Morta's wine folder at the back peeking up-right), scaled
    /// to <paramref name="area"/> (the intro's 260×206 stack = scale 1). <paramref name="sway"/> rotates the whole stack
    /// about its bottom centre; <paramref name="fourthOffset"/> moves only the wine folder (intro scale px). Shared by
    /// the intro and the front desk.
    /// </summary>
    /// <summary>The one-shot hover sway (radians), <paramref name="since"/> seconds after the cursor entered.</summary>
    public static float StackSway(float since)
    {
        float u = since / StackWobbleSeconds;
        return u is >= 0 and < 1 && !G.ReduceMotion ? (1 - u) * Mathf.Sin(u * Mathf.Pi * 3) * 0.07f : 0;
    }

    public static void DrawFolderStack(CanvasItem p, Rect2 area, float sway, Vector2 fourthOffset = default)
    {
        var folder = V52.Tex("ui/folder.png");
        var special = V52.Tex("ui/folder_special.png");
        float k = area.Size.X / FolderStack.Size.X;
        var size = FolderSize * k;
        var pivot = new Vector2(area.GetCenter().X, area.End.Y);
        p.DrawSetTransform(pivot, sway, Vector2.One);
        for (int i = 3; i >= 0; i--)
        {
            var tex = i == 3 ? special : folder;
            var pos = new Vector2(area.Position.X + (8 + i * 8) * k, area.End.Y - size.Y - i * 10 * k) - pivot;
            if (i == 3) pos += fourthOffset * k;
            var r = new Rect2(pos, size);
            if (tex != null) p.DrawTextureRect(tex, r, false);
            else Art.DrawFolder(p, r);
        }
        p.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    private void PaintProp(Painter p)
    {
        if (_propId == null) return;
        var note = V52.Tex("ui/note.png");
        if (note != null) p.DrawTextureRect(note, NoteRect, false);
        else Art.Fill(p, Art.RoundRect(NoteRect.Position.X, NoteRect.Position.Y, NoteRect.End.X, NoteRect.End.Y, 20), new Color(0.76f, 0.8f, 0.74f), Colors.Black, 4);
        var inner = new Rect2(NoteRect.Position + new Vector2(90, 80), NoteRect.Size - new Vector2(170, 140));
        PropView.Draw(p, _propId, inner);
    }

    public void DevAdvance() => _advanceTcs?.TrySetResult(false);
    public void DevSkip() => _advanceTcs?.TrySetResult(true);
}

/// <summary>Draws a story prop by id into a rect: delivered art where it exists, otherwise a labelled paper
/// placeholder (CDD III.D lists the missing props). Request folders render their label and stamp in the UI.</summary>
public static class PropView
{
    static GameRoot G => GameRoot.I;

    public static void Draw(CanvasItem ci, string id, Rect2 r)
    {
        var bold = G.Theme.GetFont("bold", "Fonts");
        string[] parts = id.Split(':');
        string kind = parts[0];
        int level = parts.Length > 1 && int.TryParse(parts[1], out var n) ? n : 0;
        switch (kind)
        {
            case "folder_open":
            case "folder_stamped":
            {
                var tex = V52.Tex("ui/folder.png");
                var fr = Fit(tex, r.Grow(-10));
                if (tex != null) ci.DrawTextureRect(tex, fr, false);
                else Art.DrawFolder(ci, fr);
                var def = Levels.Get(Math.Clamp(level, 1, Levels.Count));
                ci.DrawString(bold, fr.Position + new Vector2(0, fr.Size.Y * 0.38f), G.T($"speaker.{def.ClientId}"), HorizontalAlignment.Center, fr.Size.X, 44, UiKit.PhoneInk);
                ci.DrawString(bold, fr.Position + new Vector2(0, fr.Size.Y * 0.55f), G.T($"request.l{level}"), HorizontalAlignment.Center, fr.Size.X, 48, UiKit.Wine);
                if (kind == "folder_stamped")
                {
                    ci.DrawSetTransformMatrix(new Transform2D(-0.25f, fr.GetCenter() + new Vector2(0, fr.Size.Y * 0.2f)));
                    string s = G.T("stamp.matched");
                    float w = bold.GetStringSize(s, HorizontalAlignment.Left, -1, 64).X + 50;
                    var red = new Color(0.82f, 0.08f, 0.15f, 0.9f);
                    ci.DrawRect(new Rect2(-w / 2, -50, w, 100), red, false, 8);
                    ci.DrawString(bold, new Vector2(-w / 2 + 25, 22), s, HorizontalAlignment.Left, -1, 64, red);
                    ci.DrawSetTransformMatrix(Transform2D.Identity);
                }
                return;
            }
            case "invitation" or "notice" or "photo_back" when V52.Prop(kind) is { } paperArt:
            {
                // v8.5: the art carries no words; the text is laid over its blank areas, shrunk to fit (zh and en)
                var fr = Fit(paperArt, r);
                ci.DrawTextureRect(paperArt, fr, false);
                Rect2 In(float x, float y, float w, float h) => new(fr.Position + new Vector2(x, y) * fr.Size, new Vector2(w, h) * fr.Size);
                var ink = new Color(0.22f, 0.1f, 0.14f);
                switch (kind)
                {
                    case "invitation":
                        FitText(ci, bold, G.T("prop.invitation_text"), In(0.12f, 0.17f, 0.36f, 0.14f), 44, new Color(0.5f, 0.1f, 0.25f), paper: new Color(0.93f, 0.86f, 0.74f, 0.9f));
                        break;
                    case "notice":
                        FitText(ci, bold, G.T("prop.notice"), In(0.57f, 0.33f, 0.34f, 0.30f), 34, ink);
                        FitText(ci, bold, G.T("prop.notice_body"), In(0.09f, 0.665f, 0.82f, 0.2f), 30, ink);
                        break;
                    default:
                        FitText(ci, bold, G.Story.Line("END02A")?.Text(G.Lang) ?? G.T("prop.photo_back"), In(0.1f, 0.24f, 0.62f, 0.48f), 40, new Color(0.45f, 0.1f, 0.28f));
                        break;
                }
                return;
            }
            case "postcard_back":
            case "mortimer_postcard":
            {
                var paper = new Color(0.93f, 0.88f, 0.78f);
                var pr = r.Grow(-20);
                Art.Fill(ci, Art.RoundRect(pr.Position.X, pr.Position.Y, pr.End.X, pr.End.Y, 14), paper, new Color(0.3f, 0.2f, 0.2f), 4);
                if (kind == "postcard_back") ci.DrawLine(new Vector2(pr.GetCenter().X + 120, pr.Position.Y + 40), new Vector2(pr.GetCenter().X + 120, pr.End.Y - 40), new Color(0.4f, 0.3f, 0.3f), 3);
                ci.DrawString(bold, pr.Position + new Vector2(0, 70), G.T($"prop.{kind}"), HorizontalAlignment.Center, pr.Size.X, 34, new Color(0.45f, 0.15f, 0.2f));
                return;
            }
            case "sign":
            {
                var sr = new Rect2(r.Position.X + 20, r.GetCenter().Y - 100, r.Size.X - 40, 200);
                Art.DrawSign(ci, sr, true);
                string text = G.T("sign.permanent");
                int fs = 64;
                while (fs > 24 && bold.GetStringSize(text, HorizontalAlignment.Left, -1, fs).X > sr.Size.X - 40) fs -= 4;
                ci.DrawString(bold, new Vector2(sr.Position.X, sr.GetCenter().Y + fs * 0.35f), text, HorizontalAlignment.Center, sr.Size.X, fs, UiKit.Gold);
                return;
            }
        }
        var art = V52.Prop(kind == "folder4_open" ? "folder4" : kind);
        if (art != null)
        {
            ci.DrawTextureRect(art, Fit(art, r), false);
            return;
        }
        // placeholder paper with the prop's name
        var ph = r.Grow(-40);
        Art.Fill(ci, Art.RoundRect(ph.Position.X, ph.Position.Y, ph.End.X, ph.End.Y, 18), new Color(0.95f, 0.92f, 0.84f), new Color(0.35f, 0.25f, 0.3f), 4);
        ci.DrawString(bold, ph.Position + new Vector2(0, ph.Size.Y / 2 + 16), G.T($"prop.{kind}"), HorizontalAlignment.Center, ph.Size.X, 44, UiKit.PhoneInk);
        ci.DrawString(bold, ph.Position + new Vector2(0, ph.Size.Y - 24), G.T("art.placeholder"), HorizontalAlignment.Center, ph.Size.X, 20, UiKit.PhoneDim);
    }

    /// <summary>Wrapped, centred text that always stays inside <paramref name="box"/>: the font shrinks until it
    /// fits. Optional paper backing so text over drawn scribbles stays legible.</summary>
    public static void FitText(CanvasItem ci, Font font, string text, Rect2 box, int maxSize, Color color, Color? paper = null)
    {
        int size = maxSize;
        Vector2 sz;
        while (true)
        {
            sz = font.GetMultilineStringSize(text, HorizontalAlignment.Center, box.Size.X, size);
            if ((sz.Y <= box.Size.Y && sz.X <= box.Size.X) || size <= 12) break;
            size -= 2;
        }
        float top = box.Position.Y + (box.Size.Y - sz.Y) / 2;
        if (paper is { } bg)
            Art.Fill(ci, Art.RoundRect(box.Position.X, top - 6, box.End.X, top + sz.Y + 6, 10), bg);
        ci.DrawMultilineString(font, new Vector2(box.Position.X, top + font.GetAscent(size)), text, HorizontalAlignment.Center, box.Size.X, size, -1, color);
    }

    public static Rect2 Fit(Texture2D? tex, Rect2 r)
    {
        if (tex == null) return r;
        var ts = tex.GetSize();
        float k = Mathf.Min(r.Size.X / ts.X, r.Size.Y / ts.Y);
        var sz = ts * k;
        return new Rect2(r.Position + (r.Size - sz) / 2, sz);
    }
}
