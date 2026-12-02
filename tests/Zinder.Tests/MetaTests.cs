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
        if (Levels.Get(level).LookIds.Length > 1)
            for (int i = 1; i < cards.Count; i++) Assert.NotEqual(cards[i - 1].LookId, cards[i].LookId);
    }

    [Fact]
    public void Eye_cards_use_only_the_4_face_sockets()
    {
        GameConfig.ResetDefaults();
        var deck = new DeckGenerator(Levels.Get(1), 3);
        for (int i = 0; i < 200; i++)
        {
            var c = deck.Next();
            Assert.Equal(4, c.Items.Count);
            Assert.Equal(new[] { 0, 1, 2, 3 }, c.Items.Select(x => x.Slot).OrderBy(x => x));   // never the chin / mouth
            Assert.All(c.Items, x => Assert.True(x.Kind is ItemKind.EyePupil or ItemKind.EyeEmpty));
            Assert.InRange(c.TargetCount, 2, 4);
            Assert.Equal(c.Answer, Levels.Get(1).AnswerForCount(c.Items.Count(x => x.Kind == ItemKind.EyePupil)));
        }
    }

    [Fact]
    public void Rib_cards_4_5_6_target_5()
    {
        GameConfig.ResetDefaults();
        var l = Levels.Get(2);
        Assert.Equal(5, l.TargetCount);
        var deck = new DeckGenerator(l, 11);
        var seen = new HashSet<int>();
        for (int i = 0; i < 300; i++)
        {
            var c = deck.Next();
            Assert.InRange(c.TargetCount, 4, 6);
            Assert.Equal(0, c.DistractorCount);
            Assert.Equal(c.TargetCount, c.Items.Count);
            Assert.Equal(c.TargetCount < 5 ? SwipeDir.Left : c.TargetCount == 5 ? SwipeDir.Up : SwipeDir.Right, c.CorrectDir);
            seen.Add(c.TargetCount);
        }
        Assert.Equal(new[] { 4, 5, 6 }, seen.OrderBy(x => x));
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
            "intro", "l1_open_a", "l1_open_b", "l1_tut", "l1_chaos", "l1_win_a", "l1_win_b", "l1_post", "l1_fail", "l1_join",
            "l2_open", "l2_tut", "l2_chaos", "l2_win_a", "l2_win_b", "l2_fail", "l2_join",
            "l3_open", "l3_tut", "l3_chaos", "l3_win_a", "l3_win_b", "l3_win_c", "l3_stamp", "l3_fail",
            "ending_a", "ending_b", "ending_b2", "ending_c", "epilogue_a", "epilogue_b", "epilogue_card", "maggie_save",
        };
        foreach (var n in needed) Assert.True(book.Has(n), n);
        // Every line ID of the 2026-12-02 script (ZINDER_dialogue_2026-12-02.csv) is present...
        foreach (var id in Script2026_12_02) Assert.NotNull(book.Line(id));
        // ...and the lines it deleted are gone from playback (doc H)
        foreach (var id in new[] { "INTRO00", "INTRO06", "TUT104B", "TUT106", "TUT107", "L2WIN05", "L2WIN05A", "L2WIN06", "L2WIN04A", "L3WIN05", "L3POST01", "L3POST02", "TUT306A", "STAFF01", "EDGAR_START", "ARCH_TIMEOUT" })
            Assert.Null(book.Line(id));
        // speaking lines carry no script quote marks
        foreach (var line in book.AllLines.Where(l => !l.IsAction))
        {
            Assert.False(line.Zh.StartsWith("“") || line.En.StartsWith("\""), line.Id);
        }
    }

    static readonly string[] Script2026_12_02 =
    {
        "INTRO01", "INTRO02", "INTRO03", "INTRO04", "INTRO05", "INTRO07", "INTRO08", "INTRO09", "INTRO10", "INTRO11", "L1OPEN01", "L1OPEN02", "L1OPEN03", "L1OPEN05", "L1OPEN05A", "L1OPEN05B", "L1OPEN05C", "L1OPEN05D", "L1OPEN06", "L1OPEN07", "L1OPEN08", "L1OPEN09", "L1OPEN10", "L1OPEN11", "TUT100", "TUT101", "TUT102", "TUT102D", "TUT102E", "TUT102A", "TUT102B", "TUT102C", "TUT103", "TUT103A", "TUT103B", "TUT103AA", "TUT103C", "TUT103D", "TUT105", "TUT105A", "TUT105B", "TUT105C", "TUT104", "TUT104C", "TUT106A", "TUT108", "L1CHAOS01", "L1CHAOS02", "MAG_INS01", "L1WIN01", "L1WIN02", "L1WIN03", "L1WIN04", "L1WIN04A", "L1WIN05", "L1WIN06", "L1WIN06A", "L1WIN06B", "L1FAIL", "L1POST01", "L1POST02", "JOIN101", "JOIN102", "JOIN102A", "JOIN103", "JOIN104", "JOIN105", "JOIN106", "L2OPEN01", "L2OPEN02", "L2OPEN03", "L2OPEN04", "L2OPEN05", "L2OPEN06", "L2OPEN07", "L2OPEN07A", "L2OPEN08", "L2OPEN09", "L2OPEN10", "L2OPEN11", "L2OPEN12", "TUT200", "TUT201", "TUT202", "TUT203", "L2CHAOS01", "L2CHAOS02", "MAG_INS02", "L2WIN01", "L2WIN01A", "L2WIN01B", "L2WIN01C", "L2WIN01D", "L2WIN02", "L2WIN03", "L2WIN04", "L2FAIL", "JOIN201", "JOIN202", "JOIN203", "JOIN204", "JOIN205", "JOIN206", "MAG_INS00", "L3OPEN01", "L3OPEN02", "L3OPEN03", "L3OPEN04", "L3OPEN05", "L3OPEN06", "L3OPEN07", "L3OPEN08", "L3OPEN09", "L3OPEN10", "L3OPEN11", "L3OPEN11A", "L3OPEN11B", "L3OPEN11C", "L3OPEN12", "L3OPEN13", "L3OPEN14", "TUT301", "TUT302", "TUT303", "TUT304", "TUT305", "TUT306", "TUT307", "TUT308", "TUT309", "L3CHAOS01", "L3CHAOS02", "MAG_INS03", "L3WIN01", "L3WIN02", "L3WIN03", "L3WIN04", "L3WIN04A", "L3WIN04B", "L3WIN04C", "L3WIN04D", "L3WIN06", "L3WIN07", "L3FAIL", "END01", "END02", "END02A", "END03", "END03A", "END03B", "END03C", "END04", "END05", "END06", "END07", "END08", "END09", "END10", "END11", "END11A", "END12", "END13", "END14", "END15", "END16",
    };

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
