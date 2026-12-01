namespace Zinder.Core;

/// <summary>Result of one Level 3 measurement (logged as separate fields, CDD II.E).
/// Bands are 1-based; 0 = outside every band (below the first edge or at / above the last).</summary>
public readonly record struct Measurement(double MeasuredCm, int TrueCm, int MeasuredBand, int TrueBand, SwipeDir FiledDir, bool Correct);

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

    /// <summary>Correct ⇔ the marker stopped in the same band as the candidate's true height. The card is always
    /// filed by the true height.</summary>
    public static Measurement Judge(LevelDef level, int trueCm, double measuredCm)
    {
        int mb = BandOf(level, measuredCm), tb = BandOf(level, trueCm);
        return new Measurement(measuredCm, trueCm, mb, tb, level.AnswerForHeight(trueCm).ToDir(), mb != 0 && mb == tb);
    }
}
