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
        // Advance in small steps until the moving line is inside the zone, then one press.
        while (Math.Abs(s.MarkerCm - c.HeightCm) > c.ZoneCm / 2.0 - 0.5) s.Tick(0.005);
        return s.PressMeasure();
    }

    public static SubmitOutcome Wrong(RoundSession s)
    {
        var c = Ready(s);
        if (!s.Level.Measures) return s.Submit(WrongDir(c.CorrectDir));
        return s.PressMeasure();           // the line starts 30-90 cm from the zone: an immediate press misses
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
        // CDD V5.2: left = fewer, up = equal, right = more
        Assert.Equal(SwipeDir.Left, Answer.Less.ToDir());
        Assert.Equal(SwipeDir.Up, Answer.Equal.ToDir());
        Assert.Equal(SwipeDir.Right, Answer.More.ToDir());
    }

    [Theory]
    [InlineData(1, 2, Answer.Less)]
    [InlineData(1, 3, Answer.Equal)]
    [InlineData(1, 4, Answer.More)]
    [InlineData(2, 4, Answer.Less)]
    [InlineData(2, 5, Answer.Equal)]
    [InlineData(2, 6, Answer.More)]
    public void Count_answers(int level, int count, Answer expected) =>
        Assert.Equal(expected, Levels.Get(level).AnswerForCount(count));

    [Theory]
    [InlineData(169, Answer.Less)]
    [InlineData(170, Answer.Equal)]
    [InlineData(179, Answer.Equal)]
    [InlineData(180, Answer.More)]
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
        Assert.Equal(SubmitOutcome.Rejected, s1.PressMeasure());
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
    public void L3_no_press_within_window_is_timeout()
    {
        var s = T.Session(3);
        T.Ready(s);
        s.Tick(3.05);
        Assert.Equal(1, s.Timeouts);
        Assert.Equal(SubmitOutcome.Rejected, s.PressMeasure());
        Assert.Equal(0, s.Wrong);
    }
}

public class MeasureTests
{
    static (double lo, double hi) ZoneOf(CardSpec c) => HeightRules.Zone(c.HeightCm, c.ZoneCm);

    [Fact]
    public void L3_config_matches_doc_section_D()
    {
        GameConfig.ResetDefaults();
        var l = Levels.ForPlay(3);
        Assert.Equal(55, l.MarkerSpeedCmPerSec);
        Assert.Equal(63, l.MarkerSpeedCmPerSec * l.ChaosMarkerMultiplier, 0);
        Assert.Equal(4, l.ChaosSeconds);
        Assert.Equal(35, l.TutorialSlowCmPerSec);
        Assert.Equal(55, l.TutorialFullCmPerSec);
        Assert.Equal((0, 220), (l.MarkerMinCm, l.MarkerMaxCm));
        Assert.Equal((30.0, 90.0), (l.StartOffsetMinCm, l.StartOffsetMaxCm));
        Assert.Equal(new[] { 16, 18, 20, 22, 24 }, l.ZoneHeightsCm);
        Assert.Equal(20, l.TutorialZoneHeightCm);
    }

    [Fact]
    public void Line_starts_30_to_90_cm_from_the_zone_heading_for_it()
    {
        GameConfig.ResetDefaults();
        var deck = new DeckGenerator(Levels.Get(3), 7);
        bool sawUp = false, sawDown = false;
        for (int i = 0; i < 300; i++)
        {
            var c = deck.Next();
            var (lo, hi) = ZoneOf(c);
            Assert.InRange(c.MarkerStartCm, 0, 220);
            double gap = c.MarkerStartDir > 0 ? lo - c.MarkerStartCm : c.MarkerStartCm - hi;
            Assert.InRange(gap, 30 - 1e-9, 90 + 1e-9);
            if (c.MarkerStartDir > 0) sawUp = true; else sawDown = true;
        }
        Assert.True(sawUp);
        Assert.True(sawDown);   // short candidates leave room above the zone (tall ones always start below)
    }

    [Fact]
    public void Zone_height_is_one_of_16_to_24_per_card_and_varies()
    {
        GameConfig.ResetDefaults();
        var deck = new DeckGenerator(Levels.Get(3), 3);
        var seen = new HashSet<int>();
        for (int i = 0; i < 200; i++) seen.Add(deck.Next().ZoneCm);
        Assert.Subset(new HashSet<int> { 16, 18, 20, 22, 24 }, seen);
        Assert.True(seen.Count >= 4);
        Assert.Equal(20, CardSpec.Custom(Levels.Get(3), 0, 175).ZoneCm);   // tutorial cards: 20 cm
    }

