namespace Zinder.Core;

public enum ItemKind
{
    EyePupil,        // L1 target: an eye with a pupil in one of the 5 painted sockets
    EyeEmpty,        // L1: an empty painted socket, never counts
    Rib,             // L2 target: a bright rib on the X-ray (the X-ray image is picked by the count)
    Hat,             // L3 distractor: slot 0 = tall hat, slot 1 = tall hair. Never part of the height
}

/// <summary>Per-level Chaos effect (GDD II.H / II.K).</summary>
public enum ChaosEffect { Petals, BloodSplatter, RushOrder }

/// <summary>How a level's cards are judged (GDD II.B modules).</summary>
public enum Mechanic { CountClassify, RangeMeasure }

public enum Answer { More, Equal, Less }

public enum SwipeDir { None, Left, Up, Right, Down }

public static class AnswerExt
{
    /// <summary>CDD V5.2 II.D: FEWER -> LEFT (← / A), EQUAL -> UP (↑ / W), MORE -> RIGHT (→ / D). Same in every
    /// level (L3 auto-files: short -> left, in range -> up, tall -> right).</summary>
    public static SwipeDir ToDir(this Answer a) => a switch
    {
        Answer.Less => SwipeDir.Left,
        Answer.Equal => SwipeDir.Up,
        _ => SwipeDir.Right,
    };
}

/// <summary>
/// One level = one data record (CDD IV.B). A new level needs new values and art, not new rules.
/// </summary>
public sealed record LevelDef
{
    public required int Number { get; init; }
    public required string NarrativeId { get; init; }
    /// <summary>Speaker / portrait id of the client (zombella, calla, mortimer).</summary>
    public required string ClientId { get; init; }
    /// <summary>The client's chosen final partner shown after the level (S1-S3). Never used in play.</summary>
    public required string StoryPartnerId { get; init; }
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
    public double ChaosMarkerMultiplier { get; init; } = 1.15;

    /// <summary>Base characters (art) for ordinary and archive cards.</summary>
    public required int[] LookIds { get; init; }

    // ---- count_classify ----
    public ItemKind Target { get; init; } = ItemKind.EyePupil;
    public int TargetCount { get; init; } = 3;
    /// <summary>L1: number of painted sockets on every face.</summary>
    public int Sockets { get; init; } = 4;

    // ---- range_measure (CDD II.E) ----
    /// <summary>Requested range = one band: [RangeMin, RangeMax).</summary>
    public int RangeMin { get; init; }
    public int RangeMax { get; init; }
    /// <summary>Band edges from the bottom: band 1 = [e0, e1), ..., band 5 = [e4, e5).</summary>
    public int[] BandEdgesCm { get; init; } = Array.Empty<int>();
    /// <summary>Generated heights stay at least this far from every band edge.</summary>
    public int BandBufferCm { get; init; } = 2;
    // L3 measuring (v8.5): the line moves on its own at a constant speed, bouncing between MarkerMinCm and
    // MarkerMaxCm; one W / ↑ press judges it. It starts StartOffset cm away from the zone, moving toward it.
    public int MarkerMinCm { get; init; } = 0;
    public int MarkerMaxCm { get; init; } = 220;
    public double MarkerSpeedCmPerSec { get; init; } = 80.0;
    public double StartOffsetMinCm { get; init; } = 30;
    public double StartOffsetMaxCm { get; init; } = 90;
    /// <summary>The glowing zone's height, centred on the skull top: one value per card, picked at random.</summary>
    public int[] ZoneHeightsCm { get; init; } = { 20 };
    public int TutorialZoneHeightCm { get; init; } = 20;
    public double TutorialSlowCmPerSec { get; init; } = 35;
    public double TutorialFullCmPerSec { get; init; } = 80;
    /// <summary>Tombstones from the ground (each one a 40 cm unit of the height scale).</summary>
    public int TombstoneCount { get; init; } = 5;
    public int TombstoneCm { get; init; } = 40;

    public bool Measures => Mechanic == Mechanic.RangeMeasure;
    public bool FixedSockets => Mechanic == Mechanic.CountClassify && Target == ItemKind.EyePupil;
    public bool Xray => Mechanic == Mechanic.CountClassify && Target == ItemKind.Rib;
    public string Key => $"l{Number}";
    public int BandCount => Math.Max(0, BandEdgesCm.Length - 1);
    /// <summary>1-based band index of the requested range.</summary>
    public int TargetBand => HeightRules.BandOf(this, RangeMin);

