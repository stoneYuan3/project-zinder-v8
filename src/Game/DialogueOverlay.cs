using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>
/// Story dialogue (CDD V5.2 II.N). One line at a time; only the current speaker is shown (centred, full art), with
/// the name tab and the dialog box below. Player lines keep the previous character or prop on screen. A line with a
/// prop shows it in the prop display frame (the pinned note) instead of the portrait. Mouse click, the hand continue
/// arrow, Enter or Space advances; Skip ends the whole sequence. No gameplay timers run here. The input that advances
/// the last line is swallowed so it never leaks into gameplay.
/// </summary>
public partial class DialogueOverlay : Control
{
    static GameRoot G => GameRoot.I;
    static readonly HashSet<string> Portraits = new() { "morta", "zombella", "calla", "mortimer", "edgar", "maggie" };

    // dialog box art (assets/v52/ui/dialog_box.png, 1318 x 480) placed at BoxPos with scale BoxK
    static readonly Vector2 BoxPos = new(250, 560);
    const float BoxK = 1.07f;
    static Rect2 InBox(float x, float y, float w, float h) => new(BoxPos + new Vector2(x, y) * BoxK, new Vector2(w, h) * BoxK);
    static readonly Rect2 NoteRect = new(520, 40, 880, 678);

    private NpcView _npc = null!;
    private Painter _prop = null!, _box = null!, _hand = null!;
    private Label _name = null!, _text = null!, _caption = null!;
    private Button _skip = null!;
    private ColorRect _dim = null!;

    private TaskCompletionSource<bool>? _advanceTcs;   // true = skip
    private ulong _shownAt;
    private string? _propId;
    private bool _handHover;

    /// <summary>Stage cues embedded in story lines ("doorbell", "stamp", "caption:key", ...).</summary>
    public Action<string>? OnCue;
    /// <summary>The line currently shown (dev harness / tests).</summary>
    public StoryLine? Current { get; private set; }
    public string? CurrentProp => _propId;
    public bool Active => _advanceTcs != null;
    /// <summary>Staff-room scenes already show the speaker full-size behind the box: no centred portrait then.</summary>
    public bool HidePortraits { get; set; }

    public override void _Ready()
    {
        Size = new Vector2(1920, 1080);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        _dim = new ColorRect { Color = new Color(0, 0, 0, 0.3f), MouseFilter = MouseFilterEnum.Ignore };
        UiKit.Place(_dim, 0, 0, 1920, 1080);
        AddChild(_dim);

        _npc = new NpcView { Framed = false, ShowName = false };
        UiKit.Place(_npc, 560, 30, 800, 760);
        AddChild(_npc);
        _prop = new Painter { Paint = PaintProp, Animated = true, Visible = false };
        UiKit.Place(_prop, 0, 0, 1920, 1080);
        AddChild(_prop);

        var boxTex = V52.Tex("ui/dialog_box.png");
        _box = new Painter
        {
            Paint = p =>
            {
                if (boxTex != null) p.DrawTextureRect(boxTex, new Rect2(BoxPos, boxTex.GetSize() * BoxK), false);
                else Art.Fill(p, Art.RoundRect(160, 800, 1760, 1050, 24), new Color(UiKit.Panel, 0.97f), UiKit.Frame, 3);
            },
        };
        UiKit.Place(_box, 0, 0, 1920, 1080);
        AddChild(_box);

        var nameR = InBox(262, 80, 320, 100);
        _name = UiKit.Label("", 38, Colors.White, HorizontalAlignment.Center, bold: true);
        _name.AddThemeConstantOverride("outline_size", 8);
        _name.AddThemeColorOverride("font_outline_color", new Color(0.1f, 0.04f, 0.1f));
        UiKit.Place(_name, nameR.Position.X, nameR.Position.Y, nameR.Size.X, nameR.Size.Y);
        AddChild(_name);
        var textR = InBox(270, 205, 960, 185);
        _text = UiKit.Wrapped("", 36, UiKit.Ink);
        _text.VerticalAlignment = VerticalAlignment.Top;
        UiKit.Place(_text, textR.Position.X, textR.Position.Y, textR.Size.X, textR.Size.Y);
        AddChild(_text);

        // the hand continue arrow (CDD III.C1 / fig. 8): visible when the line can advance; glows on hover
        var handTex = V52.Tex("ui/hand.png");
        _hand = new Painter
        {
            Paint = p =>
            {
                float bob = Mathf.Sin(p.Time * 5) * 6;
                var r = new Rect2(new Vector2(bob, 0), p.Size);
                if (_handHover) p.DrawRect(new Rect2(Vector2.Zero, p.Size).Grow(4), new Color(0.83f, 0.93f, 0.2f, 0.45f), false, 4);
                if (handTex != null) Art.DrawFit(p, handTex, r, _handHover ? new Color(1.25f, 1.25f, 1.1f) : Colors.White);
                else p.DrawString(G.Theme.GetFont("bold", "Fonts"), new Vector2(0, p.Size.Y * 0.75f), "▶", HorizontalAlignment.Center, p.Size.X, 40, UiKit.Accent);
            },
            Animated = true, MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        var handR = InBox(1040, 365, 150, 60);
        UiKit.Place(_hand, handR.Position.X, handR.Position.Y, handR.Size.X, handR.Size.Y);
        _hand.MouseEntered += () => _handHover = true;
        _hand.MouseExited += () => _handHover = false;
        _hand.GuiInput += ev => { if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) TryAdvance(); };
        AddChild(_hand);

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

        if (line.Prop != null) _propId = line.Prop;
        else if (Portraits.Contains(line.Speaker)) _propId = null;   // a character speaking without a prop takes the stage
        _prop.Visible = _propId != null;
        if (Portraits.Contains(line.Speaker))
        {
            _npc.Mood = line.Mood ?? "neutral";
            _npc.Npc = line.Speaker;
        }
        _npc.Visible = _propId == null && !_caption.Visible && !HidePortraits;

        string name = line.IsAction ? "" : G.T("speaker." + line.Speaker);
        _name.Text = name;
        _name.Visible = name != "";
        _text.Text = line.IsAction ? line.Text(G.Lang) : line.Text(G.Lang);
        _text.AddThemeColorOverride("font_color", line.IsAction ? UiKit.InkDim : UiKit.Ink);
        _text.HorizontalAlignment = line.IsAction ? HorizontalAlignment.Center : HorizontalAlignment.Left;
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
