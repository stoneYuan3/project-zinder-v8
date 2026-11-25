using Zinder.Core;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Zinder.Tests;

/// <summary>Shared helpers. Every test resets the global tunables first.</summary>
public static class T
{
    public static RoundSession Session(int level, int seed = 1, StaffLevels staff = default, bool assist = false)
    {
        GameConfig.ResetDefaults();
        return new RoundSession(Levels.ForPlay(level), seed, staff, assist);
    }

    /// <summary>Deals + readies the next card.</summary>
    public static CardSpec Ready(RoundSession s)
    {
        var c = s.DrawCard()!;
        s.MarkCardReady();
        return c;
    }

    public static SwipeDir WrongDir(SwipeDir d) => d == SwipeDir.Left ? SwipeDir.Right : SwipeDir.Left;

    /// <summary>One correct judgment on the current level (count or measure).</summary>
    public static SubmitOutcome Correct(RoundSession s)
    {
        var c = Ready(s);
        if (!s.Level.Measures) return s.Submit(c.CorrectDir);
        s.BeginMeasure();
        // Advance until the marker is at the true height (small steps keep it inside the band).
        while (s.MarkerCm < c.HeightCm - 0.5) s.Tick(0.01);
        return s.ReleaseMeasure();
    }

    public static SubmitOutcome Wrong(RoundSession s)
    {
        var c = Ready(s);
        if (!s.Level.Measures) return s.Submit(WrongDir(c.CorrectDir));
        s.BeginMeasure();
        s.Tick(2.0);                       // marker pinned at the top (210 cm): always above every band
        return s.ReleaseMeasure();
    }

    public static void Corrects(RoundSession s, int n)
    {
        for (int i = 0; i < n; i++) Assert.Equal(SubmitOutcome.Correct, Correct(s));
    }

    public static void ArchiveNow(RoundSession s)
    {
        s.OpenArchiveInput();
        for (int i = 0; i < GameConfig.ArchiveTapsNeeded; i++) s.ArchiveTap();
    }
}

public class DirectionTests
{
    [Fact]
    public void Gdd_direction_mapping()
    {
        Assert.Equal(SwipeDir.Left, Answer.More.ToDir());
        Assert.Equal(SwipeDir.Up, Answer.Equal.ToDir());
        Assert.Equal(SwipeDir.Right, Answer.Less.ToDir());
    }

    [Theory]
    [InlineData(1, 2, Answer.Less)]
    [InlineData(1, 3, Answer.Equal)]
    [InlineData(1, 4, Answer.More)]
    [InlineData(2, 3, Answer.Less)]
    [InlineData(2, 4, Answer.Equal)]
    [InlineData(2, 5, Answer.More)]
    public void Count_answers(int level, int count, Answer expected) =>
        Assert.Equal(expected, Levels.Get(level).AnswerForCount(count));

    [Theory]
    [InlineData(169, Answer.Less)]
    [InlineData(170, Answer.Equal)]
    [InlineData(180, Answer.Equal)]
    [InlineData(181, Answer.More)]
    public void Height_answers(int cm, Answer expected) => Assert.Equal(expected, Levels.Get(3).AnswerForHeight(cm));
}

public class JudgingTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Correct_gives_2_flesh_and_streak(int level)
    {
        var s = T.Session(level);
        Assert.Equal(SubmitOutcome.Correct, T.Correct(s));
        Assert.Equal(2, s.RunFlesh);
        Assert.Equal(1, s.Streak);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Wrong_costs_1_and_resets_streak(int level)
    {
        var s = T.Session(level);
        T.Corrects(s, 3);
        Assert.Equal(SubmitOutcome.Wrong, T.Wrong(s));
        Assert.Equal(0, s.Streak);
        Assert.Equal(5, s.RunFlesh);
        Assert.Equal(1, s.StreakResets);
    }

    [Fact]
    public void Run_flesh_never_below_zero()
    {
        var s = T.Session(1);
        T.Wrong(s);
        T.Wrong(s);
        Assert.Equal(0, s.RunFlesh);
        Assert.Equal(0, s.FleshLost);
    }

    [Fact]
    public void Card_judged_once_and_input_before_ready_ignored()
    {
        var s = T.Session(1);
        var c = s.DrawCard()!;
        Assert.Equal(SubmitOutcome.Rejected, s.Submit(c.CorrectDir));    // not ready yet: not buffered
        s.MarkCardReady();
        Assert.Equal(SubmitOutcome.Correct, s.Submit(c.CorrectDir));
        Assert.Equal(SubmitOutcome.Rejected, s.Submit(c.CorrectDir));
    }

    [Fact]
    public void Down_does_nothing()
    {
        var s = T.Session(1);
        T.Ready(s);
        Assert.Equal(SubmitOutcome.Ignored, s.Submit(SwipeDir.Down));
        Assert.NotNull(s.CurrentCard);
    }

    [Fact]
    public void Count_level_rejects_measure_and_measure_level_rejects_submit()
    {
        var s1 = T.Session(1);
        T.Ready(s1);
        Assert.False(s1.BeginMeasure());
        var s3 = T.Session(3);
        T.Ready(s3);
        Assert.Equal(SubmitOutcome.Rejected, s3.Submit(SwipeDir.Up));
    }

    [Fact]
    public void Accuracy_excludes_timeouts()
    {
        var s = T.Session(1);
        T.Correct(s);
        T.Wrong(s);
        T.Ready(s);
        s.Tick(3.01);
        var r = s.BuildResult();
        Assert.Equal(1, r.Timeouts);
        Assert.Equal(0.5, r.Accuracy, 3);
    }
}

