using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>
/// Autoload. Owns the save, the locale table and story book, the shared theme and audio, the hidden tuning variant,
/// the session id and the dev command-line flags.
/// </summary>
public partial class GameRoot : Node
{
    public static GameRoot I { get; private set; } = null!;

    public Loc Loc { get; private set; } = null!;
    public StoryBook Story { get; private set; } = null!;
    public Theme Theme { get; private set; } = null!;
    public Sfx Sfx { get; private set; } = null!;
    public SaveData Save { get; private set; } = new();

    /// <summary>Hidden tuning variant (data/variants.json): -- --variant=X, else variant.txt next to the exe, else "A".</summary>
    public string Variant { get; private set; } = "A";
    /// <summary>One id per launch, written to every CSV row and event.</summary>
    public string SessionId { get; } = Guid.NewGuid().ToString("N")[..12];

    /// <summary>Test hook: fixed deck seed via  -- --seed=1234  (never shown in the UI).</summary>
    public int? FixedSeed { get; private set; }
    /// <summary>Dev hook: -- --shots  renders verification screenshots to user://shots and quits.</summary>
    public bool ShotsMode { get; private set; }
    /// <summary>Dev hook: -- --autoplay  plays New Game to the ending with real input events and quits.</summary>
    public bool AutoplayMode { get; private set; }
    public bool DevMode => ShotsMode || AutoplayMode;
    /// <summary>Dev hook: -- --real-log  makes a dev run write logs where a real play would (export smoke test).</summary>
    public bool RealLog { get; private set; }

    public bool ReduceMotion => Save.Settings.ReduceMotion;
    public event Action? LanguageChanged;

    public override void _EnterTree()
    {
        I = this;
        string? variantArg = null;
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--seed=") && int.TryParse(arg[7..], out int seed)) FixedSeed = seed;
            if (arg.StartsWith("--variant=")) variantArg = arg[10..].Trim();
            if (arg == "--shots") ShotsMode = true;
            if (arg == "--autoplay") AutoplayMode = true;
            if (arg == "--real-log") RealLog = true;
        }
        Variant = ResolveVariant(variantArg);
        ApplyVariant(1);
        Loc = Loc.FromJson(ReadText("res://data/locale.json"));
        Story = StoryBook.FromJson(ReadText("res://data/story.json"));
        // Dev runs start from a fresh in-memory save so they never touch the player's progress.
        Save = DevMode ? new SaveData() : SaveStore.Load(SavePath);
        Loc.Language = Save.Settings.Language;
        Theme = BuildTheme();
        Sfx = new Sfx { Name = "Sfx" };
        AddChild(Sfx);
        Sfx.Enabled = Save.Settings.Sound;
        GD.Print($"[ZinderV8] variant={Variant} session={SessionId} save={SavePath}");
    }

    public string SavePath => ProjectSettings.GlobalizePath(DevMode ? "user://shots/dev_save.json" : "user://save.json");

    /// <summary>Saves immediately (results, unlocks, upgrades, flags, settings).</summary>
    public void Persist()
    {
        try { SaveStore.Write(SavePath, Save); }
        catch (Exception e) { GD.PushError("save failed: " + e.Message); }
    }

    public void StartNewSave()
    {
        Save = SaveData.NewGame(Save.Settings);
        Persist();
    }

    /// <summary>Settings: reset progress (keeps settings).</summary>
    public void ResetProgress()
    {
        Save = new SaveData { Settings = Save.Settings };
        Persist();
    }

    internal static string ReadText(string path)
    {
        using var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
        return f?.GetAsText() ?? "";
    }

    public static string ExeDir => System.IO.Path.GetDirectoryName(OS.GetExecutablePath()) ?? "";

    private static string ResolveVariant(string? arg)
    {
        if (!string.IsNullOrEmpty(arg)) return arg;
        try
        {
            var file = System.IO.Path.Combine(ExeDir, "variant.txt");
            if (System.IO.File.Exists(file))
            {
                var v = System.IO.File.ReadAllText(file).Trim();
                if (v != "") return v;
            }
        }
        catch (Exception e) { GD.PushWarning("variant.txt unreadable: " + e.Message); }
        return "A";
    }

    /// <summary>Resets every tunable, then applies the variant's overrides (shared keys, then "L{level}"). Called before each run.</summary>
    public void ApplyVariant(int level)
    {
        var json = ReadText("res://data/variants.json");
        foreach (var w in VariantConfig.Apply(json == "" ? "{}" : json, Variant, level)) GD.PushWarning("[variants] " + w);
    }

    public string T(string key) => Loc.Get(key);
    public string F(string key, params object[] args) => Loc.F(key, args);
    public string Lang => Loc.Language;

    public int NewSeed() => FixedSeed ?? (int)(GD.Randi() & 0x7FFFFFFF);

    public void SetLanguage(string lang)
    {
        Loc.Language = lang;
        Save.Settings.Language = lang;
        Persist();
        LanguageChanged?.Invoke();
    }

    public void SetSound(bool on)
    {
        Save.Settings.Sound = on;
        Sfx.Enabled = on;
        Persist();
    }

    private static Theme BuildTheme()
    {
        // System font with CJK fallbacks; no downloaded font files.
        var font = new SystemFont
        {
            FontNames = new[] { "Segoe UI", "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "Noto Sans SC", "SimHei", "sans-serif" },
            Antialiasing = TextServer.FontAntialiasing.Gray,
        };
        var bold = new SystemFont { FontNames = font.FontNames, FontWeight = 700 };
        var t = new Theme { DefaultFont = font, DefaultFontSize = 28 };
        t.SetFont("bold", "Fonts", bold);
        UiKit.StyleTheme(t, bold);
        return t;
    }
}
