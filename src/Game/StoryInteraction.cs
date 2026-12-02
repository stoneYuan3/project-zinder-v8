using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>
/// Small story interactions between dialogue lines (CDD V5.2 II.N): untimed, cannot fail, no Flesh, skippable; the
/// mouse works here and anything clickable glows on hover. Three shapes cover every interaction:
/// - click N times: "door" (pull the veil through the door gap, 3), "handkerchief" (3 wipes), "nail" (3 hammer blows)
/// - drag to a target with spring-back on a wrong drop: "xylophone" (mallet, then 4 notes), "nameplate" (onto the lid)
/// - click to flip / play: "photo", "postcard" (flip to the back), "tape" (plays the duet)
/// </summary>
public partial class StoryInteraction : Control
{
    static GameRoot G => GameRoot.I;

    private string _kind = "";
    private TaskCompletionSource<bool>? _tcs;   // true = skipped
    private Painter _art = null!;
    private NpcView _client = null!;
    private Label _hint = null!;
    private Button _skip = null!;

    // state (base 1920x1080 coordinates)
    private Vector2 _propPos, _propHome, _grabOffset;
    private Rect2 _target, _clickRect;
    private bool _dragging, _done, _hover, _flipped;
    private int _clicks, _clicksNeeded, _lit = -1;
    private float _clickAt = -10, _now;
    private Tween? _tween;

    public bool Running => _tcs != null;
    public string Kind => _kind;
    /// <summary>Dev hooks: where to grab / click and where to drop.</summary>
    public Vector2 DevGrabPoint => IsDrag ? _propPos : _clickRect.GetCenter();
    public Rect2 DevTarget => _target;
    public bool IsDrag => _kind is "xylophone" or "nameplate";

    static readonly Rect2 ClientCentre = DialogueOverlay.HalfBody;
    static readonly Rect2 ClientLeft = new(40, 30, 840, 1150);
    static readonly Vector2 FaceCentre = new(840, 360);
    static readonly Rect2 Lid = new(1240, 90, 520, 780);
    static readonly Rect2 NoteBase = new(520, 60, 880, 678);
    /// <summary>The prop frame at <see cref="GameConfig.PropFrameScale"/> (85 %), same as in dialogue.</summary>
    static Rect2 NoteRect => new(NoteBase.GetCenter() - NoteBase.Size * GameConfig.PropFrameScale / 2, NoteBase.Size * GameConfig.PropFrameScale);
    /// <summary>Morta's Ghoulywood postcard: large in the middle, no frame (v8.4).</summary>
    static readonly Rect2 PostcardRect = new(240, 110, 1440, 810);
    private Label _cardText = null!;

