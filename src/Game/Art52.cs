using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>
/// CDD V5.2 art batch (assets/v52, imported from #doc/asset-1201): character art, the three card kinds, the L3
/// tombstone column, props and screen backgrounds. Everything falls back to the older procedural drawing when a file
/// is missing. Card geometry for L3 is shared with <see cref="HeightRules"/> so the picture and the rule never disagree.
/// </summary>
public static class V52
{
    public static Texture2D? Tex(string file) => Art.TryTex("v52/" + file);

    static readonly Color Ink = new(0.08f, 0.06f, 0.1f);

    // ------------------------------------------------------------------ characters

    /// <summary>Dialogue / staff-room portrait by speaker id (one image per character; mood variants pending art).</summary>
    public static Texture2D? Character(string id) => id switch
    {
        "morta" => Tex("char/morta.png") ?? Art.TryTex("aunt.png"),
        "zombella" => Tex("char/zombella.png") ?? Art.Ui("client_1.png"),
        "calla" => Tex("char/calla.png"),
        "mortimer" => Tex("char/mortimer.png"),
        "edgar" => Tex("char/edgar.png"),
        "maggie" => Tex("char/maggie.png"),
        "s1" => Tex("char/s1.png"),
        "s2" => Tex("char/s2.png"),
        "s3" => Tex("char/s3.png"),
        _ => null,
    };

    /// <summary>The client as drawn in the left column during play (Zombella has a dedicated in-game crop).</summary>
    public static Texture2D? PlayClient(string id) => id == "zombella" ? Tex("char/zombella_play.png") ?? Character(id) : Character(id);

    /// <summary>Draws the part of <paramref name="src"/> (source px, may extend past the texture) into <paramref name="dst"/>,
    /// clipping both to the texture so nothing is stretched.</summary>
    public static void DrawCropped(CanvasItem ci, Texture2D tex, Rect2 src, Rect2 dst, Color? mod = null)
    {
        var ts = tex.GetSize();
        var clipped = src.Intersection(new Rect2(Vector2.Zero, ts));
        if (clipped.Size.X <= 0 || clipped.Size.Y <= 0) return;
        var k = dst.Size / src.Size;
        var d = new Rect2(dst.Position + (clipped.Position - src.Position) * k, clipped.Size * k);
        ci.DrawTextureRectRegion(tex, d, clipped, mod ?? Colors.White);
    }

    // ------------------------------------------------------------------ L1: full-body candidates cropped to the face

    /// <summary>Painted eye sockets per L1 candidate (source px of assets/v52/l1/cand_N.png): centre, half-width,
    /// half-height. Slot 0 upper-left, 1 upper-right, 2 lower-left, 3 lower-right. Only these 4 face sockets are eye
    /// positions (v8.4): the white oval under the mouth is NOT a socket.</summary>
    static readonly (Vector2 c, float rx, float ry)[][] Sockets =
    {
        new[] { (new Vector2(352, 224), 32f, 11f), (new Vector2(462, 221), 35f, 11f), (new Vector2(350, 284), 25f, 9f), (new Vector2(464, 282), 29f, 10f) },
        new[] { (new Vector2(393, 173), 35f, 13f), (new Vector2(517, 169), 39f, 13f), (new Vector2(392, 242), 28f, 11f), (new Vector2(522, 237), 32f, 12f) },
        new[] { (new Vector2(335, 222), 34f, 12f), (new Vector2(457, 215), 37f, 12f), (new Vector2(336, 291), 24f, 11f), (new Vector2(462, 284), 29f, 12f) },
    };

    /// <summary>The white oval under the mouth (looks like an eye socket). Painted over with the candidate's skin
    /// colour until the art is replaced; the mouth above it is left alone.</summary>
    static readonly (Vector2 c, float rx, float ry, Color skin)[] ChinOval =
    {
        (new Vector2(409, 364), 22f, 8f, Color.Color8(187, 162, 173)),
        (new Vector2(463, 330), 25f, 9f, Color.Color8(158, 179, 169)),
        (new Vector2(403, 371), 20f, 9f, Color.Color8(168, 170, 134)),
    };

