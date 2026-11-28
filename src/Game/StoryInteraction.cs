using Godot;

namespace Zinder.Game;

/// <summary>
/// Post-clear desk interactions (GDD II.N): untimed, cannot fail, no Flesh, skippable. Mouse / touchpad is enabled here.
/// Same layout as story dialogue (designer ref: post-level-interaction-ref.png): the framed client in the centre, a
/// desk band across the bottom with the props on it and the instruction under them.
/// L1: click the tissue box (a tissue flies to Zombella). L2: drag the mallet onto the xylophone beside it (four
/// notes). L3: client on the left, coffin lid standing on the right; drag the brass nameplate from the desk onto the
/// lid. A wrong drop springs the prop back. Generic shape: one draggable prop (or clickable for L1) and one drop target.
/// </summary>
public partial class StoryInteraction : Control
{
    static GameRoot G => GameRoot.I;

    private int _level;
    private TaskCompletionSource<bool>? _tcs;   // true = skipped
    private Painter _art = null!, _back = null!;
    private NpcView _client = null!;
    private Label _hint = null!;
    private Button _skip = null!;

    // prop state (base 1920x1080 coordinates)
    private Vector2 _propPos, _propHome, _grabOffset;
    private Rect2 _target;
    private bool _dragging, _done, _hover;
    private int _lit = -1;
    private Vector2? _tissue;
    private Tween? _tween;

    public bool Running => _tcs != null;
    /// <summary>Dev hooks: where the prop is and where it must go.</summary>
    public Vector2 DevPropPos => _propPos;
    public Rect2 DevTarget => _target;
    public Vector2 DevGrabPoint => _level == 1 ? TissueBox.GetCenter() : _propPos;

    static readonly Rect2 TissueBox = new(830, 720, 260, 170);
    static readonly Rect2 ClientCentre = new(660, 110, 600, 690);   // = DialogueOverlay
    static readonly Rect2 ClientLeft = new(120, 110, 600, 690);
    static readonly Rect2 Coffin = new(1260, 130, 440, 820);

