using System.Text.Json;

namespace Zinder.Core;

/// <summary>Central UI string table: data/locale.json  { "key": { "en": "...", "zh": "..." } }.</summary>
public sealed class Loc
{
    private readonly Dictionary<string, Dictionary<string, string>> _table;
    public string Language { get; set; } = "en";

    public Loc(Dictionary<string, Dictionary<string, string>> table) => _table = table;

    public static Loc FromJson(string json) =>
        new(JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(json)
            ?? new Dictionary<string, Dictionary<string, string>>());

    public IEnumerable<string> Keys => _table.Keys;
    public bool Has(string key) => _table.ContainsKey(key);

    public string Get(string key, string? lang = null)
    {
        lang ??= Language;
        if (_table.TryGetValue(key, out var entry))
        {
            if (entry.TryGetValue(lang, out var s)) return s;
            if (entry.TryGetValue("en", out var en)) return en;
        }
        return "#" + key;
    }

    public string F(string key, params object[] args) => string.Format(Get(key), args);
}

/// <summary>One scripted line (GDD II.N). <see cref="Id"/> is the script line ID used by programming and localization.</summary>
public sealed class StoryLine
{
    public string Id { get; set; } = "";
    /// <summary>Speaker id (locale key speaker.&lt;id&gt;); "action" = stage direction with no nameplate.</summary>
    public string Speaker { get; set; } = "";
    public string En { get; set; } = "";
    public string Zh { get; set; } = "";
    /// <summary>Optional stage cue handled by the scene (e.g. "doorbell", "stamp", "caption:&lt;key&gt;").</summary>
    public string? Cue { get; set; }
    /// <summary>Portrait variant (CDD: one variant per character): guilty / cry / smile / excited / plates.</summary>
    public string? Mood { get; set; }
    /// <summary>Prop shown in the display frame with this line (e.g. "s1", "ring", "folder_open:1").</summary>
    public string? Prop { get; set; }
    public string Text(string lang) => lang == "zh" ? Zh : En;
    public bool IsAction => Speaker == "action";
}

/// <summary>Every narrative line, in data/story.json  { "sequenceId": [ {id,speaker,en,zh,cue?}, ... ] }.</summary>
public sealed class StoryBook
{
    private readonly Dictionary<string, List<StoryLine>> _seq;
    public StoryBook(Dictionary<string, List<StoryLine>> seq) => _seq = seq;

    private static readonly JsonSerializerOptions Opt = new() { PropertyNameCaseInsensitive = true };

    public static StoryBook FromJson(string json) =>
        new(JsonSerializer.Deserialize<Dictionary<string, List<StoryLine>>>(json, Opt) ?? new());

    public IReadOnlyList<StoryLine> Get(string id) =>
        _seq.TryGetValue(id, out var l) ? l : throw new KeyNotFoundException("Story sequence missing: " + id);

    public bool Has(string id) => _seq.ContainsKey(id);

    /// <summary>A single line by its script ID (e.g. "L1CHAOS").</summary>
    public StoryLine? Line(string lineId) => _seq.Values.SelectMany(l => l).FirstOrDefault(l => l.Id == lineId);

    public IEnumerable<string> Ids => _seq.Keys;
    public IEnumerable<StoryLine> AllLines => _seq.Values.SelectMany(l => l);
}
