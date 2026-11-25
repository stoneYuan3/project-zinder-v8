using System.Text.Json;
using System.Text.Json.Serialization;

namespace Zinder.Core;

/// <summary>GDD III.F settings.</summary>
public sealed class SettingsData
{
    public string Language { get; set; } = "en";   // default English
    public bool Sound { get; set; } = true;
    public bool ReduceMotion { get; set; }
    /// <summary>Archiving: standard 5 s or assisted 8 s. Assisted mode does not reduce Flesh.</summary>
    public bool AssistArchive { get; set; }
}

/// <summary>
/// Persistent progress (GDD IV.C). An unfinished run is never saved; Continue returns to reception.
/// </summary>
public sealed class SaveData
{
    public const int LevelCount = 3;

    public int Version { get; set; } = 1;
    public bool HasGame { get; set; }
    public bool IntroDone { get; set; }
    public bool[] TutorialDone { get; set; } = new bool[LevelCount];
    public bool[] Unlocked { get; set; } = { true, false, false };
    public bool[] FirstCleared { get; set; } = new bool[LevelCount];
    public int Flesh { get; set; }
    public int EdgarLevel { get; set; }             // 0 = not recruited
    public int MaggieLevel { get; set; }
    public bool EdgarIntroSeen { get; set; }
    public bool MaggieIntroSeen { get; set; }
    public bool StaffRoomTutorialDone { get; set; }
    public bool StaffRoomUnlocked { get; set; }
    /// <summary>Best streak per level and mode: [level-1][0 = standard, 1 = assisted archive].</summary>
    public int[][] BestStreak { get; set; } = NewBest();
    public bool EndingDone { get; set; }
    public string LastSettledRoundId { get; set; } = "";
    public SettingsData Settings { get; set; } = new();

    [JsonIgnore] public StaffLevels Staff => new(EdgarLevel, MaggieLevel);

    /// <summary>Wipes progress but keeps the player's settings.</summary>
    public static SaveData NewGame(SettingsData? keepSettings = null)
    {
        var s = new SaveData { HasGame = true };
        if (keepSettings != null) s.Settings = keepSettings;
        return s;
    }

    private static int[][] NewBest() => Enumerable.Range(0, LevelCount).Select(_ => new int[2]).ToArray();

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static SaveData FromJson(string json)
    {
        try
        {
            var s = JsonSerializer.Deserialize<SaveData>(json, Json) ?? new SaveData();
            s.Normalize();
            return s;
        }
        catch (JsonException)
        {
            return new SaveData();
        }
    }

    private void Normalize()
    {
        TutorialDone = Fix(TutorialDone);
        FirstCleared = Fix(FirstCleared);
        Unlocked = Fix(Unlocked);
        Unlocked[0] = true;
        if (BestStreak is not { Length: LevelCount } || BestStreak.Any(b => b is not { Length: 2 })) BestStreak = NewBest();
        EdgarLevel = Math.Clamp(EdgarLevel, 0, GameConfig.StaffMaxLevel);
        MaggieLevel = Math.Clamp(MaggieLevel, 0, GameConfig.StaffMaxLevel);
        Flesh = Math.Max(0, Flesh);
        Settings ??= new SettingsData();
        if (Settings.Language is not ("en" or "zh")) Settings.Language = "en";
    }

    private static bool[] Fix(bool[]? a)
    {
        var r = new bool[LevelCount];
        for (int i = 0; i < LevelCount; i++) r[i] = a != null && i < a.Length && a[i];
        return r;
    }
}

/// <summary>File I/O for saves; the path is supplied by the engine layer (user://save.json).</summary>
public static class SaveStore
{
    public static SaveData Load(string path) =>
        File.Exists(path) ? SaveData.FromJson(File.ReadAllText(path)) : new SaveData();

    public static void Write(string path, SaveData data)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, data.ToJson());
        File.Move(tmp, path, overwrite: true);
    }
}