    public override void _Ready()
    {
        Size = new Vector2(1920, 1080);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        AddChild(UiKit.Place(new ColorRect { Color = new Color(0, 0, 0, 0.3f), MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 1080));
        _client = new NpcView { Framed = true, ShowName = false };
        UiKit.Place(_client, ClientCentre.Position.X, ClientCentre.Position.Y, ClientCentre.Size.X, ClientCentre.Size.Y);
        AddChild(_client);
        // behind the desk (L3 coffin lid), then the desk band, then the props on it
        _back = new Painter { Paint = PaintBack, Animated = true };
        UiKit.Place(_back, 0, 0, 1920, 1080);
        AddChild(_back);
        AddChild(UiKit.Place(new ColorRect { Color = new Color(0.29f, 0.18f, 0.13f), MouseFilter = MouseFilterEnum.Ignore }, 0, 880, 1920, 200));
        _art = new Painter { Paint = Paint, Animated = true };
        UiKit.Place(_art, 0, 0, 1920, 1080);
        AddChild(_art);
        _hint = UiKit.Wrapped("", 36, Colors.White, HorizontalAlignment.Center);
        _hint.AddThemeFontOverride("font", G.Theme.GetFont("bold", "Fonts"));
        _hint.AddThemeConstantOverride("outline_size", 8);
        _hint.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.04f, 0.1f));
        UiKit.Place(_hint, 160, 990, 1600, 70);
        AddChild(_hint);
        _skip = UiKit.Button("", () => _tcs?.TrySetResult(true), 28, new Vector2(200, 64));
        UiKit.Place(_skip, 1690, 24, 200, 64);
        AddChild(_skip);
    }

    public async Task<bool> Run(int level, string clientId)
    {
        _level = level;
        _done = false;
        _dragging = false;
        _lit = -1;
        _tissue = null;
        _client.Npc = clientId;
        _client.Mood = level == 1 ? "cry" : "happy";
        _skip.Text = G.T("dialog.skip");
        _hint.Text = G.T($"interact.l{level}");
        var client = level == 3 ? ClientLeft : ClientCentre;
        _client.Position = client.Position;
        switch (level)
        {
            case 1:
                _target = new Rect2(780, 220, 360, 360);   // the client's face
                break;
            case 2:
                _propHome = _propPos = new Vector2(680, 780);   // mallet head, beside the xylophone
                _target = new Rect2(860, 780, 420, 170);
                break;
            default:
                _propHome = _propPos = new Vector2(960, 915);   // nameplate at the desk centre
                _target = new Rect2(1370, 300, 220, 70);   // slot on the standing lid
                break;
        }
        Visible = true;
        _tcs = new TaskCompletionSource<bool>();
        bool skipped = await _tcs.Task;
        _tcs = null;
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
            if (_dragging) _propPos = pos - _grabOffset;
        }
        else if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left } mb)
        {
            if (mb.Pressed && Grabbable(pos))
            {
                G.Sfx.Play(SfxEvent.Interaction);
                if (_level == 1) { _ = Tissue(); return; }
                _tween?.Kill();   // grabbing a returning prop stops its tween
                _dragging = true;
                _grabOffset = pos - _propPos;
            }
            else if (!mb.Pressed && _dragging)
            {
                _dragging = false;
                if (_target.Grow(40).HasPoint(DropPoint)) _ = Complete();
                else
                {
                    _tween = CreateTween();
                    _tween.TweenMethod(Callable.From<Vector2>(v => _propPos = v), _propPos, _propHome, 0.3).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                }
            }
        }
    }

    /// <summary>The point that must land on the target: the mallet head / the nameplate centre.</summary>
    private Vector2 DropPoint => _propPos;

    private bool Grabbable(Vector2 p) => _level switch
    {
        1 => TissueBox.HasPoint(p),
        2 => p.DistanceTo(_propPos) < 40 || new Rect2(_propPos + new Vector2(-12, 0), new Vector2(24, 160)).HasPoint(p),
        _ => new Rect2(_propPos - new Vector2(110, 35), new Vector2(220, 70)).HasPoint(p),
    };

    private async Task Tissue()
    {
        _done = true;
        var from = new Vector2(TissueBox.GetCenter().X, TissueBox.Position.Y + 14);
        var to = _target.GetCenter();
        for (float t = 0; t <= 1; t += (float)GetProcessDeltaTime() / 0.6f)
        {
            _tissue = from.Lerp(to, t) + new Vector2(0, -Mathf.Sin(t * Mathf.Pi) * 160);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        _tissue = null;
        G.Sfx.Play(SfxEvent.Interaction);
        await UiKit.Wait(this, 0.4);
        _tcs?.TrySetResult(false);
    }

    private async Task Complete()
    {
        _done = true;
        if (_level == 2)
        {
            _propPos = _target.GetCenter() + new Vector2(0, -40);
            SfxEvent[] notes = { SfxEvent.Note1, SfxEvent.Note2, SfxEvent.Note3, SfxEvent.Note4 };
            for (int i = 0; i < 4; i++)
            {
                _lit = i;
                _propPos = new Vector2(_target.Position.X + _target.Size.X * (i + 0.5f) / 4, _target.Position.Y + 30);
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
        switch (_level)
        {
            case 1:
                Art.DrawTissueBox(p, TissueBox, _hover && !_done);
                if (_tissue is { } t) Art.DrawTissue(p, t, 1.6f);
                break;
            case 2:
                Art.DrawXylophone(p, _target, _lit, _dragging);
                Art.DrawMallet(p, _propPos, _done ? -0.6f : 0, _hover && !_done);
                break;
            default:
                if (!_done) Art.DrawNameplate(p, new Rect2(_propPos - new Vector2(110, 35), new Vector2(220, 70)), _hover);
                break;
        }
    }

    /// <summary>Behind the desk: the L3 coffin lid standing on the right (the plate shows on it once placed).</summary>
    private void PaintBack(Painter p)
    {
        if (_level == 3) Art.DrawCoffin(p, Coffin, _target, _done, _dragging);
    }
}
