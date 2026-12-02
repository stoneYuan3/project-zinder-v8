using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>
/// Draws one candidate card from a <see cref="CardSpec"/>. Pure presentation: never judges anything.
/// L1: a V5.2 candidate cropped to the face, pupils drawn into the 5 painted sockets from the spec.
/// L2: the delivered X-ray for the rib count. L3: a full-body candidate whose skull top is at its exact height,
/// and the measuring marker (the tombstone column is drawn beside the card by the gameplay screen).
/// The streak fills the frame mat (never the photo, so target contrast is untouched); a ring around the frame shows
/// the answer window.
/// </summary>
public partial class CardView : Control
{
    public CardSpec Spec { get; private set; }
    public string? TrueName { get; set; }            // set => verified candidate (combo mode)
    public bool ReduceMotion { get; set; }
    public float Shake { get; set; }
    public bool Dimmed { get; set; }
    /// <summary>Drawn inside the designer's card frame (card_frame.png). Off for thumbnails.</summary>
    public bool Framed { get; set; } = true;
    /// <summary>Verified candidate: taps so far (the combo frame reveals its VFX pieces as this rises).</summary>
    public int ComboTaps { get; set; }
    public int ComboNeeded { get; set; } = 10;

    // streak fill (0..1 of the target); the shown value eases toward it so resets visibly drain
    public float StreakFill { get; set; }
    private float _shownFill;
    /// <summary>Answer window left as 0..1 (negative = no ring).</summary>
    public float WindowFrac { get; set; } = -1;

    // L3 measuring
    public double? MarkerCm { get; set; }
    public Color MarkerColor { get; set; } = UiKit.Wine;
    /// <summary>Tutorial: a line from the candidate's skull top out to the tombstone column.</summary>
    public bool ShowSkullLine { get; set; }
    // tutorial highlights
    public bool HighlightTargets { get; set; }
    public bool HighlightOthers { get; set; }
    /// <summary>A stamp across the photo ("MISMEASURED"), or null.</summary>
    public string? Stamp { get; set; }

    private float _lastTap = -10f;
    private readonly Dictionary<int, float> _pieceShownAt = new();
    private float _time;

    public CardView(CardSpec spec, float startFill = 0)
    {
        Spec = spec;
        Size = Art.CardSize;
        CustomMinimumSize = Art.CardSize;
        PivotOffset = Art.CardSize / 2;
        MouseFilter = MouseFilterEnum.Ignore;   // keyboard-only gameplay: cards never take the mouse
        _shownFill = StreakFill = startFill;
    }

    public CardView() : this(CardSpec.Custom(Levels.Get(1), 0, Array.Empty<ItemPlacement>())) { }

    /// <summary>Combo mode: a tap happened (the key dips, the splash bounces).</summary>
    public void OnComboTap() => _lastTap = _time;

    public override void _Process(double delta)
    {
        _time += (float)delta;
        float speed = StreakFill < _shownFill ? 3.5f : 5f;   // drains quickly, fills a bit faster
        _shownFill = Mathf.MoveToward(_shownFill, StreakFill, (float)delta * speed);
        QueueRedraw();
    }

    public float ShownFill => _shownFill;

