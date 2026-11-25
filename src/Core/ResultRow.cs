using System.Globalization;

namespace Zinder.Core;

/// <summary>One results.csv row per finished or abandoned run. The Godot side (ResultLog) only appends the text.</summary>
public static class ResultRow
{
    public const string Header =
        "timestamp_utc,session_id,variant,mode,level,seed,reason,run_flesh,flesh_paid,correct,wrong,mismeasures,timeouts," +
        "accuracy,archived,archive_goal,archive_attempts,archive_timeouts,best_streak,streak_target,streak_resets," +
        "chaos_triggers,maggie_saves,edgar_level,maggie_level,assist,time_left_s,play_seconds";

    public static string ReasonId(EndReason r) => r switch
    {
        EndReason.Won => "won",
        EndReason.TimeUp => "timeup",
        EndReason.Retry => "retry",
        _ => "quit",
    };

    /// <param name="mode">"story" (New Game / Continue flow) or "quick" (Choose level).</param>
    /// <param name="fleshPaid">Flesh actually paid out at settlement (0 when abandoned).</param>
    public static string Format(DateTime utc, string sessionId, string variant, string mode, RoundResult r,
        StaffLevels staff, int fleshPaid, double playSeconds)
    {
        var c = CultureInfo.InvariantCulture;
        string[] cols =
        {
            utc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", c),
            Csv(sessionId),
            Csv(variant),
            Csv(mode),
            r.LevelNumber.ToString(c),
            r.Seed.ToString(c),
            ReasonId(r.Reason),
            r.RunFlesh.ToString(c),
            fleshPaid.ToString(c),
            r.Correct.ToString(c),
            r.Wrong.ToString(c),
            r.Mismeasures.ToString(c),
            r.Timeouts.ToString(c),
            r.Accuracy.ToString("0.000", c),
            r.ArchivedCount.ToString(c),
            r.ArchiveGoal.ToString(c),
            r.ArchiveAttempts.ToString(c),
            r.ArchiveTimeouts.ToString(c),
            r.BestStreak.ToString(c),
            r.StreakTarget.ToString(c),
            r.StreakResets.ToString(c),
            r.ChaosTriggers.ToString(c),
            r.MaggieSaves.ToString(c),
            staff.Edgar.ToString(c),
            staff.Maggie.ToString(c),
            r.AssistMode ? "1" : "0",
            r.TimeLeft.ToString("0.00", c),
            playSeconds.ToString("0.00", c),
        };
        return string.Join(",", cols);
    }

    public static string Csv(string s) =>
        s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0 ? s : "\"" + s.Replace("\"", "\"\"") + "\"";
}