    public override void _Ready()
    {
        Size = new Vector2(1920, 1080);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        AddChild(DialogueOverlay.OfficeRoom());
        AddChild(UiKit.Place(new ColorRect { Color = new Color(0, 0, 0, 0.12f), MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 1080));
        _client = new NpcView { Framed = false, ShowName = false };
        UiKit.Place(_client, ClientCentre.Position.X, ClientCentre.Position.Y, ClientCentre.Size.X, ClientCentre.Size.Y);
        AddChild(_client);
        AddChild(DialogueOverlay.OfficeDesk());   // the desk hides the client's lower body
        _art = new Painter { Paint = Paint, Animated = true };
        UiKit.Place(_art, 0, 0, 1920, 1080);
        AddChild(_art);
        _hint = UiKit.Wrapped("", 38, Colors.White, HorizontalAlignment.Center);
        _hint.AddThemeFontOverride("font", G.Theme.GetFont("bold", "Fonts"));
        _hint.AddThemeConstantOverride("outline_size", 10);
        _hint.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.04f, 0.1f));
        UiKit.Place(_hint, 160, 970, 1600, 80);
        AddChild(_hint);
        _cardText = UiKit.Wrapped("", 34, new Color(0.42f, 0.1f, 0.16f));
        _cardText.AddThemeFontOverride("font", G.Theme.GetFont("bold", "Fonts"));
        _cardText.VerticalAlignment = VerticalAlignment.Center;
        _cardText.ClipText = true;
        UiKit.Place(_cardText, PostcardRect.Position.X + 70, PostcardRect.Position.Y + 60, PostcardRect.Size.X * 0.66f - 120, PostcardRect.Size.Y - 120);
        _cardText.Visible = false;
        AddChild(_cardText);
        _skip = UiKit.Button("", () => _tcs?.TrySetResult(true), 28, new Vector2(220, 74));
        UiKit.Place(_skip, 1670, 20, 220, 74);
        AddChild(_skip);
    }

    public override void _Process(double delta) => _now += (float)delta;

    /// <summary>Runs one interaction; returns true if it was skipped (the outcome is the same either way).</summary>
    public async Task<bool> Run(string kind, string clientId = "")
    {
        _kind = kind;
        _done = _dragging = _flipped = false;
        _clicks = 0;
        _lit = -1;
        _hankies.Clear();
        _cardText.Visible = false;
        _client.Npc = kind is "door" or "photo" or "tape" or "postcard" ? "" : clientId;
        _client.Mood = kind == "handkerchief" ? "cry" : "neutral";
        var cr = kind is "nameplate" or "nail" ? ClientLeft : ClientCentre;
        _client.Position = cr.Position;
        _client.Size = cr.Size;
        _skip.Text = G.T("dialog.skip");
        _hint.Text = G.T($"interact.{kind}");
        switch (kind)
        {
            case "door":
                _clicksNeeded = 3;
                _clickRect = new Rect2(880, 260, 160, 520);       // the gap between the double doors
                break;
            case "handkerchief":
                _clicksNeeded = 3;
                _clickRect = new Rect2(1180, 800, 320, 200);   // on the desk, right of Zombella
                break;
            case "nail":
                _clicksNeeded = 3;
                _clickRect = new Rect2(1440, 470, 120, 150);
                _target = new Rect2(1380, 300, 230, 66);
                break;
            case "xylophone":
                _propHome = _propPos = new Vector2(560, 830);     // mallet head, left of the xylophone
                _target = new Rect2(760, 760, 500, 300);
                break;
            case "nameplate":
                _propHome = _propPos = new Vector2(960, 930);     // brass plate on the desk
                _target = new Rect2(1380, 300, 230, 66);          // its slot on the standing lid
                break;
            case "postcard":                                    // click flips; continue puts it away
                _clicksNeeded = 2;
                _clickRect = PostcardRect;
                break;
            default:                                            // photo / tape: click the prop
                _clicksNeeded = 1;
                _clickRect = NoteRect;
                break;
        }
        Visible = true;
        _tcs = new TaskCompletionSource<bool>();
        bool skipped = await _tcs.Task;
        _tcs = null;
        _tween?.Kill();
        Visible = false;
        return skipped;
    }

    public override void _Input(InputEvent ev)
    {
        if (!Visible || _tcs == null) return;
        if (ev is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            GetViewport()?.SetInputAsHandled();
            _tcs.TrySetResult(true);
        }
        // the postcard can also be flipped / put away with Enter or Space
        else if (_kind == "postcard" && !_done && ev is InputEventKey { Pressed: true, Echo: false } k && k.Keycode is Key.Enter or Key.KpEnter or Key.Space)
        {
            GetViewport()?.SetInputAsHandled();
            Click();
        }
    }

    public override void _GuiInput(InputEvent ev)
    {
        if (_done || _tcs == null) return;
        var pos = ev is InputEventMouse m ? m.Position : Vector2.Zero;
        if (ev is InputEventMouseMotion)
        {
            _hover = Grabbable(pos);
            MouseDefaultCursorShape = _hover ? CursorShape.PointingHand : CursorShape.Arrow;
            if (_dragging) _propPos = pos - _grabOffset;
        }
        else if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left } mb)
        {
            if (mb.Pressed && Grabbable(pos))
            {
                if (!IsDrag) { Click(); return; }
                G.Sfx.Play(SfxEvent.Interaction);
                _tween?.Kill();   // grabbing a returning prop stops its tween
                _dragging = true;
                _grabOffset = pos - _propPos;
            }
            else if (!mb.Pressed && _dragging)
            {
                _dragging = false;
                if (_target.Grow(40).HasPoint(_propPos)) _ = Complete();
                else
                {
                    _tween = CreateTween();
                    _tween.TweenMethod(Callable.From<Vector2>(v => _propPos = v), _propPos, _propHome, 0.3).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                }
            }
        }
    }

    private bool Grabbable(Vector2 p) => _kind switch
    {
        "xylophone" => p.DistanceTo(_propPos) < 50 || new Rect2(_propPos + new Vector2(-16, 0), new Vector2(32, 180)).HasPoint(p),
        "nameplate" => new Rect2(_propPos - new Vector2(120, 40), new Vector2(240, 80)).HasPoint(p),
        _ => _clickRect.HasPoint(p),
    };

    // handkerchiefs in flight: start time of each throw
    private readonly List<float> _hankies = new();

    private void Click()
    {
        _clicks++;
        _clickAt = _now;
        if (_kind == "handkerchief") _hankies.Add(_now);
        G.Sfx.Play(_kind switch { "handkerchief" => SfxEvent.Wipe, "nail" => SfxEvent.Hammer, "tape" => SfxEvent.Duet, _ => SfxEvent.Interaction });
        if (_kind is "photo" or "postcard") _flipped = true;
        if (_kind == "postcard")
        {
            // END15 laid out by the UI inside the blank back (no dialog box)
            _cardText.Text = _clicks == 1 ? G.Story.Line("END15")?.Text(G.Lang) ?? "" : "";
            _cardText.Visible = _clicks == 1;
            // v8.5: shrink until the whole note fits on the card (never cut off, zh or en)
            var font = _cardText.GetThemeFont("font");
            int size = 34;
            while (size > 18 && font.GetMultilineStringSize(_cardText.Text, HorizontalAlignment.Left, _cardText.Size.X, size).Y > _cardText.Size.Y) size -= 2;
            _cardText.AddThemeFontSizeOverride("font_size", size);
            _hint.Text = _clicks == 1 ? G.T("tut.postcard_continue") : "";
        }
        if (_clicks >= _clicksNeeded) _ = Finish(_kind switch { "tape" => 1.8, "handkerchief" => 1.3, "door" => 1.0, "postcard" => 0.05, _ => 0.6 });
    }

    private async Task Finish(double hold)
    {
        _done = true;
        _hover = false;
        await UiKit.Wait(this, hold);
        _tcs?.TrySetResult(false);
    }

    private async Task Complete()
    {
        _done = true;
        if (_kind == "xylophone")
        {
            SfxEvent[] notes = { SfxEvent.Note1, SfxEvent.Note2, SfxEvent.Note3, SfxEvent.Note4 };
            for (int i = 0; i < 4; i++)
            {
                _lit = i;
                _propPos = new Vector2(_target.Position.X + _target.Size.X * (0.18f + 0.21f * i), _target.Position.Y + 90);
                G.Sfx.Play(notes[i]);
                await UiKit.Wait(this, 0.4);
            }
            _lit = -1;
        }
        else
        {
            _propPos = _target.GetCenter();
            G.Sfx.Play(SfxEvent.Interaction);
        }
        await UiKit.Wait(this, 0.6);
        _tcs?.TrySetResult(false);
    }

    private void Paint(Painter p)
    {
        var bold = G.Theme.GetFont("bold", "Fonts");
        float sinceClick = _now - _clickAt;
        // hover = a small wiggle (no outline glow)
        float Wig(bool on) => on && !_done ? Mathf.Sin(_now * 18) * 0.08f : 0f;
        void Wiggle(Rect2 r, bool on) => p.DrawSetTransform(r.GetCenter(), Wig(on), Vector2.One);
        Rect2 Local(Rect2 r) => new(-r.Size / 2, r.Size);
        void Reset() => p.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        switch (_kind)
        {
            case "door":
            {
                // a lace veil caught in the gap: it sways; each click tugs more of it through; the last one pulls it free
                float pulled = Mathf.Min(1, _clicks / 3f);
                float tug = _now - _clickAt < 0.25f ? Mathf.Sin((_now - _clickAt) / 0.25f * Mathf.Pi) * 30 : 0;
                float free = _clicks >= _clicksNeeded ? Mathf.Clamp((_now - _clickAt) / 0.7f, 0, 1) : 0;
                var top = new Vector2(960, 260 + free * 520);
                float len = 120 + 300 * pulled + tug, sway = Mathf.Sin(_now * 2.4f) * 22 + Wig(_hover) * 300;
                var pts = new List<Vector2>();
                for (int i = 0; i <= 12; i++)
                {
                    float t = i / 12f, w = 14 + 90 * t * (0.4f + pulled);
                    pts.Add(top + new Vector2(-w + Mathf.Sin(t * 3 + _now * 3) * sway * t, len * t));
                }
                for (int i = 12; i >= 0; i--)
                {
                    float t = i / 12f, w = 14 + 90 * t * (0.4f + pulled);
                    pts.Add(top + new Vector2(w + Mathf.Sin(t * 3 + _now * 3) * sway * t, len * t));
                }
                var arr = pts.ToArray();
                p.DrawColoredPolygon(arr, new Color(0.35f, 0.04f, 0.12f, 0.82f));
                p.DrawPolyline(arr.Append(arr[0]).ToArray(), new Color(0.12f, 0.02f, 0.05f), 4, true);
                // lace scallops along the hem
                var a = arr[12]; var b = arr[13];
                for (int i = 0; i < 7; i++) p.DrawCircle(a.Lerp(b, (i + 0.5f) / 7f), 9, new Color(0.9f, 0.85f, 0.88f, 0.9f));
                break;
            }
            case "handkerchief":
            {
                var tex = V52.Prop("handkerchief");
                // the folded pile on the desk (wiggles on hover)
                if (_clicks < _clicksNeeded)
                {
                    Wiggle(_clickRect, _hover);
                    if (tex != null) Art.DrawFit(p, tex, Local(_clickRect));
                    else Art.DrawTissueBox(p, Local(_clickRect), false);
                    Reset();
                }
                // each click: a hanky flies in an arc to Zombella's face and dabs there, then fades
                foreach (float t0 in _hankies)
                {
                    float t = (_now - t0) / 0.5f;
                    if (t > 2.2f) continue;
                    float k = Mathf.Clamp(t, 0, 1);
                    var pos = _clickRect.GetCenter().Lerp(FaceCentre, k) + new Vector2(0, -Mathf.Sin(k * Mathf.Pi) * 220);
                    float rot = k < 1 ? k * 6f : Mathf.Sin((t - 1) * 14) * 0.35f;
                    float alpha = t < 1.6f ? 1 : Mathf.Clamp(1 - (t - 1.6f) / 0.6f, 0, 1);
                    p.DrawSetTransform(pos, rot, Vector2.One * (1 - 0.35f * k));
                    if (tex != null) Art.DrawFit(p, tex, new Rect2(-110, -75, 220, 150), new Color(1, 1, 1, alpha));
                    Reset();
                }
                break;
            }
            case "xylophone":
            {
                var xyl = V52.Prop("xylophone");
                if (xyl != null) Art.DrawFit(p, xyl, _target);
                else Art.DrawXylophone(p, _target, _lit, _dragging);
                if (_lit >= 0) p.DrawCircle(new Vector2(_target.Position.X + _target.Size.X * (0.18f + 0.21f * _lit), _target.Position.Y + 150), 46, new Color(1, 1, 0.6f, 0.45f));

                var mallet = V52.Prop("mallet");
                if (mallet != null)
                {
                    var ms = mallet.GetSize() * (220f / mallet.GetSize().Y);
                    p.DrawSetTransform(_propPos, (_done ? -0.6f : 0) + Wig(_hover && !_dragging), Vector2.One);
                    p.DrawTextureRect(mallet, new Rect2(new Vector2(-ms.X / 2, -ms.X * 0.45f), ms), false);
                    p.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                }
                else Art.DrawMallet(p, _propPos, _done ? -0.6f : 0, _hover && !_done);

                break;
            }
            case "nameplate":
            case "nail":
            {
                var lid = V52.Prop("coffin_lid");
                var lr = PropView.Fit(lid, Lid);
                if (lid != null) p.DrawTextureRect(lid, lr, false);
                else Art.DrawCoffin(p, Lid, _target, _done, _dragging);

                bool placed = _kind == "nail" || _done;
                var plate = V52.Prop("nameplate");
                var pr = placed ? _target : new Rect2(_propPos - new Vector2(120, 34), new Vector2(240, 68));
                Wiggle(pr, _hover && !placed && !_dragging);
                if (plate != null) p.DrawTextureRect(plate, Local(pr), false);
                else Art.DrawNameplate(p, Local(pr), false);
                p.DrawString(bold, Local(pr).Position + new Vector2(0, pr.Size.Y * 0.66f), G.T("prop.nameplate_text"), HorizontalAlignment.Center, pr.Size.X, 24, new Color(0.3f, 0.18f, 0.08f));
                Reset();
                if (_kind == "nail")
                {
                    // the little door on the lid, then the nail being driven in
                    var door = new Rect2(1400, 470, 190, 230);
                    p.DrawRect(door, new Color(0.25f, 0.13f, 0.07f, 0.55f));
                    p.DrawRect(door, new Color(0.12f, 0.06f, 0.03f), false, 4);
                    var nail = V52.Prop("nail");
                    float sink = Mathf.Min(_clicks, 3) * 22 + (sinceClick < 0.12f ? 8 : 0);
                    var nr = new Rect2(_clickRect.Position + new Vector2(0, sink), _clickRect.Size);
                    Wiggle(nr, _hover);
                    if (nail != null) Art.DrawFit(p, nail, Local(nr));
                    else p.DrawRect(Local(nr), new Color(0.6f, 0.6f, 0.65f));
                    Reset();
                }
                break;
            }
            case "postcard":
            {
                if (_flipped)
                {
                    Art.Fill(p, Art.RoundRect(PostcardRect.Position.X, PostcardRect.Position.Y, PostcardRect.End.X, PostcardRect.End.Y, 18), new Color(0.93f, 0.88f, 0.78f), new Color(0.3f, 0.2f, 0.2f), 5);
                    float mid = PostcardRect.Position.X + PostcardRect.Size.X * 0.66f;
                    p.DrawLine(new Vector2(mid, PostcardRect.Position.Y + 60), new Vector2(mid, PostcardRect.End.Y - 60), new Color(0.4f, 0.3f, 0.3f), 3);
                }
                else
                {
                    var front = V52.Prop("postcard_front");
                    Wiggle(PostcardRect, _hover);
                    if (front != null) p.DrawTextureRect(front, PropView.Fit(front, Local(PostcardRect)), false);
                    Reset();
                }
                break;
            }
            default:
            {
                // photo / tape in the display frame
                var note = V52.Tex("ui/note.png");
                if (note != null) p.DrawTextureRect(note, NoteRect, false);
                var inner = new Rect2(NoteRect.Position + new Vector2(90, 80), NoteRect.Size - new Vector2(170, 140));
                string id = _kind switch
                {
                    "photo" => _flipped ? "photo_back" : "photo",
                    "postcard" => _flipped ? "postcard_back" : "postcard_front",
                    _ => "tape",
                };
                Wiggle(inner, _hover);
                PropView.Draw(p, id, Local(inner));
                Reset();
                if (_kind == "tape" && _clicks > 0)
                {
                    for (int i = 0; i < 2; i++)
                    {
                        var c = inner.GetCenter() + new Vector2(i == 0 ? -110 : 110, -10);
                        float a = _now * 6;
                        p.DrawLine(c, c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 34, new Color(0.9f, 0.85f, 0.7f), 5);
                    }
                }
                break;
            }
        }
        if (_clicksNeeded > 1 && !IsDrag && _kind != "postcard")
            p.DrawString(bold, new Vector2(0, 950), $"{Math.Min(_clicks, _clicksNeeded)} / {_clicksNeeded}", HorizontalAlignment.Center, 1920, 34, UiKit.Gold);
    }
}
