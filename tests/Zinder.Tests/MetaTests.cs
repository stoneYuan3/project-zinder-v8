using System.Text.RegularExpressions;
using Zinder.Core;
using Xunit;

namespace Zinder.Tests;

public class DeckTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Batches_are_2_2_2_and_run_rules_hold(int level)
    {
        GameConfig.ResetDefaults();
        var deck = new DeckGenerator(Levels.Get(level), 7);
        var cards = Enumerable.Range(0, 120).Select(_ => deck.Next()).ToList();
        for (int b = 0; b < 20; b++)
        {
            var batch = cards.Skip(b * 6).Take(6).Select(c => c.Answer).ToList();
            Assert.Equal(2, batch.Count(a => a == Answer.Less));
            Assert.Equal(2, batch.Count(a => a == Answer.Equal));
            Assert.Equal(2, batch.Count(a => a == Answer.More));
        }
        Assert.True(DeckGenerator.SatisfiesRunRules(cards.Select(c => c.Answer).ToList()));
        for (int i = 1; i < cards.Count; i++) Assert.NotEqual(cards[i - 1].LookId, cards[i].LookId);
    }

    [Fact]
    public void Eye_cards_show_2_3_4_pupils_in_4_sockets()
    {
        GameConfig.ResetDefaults();
        var deck = new DeckGenerator(Levels.Get(1), 3);
        for (int i = 0; i < 200; i++)
        {
            var c = deck.Next();
            Assert.Equal(4, c.Items.Count);
            Assert.InRange(c.TargetCount, 2, 4);
            Assert.Equal(c.Answer, Levels.Get(1).AnswerForCount(c.Items.Count(x => x.Kind == ItemKind.EyePupil)));
        }
    }

    [Fact]
    public void Rib_cards_3_4_5_with_distractor_caps()
    {
        GameConfig.ResetDefaults();
        var l = Levels.Get(2);
        var deck = new DeckGenerator(l, 11);
        bool sawDistractor = false;
        for (int i = 0; i < 300; i++)
        {
            var c = deck.Next();
            Assert.InRange(c.TargetCount, 3, 5);
            int cap = i < GameConfig.EasyCardCount ? 1 : 2;
            Assert.InRange(c.DistractorCount, 0, cap);
            sawDistractor |= c.DistractorCount > 0;
            // ribs in distinct rows, scars in distinct spots, at most one necklace / strap
            var ribs = c.Items.Where(x => x.Kind == ItemKind.Rib).Select(x => x.Slot).ToList();
            Assert.Equal(ribs.Count, ribs.Distinct().Count());
            Assert.All(ribs, r => Assert.InRange(r, 0, CardLayout.RibRows - 1));
            var scars = c.Items.Where(x => x.Kind == ItemKind.Scar).Select(x => x.Slot).ToList();
            Assert.Equal(scars.Count, scars.Distinct().Count());
            Assert.True(c.Items.Count(x => x.Kind == ItemKind.RibNecklace) <= 1);
            Assert.True(c.Items.Count(x => x.Kind == ItemKind.SuspenderStrap) <= 1);
        }
        Assert.True(sawDistractor);
    }

    [Fact]
    public void Same_seed_same_deck_different_seed_different_deck()
    {
        GameConfig.ResetDefaults();
        string Sig(int seed) { var d = new DeckGenerator(Levels.Get(2), seed); return string.Join("|", Enumerable.Range(0, 30).Select(_ => d.Next().Signature)); }
        Assert.Equal(Sig(5), Sig(5));
        Assert.NotEqual(Sig(5), Sig(6));
    }
}

public class EconomyTests
{
    static RoundResult Result(int level, EndReason reason, int runFlesh, int bestStreak = 3, string? id = null) => new()
    {
        RoundId = id ?? Guid.NewGuid().ToString("N"), LevelNumber = level, Reason = reason, RunFlesh = runFlesh,
        Correct = 10, Wrong = 2, ArchivedCount = reason == EndReason.Won ? 3 : 1, ArchiveGoal = 3, BestStreak = bestStreak,
    };

    [Fact]
    public void Win_pays_run_clear_and_first_clear_once()
    {
        GameConfig.ResetDefaults();
        var save = SaveData.NewGame();
        var r = Economy.Settle(save, Result(1, EndReason.Won, 70));
        Assert.Equal(70 + 20 + 30, r.Total);
        Assert.True(r.FirstClear);
        Assert.Equal(1, save.EdgarLevel);
        Assert.True(save.StaffRoomUnlocked);
        Assert.True(save.Unlocked[1]);
        var r2 = Economy.Settle(save, Result(1, EndReason.Won, 70));
        Assert.Equal(90, r2.Total);
        Assert.False(r2.FirstClear);
        Assert.Equal(210, save.Flesh);
    }