    const float FaceCropW = 470f;
    static Rect2 FaceCrop(int look)
    {
        var s = Sockets[look];
        float midX = (s[0].c.X + s[1].c.X) / 2, eyeY = (s[0].c.Y + s[1].c.Y) / 2;
        float h = FaceCropW * Art.CardSize.Y / Art.CardSize.X;
        return new Rect2(midX - FaceCropW / 2, eyeY - h * 0.36f, FaceCropW, h);
    }

    public static bool HasL1(int look) => look >= 0 && look < Sockets.Length && Tex($"l1/cand_{look + 1}.png") != null;

    /// <summary>Card-local socket centre and radii.</summary>
    public static (Vector2 c, float rx, float ry) Socket(int look, int slot)
    {
        var crop = FaceCrop(look);
        float k = Art.CardSize.X / crop.Size.X;
        var s = Sockets[look][Math.Clamp(slot, 0, Sockets[look].Length - 1)];
        return ((s.c - crop.Position) * k, s.rx * k, s.ry * k);
    }

    public static void DrawL1Face(CanvasItem ci, int look, Transform2D xf)
    {
        var tex = Tex($"l1/cand_{look + 1}.png");
        if (tex == null) return;
        ci.DrawSetTransformMatrix(xf);
        ci.DrawRect(new Rect2(Vector2.Zero, Art.CardSize), new Color(0.86f, 0.84f, 0.9f));
        var crop = FaceCrop(look);
        DrawCropped(ci, tex, crop, new Rect2(Vector2.Zero, Art.CardSize));
        // cover the chin oval (incl. its outline) so it can never read as an eye
        float k = Art.CardSize.X / crop.Size.X;
        var o = ChinOval[look];
        ci.DrawColoredPolygon(Art.Ellipse((o.c - crop.Position) * k, (o.rx + 5) * k, (o.ry + 5) * k, 24), o.skin);
        ci.DrawSetTransformMatrix(Transform2D.Identity);
    }

    /// <summary>An eye with a pupil drawn into a painted socket (empty sockets stay as painted).</summary>
    public static void DrawPupilEye(CanvasItem ci, Vector2 c, float rx, float ry, Transform2D xf)
    {
        ci.DrawSetTransformMatrix(xf);
        var white = Art.Ellipse(c, rx * 0.97f, ry * 0.97f, 28);
        ci.DrawColoredPolygon(white, new Color(0.97f, 0.95f, 0.86f));
        float ir = ry * 0.95f;
        ci.DrawCircle(c + new Vector2(0, ry * 0.05f), ir, new Color(0.84f, 0.71f, 0.36f));
        ci.DrawCircle(c + new Vector2(0, ry * 0.1f), ir * 0.55f, Ink);
        ci.DrawCircle(c + new Vector2(-ir * 0.3f, -ir * 0.25f), ir * 0.18f, new Color(1, 1, 1, 0.9f));
        ci.DrawPolyline(white.Append(white[0]).ToArray(), Ink, 2.5f, true);
        ci.DrawSetTransformMatrix(Transform2D.Identity);
    }

    public static void RingSocket(CanvasItem ci, Vector2 c, float rx, float ry, Color col, Transform2D xf)
    {
        ci.DrawSetTransformMatrix(xf);
        var pts = Art.Ellipse(c, rx + 9, ry + 9, 28);
        ci.DrawPolyline(pts.Append(pts[0]).ToArray(), col, 4, true);
        ci.DrawSetTransformMatrix(Transform2D.Identity);
    }

    // ------------------------------------------------------------------ L2: the X-ray as delivered (4 / 5 / 6 ribs)

    public static readonly Color XrayBg = new(20 / 255f, 30 / 255f, 56 / 255f);
    /// <summary>The square X-ray fitted to the card width, centred vertically.</summary>
    public static Rect2 XrayRect => new(0, (Art.CardSize.Y - Art.CardSize.X) / 2, Art.CardSize.X, Art.CardSize.X);

    public static bool HasXray(int count) => Tex($"l2/xray_{count}.png") != null;

    public static void DrawXray(CanvasItem ci, int count, Transform2D xf)
    {
        ci.DrawSetTransformMatrix(xf);
        ci.DrawRect(new Rect2(Vector2.Zero, Art.CardSize), XrayBg);
        var tex = Tex($"l2/xray_{Math.Clamp(count, 4, 6)}.png");
        if (tex != null) ci.DrawTextureRect(tex, XrayRect, false);
        ci.DrawSetTransformMatrix(Transform2D.Identity);
    }