    public override void _Draw()
    {
        var bold = GameRoot.I.Theme.GetFont("bold", "Fonts");
        var size = Art.CardSize;
        bool isTrue = TrueName != null;
        Vector2 shake = Shake > 0 ? new Vector2(Mathf.Sin(_time * 90) * 10 * Shake, 0) : Vector2.Zero;
        float floatY = isTrue && !ReduceMotion ? Mathf.Sin(_time * 3f) * 6 : 0;
        var baseXf = new Transform2D(0, shake + new Vector2(0, floatY));
        DrawSetTransformMatrix(baseXf);

        if (isTrue && Framed) Art.DrawComboBack(this, size, ComboTaps, _time - _lastTap);
        if (Framed && isTrue) Art.DrawComboFrame(this, size);
        else if (Framed)
        {
            int tenths = Mathf.Clamp((int)(_shownFill * 10 + 1e-4f), 0, 10);
            Art.DrawCardFrame(this, size, _shownFill, Art.DiscoveryTierColor(tenths));
        }

        // Photo background.
        if (Framed) DrawRect(new Rect2(Vector2.Zero, size), new Color(0.93f, 0.93f, 0.93f));
        else Art.Fill(this, Art.RoundRect(0, 0, size.X, size.Y, 28), new Color(0.97f, 0.94f, 0.89f));
        DrawSetTransformMatrix(Transform2D.Identity);

        // v8.4: the level's partner (S1-S3) is shown as its full-body art (also on L2: not an X-ray)
        int level = Spec.Partner ? 0 : Spec.LevelNumber;
        if (Spec.Partner && V52.Character(Spec.Level.StoryPartnerId) is { } partner)
        {
            DrawSetTransformMatrix(baseXf);
            DrawRect(new Rect2(Vector2.Zero, size), new Color(0.88f, 0.86f, 0.93f));
            Art.DrawFit(this, partner, new Rect2(10, 10, size.X - 20, size.Y - 20));
            DrawSetTransformMatrix(Transform2D.Identity);
        }
        switch (level)
        {
            case 0: break;
            case 1: DrawEyes(baseXf); break;
            case 2:
                V52.DrawXray(this, Spec.TargetCount, baseXf);
                V52.RingRibs(this, Spec.TargetCount, HighlightTargets, HighlightOthers, baseXf);
                break;
            default:
                DrawSetTransformMatrix(baseXf);
                DrawLine(new Vector2(0, HeightRules.FloorY), new Vector2(size.X, HeightRules.FloorY), new Color(0.3f, 0.25f, 0.3f), 3);
                DrawSetTransformMatrix(Transform2D.Identity);
                DrawZone(baseXf);
                V52.DrawL3Candidate(this, Spec.LookId, Spec.HeightCm, null, baseXf);
                if (ShowSkullLine) DrawSkullLine(baseXf);
                if (MarkerCm is { } cm) DrawMarker(cm, baseXf);
                break;
        }

        DrawSetTransformMatrix(baseXf);
        if (isTrue && Framed)
        {
            Art.DrawComboFront(this, size, ComboTaps, ComboNeeded, _time, _time - _lastTap, _pieceShownAt);
            DrawSetTransformMatrix(baseXf);
            if (TrueName != "")
            {
                Art.Fill(this, Art.RoundRect(60, -26, size.X - 60, 26, 14), new Color(0.2f, 0.1f, 0.25f), new Color(1f, 0.85f, 0.4f), 3);
                DrawString(bold, new Vector2(60, 12), TrueName, HorizontalAlignment.Center, size.X - 120, 30, new Color(1f, 0.9f, 0.6f));
            }
        }
        else if (Framed && WindowFrac >= 0) DrawWindowRing();

        if (Stamp != null)
        {
            DrawSetTransformMatrix(baseXf * new Transform2D(-0.35f, size / 2));
            var red = new Color(0.82f, 0.08f, 0.15f, 0.92f);
            float w = bold.GetStringSize(Stamp, HorizontalAlignment.Left, -1, 46).X + 40;
            DrawRect(new Rect2(-w / 2, -40, w, 80), new Color(1, 1, 1, 0.6f));
            DrawRect(new Rect2(-w / 2, -40, w, 80), red, false, 6);
            DrawString(bold, new Vector2(-w / 2 + 20, 16), Stamp, HorizontalAlignment.Left, -1, 46, red);
        }
        DrawSetTransformMatrix(Transform2D.Identity);

        if (Dimmed) DrawRect(new Rect2(Vector2.Zero, size), new Color(0, 0, 0, 0.35f));
    }

    private void DrawEyes(Transform2D baseXf)
    {
        if (V52.HasL1(Spec.LookId))
        {
            V52.DrawL1Face(this, Spec.LookId, baseXf);
            foreach (var it in Spec.Items)
            {
                // The sockets are painted empty: an eye is drawn only where the spec has a pupil.
                var (c, rx, ry) = V52.Socket(Spec.LookId, it.Slot);
                if (it.Kind == ItemKind.EyePupil) V52.DrawPupilEye(this, c, rx, ry, baseXf);
                if (HighlightTargets && it.Kind == ItemKind.EyePupil) V52.RingSocket(this, c, rx, ry, Art.HighlightColor, baseXf);
                if (HighlightOthers && it.Kind == ItemKind.EyeEmpty) V52.RingSocket(this, c, rx, ry, UiKit.Bad, baseXf);
            }
            return;
        }
        bool portrait = Art.HasCastArt(Spec.LookId) && Art.DrawCastFace(this, Spec.LookId, baseXf, Framed ? 2 : 28);
        if (!portrait) Art.DrawCandidateBody(this, 1, Spec.LookId, baseXf);
        foreach (var it in Spec.Items)
        {
            if (portrait)
            {
                // The cast art's sockets are all painted empty: an eye is drawn only where the spec has a pupil.
                var at = Art.CastSocket(Spec.LookId, it.Slot, out float dia);
                if (it.Kind == ItemKind.EyePupil) Art.DrawEyeTex(this, at, dia, baseXf);
                if (HighlightTargets && it.Kind == ItemKind.EyePupil) Ring(baseXf, at, dia * 0.9f, Art.HighlightColor);
                if (HighlightOthers && it.Kind == ItemKind.EyeEmpty) Ring(baseXf, at, dia * 0.9f, UiKit.Bad);
                continue;
            }
            var c = Art.SlotCenter(1, it.Slot);
            Art.DrawItem(this, it.Kind, c, 1f, 0, false, HighlightTargets && it.Kind == ItemKind.EyePupil, baseXf);
        }
    }

