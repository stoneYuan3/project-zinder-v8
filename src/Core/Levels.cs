namespace Zinder.Core;

public enum ItemKind
{
    EyePupil,        // L1 target: an eye with a pupil
    EyeEmpty,        // L1 distractor: an empty socket, never counts
    Rib,             // L2 target: an exposed rib
    Scar,            // L2 distractor: stitched scar
    RibNecklace,     // L2 distractor: a necklace of small bones
    SuspenderStrap,  // L2 distractor: suspender straps
}

/// <summary>L3 decorations above the skull. They never count toward height.</summary>
public enum HeadExtra { None, Hat, TallHair }

/// <summary>Per-level Chaos effect (GDD II.H / II.K).</summary>
public enum ChaosEffect { Petals, MusicNotes, RushOrder }

/// <summary>How a level's cards are judged (GDD II.B modules).</summary>
public enum Mechanic { CountClassify, RangeMeasure }

public enum Answer { More, Equal, Less }

public enum SwipeDir { None, Left, Up, Right, Down }

public static class AnswerExt
{
    /// <summary>GDD II.D: MORE -> LEFT (← / A), EQUAL -> UP (↑ / W), LESS -> RIGHT (→ / D). Same in every level
    /// (L3 auto-files: above range -> left, in range -> up, below range -> right).</summary>
    public static SwipeDir ToDir(this Answer a) => a switch
    {
        Answer.More => SwipeDir.Left,
        Answer.Equal => SwipeDir.Up,
        _ => SwipeDir.Right,
    };
}

public sealed class TrueCandidateDef
{
    public required string Id { get; init; }        // unique identity, also the locale key for the name
    public required int LookId { get; init; }
}

/// <summary>
/// One level = one data record (GDD IV.B). A new level needs new values and art, not new rules.
/// </summary>
public sealed record LevelDef
{
    public required int Number { get; init; }
    public required string NarrativeId { get; init; }
    /// <summary>Speaker / portrait id of the client (zombella, calla, mortimer).</summary>
    public required string ClientId { get; init; }
    public required Mechanic Mechanic { get; init; }

    // Timer / quota / streak
    public required double MainSeconds { get; init; }
    public required int ArchiveGoal { get; init; }               // pass_count
    public double AnswerWindowSeconds { get; init; } = 3.0;
    public int StreakTarget { get; init; } = 10;                  // before Edgar

    // Chaos
    public required ChaosEffect Chaos { get; init; }
    public required double ChaosSeconds { get; init; }
    public double ChaosRecoverySeconds { get; init; } = 2.0;
    public int ChaosThreshold { get; init; } = 3;
    /// <summary>RushOrder: marker speed multiplier while Chaos is active.</summary>
    public double ChaosMarkerMultiplier { get; init; } = 1.3;

    /// <summary>Base characters for ordinary cards.</summary>
    public required int[] LookIds { get; init; }
    public required TrueCandidateDef[] TruePool { get; init; }

    // ---- count_classify ----
    public ItemKind Target { get; init; } = ItemKind.EyePupil;
    public int TargetCount { get; init; } = 3;
    public ItemKind[] Distractors { get; init; } = Array.Empty<ItemKind>();
    public int MaxDistractorsEasy { get; init; }
    public int MaxDistractorsLater { get; init; }

    // ---- range_measure ----
    public int RangeMin { get; init; }
    public int RangeMax { get; init; }
    public double ToleranceCm { get; init; } = 4.0;
    public int ScaleMinCm { get; init; } = 140;
    public int ScaleMaxCm { get; init; } = 210;
    public double MarkerSpeedCmPerSec { get; init; } = 45.0;
    public (int min, int max) BelowBand { get; init; }
    public (int min, int max) InBand { get; init; }
    public (int min, int max) AboveBand { get; init; }

    public bool Measures => Mechanic == Mechanic.RangeMeasure;
    /// <summary>L1: four fixed sockets, the count is expressed by which ones have a pupil.</summary>
    public bool FixedSockets => Mechanic == Mechanic.CountClassify && Target == ItemKind.EyePupil;
    public string Key => $"l{Number}";

    /// <summary>Count spread is target ±1 so every card is fewer / equal / more.</summary>
    public int CountFor(Answer a) => a switch
    {
        Answer.More => TargetCount + 1,
        Answer.Equal => TargetCount,
        _ => TargetCount - 1,
    };

    public Answer AnswerForCount(int count) =>
        count > TargetCount ? Answer.More : count == TargetCount ? Answer.Equal : Answer.Less;

