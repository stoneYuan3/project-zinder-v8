using System.Text.Json;
using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>
/// Playtest logs, both next to each other:
/// - results.csv: one row per finished or abandoned run (columns: <see cref="ResultRow.Header"/>).
/// - events.jsonl: one JSON object per event (GDD IV.B: card_shown, input / measure_release, system_judgment,
///   result, streak_change, chaos_change, archive_enter / tap / result, flesh_change), tagged with session,
///   run id, level and mode.
/// Exported build: next to the exe, falling back to user:// when that folder is not writable.
/// Editor runs: user://. Dev harness runs: user://shots/, so real logs stay clean.
/// </summary>
public static class ResultLog
{
    static GameRoot G => GameRoot.I;

    /// <summary>Where the last CSV row actually went (null until the first write).</summary>
    public static string? LastPath { get; private set; }

    public static string Dir
    {
        get
        {
            if (G.DevMode && !G.RealLog) return ProjectSettings.GlobalizePath("user://shots");
            if (OS.HasFeature("template")) return GameRoot.ExeDir;
            return ProjectSettings.GlobalizePath("user://");
        }
    }

    public static string FallbackDir => ProjectSettings.GlobalizePath("user://");

    public static void Append(RoundResult r, string mode, StaffLevels staff, int fleshPaid, double playSeconds)
    {
        var row = ResultRow.Format(DateTime.UtcNow, G.SessionId, G.Variant, mode, r, staff, fleshPaid, playSeconds);
        foreach (var dir in new[] { Dir, FallbackDir })
            if (TryAppend(System.IO.Path.Combine(dir, "results.csv"), (isNew => (isNew ? ResultRow.Header + "\n" : "") + row + "\n")))
            {
                LastPath = System.IO.Path.Combine(dir, "results.csv");
                return;
            }
        GD.PushError("results.csv could not be written: " + row);
    }

    internal static bool TryAppend(string path, Func<bool, string> text)
    {
        try
        {
            var dir = System.IO.Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);
            bool isNew = !System.IO.File.Exists(path) || new System.IO.FileInfo(path).Length == 0;
            System.IO.File.AppendAllText(path, text(isNew));
            return true;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"log not writable at {path}: {e.Message}");
            return false;
        }
    }
}

/// <summary>Buffers one run's events and appends them to events.jsonl when the run ends.</summary>
public sealed class EventLog
{
    private readonly List<string> _lines = new();
    private readonly string _level, _mode;
    private string _runId = "";

    public EventLog(int level, string mode)
    {
        _level = level.ToString();
        _mode = mode;
    }

    public int Count => _lines.Count;

    public void Add(LogEvent e)
    {
        var obj = new Dictionary<string, object?>
        {
            ["utc"] = DateTime.UtcNow.ToString("o"),
            ["session"] = GameRoot.I.SessionId,
            ["variant"] = GameRoot.I.Variant,
            ["run"] = _runId,
            ["level"] = _level,
            ["mode"] = _mode,
            ["type"] = e.Type,
            ["t"] = e.T,
        };
        foreach (var (k, v) in e.Data) obj[k] = v;
        _lines.Add(JsonSerializer.Serialize(obj));
    }

    public void Flush(string runId)
    {
        _runId = runId;
        if (_lines.Count == 0) return;
        // the run id is only known for sure at the end; patch it into every buffered line
        var text = string.Concat(_lines.Select(l => l.Replace("\"run\":\"\"", $"\"run\":\"{runId}\"") + "\n"));
        _lines.Clear();
        foreach (var dir in new[] { ResultLog.Dir, ResultLog.FallbackDir })
            if (ResultLog.TryAppend(System.IO.Path.Combine(dir, "events.jsonl"), _ => text)) return;
        GD.PushError("events.jsonl could not be written");
    }
}
