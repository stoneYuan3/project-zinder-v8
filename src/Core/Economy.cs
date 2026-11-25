namespace Zinder.Core;

public enum StaffId { Edgar, Maggie }

public sealed class SettlementReport
{
    /// <summary>False if this run was already settled or was abandoned (run Flesh lost).</summary>
    public bool Granted { get; init; }
    public bool Won { get; init; }
    public int RunFlesh { get; init; }          // kept on success and on natural failure
    public int ClearFlesh { get; init; }        // success only
    public int FirstClearFlesh { get; init; }   // first success of that level only
    public int Total => RunFlesh + ClearFlesh + FirstClearFlesh;
    public int Balance { get; init; }
    public bool NewBestStreak { get; init; }
    public bool FirstClear { get; init; }
    /// <summary>Locale keys for unlock notices.</summary>
    public List<string> UnlockKeys { get; init; } = new();
}

public enum UpgradeResult { Ok, NotJoined, MaxLevel, InsufficientFlesh }

/// <summary>Flesh economy and results (GDD II.J) and employee upgrades (GDD II.I).</summary>
public static class Economy
{
    /// <summary>
    /// Pays out a run exactly once. Natural failure keeps run Flesh with no clear bonus. Voluntary exit / retry
    /// forfeits everything. Replays pay normal rewards but never repeat first-clear rewards or recruitment.
    /// The caller must persist the save immediately afterwards.
    /// </summary>
    public static SettlementReport Settle(SaveData save, RoundResult r)
    {
        if (r.Reason is EndReason.Quit or EndReason.Retry or EndReason.None || save.LastSettledRoundId == r.RoundId)
            return new SettlementReport { Granted = false, Won = r.Won, Balance = save.Flesh };

        save.LastSettledRoundId = r.RoundId;
        int li = r.LevelNumber - 1;
        bool first = r.Won && !save.FirstCleared[li];
        int clear = r.Won ? GameConfig.FleshClear : 0;
        int firstFlesh = first ? GameConfig.FleshFirstClear : 0;
        save.Flesh += r.RunFlesh + clear + firstFlesh;

        int mode = r.AssistMode ? 1 : 0;
        bool newBest = r.BestStreak > save.BestStreak[li][mode];
        if (newBest) save.BestStreak[li][mode] = r.BestStreak;

        var unlocks = new List<string>();
        if (first)
        {
            save.FirstCleared[li] = true;
            if (r.LevelNumber == 1)
            {
                if (save.EdgarLevel == 0) save.EdgarLevel = 1;
                save.StaffRoomUnlocked = true;
                save.Unlocked[1] = true;
                unlocks.AddRange(new[] { "unlock.edgar", "unlock.staffroom", "unlock.level2" });
            }
            else if (r.LevelNumber == 2)
            {
                if (save.MaggieLevel == 0) save.MaggieLevel = 1;
                save.Unlocked[2] = true;
                unlocks.AddRange(new[] { "unlock.maggie", "unlock.level3" });
            }
            else
            {
                unlocks.Add("unlock.ending");
            }
        }
        return new SettlementReport
        {
            Granted = true, Won = r.Won, RunFlesh = r.RunFlesh, ClearFlesh = clear, FirstClearFlesh = firstFlesh,
            NewBestStreak = newBest, FirstClear = first, UnlockKeys = unlocks, Balance = save.Flesh,
        };
    }

    public static int Level(SaveData s, StaffId id) => id == StaffId.Edgar ? s.EdgarLevel : s.MaggieLevel;

    /// <summary>Cost of the next level, or 0 when not recruited / maxed.</summary>
    public static int NextCost(SaveData s, StaffId id)
    {
        int lv = Level(s, id);
        return lv is >= 1 and < GameConfig.StaffMaxLevel ? GameConfig.UpgradeCost[lv] : 0;
    }

    /// <summary>Checks the balance first, then deducts. The caller saves immediately on Ok.</summary>
    public static UpgradeResult TryUpgrade(SaveData s, StaffId id)
    {
        int lv = Level(s, id);
        if (lv == 0) return UpgradeResult.NotJoined;
        if (lv >= GameConfig.StaffMaxLevel) return UpgradeResult.MaxLevel;
        int cost = GameConfig.UpgradeCost[lv];
        if (s.Flesh < cost) return UpgradeResult.InsufficientFlesh;
        s.Flesh -= cost;
        if (id == StaffId.Edgar) s.EdgarLevel++;
        else s.MaggieLevel++;
        return UpgradeResult.Ok;
    }
}