public class StreakTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Ten_consecutive_starts_archive(int level)
    {
        var s = T.Session(level);
        T.Corrects(s, 9);
        Assert.Equal(RoundPhase.Normal, s.Phase);
        T.Correct(s);
        Assert.Equal(RoundPhase.Archive, s.Phase);
    }

    [Fact]
    public void Non_consecutive_does_not_count()
    {
        var s = T.Session(1);
        T.Corrects(s, 9);
        T.Wrong(s);
        T.Corrects(s, 9);
        Assert.Equal(RoundPhase.Normal, s.Phase);
        Assert.Equal(9, s.BestStreak);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 9)]
    [InlineData(2, 8)]
    [InlineData(3, 7)]
    public void Edgar_lowers_target(int edgar, int target)
    {
        var s = T.Session(1, staff: new StaffLevels(edgar, 0));
        Assert.Equal(target, s.StreakTarget);
        T.Corrects(s, target);
        Assert.Equal(RoundPhase.Archive, s.Phase);
    }

    [Fact]
    public void Target_never_below_minimum()
    {
        var s = T.Session(1);
        GameConfig.EdgarStreakBonus = new[] { 0, 9, 9, 9 };
        var s2 = new RoundSession(Levels.Get(1), 1, new StaffLevels(3, 0));
        Assert.Equal(GameConfig.StreakMin, s2.StreakTarget);
        GameConfig.ResetDefaults();
    }
}

public class AnswerWindowTests
{
    [Fact]
    public void Timeout_resolves_card_resets_streak_no_chaos_no_flesh()
    {
        var s = T.Session(1);
        T.Corrects(s, 4);
        T.Ready(s);
        s.Tick(2.99);
        Assert.NotNull(s.CurrentCard);
        s.Tick(0.02);
        Assert.Null(s.CurrentCard);
        Assert.Equal(0, s.Streak);
        Assert.Equal(8, s.RunFlesh);
        Assert.Equal(0, s.ChaosValue);
        Assert.Equal(1, s.Timeouts);
    }

    [Fact]
    public void Input_at_deadline_is_valid()
    {
        var s = T.Session(1);
        var c = T.Ready(s);
        s.Tick(2.999999);
        Assert.Equal(SubmitOutcome.Correct, s.Submit(c.CorrectDir));
    }

    [Fact]
    public void Window_starts_only_when_ready()
    {
        var s = T.Session(1);
        s.DrawCard();
        s.Tick(5);
        Assert.NotNull(s.CurrentCard);
        Assert.Equal(0, s.Timeouts);
    }

    [Fact]
    public void Pause_freezes_window()
    {
        var s = T.Session(1);
        T.Ready(s);
        s.Paused = true;
        s.Tick(10);
        s.Paused = false;
        Assert.NotNull(s.CurrentCard);
    }

    [Fact]
    public void Release_after_deadline_is_timeout()
    {
        var s = T.Session(3);
        T.Ready(s);
        s.BeginMeasure();
        s.Tick(3.05);
        Assert.Equal(1, s.Timeouts);
        Assert.Equal(SubmitOutcome.Rejected, s.ReleaseMeasure());
        Assert.Equal(0, s.Wrong);
    }
}

public class MeasureTests
{
    [Fact]
    public void Marker_rises_at_45_and_clamps_at_top()
    {
        var s = T.Session(3);
        T.Ready(s);
        s.BeginMeasure();
        s.Tick(1.0);
        Assert.Equal(185, s.MarkerCm, 3);
        s.Tick(0.5);
        s.Tick(0.5);
        Assert.Equal(210, s.MarkerCm, 3);
    }

    [Fact]
    public void Short_tap_ignored()
    {
        var s = T.Session(3);
        T.Ready(s);
        s.BeginMeasure();
        s.Tick(0.05);
        Assert.Equal(SubmitOutcome.Ignored, s.ReleaseMeasure());
        Assert.NotNull(s.CurrentCard);
        Assert.True(s.BeginMeasure());
    }