    public Answer AnswerForHeight(int cm) =>
        cm > RangeMax ? Answer.More : cm >= RangeMin ? Answer.Equal : Answer.Less;

    public (int min, int max) HeightBand(Answer a) => a switch
    {
        Answer.More => AboveBand,
        Answer.Equal => InBand,
        _ => BelowBand,
    };
}

public static class Levels
{
    public static readonly LevelDef[] All =
    {
        // Level 1: Three Eyes as Proof (Zombella).
        new LevelDef
        {
            Number = 1, NarrativeId = "NAR_ZOMBELLA", ClientId = "zombella", Mechanic = Mechanic.CountClassify,
            MainSeconds = 120, ArchiveGoal = 3,
            Chaos = ChaosEffect.Petals, ChaosSeconds = 3,
            Target = ItemKind.EyePupil, TargetCount = 3, Distractors = new[] { ItemKind.EyeEmpty },
            LookIds = new[] { 0, 1, 2 },                                   // assets/zombie-eyecount-*.png
            TruePool = Pool("tc.l1.", new[] { 0, 1, 2, 3, 4 }),            // 3-5 = the portraits mirrored
        },
        // Level 2: Play It By Ribs (Calla Marrow).
        new LevelDef
        {
            Number = 2, NarrativeId = "NAR_CALLA", ClientId = "calla", Mechanic = Mechanic.CountClassify,
            MainSeconds = 150, ArchiveGoal = 3,
            Chaos = ChaosEffect.MusicNotes, ChaosSeconds = 4,
            Target = ItemKind.Rib, TargetCount = 4,
            Distractors = new[] { ItemKind.Scar, ItemKind.RibNecklace, ItemKind.SuspenderStrap },
            MaxDistractorsEasy = 1, MaxDistractorsLater = 2,
            LookIds = new[] { 0, 1, 2, 3 },                                // procedural torsos
            TruePool = Pool("tc.l2.", new[] { 0, 1, 2, 3, 0 }),
        },
        // Level 3: Made to Measure (Mortimer Plank).
        new LevelDef
        {
            Number = 3, NarrativeId = "NAR_MORTIMER", ClientId = "mortimer", Mechanic = Mechanic.RangeMeasure,
            MainSeconds = 180, ArchiveGoal = 4,
            Chaos = ChaosEffect.RushOrder, ChaosSeconds = 4, ChaosMarkerMultiplier = 1.3,
            RangeMin = 170, RangeMax = 180, ToleranceCm = 4, ScaleMinCm = 140, ScaleMaxCm = 210, MarkerSpeedCmPerSec = 45,
            BelowBand = (150, 165), InBand = (171, 179), AboveBand = (185, 200),
            LookIds = new[] { 0, 1, 2 },                                   // assets/zombie-{look+1}.png
            TruePool = Pool("tc.l3.", new[] { 0, 1, 2, 0, 1, 2 }),
        },
    };

    public static int Count => All.Length;

    public static LevelDef Get(int number) => All[number - 1];

    /// <summary>The level after <paramref name="number"/>, or null when it is the last one.</summary>
    public static int? Next(int number) => number < Count ? number + 1 : null;

    /// <summary>The level as played: hidden tuning overrides (data/variants.json via <see cref="GameConfig"/>) applied.</summary>
    public static LevelDef ForPlay(int number)
    {
        var l = Get(number);
        return l with
        {
            MainSeconds = GameConfig.MainSeconds ?? l.MainSeconds,
            ChaosSeconds = GameConfig.ChaosSeconds ?? l.ChaosSeconds,
            ArchiveGoal = GameConfig.ArchiveGoal ?? l.ArchiveGoal,
            AnswerWindowSeconds = GameConfig.AnswerWindowSeconds ?? l.AnswerWindowSeconds,
            StreakTarget = GameConfig.StreakTarget ?? l.StreakTarget,
            ChaosThreshold = GameConfig.ChaosThreshold ?? l.ChaosThreshold,
            MarkerSpeedCmPerSec = GameConfig.MarkerSpeedCmPerSec ?? l.MarkerSpeedCmPerSec,
            ToleranceCm = GameConfig.ToleranceCm ?? l.ToleranceCm,
        };
    }

    private static TrueCandidateDef[] Pool(string prefix, int[] looks) =>
        looks.Select((look, i) => new TrueCandidateDef { Id = prefix + (i + 1), LookId = look }).ToArray();
}