    /// <summary>Bright-rib spots on the X-ray (fractions of the square image) in the order they appear with the count:
    /// 4 = both upper pairs, 5 adds lower-left, 6 adds lower-right.</summary>
    static readonly Vector2[] RibSpots = { new(0.29f, 0.42f), new(0.71f, 0.42f), new(0.29f, 0.555f), new(0.71f, 0.555f), new(0.28f, 0.69f), new(0.72f, 0.69f) };
    static readonly Vector2[] NotRibSpots = { new(0.5f, 0.55f), new(0.69f, 0.48f) };   // spine, heart

    static Vector2 XrayPoint(Vector2 f) => XrayRect.Position + f * XrayRect.Size;

    public static void RingRibs(CanvasItem ci, int count, bool ribs, bool others, Transform2D xf)
    {
        ci.DrawSetTransformMatrix(xf);
        float w = XrayRect.Size.X;
        if (ribs)
            for (int i = 0; i < Math.Min(count, RibSpots.Length); i++)
            {
                var pts = Art.Ellipse(XrayPoint(RibSpots[i]), w * 0.19f, w * 0.05f, 28);
                ci.DrawPolyline(pts.Append(pts[0]).ToArray(), Art.HighlightColor, 4, true);
            }
        if (others)
        {
            var spine = Art.Ellipse(XrayPoint(NotRibSpots[0]), w * 0.06f, w * 0.4f, 28);
            ci.DrawPolyline(spine.Append(spine[0]).ToArray(), UiKit.Bad, 4, true);
            var heart = Art.Ellipse(XrayPoint(NotRibSpots[1]), w * 0.1f, w * 0.14f, 28);
            ci.DrawPolyline(heart.Append(heart[0]).ToArray(), UiKit.Bad, 4, true);
        }
        ci.DrawSetTransformMatrix(Transform2D.Identity);
    }

    // ------------------------------------------------------------------ L3: full-body candidates + tombstone column

    /// <summary>Skull-top offset from the top of each trimmed sprite (fraction of its height): the hair above it
    /// never counts toward the height (CDD II.K).</summary>
    static readonly float[] SkullTop = { 0.035f, 0.03f, 0.05f, 0.035f, 0.03f, 0.03f };

    public static bool HasL3(int look) => Tex($"l3/cand_{look + 1}.png") != null;

    /// <summary>Draws a candidate whose skull top is exactly at <see cref="HeightRules.CardY"/>(height) and whose
    /// soles are on the ground line, plus an optional tall hat (0) or tall hair (1) that adds nothing to the height.</summary>
    public static void DrawL3Candidate(CanvasItem ci, int look, int heightCm, int? hat, Transform2D xf)
    {
        var tex = Tex($"l3/cand_{look % SkullTop.Length + 1}.png");
        if (tex == null) return;
        ci.DrawSetTransformMatrix(xf);
        var ts = tex.GetSize();
        float off = SkullTop[look % SkullTop.Length];
        float skullY = HeightRules.CardY(heightCm), floor = HeightRules.FloorY;
        // sprite height H with skull at top + off*H and soles at bottom: (1 - off) * H = floor - skullY
        float h = (floor - skullY) / (1 - off);
        float w = ts.X * h / ts.Y;
        float cx = Art.CardSize.X * 0.55f;
        var r = new Rect2(cx - w / 2, floor - h, w, h);
        ci.DrawTextureRect(tex, r, false);
        if (hat is int kind)
        {
            float headW = w * 0.55f;
            var top = new Vector2(cx, r.Position.Y + 4);
            if (kind == 0)
            {
                var hatCol = new Color(0.14f, 0.1f, 0.16f);
                ci.DrawRect(new Rect2(top.X - headW * 0.62f, top.Y - 10, headW * 1.24f, 14), hatCol);
                ci.DrawRect(new Rect2(top.X - headW * 0.38f, top.Y - 78, headW * 0.76f, 72), hatCol);
                ci.DrawRect(new Rect2(top.X - headW * 0.38f, top.Y - 26, headW * 0.76f, 10), new Color(0.6f, 0.15f, 0.25f));
            }
            else
            {
                var hair = Art.Ellipse(top + new Vector2(0, -36), headW * 0.42f, 46, 24);
                ci.DrawColoredPolygon(hair, new Color(0.3f, 0.18f, 0.12f));
                ci.DrawPolyline(hair.Append(hair[0]).ToArray(), Ink, 3, true);
            }
        }
        ci.DrawSetTransformMatrix(Transform2D.Identity);
    }