    [Fact]
    public void Band_edges_inclusive()
    {
        var l = Levels.Get(3);
        Assert.True(HeightRules.Judge(l, 175, 179).Correct);
        Assert.True(HeightRules.Judge(l, 175, 171).Correct);
        Assert.False(HeightRules.Judge(l, 175, 179.1).Correct);
        Assert.False(HeightRules.Judge(l, 175, 170.9).Correct);
    }

    [Fact]
    public void Mismeasure_is_error_and_files_to_true_side()
    {
        var s = T.Session(3);
        var c = T.Ready(s);
        s.BeginMeasure();
        s.Tick(2.0);
        Assert.Equal(SubmitOutcome.Wrong, s.ReleaseMeasure());
        var m = s.LastMeasurement!.Value;
        Assert.False(m.Correct);
        Assert.Equal(c.CorrectDir, m.FiledDir);
        Assert.Equal(1, s.Mismeasures);
        Assert.Equal(1, s.ChaosValue);
    }

    [Fact]
    public void Rush_order_speeds_marker()
    {
        var s = T.Session(3);
        for (int i = 0; i < 3; i++) T.Wrong(s);
        Assert.Equal(ChaosState.Active, s.Chaos);
        T.Ready(s);
        s.BeginMeasure();
        s.Tick(0.5);
        Assert.Equal(140 + 45 * 1.3 * 0.5, s.MarkerCm, 3);
    }

    [Fact]
    public void Heights_never_within_1cm_of_edges()
    {
        GameConfig.ResetDefaults();
        var l = Levels.Get(3);
        var deck = new DeckGenerator(l, 42);
        for (int i = 0; i < 300; i++)
        {
            var c = deck.Next();
            Assert.True(Math.Abs(c.HeightCm - l.RangeMin) >= 1 && Math.Abs(c.HeightCm - l.RangeMax) >= 1, $"{c.HeightCm}");
            if (i < GameConfig.EasyCardCount) Assert.Equal(HeadExtra.None, c.Extra);
        }
    }
}

public class ArchiveTests
{
    [Fact]
    public void Ten_taps_archive_gives_10_and_resets_streak()
    {
        var s = T.Session(1);
        T.Corrects(s, 10);
        T.ArchiveNow(s);
        Assert.Equal(1, s.ArchivedCount);
        Assert.Equal(30, s.RunFlesh);
        Assert.Equal(0, s.Streak);
        Assert.Equal(RoundPhase.Normal, s.Phase);
    }

    [Fact]
    public void Tap_timer_starts_after_entry_and_main_time_frozen()
    {
        var s = T.Session(1);
        T.Corrects(s, 10);
        double t = s.MainTimeLeft;
        s.Tick(20);
        Assert.Equal(ArchiveStage.Entering, s.ArchiveStage);
        s.OpenArchiveInput();
        s.Tick(4.9);
        Assert.Equal(t, s.MainTimeLeft);
        Assert.Equal(RoundPhase.Archive, s.Phase);
        s.Tick(0.2);
        Assert.Equal(RoundPhase.Normal, s.Phase);
        Assert.Equal(1, s.ArchiveTimeouts);
        Assert.Equal(0, s.Streak);
    }

    [Fact]
    public void Archive_timeout_costs_nothing()
    {
        var s = T.Session(1);
        T.Corrects(s, 10);
        int flesh = s.RunFlesh;
        s.OpenArchiveInput();
        s.Tick(6);
        Assert.Equal(flesh, s.RunFlesh);
        Assert.Equal(0, s.ChaosValue);
    }

    [Fact]
    public void Assist_gives_8_seconds()
    {
        var s = T.Session(1, assist: true);
        T.Corrects(s, 10);
        s.OpenArchiveInput();
        s.Tick(7.9);
        Assert.Equal(RoundPhase.Archive, s.Phase);
    }