    [Fact]
    public void Line_moves_at_55_and_bounces_off_0_and_220()
    {
        Assert.Equal((210.0, 1), HeightRules.Advance(100, 1, 110, 0, 220));
        Assert.Equal((200.0, -1), HeightRules.Advance(100, 1, 140, 0, 220));    // 120 up to the top, 20 back down
        Assert.Equal((30.0, 1), HeightRules.Advance(20, -1, 50, 0, 220));       // 20 down to 0, 30 back up
        Assert.Equal((100.0, 1), HeightRules.Advance(100, 1, 440, 0, 220));     // a full round trip

        var s = T.Session(3);
        var c = T.Ready(s);
        double start = s.MarkerCm;
        Assert.Equal(c.MarkerStartCm, start, 6);
        s.Tick(0.2);
        Assert.Equal(start + c.MarkerStartDir * 11, s.MarkerCm, 6);               // 55 cm/s, toward the zone
    }

    [Fact]
    public void Line_position_does_not_depend_on_frame_rate()
    {
        var a = T.Session(3, 5);
        T.Ready(a);
        var b = T.Session(3, 5);
        T.Ready(b);
        a.Tick(2.4);
        for (int i = 0; i < 240; i++) b.Tick(0.01);
        Assert.Equal(a.MarkerCm, b.MarkerCm, 6);
    }

    [Fact]
    public void Line_waits_for_the_card_and_stops_on_pause()
    {
        var s = T.Session(3);
        var c = s.DrawCard()!;
        s.Tick(1);
        Assert.Equal(c.MarkerStartCm, s.MarkerCm, 6);    // not ready yet: the line waits
        s.MarkCardReady();
        s.Paused = true;
        s.Tick(1);
        Assert.Equal(c.MarkerStartCm, s.MarkerCm, 6);
    }

    [Fact]
    public void Press_judges_by_position_edges_inclusive()
    {
        var l = Levels.Get(3);
        Assert.True(HeightRules.Judge(l, 175, 20, 165).Correct);
        Assert.True(HeightRules.Judge(l, 175, 20, 185).Correct);
        Assert.False(HeightRules.Judge(l, 175, 20, 164.9).Correct);
        Assert.False(HeightRules.Judge(l, 175, 20, 185.1).Correct);
        Assert.True(HeightRules.Judge(l, 175, 16, 183).Correct);
        Assert.False(HeightRules.Judge(l, 175, 16, 183.1).Correct);
        Assert.True(HeightRules.Judge(l, 155, 24, 143).Correct);        // the zone follows the candidate, not the client
        Assert.Equal(SwipeDir.Left, HeightRules.Judge(l, 165, 20, 0).FiledDir);
        Assert.Equal(SwipeDir.Up, HeightRules.Judge(l, 175, 20, 0).FiledDir);
        Assert.Equal(SwipeDir.Right, HeightRules.Judge(l, 185, 20, 0).FiledDir);
    }

    [Fact]
    public void Only_the_first_press_counts()
    {
        var s = T.Session(3);
        T.Ready(s);
        Assert.Equal(SubmitOutcome.Wrong, s.PressMeasure());
        Assert.Equal(SubmitOutcome.Rejected, s.PressMeasure());
        Assert.Equal(1, s.Wrong);
    }

    [Fact]
    public void Pressing_at_once_is_never_correct()
    {
        for (int seed = 1; seed <= 20; seed++)
        {
            var s = T.Session(3, seed);
            T.Ready(s);
            Assert.Equal(SubmitOutcome.Wrong, s.PressMeasure());
        }
    }

    [Fact]
    public void Press_logs_start_direction_zone_marker_and_result()
    {
        var s = T.Session(3);
        var logs = new List<LogEvent>();
        s.OnLog += logs.Add;
        T.Correct(s);
        var press = logs.Single(e => e.Type == "measure_press");
        foreach (var k in new[] { "start_cm", "start_dir", "zone_cm", "marker_cm", "result" }) Assert.True(press.Data.ContainsKey(k), k);
        Assert.Equal("correct", press.Data["result"]);
        var shown = logs.First(e => e.Type == "card_shown");
        Assert.True(shown.Data.ContainsKey("start_cm") && shown.Data.ContainsKey("zone_cm"));
    }