    /// <summary>Count spread is target ±1 so every card is fewer / equal / more.</summary>
    public int CountFor(Answer a) => a switch
    {
        Answer.More => TargetCount + 1,
        Answer.Equal => TargetCount,
        _ => TargetCount - 1,
    };

    public Answer AnswerForCount(int count) =>
        count > TargetCount ? Answer.More : count == TargetCount ? Answer.Equal : Answer.Less;

    /// <summary>Short (below the range) = fewer, inside = equal, tall (at or above the top edge) = more.</summary>
    public Answer AnswerForHeight(int cm) =>
        cm >= RangeMax ? Answer.More : cm >= RangeMin ? Answer.Equal : Answer.Less;

    /// <summary>Safe heights inside band b (1-based): at least <see cref="BandBufferCm"/> from both edges.
    /// Centered = within 1 cm of the band centre (first 6 cards).</summary>
    public (int min, int max) BandHeights(int band, bool centered)
    {
        int lo = BandEdgesCm[band - 1], hi = BandEdgesCm[band];
        if (centered)
        {
            int mid = (lo + hi) / 2;
            return (mid - 1, mid + 1);
        }
        return (lo + BandBufferCm, hi - BandBufferCm);
    }
}

public static class Levels
{
    public static readonly LevelDef[] All =
    {
        // Level 1: Three Eyes as Proof (Zombella). 4 full-body candidates, 5 painted sockets.
        new LevelDef
        {
            Number = 1, NarrativeId = "NAR_ZOMBELLA", ClientId = "zombella", StoryPartnerId = "s1",
            Mechanic = Mechanic.CountClassify,
            MainSeconds = 80, ArchiveGoal = 3,
            Chaos = ChaosEffect.Petals, ChaosSeconds = 3,
            Target = ItemKind.EyePupil, TargetCount = 3, Sockets = 4,   // 4 face sockets; never the chin / mouth
            LookIds = new[] { 0, 1, 2 },                                   // assets/v52/l1/cand_{look+1}.png (source 1, 3, 4; 2 has eyes painted in)
        },
        // Level 2: Play It By Bone (Calla Marrow). X-ray art as delivered: 4 / 5 / 6 bright ribs, target 5.
        new LevelDef
        {
            Number = 2, NarrativeId = "NAR_CALLA", ClientId = "calla", StoryPartnerId = "s2",
            Mechanic = Mechanic.CountClassify,
            MainSeconds = 55, ArchiveGoal = 3,     // v8.6: 100 -> 55 s
            Chaos = ChaosEffect.BloodSplatter, ChaosSeconds = 4,
            Target = ItemKind.Rib, TargetCount = 5,
            LookIds = new[] { 0 },                                         // assets/v52/l2/xray_{count}.png
        },
        // Level 3: Made to Measure (Mortimer Plank). v8.5: the line bounces on its own; press W / Up once while it is
        // in the glowing zone. All values provisional (2026-12-02 doc, section D).
        new LevelDef
        {
            Number = 3, NarrativeId = "NAR_MORTIMER", ClientId = "mortimer", StoryPartnerId = "s3",
            Mechanic = Mechanic.RangeMeasure,
            MainSeconds = 90, ArchiveGoal = 4,     // v8.6: 120 -> 90 s
            Chaos = ChaosEffect.RushOrder, ChaosSeconds = 4, ChaosMarkerMultiplier = 1.5,    // 130 -> 195 cm/s (v8.6)
            RangeMin = 170, RangeMax = 180, BandEdgesCm = new[] { 150, 160, 170, 180, 190, 200 }, BandBufferCm = 2,
            MarkerMinCm = 0, MarkerMaxCm = 220, MarkerSpeedCmPerSec = 130,
            StartOffsetMinCm = 30, StartOffsetMaxCm = 90,
            ZoneHeightsCm = new[] { 16, 18, 20, 22, 24 }, TutorialZoneHeightCm = 20,
            TutorialSlowCmPerSec = 35, TutorialFullCmPerSec = 80,
            LookIds = new[] { 0, 1, 2, 3, 4, 5 },                          // assets/v52/l3/cand_{look+1}.png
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
            ChaosMarkerMultiplier = GameConfig.ChaosMarkerMultiplier ?? l.ChaosMarkerMultiplier,
        };
    }
}
