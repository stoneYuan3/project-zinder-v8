using Godot;

namespace Zinder.Game;

/// <summary>
/// Post-clear desk interactions (GDD II.N): untimed, cannot fail, no Flesh, skippable. Mouse is enabled here.
/// L1: click the tissue box (a tissue flies to Zombella). L2: drag the mallet onto the xylophone (four notes).
/// L3: drag the brass nameplate onto the coffin lid. A wrong drop springs the prop back.
/// Generic shape: one draggable prop (or clickable for L1) and one drop target rect.
/// </summary>
public partial class StoryInteraction : Control
{
    static GameRoot G => GameRoot.I;

    private int _level;
    private TaskCompletionSource<bool>? _tcs;   // true = skipped
    private Painter _art = null!;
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

    static readonly Rect2 TissueBox = new(1080, 600, 260, 170);

    public override void _Ready()
    {
        Size = new Vector2(1920, 1080);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        AddChild(UiKit.Place(new ColorRect { Color = new Color(0.05f, 0.03f, 0.06f, 0.55f), MouseFilter = MouseFilterEnum.Ignore }, 0, 0, 1920, 1080));
        _client = new NpcView { Framed = true, ShowName = true };
        UiKit.Place(_client, 120, 150, 560, 760);
        AddChild(_client);
        // desk
        AddChild(UiKit.Place(new Painter { Paint = p => Art.Fill(p, Art.RoundRect(0, 0, p.Size.X, p.Size.Y, 20), new Color(0.3f, 0.18f, 0.14f), new Color(0.12f, 0.08f, 0.06f), 4) }, 700, 820, 1150, 220));
        _art = new Painter { Paint = Paint, Animated = true };
        UiKit.Place(_art, 0, 0, 1920, 1080);
        AddChild(_art);
        _hint = UiKit.Label("", 40, UiKit.Gold, HorizontalAlignment.Center, bold: true);
        _hint.AddThemeConstantOverride("outline_size", 10);
        _hint.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.04f, 0.1f));
        UiKit.Place(_hint, 700, 60, 1150, 70);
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
        switch (level)
        {
            case 1:
                _target = new Rect2(220, 250, 360, 360);   // the client
                break;
            case 2:
                _propHome = _propPos = new Vector2(860, 520);
                _target = new Rect2(1180, 560, 460, 220);
                break;
            default:
                _propHome = _propPos = new Vector2(860, 880);
                _target = new Rect2(1340, 330, 220, 70);   // nameplate slot on the lid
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
                var coffin = new Rect2(1210, 180, 480, 860);
                Art.DrawCoffin(p, coffin, _target, _done, _dragging);
                if (!_done) Art.DrawNameplate(p, new Rect2(_propPos - new Vector2(110, 35), new Vector2(220, 70)), _hover);
                break;
        }
    }
}