    [Fact]
    public void Tenth_tap_at_deadline_valid()
    {
        var s = T.Session(1);
        T.Corrects(s, 10);
        s.OpenArchiveInput();
        for (int i = 0; i < 9; i++) s.ArchiveTap();
        s.Tick(4.999999);
        Assert.True(s.ArchiveTap());
        Assert.Equal(1, s.ArchivedCount);
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 3)]
    [InlineData(3, 4)]
    public void Quota_clears_level(int level, int quota)
    {
        var s = T.Session(level);
        Assert.Equal(quota, s.Level.ArchiveGoal);
        for (int k = 0; k < quota; k++)
        {
            T.Corrects(s, 10);
            T.ArchiveNow(s);
        }
        Assert.Equal(RoundPhase.Won, s.Phase);
        Assert.Equal(quota, s.ArchivedIds.Distinct().Count());
    }

    [Fact]
    public void Archive_after_main_time_still_gets_full_attempt()
    {
        var s = T.Session(1);
        T.Corrects(s, 9);
        s.Tick(s.MainTimeLeft - 0.5);      // no card on screen: only main time runs
        var c = T.Ready(s);
        s.Tick(0.499);                      // nearly out of time
        s.Submit(c.CorrectDir);             // 10th correct before time ends
        Assert.Equal(RoundPhase.Archive, s.Phase);
        T.ArchiveNow(s);
        Assert.Equal(1, s.ArchivedCount);
        s.Tick(0.01);
        Assert.Equal(RoundPhase.Lost, s.Phase);
    }

    [Fact]
    public void Pools_are_large_enough()
    {
        foreach (var l in Levels.All)
        {
            Assert.True(l.TruePool.Length >= l.ArchiveGoal + 2, $"L{l.Number}");
            Assert.Equal(l.TruePool.Length, l.TruePool.Select(t => t.Id).Distinct().Count());
            foreach (var t in l.TruePool) Assert.Equal(Answer.Equal, TrueCandidatePool.CardFor(l, t).Answer);
        }
        Assert.Equal(new[] { 5, 5, 6 }, Levels.All.Select(l => l.TruePool.Length));
    }

    [Fact]
    public void Timers_and_quotas_match_gdd()
    {
        Assert.Equal(new double[] { 120, 150, 180 }, Levels.All.Select(l => l.MainSeconds));
        Assert.Equal(new[] { 3, 3, 4 }, Levels.All.Select(l => l.ArchiveGoal));
        Assert.All(Levels.All, l => Assert.Equal(3.0, l.AnswerWindowSeconds));
    }
}

public class ChaosTests
{
    [Theory]
    [InlineData(1, 3.0)]
    [InlineData(2, 4.0)]
    [InlineData(3, 4.0)]
    public void Three_errors_trigger_chaos_for_level_duration(int level, double secs)
    {
        var s = T.Session(level);
        for (int i = 0; i < 3; i++) T.Wrong(s);
        Assert.Equal(ChaosState.Active, s.Chaos);
        s.Tick(secs - 0.01);
        Assert.Equal(ChaosState.Active, s.Chaos);
        s.Tick(0.02);
        Assert.Equal(ChaosState.Recovery, s.Chaos);
        s.Tick(2.0);
        Assert.Equal(ChaosState.Normal, s.Chaos);
    }

    [Fact]
    public void No_gain_during_active_or_recovery_and_no_stacking()
    {
        var s = T.Session(1);
        for (int i = 0; i < 3; i++) T.Wrong(s);
        T.Wrong(s);
        Assert.Equal(1, s.ChaosTriggers);
        s.Tick(3.01);
        T.Wrong(s);
        Assert.Equal(0, s.ChaosValue);
        Assert.Equal(1, s.ChaosTriggers);
    }

    [Fact]
    public void Timeouts_never_add_chaos()
    {
        var s = T.Session(1);
        for (int i = 0; i < 5; i++) { T.Ready(s); s.Tick(3.01); }
        Assert.Equal(0, s.ChaosValue);
    }

    [Fact]
    public void Maggie_blocks_chaos_gain_but_not_penalties()
    {
        var s = T.Session(1, staff: new StaffLevels(0, 2));
        T.Corrects(s, 2);
        T.Wrong(s);
        T.Wrong(s);
        Assert.Equal(0, s.ChaosValue);
        Assert.Equal(0, s.MaggieChargesLeft);
        Assert.Equal(2, s.MaggieSaves);
        Assert.Equal(2, s.RunFlesh);
        Assert.Equal(0, s.Streak);
        T.Wrong(s);
        Assert.Equal(1, s.ChaosValue);
    }

    [Fact]
    public void Maggie_not_used_during_active()
    {
        GameConfig.ResetDefaults();
        var s = new RoundSession(Levels.Get(1), 1, new StaffLevels(0, 0));
        for (int i = 0; i < 3; i++) T.Wrong(s);
        Assert.Equal(ChaosState.Active, s.Chaos);
    }

    [Fact]
    public void Chaos_frozen_during_archive_and_cleared_on_win()
    {
        var s = T.Session(1);
        for (int i = 0; i < 3; i++) T.Wrong(s);
        T.Corrects(s, 10);
        Assert.Equal(RoundPhase.Archive, s.Phase);
        double left = s.ChaosTimeLeft;
        s.OpenArchiveInput();
        s.Tick(1);
        Assert.Equal(left, s.ChaosTimeLeft);
        Assert.False(s.DisturbanceVisible);
    }
}
