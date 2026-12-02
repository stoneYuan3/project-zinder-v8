namespace Zinder.Core;

/// <summary>Result of one Level 3 measurement (logged as separate fields). The zone is centred on the candidate's
/// true skull height; its height is the card's own <see cref="CardSpec.ZoneCm"/> (v8.5).</summary>
public readonly record struct Measurement(double MeasuredCm, int TrueCm, double ZoneMin, double ZoneMax, SwipeDir FiledDir, bool Correct);

/// <summary>
/// Band measuring (CDD V5.2 II.E) and the card geometry shared by the view and the tests, so the picture and the
/// rule can never disagree. The candidate, the tombstones and the band lines share one ground line and one cm scale.
/// All Y values are card-local pixels (card 420 x 580, origin top-left); the skull top of a candidate of height h is
/// at <see cref="CardY"/>(h) and the marker at value m is drawn at CardY(m).
/// </summary>
public static class HeightRules
{
    public const float CardWidth = 420f;
    public const float CardHeight = 580f;
    /// <summary>Card Y of the ground line (the candidate's feet and the bottom tombstone).</summary>
    public const float FloorY = 560f;
    /// <summary>Card pixels per centimetre: 210 cm = 525 px above the ground.</summary>
    public const float PxPerCm = 2.5f;

    /// <summary>Card Y of a height value (skull top, band line or marker).</summary>
    public static float CardY(double cm) => FloorY - (float)cm * PxPerCm;

    /// <summary>1-based band for a value: lower edge inclusive, upper exclusive. 0 = no band.</summary>
    public static int BandOf(LevelDef level, double cm)
    {
        var e = level.BandEdgesCm;
        for (int b = 1; b < e.Length; b++)
            if (cm >= e[b - 1] - 1e-9 && cm < e[b] - 1e-9) return b;
        return 0;
    }

    /// <summary>The glowing zone: <paramref name="zoneCm"/> tall, centred on the skull top.</summary>
    public static (double min, double max) Zone(int trueCm, double zoneCm) => (trueCm - zoneCm / 2, trueCm + zoneCm / 2);

    /// <summary>Correct ⇔ the line is inside the zone at the moment of the press (edges inclusive). Judged by the
    /// line's position, never by whether a frame touched the zone. The card is always filed by the true height
    /// against the client's range.</summary>
    public static Measurement Judge(LevelDef level, int trueCm, double zoneCm, double measuredCm)
    {
        var (lo, hi) = Zone(trueCm, zoneCm);
        bool ok = measuredCm >= lo - 1e-6 && measuredCm <= hi + 1e-6;
        return new Measurement(measuredCm, trueCm, lo, hi, level.AnswerForHeight(trueCm).ToDir(), ok);
    }

    public static Measurement Judge(CardSpec card, double measuredCm) => Judge(card.Level, card.HeightCm, card.ZoneCm, measuredCm);

    /// <summary>
    /// Where the line starts on a card: <see cref="LevelDef.StartOffsetMinCm"/>–<see cref="LevelDef.StartOffsetMaxCm"/>
    /// away from the nearer zone edge, above or below at random, moving toward the zone (+1 = up, −1 = down). A side
    /// that would leave the 0–220 range is swapped for the other; if neither fits, the start is clamped into range.
    /// </summary>
    public static (double startCm, int dir) PickStart(LevelDef level, int trueCm, double zoneCm, Random rng)
    {
        var (lo, hi) = Zone(trueCm, zoneCm);
        double off = level.StartOffsetMinCm + rng.NextDouble() * (level.StartOffsetMaxCm - level.StartOffsetMinCm);
        bool above = rng.Next(2) == 1;
        double Start(bool up) => up ? hi + off : lo - off;
        bool Fits(double cm) => cm >= level.MarkerMinCm && cm <= level.MarkerMaxCm;
        if (!Fits(Start(above))) above = !above;
        double s = Math.Clamp(Start(above), level.MarkerMinCm, level.MarkerMaxCm);
        return (s, above ? -1 : +1);
    }

    /// <summary>Moves the line <paramref name="distanceCm"/> along its direction, bouncing off both ends of the range
    /// (any number of times). Pure function of time and speed, so frame rate never changes where the line is.</summary>
    public static (double cm, int dir) Advance(double cm, int dir, double distanceCm, double min, double max)
    {
        if (max <= min) return (min, dir);
        double left = Math.Max(0, distanceCm);
        while (left > 1e-9)
        {
            double room = dir > 0 ? max - cm : cm - min;
            if (left <= room) { cm += dir * left; break; }
            cm = dir > 0 ? max : min;
            left -= room;
            dir = -dir;
        }
        return (cm, dir);
    }
}