    [Fact]
    public void Settles_exactly_once()
    {
        var save = SaveData.NewGame();
        var res = Result(1, EndReason.TimeUp, 40, id: "abc");
        Economy.Settle(save, res);
        var again = Economy.Settle(save, res);
        Assert.False(again.Granted);
        Assert.Equal(40, save.Flesh);
    }

    [Fact]
    public void Time_up_keeps_run_flesh_no_bonus_abandon_loses_it()
    {
        GameConfig.ResetDefaults();
        var save = SaveData.NewGame();
        Assert.Equal(40, Economy.Settle(save, Result(1, EndReason.TimeUp, 40)).Total);
        Assert.False(Economy.Settle(save, Result(1, EndReason.Quit, 99)).Granted);
        Assert.False(Economy.Settle(save, Result(1, EndReason.Retry, 99)).Granted);
        Assert.Equal(40, save.Flesh);
        Assert.False(save.FirstCleared[0]);
    }

    [Fact]
    public void Level2_recruits_maggie_level3_unlocks_ending()
    {
        var save = SaveData.NewGame();
        Economy.Settle(save, Result(2, EndReason.Won, 10));
        Assert.Equal(1, save.MaggieLevel);
        Assert.True(save.Unlocked[2]);
        var r = Economy.Settle(save, Result(3, EndReason.Won, 10));
        Assert.Contains("unlock.ending", r.UnlockKeys);
    }

    [Fact]
    public void Upgrades_cost_100_then_180_max_3()
    {
        GameConfig.ResetDefaults();
        var save = SaveData.NewGame();
        Assert.Equal(UpgradeResult.NotJoined, Economy.TryUpgrade(save, StaffId.Edgar));
        save.EdgarLevel = 1;
        save.Flesh = 99;
        Assert.Equal(UpgradeResult.InsufficientFlesh, Economy.TryUpgrade(save, StaffId.Edgar));
        Assert.Equal(99, save.Flesh);
        save.Flesh = 280;
        Assert.Equal(100, Economy.NextCost(save, StaffId.Edgar));
        Assert.Equal(UpgradeResult.Ok, Economy.TryUpgrade(save, StaffId.Edgar));
        Assert.Equal(180, Economy.NextCost(save, StaffId.Edgar));
        Assert.Equal(UpgradeResult.Ok, Economy.TryUpgrade(save, StaffId.Edgar));
        Assert.Equal(0, save.Flesh);
        Assert.Equal(3, save.EdgarLevel);
        Assert.Equal(UpgradeResult.MaxLevel, Economy.TryUpgrade(save, StaffId.Edgar));
    }

    [Fact]
    public void Best_streak_tracked_per_mode()
    {
        var save = SaveData.NewGame();
        Economy.Settle(save, Result(1, EndReason.TimeUp, 0, bestStreak: 7));
        Assert.Equal(7, save.BestStreak[0][0]);
        Assert.Equal(0, save.BestStreak[0][1]);
    }
}

public class SaveTests
{
    [Fact]
    public void Round_trip()
    {
        var s = SaveData.NewGame();
        s.Flesh = 123;
        s.EdgarLevel = 2;
        s.TutorialDone[1] = true;
        s.Settings.Language = "zh";
        s.Settings.AssistArchive = true;
        var back = SaveData.FromJson(s.ToJson());
        Assert.Equal(123, back.Flesh);
        Assert.Equal(2, back.EdgarLevel);
        Assert.True(back.TutorialDone[1]);
        Assert.Equal("zh", back.Settings.Language);
        Assert.True(back.Settings.AssistArchive);
    }

    [Fact]
    public void Corrupt_or_odd_json_is_repaired()
    {
        Assert.False(SaveData.FromJson("{not json").HasGame);
        var s = SaveData.FromJson("{\"TutorialDone\":[true],\"EdgarLevel\":9,\"Flesh\":-5,\"Settings\":{\"Language\":\"fr\"}}");
        Assert.Equal(3, s.TutorialDone.Length);
        Assert.True(s.Unlocked[0]);
        Assert.Equal(3, s.EdgarLevel);
        Assert.Equal(0, s.Flesh);
        Assert.Equal("en", s.Settings.Language);
    }

