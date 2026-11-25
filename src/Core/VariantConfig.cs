using System.Reflection;
using System.Text.Json;

namespace Zinder.Core;

/// <summary>
/// Hidden tuning overrides (playtest variants): data/variants.json, e.g.
/// <code>
/// { "A": {}, "B": { "FleshPerWrong": 0, "L1": { "AnswerWindowSeconds": 4.0 } } }
/// </code>
/// Each flat key names a static <see cref="GameConfig"/> property and applies to every level. An "L{n}" object holds
/// overrides for level n only and is applied after the flat keys. Problems never throw; they come back as warnings and
/// the affected values keep their defaults.
/// </summary>
public static class VariantConfig
{
    public static List<string> Apply(string json, string variant, int level = 1)
    {
        var warnings = new List<string>();
        GameConfig.ResetDefaults();

        Dictionary<string, Dictionary<string, JsonElement>>? all;
        try
        {
            all = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, JsonElement>>>(json);
        }
        catch (JsonException e)
        {
            warnings.Add("variants.json is not valid JSON: " + e.Message);
            return warnings;
        }

        if (all == null || !all.TryGetValue(variant, out var overrides))
        {
            warnings.Add($"variant '{variant}' not found in variants.json; using defaults");
            return warnings;
        }

        // Flat keys first (every level), then this level's own section.
        foreach (var (key, value) in overrides)
        {
            if (IsLevelSection(key)) continue;
            Set(variant, key, value, warnings);
        }
        if (overrides.TryGetValue("L" + level, out var section))
        {
            if (section.ValueKind != JsonValueKind.Object)
                warnings.Add($"variant '{variant}': 'L{level}' must be an object");
            else
                foreach (var p in section.EnumerateObject()) Set(variant, p.Name, p.Value, warnings, $"L{level}.");
        }
        return warnings;
    }

    private static bool IsLevelSection(string key) =>
        key.Length > 1 && key[0] == 'L' && key[1..].All(char.IsDigit);

    private static void Set(string variant, string key, JsonElement value, List<string> warnings, string prefix = "")
    {
        var prop = typeof(GameConfig).GetProperty(key, BindingFlags.Public | BindingFlags.Static);
        if (prop == null || !prop.CanWrite)
        {
            warnings.Add($"variant '{variant}': unknown tunable '{prefix}{key}'");
            return;
        }
        try
        {
            var type = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
            object? v = value.ValueKind == JsonValueKind.Null ? null : value.Deserialize(type);
            prop.SetValue(null, v);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or ArgumentException)
        {
            warnings.Add($"variant '{variant}': bad value for '{prefix}{key}': {value}");
        }
    }
}
