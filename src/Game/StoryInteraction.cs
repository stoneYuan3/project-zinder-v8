using Godot;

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

    static readonly Rect2 ClientCentre = new(560, 30, 800, 760);
    static readonly Rect2 ClientLeft = new(80, 60, 700, 760);
    static readonly Rect2 Lid = new(1240, 90, 520, 780);
    static readonly Rect2 NoteRect = new(520, 60, 880, 678);

    public override void _Ready()
    {
        Size = new Vector2(1920, 1080);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        AddChild(UiKit.Place(new ColorRect { Color = new Color(0, 0, 0, 0.25f), MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 1080));
        _client = new NpcView { Framed = false, ShowName = false };
        UiKit.Place(_client, ClientCentre.Position.X, ClientCentre.Position.Y, ClientCentre.Size.X, ClientCentre.Size.Y);
        AddChild(_client);
        _art = new Painter { Paint = Paint, Animated = true };
        UiKit.Place(_art, 0, 0, 1920, 1080);
        AddChild(_art);
        _hint = UiKit.Wrapped("", 38, Colors.White, HorizontalAlignment.Center);
        _hint.AddThemeFontOverride("font", G.Theme.GetFont("bold", "Fonts"));
        _hint.AddThemeConstantOverride("outline_size", 10);
        _hint.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.04f, 0.1f));
        UiKit.Place(_hint, 160, 970, 1600, 80);
        AddChild(_hint);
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
                _clickRect = new Rect2(800, 800, 320, 200);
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
            default:                                            // photo / postcard / tape: click the prop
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

    private void Click()
    {
        _clicks++;
        _clickAt = _now;
        G.Sfx.Play(_kind switch { "handkerchief" => SfxEvent.Wipe, "nail" => SfxEvent.Hammer, "tape" => SfxEvent.Duet, _ => SfxEvent.Interaction });
        if (_kind is "photo" or "postcard") _flipped = true;
        if (_clicks >= _clicksNeeded) _ = Finish(_kind == "tape" ? 1.8 : 0.6);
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
        Color Glow(bool on) => on && !_done ? new Color(0.83f, 0.93f, 0.2f, 0.6f + 0.4f * Mathf.Sin(_now * 6)) : new Color(0, 0, 0, 0);
        switch (_kind)
        {
            case "door":
            {
                // the veil caught in the door gap; each click pulls more of it through
                float pulled = Mathf.Min(1, (_clicks + Mathf.Clamp(sinceClick / 0.2f, 0, 1) * (_clicks > 0 ? 0 : 0)) / 3f);
                var top = new Vector2(960, 300);
                float len = 160 + 380 * pulled;
                var veil = new[] { top + new Vector2(-14, 0), top + new Vector2(14, 0), top + new Vector2(70 + 60 * pulled, len), top + new Vector2(-50 - 60 * pulled, len) };
                p.DrawColoredPolygon(veil, new Color(0.15f, 0.05f, 0.08f, 0.85f));
                p.DrawPolyline(veil.Append(veil[0]).ToArray(), new Color(0.55f, 0.1f, 0.2f), 4, true);
                if (_hover || !_done) p.DrawRect(_clickRect, Glow(_hover), false, 6);
                break;
            }
            case "handkerchief":
            {
                var tex = V52.Prop("handkerchief");
                float lift = sinceClick < 0.3f ? Mathf.Sin(sinceClick / 0.3f * Mathf.Pi) * 60 : 0;
                var r = new Rect2(_clickRect.Position + new Vector2(0, -lift), _clickRect.Size);
                if (tex != null) Art.DrawFit(p, tex, r);
                else Art.DrawTissueBox(p, r, _hover);
                if (_hover) p.DrawRect(r.Grow(8), Glow(true), false, 6);
                break;
            }
            case "xylophone":
            {
                var xyl = V52.Prop("xylophone");
                if (xyl != null) Art.DrawFit(p, xyl, _target);
                else Art.DrawXylophone(p, _target, _lit, _dragging);
                if (_lit >= 0) p.DrawCircle(new Vector2(_target.Position.X + _target.Size.X * (0.18f + 0.21f * _lit), _target.Position.Y + 150), 46, new Color(1, 1, 0.6f, 0.45f));
                if (_dragging) p.DrawRect(_target.Grow(10), Glow(true), false, 6);
                var mallet = V52.Prop("mallet");
                if (mallet != null)
                {
                    var ms = mallet.GetSize() * (220f / mallet.GetSize().Y);
                    p.DrawSetTransform(_propPos, _done ? -0.6f : 0, Vector2.One);
                    p.DrawTextureRect(mallet, new Rect2(new Vector2(-ms.X / 2, -ms.X * 0.45f), ms), false, _hover && !_done ? new Color(1.2f, 1.2f, 1.1f) : Colors.White);
                    p.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                }
                else Art.DrawMallet(p, _propPos, _done ? -0.6f : 0, _hover && !_done);
                if (_hover && !_done) p.DrawCircle(_propPos, 58, new Color(0.83f, 0.93f, 0.2f, 0.25f));
                break;
            }
            case "nameplate":
            case "nail":
            {
                var lid = V52.Prop("coffin_lid");
                var lr = PropView.Fit(lid, Lid);
                if (lid != null) p.DrawTextureRect(lid, lr, false);
                else Art.DrawCoffin(p, Lid, _target, _done, _dragging);
                if (_kind == "nameplate" && _dragging) p.DrawRect(_target.Grow(8), Glow(true), false, 6);
                bool placed = _kind == "nail" || _done;
                var plate = V52.Prop("nameplate");
                var pr = placed ? _target : new Rect2(_propPos - new Vector2(120, 34), new Vector2(240, 68));
                if (plate != null) p.DrawTextureRect(plate, pr, false, _hover && !placed ? new Color(1.2f, 1.2f, 1.1f) : Colors.White);
                else Art.DrawNameplate(p, pr, _hover);
                p.DrawString(bold, pr.Position + new Vector2(0, pr.Size.Y * 0.66f), G.T("prop.nameplate_text"), HorizontalAlignment.Center, pr.Size.X, 24, new Color(0.3f, 0.18f, 0.08f));
                if (_kind == "nail")
                {
                    // the little door on the lid, then the nail being driven in
                    var door = new Rect2(1400, 470, 190, 230);
                    p.DrawRect(door, new Color(0.25f, 0.13f, 0.07f, 0.55f));
                    p.DrawRect(door, new Color(0.12f, 0.06f, 0.03f), false, 4);
                    var nail = V52.Prop("nail");
                    float sink = Mathf.Min(_clicks, 3) * 22 + (sinceClick < 0.12f ? 8 : 0);
                    var nr = new Rect2(_clickRect.Position + new Vector2(0, sink), _clickRect.Size);
                    if (nail != null) Art.DrawFit(p, nail, nr);
                    else p.DrawRect(nr, new Color(0.6f, 0.6f, 0.65f));
                    if (_hover) p.DrawRect(_clickRect.Grow(8), Glow(true), false, 6);
                }
                break;
            }
            default:
            {
                // photo / postcard / tape in the display frame
                var note = V52.Tex("ui/note.png");
                if (note != null) p.DrawTextureRect(note, NoteRect, false);
                var inner = new Rect2(NoteRect.Position + new Vector2(90, 80), NoteRect.Size - new Vector2(170, 140));
                string id = _kind switch
                {
                    "photo" => _flipped ? "photo_back" : "photo",
                    "postcard" => _flipped ? "postcard_back" : "postcard_front",
                    _ => "tape",
                };
                PropView.Draw(p, id, inner);
                if (_kind == "tape" && _clicks > 0)
                {
                    for (int i = 0; i < 2; i++)
                    {
                        var c = inner.GetCenter() + new Vector2(i == 0 ? -110 : 110, -10);
                        float a = _now * 6;
                        p.DrawLine(c, c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 34, new Color(0.9f, 0.85f, 0.7f), 5);
                    }
                }
                if (_hover) p.DrawRect(NoteRect.Grow(6), Glow(true), false, 6);
                break;
            }
        }
        if (_clicksNeeded > 1 && !IsDrag)
            p.DrawString(bold, new Vector2(0, 950), $"{Math.Min(_clicks, _clicksNeeded)} / {_clicksNeeded}", HorizontalAlignment.Center, 1920, 34, UiKit.Gold);
    }
}