    [Fact]
    public void Store_writes_atomically()
    {
        var dir = Path.Combine(Path.GetTempPath(), "zinder-test-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "save.json");
        var s = SaveData.NewGame();
        s.Flesh = 5;
        SaveStore.Write(path, s);
        Assert.Equal(5, SaveStore.Load(path).Flesh);
        Assert.False(File.Exists(path + ".tmp"));
        Directory.Delete(dir, true);
    }
}

public class DataTests
{
    static string Data(string f) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", f));

    [Fact]
    public void Every_locale_key_has_en_and_zh_with_matching_placeholders()
    {
        var json = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(Data("locale.json"))!;
        foreach (var (key, v) in json)
        {
            Assert.True(v.ContainsKey("en") && v.ContainsKey("zh"), key);
            Assert.False(string.IsNullOrWhiteSpace(v["en"]), key);
            Assert.False(string.IsNullOrWhiteSpace(v["zh"]), key);
            var pe = Regex.Matches(v["en"], @"\{\d+[^}]*\}").Select(m => m.Value[..2]).OrderBy(x => x);
            var pz = Regex.Matches(v["zh"], @"\{\d+[^}]*\}").Select(m => m.Value[..2]).OrderBy(x => x);
            Assert.True(pe.SequenceEqual(pz), key);
        }
    }

    [Fact]
    public void Story_lines_have_ids_speakers_and_both_languages()
    {
        var book = StoryBook.FromJson(Data("story.json"));
        var loc = Loc.FromJson(Data("locale.json"));
        var ids = new HashSet<string>();
        foreach (var line in book.AllLines)
        {
            Assert.True(ids.Add(line.Id), "duplicate " + line.Id);
            Assert.False(string.IsNullOrWhiteSpace(line.En), line.Id);
            Assert.False(string.IsNullOrWhiteSpace(line.Zh), line.Id);
            if (!line.IsAction) Assert.True(loc.Has("speaker." + line.Speaker), "speaker." + line.Speaker);
        }
        string[] needed =
        {
            "intro", "l1_open", "l1_tut", "l1_chaos", "l1_win_a", "l1_win_b", "l1_fail", "l1_join",
            "l2_open", "l2_tut", "l2_chaos", "l2_win_a", "l2_win_b", "l2_fail", "l2_join",
            "l3_open", "l3_tut", "l3_tut_after", "l3_chaos", "l3_win_a", "l3_win_b", "l3_fail",
            "ending_a", "ending_b", "staffroom_tut", "archive_timeout", "edgar_start", "maggie_save",
        };
        foreach (var n in needed) Assert.True(book.Has(n), n);
        // Every scripted line ID from GDD II.N is present.
        foreach (var id in new[] { "INTRO01", "INTRO11", "L1OPEN07", "TUT106", "L1CHAOS", "L1WIN03", "L1FAIL", "JOIN104",
                     "L2OPEN12", "TUT202", "L2WIN03", "JOIN206", "L3OPEN11", "TUT303", "L3WIN04", "L3FAIL", "END08" })
            Assert.NotNull(book.Line(id));
    }

    [Fact]
    public void Verified_candidate_names_exist()
    {
        var loc = Loc.FromJson(Data("locale.json"));
        foreach (var l in Levels.All)
            foreach (var t in l.TruePool)
                Assert.True(loc.Has(t.Id), t.Id);
    }

    [Fact]
    public void Shipped_variants_apply_without_warnings()
    {
        var json = Data("variants.json");
        foreach (var v in new[] { "A", "B" })
            for (int level = 1; level <= 3; level++)
                Assert.Empty(VariantConfig.Apply(json, v, level));
        VariantConfig.Apply(json, "B", 2);
        Assert.Equal(4.0, Levels.ForPlay(2).AnswerWindowSeconds);
        GameConfig.ResetDefaults();
        Assert.Equal(3.0, Levels.ForPlay(2).AnswerWindowSeconds);
    }

    [Fact]
    public void Result_row_has_header_column_count()
    {
        var r = new RoundResult { RoundId = "x", LevelNumber = 2, Reason = EndReason.Won, RunFlesh = 10, Correct = 1, Wrong = 0, ArchivedCount = 3, ArchiveGoal = 3 };
        var row = ResultRow.Format(DateTime.UtcNow, "s", "A", "story", r, new StaffLevels(1, 0), 60, 12.5);
        Assert.Equal(ResultRow.Header.Split(',').Length, row.Split(',').Length);
        Assert.Contains(",won,", row);
    }
}