    [Fact]
    public void Rush_order_is_about_63()
    {
        var s = T.Session(3);
        for (int i = 0; i < 3; i++) T.Wrong(s);
        Assert.Equal(ChaosState.Active, s.Chaos);
        var c = T.Ready(s);
        double start = s.MarkerCm;
        s.Tick(0.2);
        Assert.Equal(63.25 * 0.2, Math.Abs(s.MarkerCm - start), 6);
    }

    [Fact]
    public void L3_cards_have_no_head_decoration()
    {
        GameConfig.ResetDefaults();
        var deck = new DeckGenerator(Levels.Get(3), 42);
        for (int i = 0; i < 200; i++) Assert.Equal(0, deck.Next().DistractorCount);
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
        Assert.Equal(quota, s.ArchivedCount);
        Assert.All(s.ArchivedCards, c => Assert.Equal(Answer.Equal, c.Answer));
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
    public void Archive_candidates_always_meet_the_request()
    {
        foreach (var l in Levels.All)
        {
            var gen = new ArchiveCandidates(l, 7);
            for (int i = 0; i < 200; i++)
            {
                var c = gen.Next();
                Assert.Equal(Answer.Equal, c.Answer);
                if (l.Number == 1) Assert.Equal(3, c.TargetCount);
                if (l.Number == 2) Assert.Equal(5, c.TargetCount);
                if (l.Number == 3) Assert.InRange(c.HeightCm, 172, 178);
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Partner_comes_first_returns_after_timeout_then_random(int level)
    {
        var s = T.Session(level);
        T.Corrects(s, s.StreakTarget);
        Assert.True(s.ArchiveCard!.Partner);                  // the first Undead Soulmate Time is S1 / S2 / S3
        s.OpenArchiveInput();
        s.Tick(s.ArchiveDuration + 0.01);                     // timeout: not archived
        Assert.False(s.PartnerArchived);
        T.Corrects(s, s.StreakTarget);
        Assert.True(s.ArchiveCard!.Partner);                  // the same partner again
        T.ArchiveNow(s);
        Assert.True(s.PartnerArchived);
        Assert.Equal(1, s.ArchivedCount);
        T.Corrects(s, s.StreakTarget);
        Assert.False(s.ArchiveCard!.Partner);                 // random from now on, always valid
        Assert.Equal(Answer.Equal, s.ArchiveCard.Answer);
        Assert.False(T.Session(level).PartnerArchived);       // a new run (retry / replay) resets it
    }

    [Fact]
    public void No_clear_without_the_partner()
    {
        var s = T.Session(1);
        Assert.False(s.PartnerArchived);
        for (int k = 0; k < s.Level.ArchiveGoal; k++) { T.Corrects(s, s.StreakTarget); T.ArchiveNow(s); }
        Assert.True(s.PartnerArchived);                      // the first archive is always the partner
        Assert.Equal(RoundPhase.Won, s.Phase);
        Assert.True(s.ArchivedCards[0].Partner);
    }

    [Fact]
    public void Archive_candidates_vary_within_a_run()
    {
        foreach (var l in new[] { Levels.Get(1), Levels.Get(3) })
        {
            var gen = new ArchiveCandidates(l, 3);
            var sigs = Enumerable.Range(0, l.ArchiveGoal).Select(_ => gen.Next().Signature).ToList();
            Assert.Equal(sigs.Count, sigs.Distinct().Count());
        }
    }

    [Fact]
    public void Timers_and_quotas_match_gdd()
    {
        Assert.Equal(new double[] { 80, 100, 120 }, Levels.All.Select(l => l.MainSeconds));   // v8.4: a third shorter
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
    public void Maggie_plate_cancels_whole_chaos_only_at_threshold()
    {
        var s = T.Session(1, staff: new StaffLevels(0, 1));
        T.Corrects(s, 2);
        T.Wrong(s);
        T.Wrong(s);
        Assert.Equal(2, s.ChaosValue);            // errors below the threshold use no plate
        Assert.Equal(1, s.MaggieChargesLeft);
        T.Wrong(s);                               // would trigger: the plate cancels it
        Assert.Equal(ChaosState.Normal, s.Chaos);
        Assert.Equal(0, s.ChaosValue);
        Assert.Equal(0, s.MaggieChargesLeft);
        Assert.Equal(1, s.MaggieSaves);
        Assert.Equal(1, s.RunFlesh);              // penalties still apply: 4 - 3
        Assert.Equal(0, s.Streak);
        for (int i = 0; i < 3; i++) T.Wrong(s);   // no plates left: Chaos starts
        Assert.Equal(ChaosState.Active, s.Chaos);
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