    /// <summary>L3: the sweep line across the card, rising from the feet.</summary>
    private void DrawMarker(double cm, Transform2D xf)
    {
        DrawSetTransformMatrix(xf);
        float y = HeightRules.CardY(cm);
        DrawLine(new Vector2(0, y), new Vector2(Art.CardSize.X, y), new Color(0.08f, 0.05f, 0.1f), 9);
        DrawLine(new Vector2(0, y), new Vector2(Art.CardSize.X, y), MarkerColor, 5);
        DrawColoredPolygon(new[] { new Vector2(0, y - 14), new Vector2(22, y), new Vector2(0, y + 14) }, MarkerColor);
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    /// <summary>L3 (v8.3): the target zone follows this candidate's own skull height (± the level's zone): a glowing
    /// bracket on the left edge and a faint band across the card. No scale ticks.</summary>
    private void DrawZone(Transform2D xf)
    {
        DrawSetTransformMatrix(xf);
        float y0 = HeightRules.CardY(Spec.HeightCm + Spec.Level.ZoneHalfCm), y1 = HeightRules.CardY(Spec.HeightCm - Spec.Level.ZoneHalfCm);
        float pulse = 0.5f + 0.5f * Mathf.Sin(_time * 5);
        var lime = new Color(0.83f, 0.93f, 0.2f);
        DrawRect(new Rect2(0, y0, Art.CardSize.X, y1 - y0), new Color(lime, 0.16f + 0.08f * pulse));
        DrawRect(new Rect2(0, y0, 26, y1 - y0), new Color(lime, 0.75f + 0.25f * pulse));
        DrawLine(new Vector2(0, y0), new Vector2(44, y0), new Color(0.1f, 0.08f, 0.12f), 3);
        DrawLine(new Vector2(0, y1), new Vector2(44, y1), new Color(0.1f, 0.08f, 0.12f), 3);
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    /// <summary>Tutorial: a dashed line from the skull top out to the column (CDD L3 tutorial step 3).</summary>
    private void DrawSkullLine(Transform2D xf)
    {
        DrawSetTransformMatrix(xf);
        float y = HeightRules.CardY(Spec.HeightCm);
        var col = new Color(0.83f, 0.93f, 0.2f);
        for (float x = -70; x < Art.CardSize.X * 0.55f; x += 22) DrawLine(new Vector2(x, y), new Vector2(x + 12, y), col, 4);
        DrawCircle(new Vector2(Art.CardSize.X * 0.55f, y), 7, col);
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    private void Ring(Transform2D xf, Vector2 c, float r, Color col)
    {
        DrawSetTransformMatrix(xf);
        DrawArc(c, r, 0, Mathf.Tau, 32, col, 4, true);
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    /// <summary>The answer window: a ring around the frame that empties clockwise; red in the last third.</summary>
    private void DrawWindowRing()
    {
        var m = Art.FrameMargins;
        var r = new Rect2(-m.X - 10, -m.Y - 10, Art.CardSize.X + m.X + m.Z + 20, Art.CardSize.Y + m.Y + m.W + 20);
        var pts = Art.RoundRect(r.Position.X, r.Position.Y, r.End.X, r.End.Y, 24, 8);
        // start at top centre
        var list = pts.ToList();
        int start = 0;
        float best = float.MaxValue;
        for (int i = 0; i < list.Count; i++)
        {
            float d = list[i].DistanceTo(new Vector2(r.GetCenter().X, r.Position.Y));
            if (d < best) { best = d; start = i; }
        }
        var ordered = list.Skip(start).Concat(list.Take(start)).Append(list[start]).ToArray();
        DrawPolyline(ordered, new Color(0.15f, 0.12f, 0.2f, 0.55f), 9, true);
        float frac = Mathf.Clamp(WindowFrac, 0, 1);
        if (frac <= 0) return;
        // total length, then walk the fraction
        float total = 0;
        for (int i = 1; i < ordered.Length; i++) total += ordered[i - 1].DistanceTo(ordered[i]);
        float want = total * frac, acc = 0;
        var part = new List<Vector2> { ordered[0] };
        for (int i = 1; i < ordered.Length && acc < want; i++)
        {
            float seg = ordered[i - 1].DistanceTo(ordered[i]);
            if (acc + seg >= want) { part.Add(ordered[i - 1].Lerp(ordered[i], (want - acc) / seg)); break; }
            part.Add(ordered[i]);
            acc += seg;
        }
        var col = frac < 1f / 3 ? UiKit.Bad : new Color(0.83f, 0.93f, 0.2f);
        if (part.Count >= 2) DrawPolyline(part.ToArray(), col, 7, true);
    }
}
