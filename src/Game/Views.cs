using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>Control whose drawing is supplied by a delegate; optionally redraws every frame.</summary>
public partial class Painter : Control
{
    public Action<Painter>? Paint;
    public bool Animated;
    public float Time;

    public Painter() { MouseFilter = MouseFilterEnum.Ignore; }

    public override void _Process(double delta)
    {
        Time += (float)delta;
        if (Animated) QueueRedraw();
    }

    public override void _Draw() => Paint?.Invoke(this);
}

/// <summary>
/// A character portrait by speaker id. Provided art where it exists (Morta = aunt.png, Zombella = ui/client_1.png);
/// everyone else is a framed procedural placeholder (Art.DrawNpc). Name banner below.
/// </summary>
public partial class NpcView : Control
{
    private string _npc = "";
    private readonly Label _name;
    public bool ShowName = true;
    /// <summary>Draw a plum card behind procedural figures (dialogue / staff room).</summary>
    public bool Framed = true;
    /// <summary>Emotion for placeholders: "neutral", "happy", "sad", "cry".</summary>
    public string Mood = "neutral";

    public NpcView()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _name = UiKit.Label("", 30, UiKit.Ink, HorizontalAlignment.Center, bold: true);
        AddChild(_name);
    }

    public string Npc
    {
        get => _npc;
        set { _npc = value; Refresh(); }
    }

    /// <summary>The in-play left column uses the client's in-game art (Zombella has her own crop).</summary>
    public bool PlayArt;

    public static Texture2D? PortraitFor(string npc) => V52.Character(npc);

    public void Refresh()
    {
        _name.Visible = ShowName && _npc != "";
        _name.Text = _npc == "" ? "" : GameRoot.I.T("speaker." + _npc);
        _name.Position = new Vector2(0, Size.Y - 50);
        _name.Size = new Vector2(Size.X, 50);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_npc == "") return;
        float bottom = ShowName ? Size.Y - 50 : Size.Y;
        var area = new Vector2(Size.X, bottom);
        var tex = PlayArt ? V52.PlayClient(_npc) : PortraitFor(_npc);
        if (tex != null)
        {
            var ts = tex.GetSize();
            float k = Mathf.Min(area.X / ts.X, area.Y / ts.Y);
            var sz = ts * k;
            var pos = new Vector2((Size.X - sz.X) / 2, area.Y - sz.Y);
            if (Framed)
            {
                var pts = Art.RoundRect(pos.X, pos.Y, pos.X + sz.X, pos.Y + sz.Y, 22);
                var uvs = pts.Select(p => (p - pos) / sz).ToArray();
                DrawPolygon(pts, pts.Select(_ => Colors.White).ToArray(), uvs, tex);
                DrawPolyline(pts.Append(pts[0]).ToArray(), UiKit.Frame, 4, true);
            }
            else DrawTextureRect(tex, new Rect2(pos, sz), false);
            if (ShowName) Art.Fill(this, Art.RoundRect(pos.X + 30, Size.Y - 56, pos.X + sz.X - 30, Size.Y - 4, 10), UiKit.Panel, UiKit.Frame, 2);
            return;
        }
        // Placeholder: 2:3 card with a procedural figure.
        float w = Mathf.Min(area.X, area.Y * 2 / 3f), h = w * 1.5f;
        var r = new Rect2((Size.X - w) / 2, bottom - h, w, h);
        if (Framed)
        {
            Art.Fill(this, Art.RoundRect(r.Position.X, r.Position.Y, r.End.X, r.End.Y, 22), new Color(0.27f, 0.16f, 0.3f, 0.96f), UiKit.Frame, 4);
            var font = GameRoot.I.Theme.GetFont("bold", "Fonts");
            DrawString(font, new Vector2(r.Position.X + 16, r.Position.Y + 30), GameRoot.I.T("art.placeholder"), HorizontalAlignment.Left, -1, 16, new Color(1, 1, 1, 0.35f));
        }
        float s = h / 520f;
        Art.DrawNpc(this, _npc, new Vector2(r.GetCenter().X, r.Position.Y + 190 * s), s, Mood);
        if (ShowName) Art.Fill(this, Art.RoundRect(r.Position.X + 20, Size.Y - 56, r.End.X - 20, Size.Y - 4, 10), UiKit.Panel, UiKit.Frame, 2);
    }
}

/// <summary>
/// Chaos interference layer (GDD II.H), clipped to the card's photo. It never covers the target reference, the main
/// timer, the streak number or the legend, never changes counts, and covers well under 15% of the card at any moment:
/// - Petals (L1 Bouquet Toss): translucent petals drifting down.
/// - BloodSplatter (L2 Encore): blood splashes onto the X-ray (assets/v52/l2/blood_1.png, about 4 % of the card),
///   then stays until the effect ends; reduced motion shows it without the splash.
/// - RushOrder (L3): sawdust specks; the shake itself is applied to the room, never to the card or scale.
/// Reduced motion lowers decoration speed only.
/// </summary>
public partial class ChaosOverlay : Control
{
    public ChaosEffect Effect;
    public bool ReduceMotion;
    private float _t;
    private readonly List<Vector4> _bits = new(); // x, y, phase, size

