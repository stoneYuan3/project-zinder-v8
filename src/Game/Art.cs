using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>
/// Placeholder art, drawn procedurally. This is the single replacement point for final art:
/// the same <see cref="DrawItem"/> is used by candidate cards, the right-hand target reference,
/// tutorials and story props, so silhouettes always match the rules.
/// </summary>
public static class Art
{
    static readonly Color Outline = new(0.12f, 0.1f, 0.14f);
    static readonly Color Steel = new(0.8f, 0.83f, 0.88f);
    static readonly Color SteelDark = new(0.6f, 0.64f, 0.7f);
    static readonly Color Hole = new(0.1f, 0.08f, 0.1f);
    public static readonly Color HighlightColor = new(1f, 0.85f, 0.1f);

    // ---------- provided textures (procedural drawing is the fallback) ----------
    private static readonly Dictionary<string, Texture2D?> TexCache = new();

    /// <summary>res://assets/&lt;file&gt; if it exists, else null (callers then draw procedurally).</summary>
    public static Texture2D? TryTex(string file)
    {
        if (TexCache.TryGetValue(file, out var t)) return t;
        var path = "res://assets/" + file;
        t = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
        TexCache[file] = t;
        return t;
    }

    // ---------- primitives ----------
    public static Vector2[] Rect(float x0, float y0, float x1, float y1) =>
        new[] { new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1) };

    public static Vector2[] RoundRect(float x0, float y0, float x1, float y1, float r, int seg = 5)
    {
        r = Mathf.Min(r, Mathf.Min((x1 - x0) / 2, (y1 - y0) / 2));
        var pts = new List<Vector2>();
        void Corner(float cx, float cy, float a0)
        {
            for (int i = 0; i <= seg; i++)
            {
                float a = a0 + Mathf.Pi / 2 * i / seg;
                pts.Add(new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r));
            }
        }
        Corner(x1 - r, y0 + r, -Mathf.Pi / 2);
        Corner(x1 - r, y1 - r, 0);
        Corner(x0 + r, y1 - r, Mathf.Pi / 2);
        Corner(x0 + r, y0 + r, Mathf.Pi);
        return pts.ToArray();
    }

    public static Vector2[] Ellipse(Vector2 c, float rx, float ry, int seg = 28)
    {
        var p = new Vector2[seg];
        for (int i = 0; i < seg; i++)
        {
            float a = Mathf.Tau * i / seg;
            p[i] = c + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry);
        }
        return p;
    }

    public static void Fill(CanvasItem ci, Vector2[] pts, Color fill, Color? outline = null, float w = 3f)
    {
        ci.DrawColoredPolygon(pts, fill);
        if (outline.HasValue && w > 0)
        {
            var closed = new Vector2[pts.Length + 1];
            pts.CopyTo(closed, 0);
            closed[^1] = pts[0];
            ci.DrawPolyline(closed, outline.Value, w, true);
        }
    }

    public static void Circle(CanvasItem ci, Vector2 c, float r, Color fill, Color? outline = null, float w = 3f)
    {
        ci.DrawCircle(c, r, fill);
        if (outline.HasValue && w > 0) ci.DrawArc(c, r, 0, Mathf.Tau, 36, outline.Value, w, true);
    }

    static void ResetXf(CanvasItem ci) => ci.DrawSetTransformMatrix(Transform2D.Identity);

    // ---------- countable items ----------

    static readonly Color Bone = new(0.96f, 0.93f, 0.83f);
    static readonly Color ScarRed = new(0.55f, 0.1f, 0.2f);

    /// <summary>
    /// Draws one item as a stand-alone icon (target reference, tutorials, eyes on procedural faces).
    /// On rib cards the items are drawn in place by <see cref="DrawRibItems"/> instead.
    /// </summary>
    public static void DrawItem(CanvasItem ci, ItemKind kind, Vector2 center, float scale, float rotDeg = 0,
        bool flip = false, bool highlight = false, Transform2D? parent = null)
    {
        var xf = new Transform2D(Mathf.DegToRad(rotDeg), new Vector2(flip ? -scale : scale, scale), 0, center);
        if (parent.HasValue) xf = parent.Value * xf;
        ci.DrawSetTransformMatrix(xf);
        float lw = 3f / Mathf.Max(0.3f, scale);
        switch (kind)
        {
            case ItemKind.EyePupil:
                if (EyeTex != null) ci.DrawTextureRect(EyeTex, new Rect2(-30, -30, 60, 60), false);
                else Eye(ci, true, lw);
                break;
            case ItemKind.EyeEmpty:
                if (EyeTex != null) EmptyAlmond(ci, lw);
                else Eye(ci, false, lw);
                break;
            case ItemKind.Rib: RibShape(ci, 70, 0); break;
            case ItemKind.Scar: ScarShape(ci, 34); break;
            case ItemKind.RibNecklace: NecklaceShape(ci, 60); break;
            case ItemKind.SuspenderStrap:
                StrapShape(ci, new Rect2(-12, -40, 24, 80));
                break;
        }
        if (highlight)
        {
            var ring = Ellipse(Vector2.Zero, 52, 44, 32);
            var closed = ring.Append(ring[0]).ToArray();
            ci.DrawPolyline(closed, new Color(HighlightColor, 0.35f), 14f / scale, true);
            ci.DrawPolyline(closed, HighlightColor, 5f / scale, true);
        }
        ResetXf(ci);
    }

    /// <summary>An empty socket as painted on the cast art: pale almond with a dark lid line.</summary>
    static void EmptyAlmond(CanvasItem ci, float lw)
    {
        var pts = new List<Vector2>();
        for (int i = 0; i <= 16; i++) { float t = i / 16f; pts.Add(new Vector2(-40 + 80 * t, -22 * Mathf.Sin(Mathf.Pi * t))); }
        for (int i = 15; i >= 1; i--) { float t = i / 16f; pts.Add(new Vector2(-40 + 80 * t, 18 * Mathf.Sin(Mathf.Pi * t))); }
        Fill(ci, pts.ToArray(), new Color(0.93f, 0.95f, 1f), Outline, lw * 1.6f);
    }

    static void Eye(CanvasItem ci, bool pupil, float lw)
    {
        Circle(ci, Vector2.Zero, 34, new Color(0.3f, 0.12f, 0.18f), Outline, lw);
        if (pupil)
        {
            Circle(ci, Vector2.Zero, 27, new Color(0.98f, 0.97f, 0.92f));
            Circle(ci, Vector2.Zero, 14, new Color(0.25f, 0.6f, 0.45f));
            Circle(ci, Vector2.Zero, 8, new Color(0.02f, 0.02f, 0.03f));
            Circle(ci, new Vector2(-5, -6), 3.5f, Colors.White);
        }
        else
        {
            Circle(ci, Vector2.Zero, 27, new Color(0.06f, 0.02f, 0.04f));
            ci.DrawArc(Vector2.Zero, 20, Mathf.Pi * 0.15f, Mathf.Pi * 0.85f, 12, new Color(0.22f, 0.08f, 0.12f), 4, true);
        }
    }

    /// <summary>One exposed rib: a thick bone-white bar arching upward, half-length <paramref name="half"/>.</summary>
    static void RibShape(CanvasItem ci, float half, float bend)
    {
        var pts = new List<Vector2>();
        for (int i = 0; i <= 16; i++)
        {
            float t = i / 16f * 2 - 1;
            pts.Add(new Vector2(t * half, (10 + bend) * t * t - 6));
        }
        var arr = pts.ToArray();
        ci.DrawPolyline(arr, Outline, 19, true);
        ci.DrawPolyline(arr, Bone, 13, true);
        ci.DrawCircle(arr[0], 8, Outline);
        ci.DrawCircle(arr[0], 5.5f, Bone);
        ci.DrawCircle(arr[^1], 8, Outline);
        ci.DrawCircle(arr[^1], 5.5f, Bone);
    }

    /// <summary>A stitched scar: thin dark-red line with cross stitches (never bone-coloured).</summary>
    static void ScarShape(CanvasItem ci, float half)
    {
        ci.DrawLine(new Vector2(-half, 0), new Vector2(half, 0), ScarRed, 5, true);
        for (int i = 0; i < 5; i++)
        {
            float x = -half + 6 + i * (2 * half - 12) / 4f;
            ci.DrawLine(new Vector2(x - 4, -9), new Vector2(x + 4, 9), new Color(0.15f, 0.08f, 0.1f), 3, true);
        }
    }

    /// <summary>A necklace of small round bone beads with a tiny skull charm (beads, not bars, so it never reads as ribs).</summary>
    static void NecklaceShape(CanvasItem ci, float half)
    {
        int n = 9;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)(n - 1) * 2 - 1;
            var p = new Vector2(t * half, 22 * (1 - t * t));
            Circle(ci, p, 7, Bone, Outline, 2);
        }
        Circle(ci, new Vector2(0, 36), 11, Bone, Outline, 2);
        Circle(ci, new Vector2(-4, 34), 2.5f, Outline);
        Circle(ci, new Vector2(4, 34), 2.5f, Outline);
    }

    static void StrapShape(CanvasItem ci, Rect2 r)
    {
        Fill(ci, Rect(r.Position.X, r.Position.Y, r.End.X, r.End.Y), new Color(0.55f, 0.18f, 0.32f), Outline, 2);
        float by = r.Position.Y + r.Size.Y * 0.25f;
        Fill(ci, Rect(r.Position.X - 3, by, r.End.X + 3, by + 14), new Color(0.85f, 0.75f, 0.35f), Outline, 2);
    }

    // ---------- candidate geometry ----------

    /// <summary>Card photo size for every level (L3 geometry in <see cref="HeightRules"/> uses the same 420 x 580).</summary>
    public static readonly Vector2 CardSize = new(HeightRules.CardWidth, HeightRules.CardHeight);

    /// <summary>Center of a placement slot in card-local coordinates (L1 procedural sockets, L2 rib rows).</summary>
    public static Vector2 SlotCenter(int level, int slot)
    {
        if (level == 1)
            return slot switch
            {
                0 => new Vector2(145, 200),
                1 => new Vector2(275, 200),
                2 => new Vector2(160, 312),
                _ => new Vector2(260, 312),
            };
        return new Vector2(210, RibTopY + slot * RibStep);
    }

    public static float ItemScale(int level) => 1f;

    // ---------- provided portrait art (level 1 card faces) ----------

    /// <summary>
    /// Level 1 portraits (designer art) with 4 empty eye sockets painted in. Index = lookId % 3; looks 3-5 are the
    /// same portraits mirrored (used by the True Corpse pool).
    /// </summary>
    static readonly string[] CastFiles = { "zombie-eyecount-1.png", "zombie-eyecount-2.png", "zombie-eyecount-3.png" };
    const int CastCount = 3;

    /// <summary>
    /// Painted socket centre (x, y) and eye diameter (z) in source pixels, per slot:
    /// 0 = upper-left, 1 = upper-right, 2 = lower-left, 3 = lower-right. Centres sit in the visible white of each
    /// socket (measured from the art by scanning the white blobs; see #doc/ASSET_MAP.md).
    /// </summary>
    static readonly Vector3[][] CastSockets =
    {
        new Vector3[] { new(157, 236, 34), new(295, 211, 34), new(164, 286, 34), new(301, 266, 34) },   // eyecount-1 (541x708)
        new Vector3[] { new(175, 285, 34), new(287, 243, 34), new(193, 337, 34), new(313, 291, 34) },   // eyecount-2 (561x719)
        new Vector3[] { new(178, 264, 32), new(299, 216, 32), new(196, 295, 32), new(313, 251, 32) },   // eyecount-3 (541x688)
    };

    /// <summary>Source crop (head and shoulders, card aspect 420:580) per portrait; scaled to fill the 420x580 photo.</summary>
    static readonly Rect2[] CastCrops =
    {
        new(45, 0, 370, 511),
        new(70, 20, 370, 511),
        new(85, 0, 370, 511),
    };

    /// <summary>The eye drawn into a socket for every EyePupil item (assets/eye.svg).</summary>
    public static Texture2D? EyeTex => TryTex("eye.svg");

    static Texture2D? CastTex(int lookId) => TryTex(CastFiles[lookId % CastCount]);
    static bool CastMirrored(int lookId) => lookId % (CastCount * 2) >= CastCount;

    /// <summary>True when the portrait art (and the eye) can draw this look; otherwise the procedural candidate is used.</summary>
    public static bool HasCastArt(int lookId) => CastTex(lookId) != null && EyeTex != null;

    /// <summary>
    /// Draws the portrait for a look, clipped to the card's rect (rounded by <paramref name="radius"/>); mirrored looks
    /// flip it. Its painted sockets are all empty; the caller draws the eye only for EyePupil items in CardSpec.Items.
    /// </summary>
    public static bool DrawCastFace(CanvasItem ci, int lookId, Transform2D xf, float radius = 28)
    {
        var tex = CastTex(lookId);
        if (tex == null) return false;
        var crop = CastCrops[lookId % CastCount];
        bool mirror = CastMirrored(lookId);
        var texSize = tex.GetSize();
        var pts = RoundRect(0, 0, CardSize.X, CardSize.Y, radius);
        var uvs = new Vector2[pts.Length];
        var cols = new Color[pts.Length];
        for (int i = 0; i < pts.Length; i++)
        {
            var k = pts[i] / CardSize;
            if (mirror) k.X = 1 - k.X;
            uvs[i] = (crop.Position + k * crop.Size) / texSize;
            cols[i] = Colors.White;
        }
        ci.DrawSetTransformMatrix(xf);
        ci.DrawPolygon(pts, cols, uvs, tex);
        ResetXf(ci);
        return true;
    }

    /// <summary>Card-local centre of a painted socket, and the eye diameter that fits it.</summary>
    public static Vector2 CastSocket(int lookId, int slot, out float diameter)
    {
        int cast = lookId % CastCount;
        var crop = CastCrops[cast];
        float scale = CardSize.X / crop.Size.X;
        var sk = CastSockets[cast][Math.Clamp(slot, 0, 3)];
        var p = (new Vector2(sk.X, sk.Y) - crop.Position) * scale;
        if (CastMirrored(lookId)) p.X = CardSize.X - p.X;
        diameter = sk.Z * scale;
        return p;
    }

    /// <summary>Draws eye.svg centred at <paramref name="center"/> with the given diameter.</summary>
    public static void DrawEyeTex(CanvasItem ci, Vector2 center, float diameter, Transform2D xf)
    {
        var eye = EyeTex;
        if (eye == null) return;
        ci.DrawSetTransformMatrix(xf);
        ci.DrawTextureRect(eye, new Rect2(center - new Vector2(diameter, diameter) / 2, new Vector2(diameter, diameter)), false);
        ResetXf(ci);
    }

    public sealed record Look(Color Skin, Color Hair, Color Shirt, int HairStyle);

    public static readonly Look[] Looks =
    {
        new(new Color(0.55f, 0.72f, 0.5f), new Color(0.12f, 0.1f, 0.12f), new Color(0.55f, 0.15f, 0.2f), 0),
        new(new Color(0.62f, 0.68f, 0.78f), new Color(0.9f, 0.5f, 0.15f), new Color(0.15f, 0.5f, 0.5f), 1),
        new(new Color(0.7f, 0.62f, 0.74f), new Color(0.3f, 0.25f, 0.3f), new Color(0.8f, 0.65f, 0.15f), 2),
        new(new Color(0.8f, 0.82f, 0.6f), new Color(0.95f, 0.45f, 0.7f), new Color(0.15f, 0.2f, 0.45f), 3),
        new(new Color(0.5f, 0.6f, 0.42f), new Color(0.95f, 0.95f, 0.92f), new Color(0.45f, 0.25f, 0.6f), 4),
        new(new Color(0.52f, 0.64f, 0.82f), new Color(0.4f, 0.25f, 0.12f), new Color(0.2f, 0.5f, 0.25f), 1),
        new(new Color(0.72f, 0.66f, 0.58f), new Color(0.75f, 0.15f, 0.12f), new Color(0.4f, 0.42f, 0.45f), 0),
        new(new Color(0.62f, 0.84f, 0.72f), new Color(0.2f, 0.35f, 0.75f), new Color(0.45f, 0.3f, 0.18f), 3),
    };


    /// <summary>L1 fallback face (used only when the eye-count portraits are missing). Hair never covers the sockets.</summary>
    public static void DrawCandidateBody(CanvasItem ci, int level, int lookId, Transform2D xf)
    {
        var look = Looks[lookId % Looks.Length];
        ci.DrawSetTransformMatrix(xf);
        Fill(ci, RoundRect(92, 400, 328, 578, 30), look.Shirt, Outline, 3);
        Fill(ci, Rect(180, 370, 240, 410), look.Skin, Outline, 3);
        Circle(ci, new Vector2(210, 250), 152, look.Skin, Outline, 4);
        DrawHair(ci, look, new Vector2(210, 250), 152, true);
        ci.DrawLine(new Vector2(170, 372), new Vector2(250, 372), Outline, 4, true);
        for (int i = 0; i < 5; i++)
            ci.DrawLine(new Vector2(176 + i * 17, 364), new Vector2(176 + i * 17, 380), Outline, 3, true);
        ResetXf(ci);
    }

    // ---------- L2: torso with a torn-chest window (placeholder art) ----------

    public const float RibTopY = 252, RibStep = 50;
    static readonly Rect2 ChestWindow = new(118, 216, 184, 316);   // ribs are drawn only inside this
    static readonly Vector2[] ScarSpots = { new(78, 300), new(342, 300), new(78, 468), new(342, 468) };

    /// <summary>
    /// L2 candidate: head, coat and a torn-chest window. Ribs sit in separate rows inside the window; scars sit on the
    /// coat outside it, the necklace at the neck and the straps at the coat edges, so no distractor ever overlaps a rib.
    /// </summary>
    public static void DrawTorso(CanvasItem ci, int lookId, Transform2D xf)
    {
        var look = Looks[(lookId + 2) % Looks.Length];
        ci.DrawSetTransformMatrix(xf);
        // coat
        Fill(ci, RoundRect(34, 168, 386, 580, 46), look.Shirt, Outline, 3);
        // neck + head
        Fill(ci, Rect(186, 140, 234, 180), look.Skin, Outline, 3);
        Circle(ci, new Vector2(210, 92), 58, look.Skin, Outline, 3);
        DrawHair(ci, look, new Vector2(210, 92), 58, false);
        Circle(ci, new Vector2(189, 94), 7, Outline);
        Circle(ci, new Vector2(231, 94), 7, Outline);
        ci.DrawArc(new Vector2(210, 114), 15, 0.3f, Mathf.Pi - 0.3f, 10, Outline, 3, true);
        // skin around the window, then the torn opening (jagged edge)
        var w = ChestWindow;
        Fill(ci, RoundRect(w.Position.X - 14, w.Position.Y - 14, w.End.X + 14, w.End.Y + 14, 30), look.Skin, Outline, 3);
        var hole = new List<Vector2>();
        int n = 28;
        for (int i = 0; i < n; i++)
        {
            float a = Mathf.Tau * i / n;
            float j = i % 2 == 0 ? 1f : 0.93f;
            hole.Add(w.GetCenter() + new Vector2(Mathf.Cos(a) * w.Size.X / 2 * j, Mathf.Sin(a) * w.Size.Y / 2 * j));
        }
        Fill(ci, hole.ToArray(), new Color(0.32f, 0.07f, 0.13f), Outline, 3);
        ResetXf(ci);
    }

    /// <summary>Draws a rib card's items in place (same item list the rules count).</summary>
    public static void DrawRibItems(CanvasItem ci, IReadOnlyList<ItemPlacement> items, Transform2D xf, bool highlightRibs = false, bool highlightOthers = false)
    {
        foreach (var it in items)
        {
            switch (it.Kind)
            {
                case ItemKind.Rib:
                {
                    var c = SlotCenter(2, it.Slot);
                    ci.DrawSetTransformMatrix(xf * new Transform2D(Mathf.DegToRad(it.RotationDeg), new Vector2(it.Flip ? -1 : 1, 1), 0, c));
                    RibShape(ci, ChestWindow.Size.X / 2 - 22, 0);
                    if (highlightRibs) ci.DrawArc(Vector2.Zero, 74, 0, Mathf.Tau, 36, HighlightColor, 4, true);
                    break;
                }
                case ItemKind.Scar:
                    ci.DrawSetTransformMatrix(xf * new Transform2D(Mathf.DegToRad(it.RotationDeg + 90), ScarSpots[it.Slot % ScarSpots.Length]));
                    ScarShape(ci, 34);
                    if (highlightOthers) ci.DrawArc(Vector2.Zero, 42, 0, Mathf.Tau, 28, UiKit.Bad, 4, true);
                    break;
                case ItemKind.RibNecklace:
                    ci.DrawSetTransformMatrix(xf * new Transform2D(0, new Vector2(210, 166)));
                    NecklaceShape(ci, 54);
                    if (highlightOthers) ci.DrawArc(new Vector2(0, 18), 64, 0, Mathf.Tau, 28, UiKit.Bad, 4, true);
                    break;
                case ItemKind.SuspenderStrap:
                    ci.DrawSetTransformMatrix(xf);
                    StrapShape(ci, new Rect2(76, 170, 22, 410));
                    StrapShape(ci, new Rect2(322, 170, 22, 410));
                    if (highlightOthers)
                    {
                        ci.DrawRect(new Rect2(70, 170, 34, 400), UiKit.Bad, false, 4);
                        ci.DrawRect(new Rect2(316, 170, 34, 400), UiKit.Bad, false, 4);
                    }
                    break;
            }
        }
        ResetXf(ci);
    }

    // ---------- L3: full-body candidates, scale and marker ----------

    static readonly string[] ZombieFiles = { "zombie-1.png", "zombie-2.png", "zombie-3.png" };

    /// <summary>Visible bounds (alpha &gt; 40) of each sprite in source pixels; the bottom edge is the soles.</summary>
    static readonly Rect2[] ZombieBounds =
    {
        new(15, 9, 559, 1006),    // zombie-1: 580x1024
        new(20, 8, 468, 1007),    // zombie-2: 520x1024
        new(9, 6, 479, 1011),     // zombie-3: 488x1024
    };
    /// <summary>
    /// Top of the skull under the hair (source y), head centre x and head half-width, estimated from the art.
    /// Height is measured to the skull top (GDD: hair and hats don't count). The final art should have a flat skull
    /// line; until then a faint crown line marks it on the card.
    /// </summary>
    static readonly Vector3[] ZombieSkull = { new(55, 235, 105), new(55, 245, 100), new(50, 265, 95) };

    static Texture2D? ZombieTex(int lookId) => TryTex(ZombieFiles[lookId % ZombieFiles.Length]);

    /// <summary>
    /// Draws an L3 candidate whose skull top is exactly at <see cref="HeightRules.CardY"/>(heightCm) and soles on the
    /// floor line, plus a hat or tall hair above the skull (never counts). Falls back to a silhouette of the same height.
    /// </summary>
    public static void DrawHeightCandidate(CanvasItem ci, int lookId, int heightCm, HeadExtra extra, Transform2D xf)
    {
        float skullY = HeightRules.CardY(heightCm), floorY = HeightRules.FloorY;
        float cx = CardSize.X / 2 + 20;   // a little right of centre, clear of the scale
        ci.DrawSetTransformMatrix(xf);
        var tex = ZombieTex(lookId);
        float headX = cx, headHalf = 34;
        if (tex != null)
        {
            int i = lookId % ZombieBounds.Length;
            var bb = ZombieBounds[i];
            var sk = ZombieSkull[i];
            float k = (floorY - skullY) / (bb.End.Y - sk.X);
            var pos = new Vector2(cx - (bb.Position.X + bb.Size.X / 2) * k, floorY - bb.End.Y * k);
            ci.DrawTextureRect(tex, new Rect2(pos, tex.GetSize() * k), false);
            headX = pos.X + sk.Y * k;
            headHalf = sk.Z * k;
        }
        else DrawSilhouette(ci, new Vector2(cx, floorY), floorY - skullY, new Color(0.55f, 0.5f, 0.62f));

        // Decorations above the skull (hat / tall hair) never count toward height.
        switch (extra)
        {
            case HeadExtra.Hat:
                Fill(ci, RoundRect(headX - headHalf * 1.1f, skullY - 8, headX + headHalf * 1.1f, skullY + 2, 4), new Color(0.12f, 0.1f, 0.14f), Outline, 2);
                Fill(ci, Rect(headX - headHalf * 0.6f, skullY - 52, headX + headHalf * 0.6f, skullY - 6), new Color(0.15f, 0.12f, 0.18f), Outline, 2);
                Fill(ci, Rect(headX - headHalf * 0.6f, skullY - 22, headX + headHalf * 0.6f, skullY - 14), new Color(0.75f, 0.15f, 0.3f));
                break;
            case HeadExtra.TallHair:
                Fill(ci, Ellipse(new Vector2(headX, skullY - 26), headHalf * 0.55f, 34), new Color(0.95f, 0.4f, 0.7f), Outline, 2);
                Fill(ci, Ellipse(new Vector2(headX + 6, skullY - 46), headHalf * 0.35f, 18), new Color(0.98f, 0.55f, 0.8f), Outline, 2);
                break;
        }
        // Crown line: a short, faint dotted line across the head at the skull top (placeholder for flat-skull art).
        for (float x = headX - headHalf; x < headX + headHalf; x += 9)
            ci.DrawLine(new Vector2(x, skullY), new Vector2(Mathf.Min(x + 4, headX + headHalf), skullY), new Color(1, 1, 1, 0.75f), 2, true);
        ResetXf(ci);
    }

    /// <summary>Simple standing figure whose head top is exactly <paramref name="height"/> above <paramref name="feet"/>.</summary>
    public static void DrawSilhouette(CanvasItem ci, Vector2 feet, float height, Color col)
    {
        float head = height * 0.13f;
        Circle(ci, new Vector2(feet.X, feet.Y - height + head), head, col, Outline, 2);
        Fill(ci, RoundRect(feet.X - height * 0.14f, feet.Y - height + head * 2.05f, feet.X + height * 0.14f, feet.Y - height * 0.42f, head * 0.5f), col, Outline, 2);
        Fill(ci, RoundRect(feet.X - height * 0.12f, feet.Y - height * 0.44f, feet.X - height * 0.02f, feet.Y, head * 0.3f), col, Outline, 2);
        Fill(ci, RoundRect(feet.X + height * 0.02f, feet.Y - height * 0.44f, feet.X + height * 0.12f, feet.Y, head * 0.3f), col, Outline, 2);
    }

    /// <summary>
    /// The height scale on the card's left edge (scale min..max, ticks every 5 cm, labels every 10) with the client's
    /// range marked in green on the scale itself.
    /// </summary>
    public static void DrawScale(CanvasItem ci, LevelDef level, Transform2D xf)
    {
        ci.DrawSetTransformMatrix(xf);
        var font = GameRoot.I.Theme.GetFont("bold", "Fonts");
        float top = HeightRules.CardY(level.ScaleMaxCm), bottom = HeightRules.CardY(level.ScaleMinCm);
        Fill(ci, RoundRect(2, top - 12, 58, bottom + 12, 8), new Color(0.98f, 0.9f, 0.62f, 0.92f), Outline, 2);
        float ry0 = HeightRules.CardY(level.RangeMax), ry1 = HeightRules.CardY(level.RangeMin);
        ci.DrawRect(new Rect2(48, ry0, 10, ry1 - ry0), new Color(0.16f, 0.55f, 0.3f));
        for (int cm = level.ScaleMinCm; cm <= level.ScaleMaxCm; cm += 5)
        {
            float y = HeightRules.CardY(cm);
            bool major = cm % 10 == 0;
            ci.DrawLine(new Vector2(46 - (major ? 14 : 7), y), new Vector2(46, y), Outline, 2, true);
            if (major) ci.DrawString(font, new Vector2(4, y + 5), cm.ToString(), HorizontalAlignment.Left, -1, 13, Outline);
        }
        // faint floor line under the feet
        ci.DrawLine(new Vector2(70, HeightRules.FloorY + 1), new Vector2(CardSize.X - 24, HeightRules.FloorY + 1), new Color(0.45f, 0.36f, 0.42f, 0.45f), 2, true);
        ResetXf(ci);
    }

    /// <summary>The measuring marker: a line across the card at <paramref name="cm"/>, a pointer on the scale and its value.</summary>
    public static void DrawMarker(CanvasItem ci, double cm, Color col, Transform2D xf, bool showValue = true)
    {
        ci.DrawSetTransformMatrix(xf);
        float y = HeightRules.CardY(cm);
        ci.DrawLine(new Vector2(58, y), new Vector2(CardSize.X - 6, y), new Color(col, 0.9f), 4, true);
        ci.DrawColoredPolygon(new[] { new Vector2(58, y), new Vector2(76, y - 10), new Vector2(76, y + 10) }, col);
        if (showValue)
        {
            var font = GameRoot.I.Theme.GetFont("bold", "Fonts");
            string s = GameRoot.I.F("measure.cm", Math.Round(cm));
            float w = font.GetStringSize(s, HorizontalAlignment.Left, -1, 22).X + 16;
            float x = CardSize.X - w - 6, ty = Mathf.Clamp(y - 34, 2, CardSize.Y - 34);
            Fill(ci, RoundRect(x, ty, x + w, ty + 30, 8), col);
            ci.DrawString(font, new Vector2(x + 8, ty + 23), s, HorizontalAlignment.Left, -1, 22, Colors.White);
        }
        ResetXf(ci);
    }

    /// <summary>Tutorial only: the glowing band (true height ± tolerance) where a release counts.</summary>
    public static void DrawBand(CanvasItem ci, int trueCm, double tol, float pulse, Transform2D xf)
    {
        ci.DrawSetTransformMatrix(xf);
        float y0 = HeightRules.CardY(trueCm + tol), y1 = HeightRules.CardY(trueCm - tol);
        ci.DrawRect(new Rect2(58, y0, CardSize.X - 64, y1 - y0), new Color(0.3f, 0.95f, 0.45f, 0.22f + 0.15f * pulse));
        ci.DrawRect(new Rect2(58, y0, CardSize.X - 64, y1 - y0), new Color(0.2f, 0.7f, 0.35f), false, 2);
        ResetXf(ci);
    }

    /// <summary>Measuring tape icon: a vertical ruler with cm ticks.</summary>
    public static void DrawRuler(CanvasItem ci, Rect2 r)
    {
        Fill(ci, RoundRect(r.Position.X, r.Position.Y, r.End.X, r.End.Y, 6), new Color(0.98f, 0.83f, 0.45f), Outline, 2);
        int n = 10;
        for (int i = 1; i < n; i++)
        {
            float y = r.Position.Y + r.Size.Y * i / n;
            float len = i % 5 == 0 ? r.Size.X * 0.6f : r.Size.X * 0.32f;
            ci.DrawLine(new Vector2(r.Position.X, y), new Vector2(r.Position.X + len, y), Outline, 2, true);
        }
    }

    static void DrawHair(CanvasItem ci, Look look, Vector2 c, float r, bool bigHead)
    {
        // Hair stays above the top of the face so the countable area is never covered.
        float top = c.Y - r;
        float limit = bigHead ? c.Y - r * 0.62f : c.Y - r * 0.5f;   // big head: upper sockets start at c.Y - 0.36r
        switch (look.HairStyle)
        {
            case 0: // spiky
                var spikes = new List<Vector2>();
                int n = 7;
                for (int i = 0; i <= n; i++)
                {
                    float t = (float)i / n;
                    float x = c.X - r * 0.85f + t * r * 1.7f;
                    spikes.Add(new Vector2(x, limit));
                    if (i < n) spikes.Add(new Vector2(x + r * 0.85f / n, top - r * 0.25f));
                }
                spikes.Add(new Vector2(c.X + r * 0.85f, limit + 2));
                Fill(ci, spikes.ToArray(), look.Hair, Outline, 3);
                break;
            case 1: // bob cap (bottom edge stays above `limit`)
                Fill(ci, Ellipse(new Vector2(c.X, top + (limit - top) * 0.45f), r * 0.85f, (limit - top) * 0.55f), look.Hair, Outline, 3);
                break;
            case 2: // bald with stitches
                ci.DrawLine(new Vector2(c.X - r * 0.5f, top + r * 0.2f), new Vector2(c.X + r * 0.4f, top + r * 0.3f), Outline, 3, true);
                for (int i = 0; i < 5; i++)
                {
                    float x = c.X - r * 0.45f + i * r * 0.2f;
                    ci.DrawLine(new Vector2(x, top + r * 0.12f + i * 2), new Vector2(x + 4, top + r * 0.34f + i * 2), Outline, 3, true);
                }
                break;
            case 3: // bun
                Circle(ci, new Vector2(c.X, top - r * 0.12f), r * 0.32f, look.Hair, Outline, 3);
                Fill(ci, Ellipse(new Vector2(c.X, top + (limit - top) * 0.4f), r * 0.8f, (limit - top) * 0.55f), look.Hair, Outline, 3);
                break;
            default: // mohawk
                Fill(ci, RoundRect(c.X - r * 0.14f, top - r * 0.38f, c.X + r * 0.14f, limit, 10), look.Hair, Outline, 3);
                break;
        }
    }

    /// <summary>res://assets/ui/&lt;file&gt; (null when missing; callers fall back to procedural drawing).</summary>
    public static Texture2D? Ui(string file) => TryTex("ui/" + file);

    /// <summary>Draws a texture fitted (aspect kept) and centred in a rect.</summary>
    public static void DrawFit(CanvasItem ci, Texture2D tex, Rect2 r, Color? modulate = null)
    {
        var ts = tex.GetSize();
        float k = Mathf.Min(r.Size.X / ts.X, r.Size.Y / ts.Y);
        var sz = ts * k;
        ci.DrawTextureRect(tex, new Rect2(r.Position + (r.Size - sz) / 2, sz), false, modulate ?? Colors.White);
    }

    // card_frame.png (757x880): the photo window is source (97,92)-(641,774); drawn as a 9-slice at FrameScale so the
    // borders keep their look while the window wraps the unchanged 420x580 card.
    const float FrameScale = 0.55f;
    static readonly float[] FrameSrc = { 97, 92, 757 - 641, 880 - 774 };   // left, top, right, bottom (source px)

    /// <summary>Frame margins around the photo in card pixels (left, top, right, bottom).</summary>
    public static Vector4 FrameMargins => new(FrameSrc[0] * FrameScale, FrameSrc[1] * FrameScale, FrameSrc[2] * FrameScale, FrameSrc[3] * FrameScale);

    /// <summary>Pink of the discovery fill on the frame mat, deeper per tier (designer: 进度，颜色逐渐加深).</summary>
    public static Color DiscoveryTierColor(int tenths) =>
        tenths >= 9 ? new Color(0.78f, 0.22f, 0.5f) : tenths >= 6 ? new Color(0.84f, 0.38f, 0.62f) :
        tenths >= 3 ? new Color(0.87f, 0.5f, 0.72f) : new Color(0.9f, 0.62f, 0.8f);

    /// <summary>
    /// The designer's card frame around a photo at (0,0)-(photo). fill01 of the mat (from the bottom) is painted
    /// in fillCol; the photo window itself stays clean (the photo is drawn over it).
    /// </summary>
    public static void DrawCardFrame(CanvasItem ci, Vector2 photo, float fill01, Color fillCol)
    {
        var tex = Ui("card_frame.png");
        var m = FrameMargins;
        var outer = new Rect2(-m.X, -m.Y, photo.X + m.X + m.Z, photo.Y + m.Y + m.W);
        if (tex == null)
        {
            Fill(ci, RoundRect(outer.Position.X, outer.Position.Y, outer.End.X, outer.End.Y, 8), new Color(0.77f, 0.8f, 0.77f), Outline, 6);
        }
        else
        {
            DrawNine(ci, tex, FrameSrc, outer, photo);
        }
        if (fill01 <= 0) return;
        // Mat = inside the black outline, outside the photo + its blue line.
        var mat = outer.Grow(-12);
        var hole = new Rect2(Vector2.Zero, photo).Grow(6);
        float top = mat.End.Y - mat.Size.Y * Mathf.Clamp(fill01, 0, 1);
        var col = new Color(fillCol, 0.82f);
        void Band(float x0, float y0, float x1, float y1) { if (x1 > x0 && y1 > y0) ci.DrawRect(new Rect2(x0, y0, x1 - x0, y1 - y0), col); }
        Band(mat.Position.X, Mathf.Max(top, hole.End.Y), mat.End.X, mat.End.Y);                                   // below the photo
        Band(mat.Position.X, Mathf.Max(top, hole.Position.Y), hole.Position.X, hole.End.Y);                        // left of it
        Band(hole.End.X, Mathf.Max(top, hole.Position.Y), mat.End.X, hole.End.Y);                                  // right of it
        Band(mat.Position.X, top, mat.End.X, Mathf.Min(hole.Position.Y, mat.End.Y));                               // above it
    }

    // ---------- combo mode (True Corpse): designer combo frame + tap VFX ----------
    // Positions come from #doc/ui-overhaul/designer-annotation/full-combo-frame-example.png (1137x1183), where the
    // combo frame spans ComboExFrame. Each rect is mapped from that example onto the card's frame outer rect.

    static readonly float[] ComboFrameSrc = { 90, 96, 742 - 634, 874 - 776 };   // card_combo_frame.png photo window margins
    static readonly Rect2 ComboExFrame = new(255, 115, 745, 885);
    /// <summary>Example-space top-left + width of each piece (height follows the texture aspect).</summary>
    static readonly Vector3[] ComboPieceAt =
    {
        new(380, 675, 165),   // vfx_0: small heart + spark, bottom-left inside
        new(222, 618, 112),   // vfx_1: two hearts, left edge
        new(775, 498, 133),   // vfx_2: small star, right inside
        new(160, 335, 300),   // vfx_3: big spark, left
        new(805, 58, 262),    // vfx_4: two big hearts, top-right
        new(15, 5, 470),      // vfx_5: skeleton cupid, top-left
        new(822, 712, 195),   // vfx_6: anatomical heart, bottom-right
        new(500, 40, 200), new(40, 900, 200), new(900, 400, 200),   // vfx_7..9: reserved slots for future pieces
    };
    static readonly Vector3 ComboKeyAt = new(250, 893, 780);
    static readonly Vector3 ComboSplashAt = new(155, 828, 960);

    /// <summary>The combo VFX pieces that exist (combo_vfx_0..9.png), in reveal order.</summary>
    public static List<(int index, Texture2D tex)> ComboPieces()
    {
        var list = new List<(int, Texture2D)>();
        for (int i = 0; i < ComboPieceAt.Length; i++)
            if (Ui($"combo_vfx_{i}.png") is { } t) list.Add((i, t));
        return list;
    }

    /// <summary>
    /// How many of the pieces are showing after taps of needed: piece i appears at tap ceil((i+1)*needed/pieces),
    /// so the last one always lands on the final tap whatever the number of pieces.
    /// </summary>
    public static int ComboShown(int taps, int needed, int pieces)
    {
        if (pieces <= 0 || needed <= 0) return 0;
        int n = 0;
        for (int i = 0; i < pieces; i++)
            if (taps >= (int)Math.Ceiling((i + 1) * (double)needed / pieces)) n++;
        return n;
    }

    /// <summary>The combo frame outer rect around a photo at (0,0)-(photo).</summary>
    static Rect2 ComboOuter(Vector2 photo)
    {
        float s = FrameScale;
        return new Rect2(-ComboFrameSrc[0] * s, -ComboFrameSrc[1] * s,
            photo.X + (ComboFrameSrc[0] + ComboFrameSrc[2]) * s, photo.Y + (ComboFrameSrc[1] + ComboFrameSrc[3]) * s);
    }

    /// <summary>Example-space (x, y, width) to a card-local rect for a texture, keeping its aspect.</summary>
    static Rect2 ComboRect(Vector2 photo, Vector3 at, Texture2D tex)
    {
        var outer = ComboOuter(photo);
        var k = outer.Size / ComboExFrame.Size;
        var ts = tex.GetSize();
        float w = at.Z, h = at.Z * ts.Y / ts.X;
        return new Rect2(outer.Position + (new Vector2(at.X, at.Y) - ComboExFrame.Position) * k, new Vector2(w, h) * k);
    }

    static Rect2 Scaled(Rect2 r, float k) => new(r.GetCenter() - r.Size * k / 2, r.Size * k);

    /// <summary>
    /// Behind the frame: the blue splash under the space key. It shows from the first tap and bounces on every tap
    /// (sinceTap = seconds since the last tap).
    /// </summary>
    public static void DrawComboBack(CanvasItem ci, Vector2 photo, int taps, float sinceTap)
    {
        if (taps <= 0 || Ui("combo_vfx_space_key.png") is not { } splash) return;
        float bounce = sinceTap < 0.16f ? 1 + 0.08f * (1 - sinceTap / 0.16f) : 1;
        ci.DrawTextureRect(splash, Scaled(ComboRect(photo, ComboSplashAt, splash), bounce), false);
    }

    /// <summary>The combo frame itself (9-slice like the normal frame), falling back to a pink outline.</summary>
    public static void DrawComboFrame(CanvasItem ci, Vector2 photo)
    {
        var tex = Ui("card_combo_frame.png");
        var outer = ComboOuter(photo);
        if (tex == null)
        {
            Fill(ci, RoundRect(outer.Position.X, outer.Position.Y, outer.End.X, outer.End.Y, 8), new Color(0.66f, 0.25f, 0.5f), Outline, 6);
            return;
        }
        DrawNine(ci, tex, ComboFrameSrc, outer, photo);
    }

    /// <summary>
    /// In front of the photo: the SPACE key (it dips for a moment on each tap) and the VFX pieces revealed so far;
    /// a newly revealed piece pops in. shownAt holds the card time each piece first appeared.
    /// </summary>
    public static void DrawComboFront(CanvasItem ci, Vector2 photo, int taps, int needed, float now, float sinceTap, Dictionary<int, float> shownAt)
    {
        if (Ui("card_combo_space_key.png") is { } key)
        {
            var r = ComboRect(photo, ComboKeyAt, key);
            if (sinceTap < 0.1f) r.Position += new Vector2(0, 6);   // pressed
            ci.DrawTextureRect(key, r, false);
        }
        var pieces = ComboPieces();
        int shown = ComboShown(taps, needed, pieces.Count);
        for (int i = 0; i < shown; i++)
        {
            var (index, tex) = pieces[i];
            if (!shownAt.ContainsKey(index)) shownAt[index] = now;
            float t = Mathf.Clamp((now - shownAt[index]) / 0.18f, 0, 1);
            float k = 0.3f + 0.7f * (1 - (1 - t) * (1 - t)) + (t < 1 ? 0.12f * Mathf.Sin(t * Mathf.Pi) : 0);   // ease out, slight overshoot
            ci.DrawTextureRect(tex, Scaled(ComboRect(photo, ComboPieceAt[index], tex), k), false);
        }
    }

    /// <summary>9-slice draw of a frame texture around a photo; src = left, top, right, bottom margins in source px.</summary>
    static void DrawNine(CanvasItem ci, Texture2D tex, float[] src, Rect2 outer, Vector2 photo)
    {
        var ts = tex.GetSize();
        float[] sx = { 0, src[0], ts.X - src[2], ts.X }, sy = { 0, src[1], ts.Y - src[3], ts.Y };
        float[] dx = { outer.Position.X, 0, photo.X, outer.End.X }, dy = { outer.Position.Y, 0, photo.Y, outer.End.Y };
        for (int j = 0; j < 3; j++)
            for (int i = 0; i < 3; i++)
                ci.DrawTextureRectRegion(tex, new Rect2(dx[i], dy[j], dx[i + 1] - dx[i], dy[j + 1] - dy[j]),
                    new Rect2(sx[i], sy[j], sx[i + 1] - sx[i], sy[j + 1] - sy[j]));
    }

    // ---------- NPCs (placeholder half-body portraits; head centre at c, ~520 units tall at s = 1) ----------

    /// <summary>
    /// Procedural placeholders for the story characters without art yet. Mood: neutral / happy / sad / cry.
    /// Ids: morta, zombella, calla, mortimer, edgar, maggie, player.
    /// </summary>
    public static void DrawNpc(CanvasItem ci, string id, Vector2 c, float s, string mood = "neutral")
    {
        ci.DrawSetTransformMatrix(new Transform2D(0, new Vector2(s, s), 0, c));
        switch (id)
        {
            case "morta": Morta(ci, mood); break;
            case "zombella": Zombella(ci, mood); break;
            case "calla": Calla(ci, mood); break;
            case "mortimer": Mortimer(ci, mood); break;
            case "edgar": Edgar(ci, mood); break;
            case "maggie": Maggie(ci, mood); break;
        }
        ResetXf(ci);
    }

    static void Body(CanvasItem ci, Color shirt, Color skin)
    {
        Fill(ci, new[] { new Vector2(-110, 320), new Vector2(-84, 85), new Vector2(84, 85), new Vector2(110, 320) }, shirt, Outline, 4);
        Fill(ci, Rect(-20, 50, 20, 90), skin, Outline, 3);
    }

    static void Face(CanvasItem ci, Color skin, string mood)
    {
        Circle(ci, Vector2.Zero, 62, skin, Outline, 4);
        Circle(ci, new Vector2(-22, -6), 8, Outline);
        Circle(ci, new Vector2(22, -6), 8, Outline);
        switch (mood)
        {
            case "happy": ci.DrawArc(new Vector2(0, 12), 22, 0.3f, Mathf.Pi - 0.3f, 12, Outline, 4, true); break;
            case "sad":
            case "cry": ci.DrawArc(new Vector2(0, 38), 18, Mathf.Pi + 0.5f, Mathf.Tau - 0.5f, 10, Outline, 4, true); break;
            default: ci.DrawLine(new Vector2(-16, 26), new Vector2(16, 26), Outline, 4, true); break;
        }
        if (mood == "cry")
        {
            ci.DrawLine(new Vector2(-24, 4), new Vector2(-28, 30), new Color(0.4f, 0.7f, 1f), 4, true);
            ci.DrawLine(new Vector2(24, 4), new Vector2(28, 30), new Color(0.4f, 0.7f, 1f), 4, true);
        }
    }

    static void Morta(CanvasItem ci, string mood)
    {
        var skin = new Color(0.76f, 0.66f, 0.82f);
        Body(ci, new Color(0.7f, 0.18f, 0.45f), skin);
        for (int i = 0; i < 9; i++) Circle(ci, new Vector2(-48 + i * 12, 108 - Mathf.Abs(i - 4) * 3), 6, new Color(0.98f, 0.97f, 0.93f), Outline, 1.5f);
        Face(ci, skin, mood == "neutral" ? "happy" : mood);
        Circle(ci, new Vector2(0, -78), 34, new Color(0.55f, 0.5f, 0.62f), Outline, 4);
        Fill(ci, Ellipse(new Vector2(0, -44), 62, 24), new Color(0.55f, 0.5f, 0.62f), Outline, 3);
    }

    static void Zombella(CanvasItem ci, string mood)
    {
        var skin = new Color(0.58f, 0.78f, 0.55f);
        Fill(ci, new[] { new Vector2(-30, -60), new Vector2(30, -60), new Vector2(120, 260), new Vector2(-120, 260) }, new Color(0.1f, 0.1f, 0.12f, 0.5f)); // black veil
        Body(ci, new Color(0.12f, 0.1f, 0.14f), skin);   // torn black wedding dress
        Face(ci, skin, mood);

        Fill(ci, Ellipse(new Vector2(0, -50), 66, 34), new Color(0.35f, 0.75f, 0.72f), Outline, 3);   // teal updo
        Circle(ci, new Vector2(0, -92), 30, new Color(0.35f, 0.75f, 0.72f), Outline, 3);
        for (int i = 0; i < 5; i++) Circle(ci, new Vector2(-22 + i * 11, 170 + (i % 2) * 10), 14, new Color(0.85f, 0.55f, 0.6f), Outline, 2);   // brain bouquet
    }

    static void Calla(CanvasItem ci, string mood)
    {
        var skin = new Color(0.7f, 0.78f, 0.88f);
        Body(ci, new Color(0.1f, 0.1f, 0.16f), skin);    // concert black
        Fill(ci, new[] { new Vector2(-30, 90), new Vector2(0, 130), new Vector2(30, 90) }, new Color(0.9f, 0.9f, 0.95f));   // collar
        Face(ci, skin, mood);
        Fill(ci, Ellipse(new Vector2(0, -42), 64, 26), new Color(0.35f, 0.18f, 0.12f), Outline, 3);
        Circle(ci, new Vector2(0, -88), 30, new Color(0.35f, 0.18f, 0.12f), Outline, 3);   // bun
        // two mallets crossed through the bun
        ci.DrawLine(new Vector2(-60, -130), new Vector2(40, -60), new Color(0.75f, 0.6f, 0.35f), 6, true);
        ci.DrawLine(new Vector2(60, -130), new Vector2(-40, -60), new Color(0.75f, 0.6f, 0.35f), 6, true);
        Circle(ci, new Vector2(-62, -132), 12, new Color(0.85f, 0.25f, 0.35f), Outline, 2);
        Circle(ci, new Vector2(62, -132), 12, new Color(0.85f, 0.25f, 0.35f), Outline, 2);
    }

    static void Mortimer(CanvasItem ci, string mood)
    {
        var skin = new Color(0.68f, 0.7f, 0.66f);
        Body(ci, new Color(0.42f, 0.3f, 0.2f), skin);   // work coat
        for (int i = 0; i < 14; i++) Circle(ci, new Vector2(-70 + (i * 37) % 140, 140 + (i * 53) % 160), 3, new Color(0.9f, 0.8f, 0.55f));   // sawdust
        Fill(ci, new[] { new Vector2(-50, 84), new Vector2(50, 84), new Vector2(20, 260), new Vector2(-6, 260) }, new Color(0.98f, 0.85f, 0.3f), Outline, 2);   // tape measure
        for (int i = 0; i < 8; i++) ci.DrawLine(new Vector2(-30 + i * 8, 100 + i * 20), new Vector2(-22 + i * 8, 100 + i * 20), Outline, 2);
        Face(ci, skin, mood == "neutral" ? "sad" : mood);
        Fill(ci, Ellipse(new Vector2(0, -50), 62, 18), new Color(0.25f, 0.22f, 0.2f), Outline, 3);
        Fill(ci, RoundRect(-70, -64, 70, -48, 6), new Color(0.25f, 0.22f, 0.2f), Outline, 3);   // flat cap brim
    }

    static void Edgar(CanvasItem ci, string mood)
    {
        var skin = new Color(0.62f, 0.7f, 0.82f);
        Body(ci, new Color(0.88f, 0.92f, 0.96f), skin);
        Fill(ci, RoundRect(-60, 120, 60, 320, 10), new Color(0.6f, 0.66f, 0.72f), Outline, 3);   // apron
        Fill(ci, RoundRect(70, 180, 120, 250, 4), new Color(0.85f, 0.8f, 0.6f), Outline, 2);     // labeled notebook
        Face(ci, skin, mood);
        ci.DrawArc(new Vector2(-22, -6), 15, 0, Mathf.Tau, 20, Outline, 3);   // glasses
        ci.DrawArc(new Vector2(22, -6), 15, 0, Mathf.Tau, 20, Outline, 3);
        Fill(ci, Ellipse(new Vector2(0, -50), 60, 18), new Color(0.75f, 0.75f, 0.78f), Outline, 3);
        Fill(ci, RoundRect(-16, -72, 16, -54, 5), new Color(1f, 0.95f, 0.5f), Outline, 2);    // exam lamp
    }

    static void Maggie(CanvasItem ci, string mood)
    {
        var skin = new Color(0.82f, 0.66f, 0.6f);
        Body(ci, new Color(0.35f, 0.55f, 0.75f), skin);
        Fill(ci, RoundRect(-62, 110, 62, 320, 12), new Color(0.9f, 0.88f, 0.8f), Outline, 3);   // apron
        Fill(ci, RoundRect(-30, 200, 0, 230, 4), new Color(0.75f, 0.35f, 0.35f), Outline, 2);   // patch
        Fill(ci, RoundRect(-112, 100, -84, 160, 8), skin, Outline, 2);                          // rolled sleeves
        Fill(ci, RoundRect(84, 100, 112, 160, 8), skin, Outline, 2);
        for (int i = 0; i < 4; i++) DrawPlate(ci, new Vector2(100, 250 - i * 10), 30, false);      // plate stack
        Face(ci, skin, mood);
        Fill(ci, Ellipse(new Vector2(0, -44), 64, 26), new Color(0.6f, 0.3f, 0.15f), Outline, 3);
    }

    // ---------- small props ----------

    public static void DrawFleshIcon(CanvasItem ci, Vector2 c, float r)
    {
        Fill(ci, Ellipse(c, r, r * 0.75f), new Color(0.85f, 0.35f, 0.4f), Outline, 2);
        ci.DrawArc(c + new Vector2(-r * 0.2f, 0), r * 0.45f, 0.5f, 2.6f, 8, new Color(1, 0.75f, 0.75f), 2);
        Circle(ci, c + new Vector2(r * 0.4f, -r * 0.1f), r * 0.18f, new Color(0.98f, 0.9f, 0.85f));
    }

    public static void DrawPlate(CanvasItem ci, Vector2 c, float r, bool broken)
    {
        if (!broken)
        {
            Circle(ci, c, r, new Color(0.97f, 0.97f, 0.95f), Outline, 2);
            ci.DrawArc(c, r * 0.65f, 0, Mathf.Tau, 24, new Color(0.6f, 0.75f, 0.9f), 2);
        }
        else
        {
            Fill(ci, new[] { c + new Vector2(-r, 0), c + new Vector2(-r * 0.2f, -r * 0.9f), c + new Vector2(0, -r * 0.1f), c + new Vector2(-r * 0.3f, r * 0.8f) }, new Color(0.8f, 0.8f, 0.78f, 0.7f), Outline, 1.5f);
            Fill(ci, new[] { c + new Vector2(r * 0.15f, -r * 0.85f), c + new Vector2(r, -r * 0.1f), c + new Vector2(r * 0.4f, r * 0.85f), c + new Vector2(r * 0.1f, 0) }, new Color(0.8f, 0.8f, 0.78f, 0.7f), Outline, 1.5f);
        }
    }

    public static void DrawFolder(CanvasItem ci, Rect2 r, Color? col = null)
    {
        var c = col ?? new Color(0.82f, 0.62f, 0.35f);
        Fill(ci, RoundRect(r.Position.X, r.Position.Y + 18, r.End.X, r.End.Y, 12), c, Outline, 3);
        Fill(ci, RoundRect(r.Position.X, r.Position.Y, r.Position.X + r.Size.X * 0.35f, r.Position.Y + 30, 8), c, Outline, 3);
    }

    public static void DrawTissueBox(CanvasItem ci, Rect2 r, bool hover)
    {
        Fill(ci, RoundRect(r.Position.X, r.Position.Y + 30, r.End.X, r.End.Y, 10), new Color(0.85f, 0.55f, 0.7f), hover ? HighlightColor : Outline, hover ? 5 : 3);
        Fill(ci, RoundRect(r.Position.X + r.Size.X * 0.3f, r.Position.Y + 22, r.End.X - r.Size.X * 0.3f, r.Position.Y + 40, 8), new Color(0.3f, 0.15f, 0.22f));
        DrawTissue(ci, new Vector2(r.GetCenter().X, r.Position.Y + 14), 1f);
    }

    public static void DrawTissue(CanvasItem ci, Vector2 c, float s)
    {
        Fill(ci, new[] { c + new Vector2(-26, 16) * s, c + new Vector2(-14, -22) * s, c + new Vector2(0, -8) * s, c + new Vector2(16, -26) * s, c + new Vector2(26, 16) * s }, Colors.White, Outline, 2);
    }

    public static void DrawMallet(CanvasItem ci, Vector2 head, float rot, bool hover)
    {
        ci.DrawSetTransformMatrix(new Transform2D(rot, head));
        ci.DrawLine(Vector2.Zero, new Vector2(0, 150), new Color(0.75f, 0.6f, 0.35f), 10, true);
        Circle(ci, Vector2.Zero, 22, new Color(0.85f, 0.25f, 0.35f), hover ? HighlightColor : Outline, hover ? 5 : 3);
        ResetXf(ci);
    }

    /// <summary>Four bars; bar <paramref name="lit"/> glows (-1 = none).</summary>
    public static void DrawXylophone(CanvasItem ci, Rect2 r, int lit, bool target)
    {
        Fill(ci, RoundRect(r.Position.X, r.End.Y - 26, r.End.X, r.End.Y, 8), new Color(0.35f, 0.22f, 0.15f), Outline, 3);
        Color[] cols = { new(0.95f, 0.4f, 0.45f), new(0.98f, 0.75f, 0.35f), new(0.45f, 0.8f, 0.5f), new(0.45f, 0.6f, 0.95f) };
        float w = r.Size.X / 4;
        for (int i = 0; i < 4; i++)
        {
            float h = r.Size.Y - 30 - i * 18;
            var bar = new Rect2(r.Position.X + i * w + 8, r.End.Y - 28 - h, w - 16, h);
            Fill(ci, RoundRect(bar.Position.X, bar.Position.Y, bar.End.X, bar.End.Y, 8), i == lit ? Colors.White : cols[i], Outline, 3);
        }
        if (target) ci.DrawRect(r.Grow(10), new Color(HighlightColor, 0.8f), false, 4);
    }

    public static void DrawNameplate(CanvasItem ci, Rect2 r, bool hover)
    {
        Fill(ci, RoundRect(r.Position.X, r.Position.Y, r.End.X, r.End.Y, 8), new Color(0.86f, 0.68f, 0.3f), hover ? HighlightColor : Outline, hover ? 5 : 3);
        Circle(ci, r.Position + new Vector2(12, r.Size.Y / 2), 5, new Color(0.6f, 0.45f, 0.2f));
        Circle(ci, r.End - new Vector2(12, r.Size.Y / 2), 5, new Color(0.6f, 0.45f, 0.2f));
        ci.DrawLine(r.Position + new Vector2(30, r.Size.Y / 2), r.End - new Vector2(30, r.Size.Y / 2), new Color(0.5f, 0.35f, 0.15f), 4, true);
    }

    /// <summary>Coffin lid seen from above; <paramref name="slot"/> is the nameplate spot (outlined when it is the drop target).</summary>
    public static void DrawCoffin(CanvasItem ci, Rect2 r, Rect2 slot, bool plated, bool target)
    {
        float x0 = r.Position.X, x1 = r.End.X, y0 = r.Position.Y, y1 = r.End.Y, w = r.Size.X;
        Fill(ci, new[] { new Vector2(x0 + w * 0.3f, y0), new Vector2(x1 - w * 0.3f, y0), new Vector2(x1, y0 + r.Size.Y * 0.3f), new Vector2(x1 - w * 0.15f, y1), new Vector2(x0 + w * 0.15f, y1), new Vector2(x0, y0 + r.Size.Y * 0.3f) },
            new Color(0.48f, 0.28f, 0.16f), Outline, 4);
        ci.DrawLine(new Vector2(r.GetCenter().X, y0 + 20), new Vector2(r.GetCenter().X, y1 - 20), new Color(0.35f, 0.2f, 0.1f), 3);
        if (plated) DrawNameplate(ci, slot, false);
        else ci.DrawRect(slot, target ? HighlightColor : new Color(0.3f, 0.18f, 0.1f), false, target ? 4 : 2);
    }

    /// <summary>The agency sign plaque (text drawn by the caller from the locale table).</summary>
    public static void DrawSign(CanvasItem ci, Rect2 r, bool permanent)
    {
        Fill(ci, RoundRect(r.Position.X, r.Position.Y, r.End.X, r.End.Y, 14), permanent ? new Color(0.25f, 0.1f, 0.2f) : new Color(0.85f, 0.8f, 0.7f), permanent ? UiKit.Gold : Outline, 4);
    }
}
