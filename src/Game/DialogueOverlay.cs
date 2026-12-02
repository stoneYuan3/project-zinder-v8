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
    static readonly HashSet<string> Portraits = new() { "morta", "zombella", "calla", "mortimer", "edgar", "maggie" };

    static readonly Vector2 BoxPos = new(250, 560);
    const float BoxK = 1.07f;
    static readonly Rect2 NoteRect = new(520, 40, 880, 678);

    private NpcView _npc = null!;
    private Painter _prop = null!;
    private DialogBoxView _box = null!;
    private Control _room = null!, _desk = null!;
    private Label _caption = null!;
    private Button _skip = null!;
    private ColorRect _dim = null!;

    private TaskCompletionSource<bool>? _advanceTcs;   // true = skip
    private ulong _shownAt;
    private string? _propId;

    /// <summary>Stage cues embedded in story lines ("doorbell", "stamp", "caption:key", ...).</summary>
    public Action<string>? OnCue;
    /// <summary>The line currently shown (dev harness / tests).</summary>
    public StoryLine? Current { get; private set; }
    public string? CurrentProp => _propId;
    public bool Active => _advanceTcs != null;
    /// <summary>Staff-room scenes already show the speaker full-size: no portrait and no office layers then.</summary>
    public bool HidePortraits { get; set; }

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
        _prop.Visible = false;
        _npc.Npc = "";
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

        _room.Visible = _desk.Visible = !HidePortraits;
        if (line.Prop != null) _propId = line.Prop;
        else if (Portraits.Contains(line.Speaker)) _propId = null;   // a character speaking without a prop takes the stage
        _prop.Visible = _propId != null;
        // the player's line: the character being spoken to stays, dimmed
        _npc.Modulate = line.Speaker == "player" ? new Color(0.45f, 0.45f, 0.5f) : Colors.White;
        if (Portraits.Contains(line.Speaker))
        {
            _npc.Mood = line.Mood ?? "neutral";
            _npc.Npc = line.Speaker;
        }
        _npc.Visible = _propId == null && !_caption.Visible && !HidePortraits;

        _box.Set(line.Speaker, line.Text(G.Lang), line.IsAction);
    }

    // ------------------------------------------------------------------ prop display frame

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
            case "reject_card":
            {
                var card = CardSpec.Custom(Levels.Get(1), 2, new[] { 0, 1, 2, 3, 4 }.Select(s => new ItemPlacement(s < 2 ? ItemKind.EyePupil : ItemKind.EyeEmpty, s, 0, false)));
                float k = Mathf.Min(r.Size.X / Art.CardSize.X, r.Size.Y / Art.CardSize.Y) * 0.9f;
                var pos = r.GetCenter() - Art.CardSize * k / 2;
                var xf = new Transform2D(0.08f, new Vector2(k, k), 0, pos);
                V52.DrawL1Face(ci, card.LookId, xf);
                foreach (var it in card.Items)
                {
                    var (c, rx, ry) = V52.Socket(card.LookId, it.Slot);
                    if (it.Kind == ItemKind.EyePupil) V52.DrawPupilEye(ci, c, rx, ry, xf);
                }
                return;
            }
            case "photo_back":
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

    public static Rect2 Fit(Texture2D? tex, Rect2 r)
    {
        if (tex == null) return r;
        var ts = tex.GetSize();
        float k = Mathf.Min(r.Size.X / ts.X, r.Size.Y / ts.Y);
        var sz = ts * k;
        return new Rect2(r.Position + (r.Size - sz) / 2, sz);
    }
}
