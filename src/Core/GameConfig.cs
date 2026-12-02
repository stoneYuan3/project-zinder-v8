namespace Zinder.Core;

/// <summary>
/// Global tunables (GDD II.J, II.I, II.C). Per-level values live in <see cref="Levels"/> (one data record per level).
/// Every value here is a static property so the hidden tuning file data/variants.json can override it
/// (see <see cref="VariantConfig"/>). <see cref="ResetDefaults"/> restores the values below.
/// All values are placeholders for tuning (GDD VI.E).
/// </summary>
public static class GameConfig
{
    // ---- Per-level overrides (null = use the level record) ----
    public static double? MainSeconds { get; set; }
    public static double? ChaosSeconds { get; set; }
    public static int? ArchiveGoal { get; set; }
    public static double? AnswerWindowSeconds { get; set; }
    public static int? StreakTarget { get; set; }
    public static int? ChaosThreshold { get; set; }
    public static double? MarkerSpeedCmPerSec { get; set; }
    public static double? ZoneHalfCm { get; set; }
    /// <summary>L3 tutorial slow practice speed.</summary>
    public static double TutorialSlowCmPerSec { get; set; } = 60;
    /// <summary>Story prop display frame scale (v8.4: 85 % of the v8.3 size, tunable).</summary>
    public static float PropFrameScale { get; set; } = 0.85f;

    // ---- Flesh (GDD II.J) ----
    public static int FleshPerCorrect { get; set; } = 2;
    public static int FleshPerWrong { get; set; } = 1;          // lost per wrong judgment / mismeasure (run Flesh never < 0)
    public static int FleshPerArchive { get; set; } = 10;
    public static int FleshClear { get; set; } = 20;
    public static int FleshFirstClear { get; set; } = 30;

    // ---- Archiving: Killer Love Tapping Time (GDD II.G) ----
    public static int ArchiveTapsNeeded { get; set; } = 10;
    public static double ArchiveSecondsStandard { get; set; } = 5.0;
    public static double ArchiveSecondsAssist { get; set; } = 8.0;

    // ---- Employees (GDD II.I). Index = employee level 0..3 (0 = not recruited). ----
    public const int StaffMaxLevel = 3;
    public static int[] EdgarStreakBonus { get; set; } = { 0, 1, 2, 3 };
    public static int[] MaggieCharges { get; set; } = { 0, 1, 2, 3 };
    /// <summary>Cost to upgrade FROM level i (index 1 = Lv1 -> Lv2, index 2 = Lv2 -> Lv3).</summary>
    public static int[] UpgradeCost { get; set; } = { 0, 100, 180 };
    public static int StreakMin { get; set; } = 5;

    // ---- Measurement (GDD II.C / II.E) ----
    /// <summary>A Space press released sooner than this is ignored (no measurement, the player can try again).</summary>
    public static double MeasureMinHoldSeconds { get; set; } = 0.1;

    // ---- Deck / pacing ----
    public static double CardEnterSeconds { get; set; } = 0.2;
    public static int EasyCardCount { get; set; } = 6;
    public static int MaxSameDirectionRun { get; set; } = 2;
    public static int MaxNotEqualRun { get; set; } = 3;
    public static int RecentUniqueWindow { get; set; } = 6;
    public static double CountdownSeconds { get; set; } = 3.0;

    /// <summary>Hidden batch composition: 2 fewer / 2 equal / 2 more.</summary>
    public const int BatchSize = 6;

    public static int EdgarBonus(int level) => EdgarStreakBonus[Math.Clamp(level, 0, EdgarStreakBonus.Length - 1)];
    public static int MaggieChargesFor(int level) => MaggieCharges[Math.Clamp(level, 0, MaggieCharges.Length - 1)];

    /// <summary>Restores every tunable to its default.</summary>
    public static void ResetDefaults()
    {
        MainSeconds = null;
        ChaosSeconds = null;
        ArchiveGoal = null;
        AnswerWindowSeconds = null;
        StreakTarget = null;
        ChaosThreshold = null;
        MarkerSpeedCmPerSec = null;
        ZoneHalfCm = null;
        TutorialSlowCmPerSec = 60;
        PropFrameScale = 0.85f;
        FleshPerCorrect = 2;
        FleshPerWrong = 1;
        FleshPerArchive = 10;
        FleshClear = 20;
        FleshFirstClear = 30;
        ArchiveTapsNeeded = 10;
        ArchiveSecondsStandard = 5.0;
        ArchiveSecondsAssist = 8.0;
        EdgarStreakBonus = new[] { 0, 1, 2, 3 };
        MaggieCharges = new[] { 0, 1, 2, 3 };
        UpgradeCost = new[] { 0, 100, 180 };
        StreakMin = 5;
        MeasureMinHoldSeconds = 0.1;
        CardEnterSeconds = 0.2;
        EasyCardCount = 6;
        MaxSameDirectionRun = 2;
        MaxNotEqualRun = 3;
        RecentUniqueWindow = 6;
        CountdownSeconds = 3.0;
    }
}