    public ChaosOverlay()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ClipContents = true;
        var rng = new RandomNumberGenerator { Seed = 7 };
        for (int i = 0; i < 14; i++)
            _bits.Add(new Vector4(rng.RandfRange(0, 1), rng.RandfRange(0, 1), rng.RandfRange(0, 6.28f), rng.RandfRange(24, 40)));
    }

    /// <summary>A new Chaos started: the splash animation plays again.</summary>
    public void Restart() => _t = 0;

    public override void _Process(double delta)
    {
        if (!Visible) return; // frozen while hidden (archive / pause)
        _t += (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var size = Size;
        float k = ReduceMotion ? 0.45f : 1f;
        switch (Effect)
        {
            case ChaosEffect.Petals:
                for (int i = 0; i < 12; i++)
                {
                    var p = _bits[i];
                    float y = (p.Y + _t * 0.09f * k) % 1f;
                    float x = p.X + Mathf.Sin(_t * 1.5f + p.Z) * 0.04f;
                    var c = new Vector2(x * size.X, y * size.Y);
                    DrawSetTransform(c, _t * 1.6f * k + p.Z, Vector2.One);
                    DrawColoredPolygon(Art.Ellipse(Vector2.Zero, p.W, p.W * 0.55f, 14), new Color(1f, 0.55f, 0.7f, 0.72f));
                    DrawSetTransform(Vector2.Zero, 0, Vector2.One);
                }
                break;
            case ChaosEffect.BloodSplatter:
            {
                var tex = V52.Tex("l2/blood_1.png");
                float grow = ReduceMotion ? 1f : Mathf.Clamp(_t / 0.25f, 0, 1);
                var rect = V52.XrayRect;
                var r = new Rect2(rect.GetCenter() - rect.Size * (0.6f + 0.4f * grow) / 2, rect.Size * (0.6f + 0.4f * grow));
                if (tex != null) DrawTextureRect(tex, r, false, new Color(1, 1, 1, 0.92f * Mathf.Max(0.3f, grow)));
                else
                    for (int i = 0; i < 6; i++)
                        DrawCircle(r.Position + new Vector2(_bits[i].X, _bits[i].Y) * r.Size, _bits[i].W * 0.6f * grow, new Color(0.75f, 0.05f, 0.12f, 0.85f));
                break;
            }
            case ChaosEffect.RushOrder:
                for (int i = 0; i < 14; i++)
                {
                    var p = _bits[i];
                    float y = (p.Y + _t * 0.25f * k) % 1f;
                    DrawCircle(new Vector2(p.X * size.X, y * size.Y), 3 + p.W * 0.06f, new Color(0.85f, 0.7f, 0.45f, 0.8f));
                }
                break;
        }
    }
}

/// <summary>Full-screen room backdrop: the designer's room (ui/background.png), else the older office art, else a gradient.</summary>
public static class Backdrop
{
    public static Control Create(float shade = 0.12f)
    {
        var tex = V52.Tex("bg/office.png") ?? Art.Ui("background.png") ?? Art.TryTex("office.png");
        var root = UiKit.Place(new Control { MouseFilter = Control.MouseFilterEnum.Ignore }, 0, 0, 1920, 1080);
        if (tex != null)
        {
            // Slightly oversized so a RushOrder shake never shows the edge.
            root.AddChild(UiKit.Place(new TextureRect
            {
                Name = "Tex",
                Texture = tex,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            }, -20, -20, 1960, 1120));
        }
        else
        {
            root.AddChild(UiKit.Place(new Painter
            {
                Paint = q =>
                {
                    var top = new Color(0.22f, 0.15f, 0.2f);
                    var bottom = new Color(0.08f, 0.06f, 0.09f);
                    q.DrawPolygon(Art.Rect(0, 0, q.Size.X, q.Size.Y), new[] { top, top, bottom, bottom });
                },
            }, -20, -20, 1960, 1120));
        }
        root.AddChild(UiKit.Place(new ColorRect { Name = "Shade", Color = new Color(0.08f, 0.05f, 0.08f, shade), MouseFilter = Control.MouseFilterEnum.Ignore }, -20, -20, 1960, 1120));
        return root;
    }

    /// <summary>Swaps the room picture (office between chapters, the darker play room, the title door...).</summary>
    public static void Set(Control root, string v52File, float shade = 0.12f)
    {
        var tex = V52.Tex(v52File);
        if (tex != null && root.GetNodeOrNull<TextureRect>("Tex") is { } tr) tr.Texture = tex;
        if (root.GetNodeOrNull<ColorRect>("Shade") is { } s) s.Color = new Color(0.08f, 0.05f, 0.08f, shade);
    }
}