    /// <summary>
    /// The tombstone column (CDD II.E / III.C5): 5 stones stacked from the ground to 200 cm (40 cm each, slightly
    /// overlapping), band lines every 10 cm from 150 to 200, the requested band glowing, and the band the marker is in
    /// lit. <paramref name="groundY"/> / <paramref name="pxPerCm"/> map cm to this canvas (shared with the card).
    /// <paramref name="stacked"/> (0..5) draws the stack-up animation; <paramref name="bandsLit"/> (0..5) the sweep.
    /// </summary>
    public static void DrawTombstones(CanvasItem ci, LevelDef level, float x, float width, float groundY, float pxPerCm,
        double? markerCm, float stacked = 5f, float bandsLit = 5f, float pulse = 0.5f)
    {
        var tex = Tex("l3/tombstone.png");
        float Y(double cm) => groundY - (float)cm * pxPerCm;
        int n = level.TombstoneCount;
        for (int i = 0; i < n; i++)
        {
            float vis = Mathf.Clamp(stacked - i, 0, 1);
            if (vis <= 0) break;
            float bottom = Y(i * level.TombstoneCm) + 6, top = Y((i + 1) * level.TombstoneCm) - 14;
            float drop = (1 - vis) * 60;
            var r = new Rect2(x, top - drop, width, bottom - top);
            var mod = new Color(1, 1, 1, vis);
            if (tex != null) ci.DrawTextureRect(tex, r, false, mod);
            else Art.Fill(ci, Art.RoundRect(r.Position.X, r.Position.Y, r.End.X, r.End.Y, 18), new Color(0.45f, 0.3f, 0.55f, vis), Ink, 3);
        }
        if (stacked < n) return;
        var e = level.BandEdgesCm;
        int target = level.TargetBand;
        int markerBand = markerCm is { } m ? HeightRules.BandOf(level, m) : 0;
        for (int b = 1; b < e.Length; b++)
        {
            if (b > bandsLit + 0.001f) break;
            var band = new Rect2(x - 6, Y(e[b]), width + 12, (e[b] - e[b - 1]) * pxPerCm);
            if (b == target) ci.DrawRect(band, new Color(0.83f, 0.93f, 0.2f, 0.32f + 0.18f * pulse));
            if (b == markerBand) ci.DrawRect(band, new Color(1f, 0.55f, 0.75f, 0.45f));
        }
        var lineCol = new Color(0.97f, 0.95f, 0.9f, 0.95f);
        for (int i = 0; i < e.Length; i++)
        {
            if (i > bandsLit + 0.001f) break;
            float y = Y(e[i]);
            ci.DrawLine(new Vector2(x - 10, y), new Vector2(x + width + 10, y), Ink, 6);
            ci.DrawLine(new Vector2(x - 10, y), new Vector2(x + width + 10, y), lineCol, 3);
        }
        if (bandsLit >= e.Length - 1)
        {
            float y0 = Y(e[target]), y1 = Y(e[target - 1]);
            ci.DrawRect(new Rect2(x - 8, y0, width + 16, y1 - y0), new Color(0.83f, 0.93f, 0.2f, 0.9f), false, 4);
        }
    }

    // ------------------------------------------------------------------ props

    public static Texture2D? Prop(string id) => id switch
    {
        "bouquet" => Tex("prop/bouquet.png"),
        "handkerchief" => Tex("prop/handkerchief.png"),
        "photo" => Tex("prop/family_photo.png"),
        "xylophone" => Tex("prop/xylophone.png"),
        "mallet" => Tex("prop/mallet.png"),
        "tape" => Tex("prop/tape.png"),
        "coffin_lid" => Tex("prop/coffin_lid.png"),
        "nameplate" => Tex("prop/nameplate.png"),
        "nail" => Tex("prop/nail.png"),
        "coffin_sketch" => Tex("prop/coffin_sketch.png"),
        "ring" => Tex("prop/ring.png"),
        "postcard_front" => Tex("prop/postcard_front.png"),
        "s1" or "s2" or "s3" => Character(id),
        "folder4" => Tex("ui/folder_special.png"),
        _ => null,
    };
}
