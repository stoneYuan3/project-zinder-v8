namespace Zinder.Core;

/// <summary>Result of one Level 3 measurement (logged as a separate event, GDD II.E).</summary>
public readonly record struct Measurement(double MeasuredCm, int TrueCm, double BandMin, double BandMax, SwipeDir FiledDir, bool Correct);

/// <summary>
/// Card geometry for drawing a zombie at a given height and the scale / marker beside it.
/// Shared by the view (drawing) and the tests, so the picture and the rule can never disagree.
/// All Y values are card-local pixels (card 420 x 580, origin top-left). The skull top of a zombie
/// of height h is at <see cref="CardY"/>(h); the marker at value m is drawn at CardY(m).
/// </summary>
public static class HeightRules
{
    public const float CardWidth = 420f;
    public const float CardHeight = 580f;
    /// <summary>Card Y of the zombie's feet (the floor line).</summary>
    public const float FloorY = 560f;
    /// <summary>Card pixels per centimetre: 210 cm = 525 px above the floor.</summary>
    public const float PxPerCm = 2.5f;

    /// <summary>Card Y of a height value (skull top, scale tick or marker).</summary>
    public static float CardY(double cm) => FloorY - (float)cm * PxPerCm;

    /// <summary>A measurement exactly on the band edge counts as inside.</summary>
    public static bool InsideBand(double measuredCm, int trueCm, double toleranceCm) =>
        Math.Abs(measuredCm - trueCm) <= toleranceCm + 1e-6;

    public static Measurement Judge(LevelDef level, int trueCm, double measuredCm)
    {
        bool ok = InsideBand(measuredCm, trueCm, level.ToleranceCm);
        return new Measurement(measuredCm, trueCm, trueCm - level.ToleranceCm, trueCm + level.ToleranceCm,
            level.AnswerForHeight(trueCm).ToDir(), ok);
    }
}
