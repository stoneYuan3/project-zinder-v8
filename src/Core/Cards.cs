namespace Zinder.Core;

/// <summary>One placed object on a card. Slot meaning depends on the kind:
/// EyePupil / EyeEmpty: painted socket 0-4. Rib: index only (the X-ray image is picked by the rib count).
/// Hat: 0 = tall hat, 1 = tall hair.</summary>
public sealed record ItemPlacement(ItemKind Kind, int Slot, float RotationDeg, bool Flip);

/// <summary>
/// One candidate card. The judged answer is derived from the same data the view draws (CDD II.D:
/// "a card can never show 3 when the data says 4"):
/// - count_classify: the item list (only <see cref="LevelDef.Target"/> items count).
/// - range_measure: the candidate's true height to the top of the skull.
/// </summary>
public sealed class CardSpec
{
    public required int Serial { get; init; }
    public required LevelDef Level { get; init; }
    public required int LookId { get; init; }
    /// <summary>Counting levels: the placed items. Height levels: at most one Hat.</summary>
    public IReadOnlyList<ItemPlacement> Items { get; init; } = Array.Empty<ItemPlacement>();
    /// <summary>Height levels: true height in cm (to the top of the skull).</summary>
    public int HeightCm { get; init; }
    /// <summary>Height levels (v8.5): this card's zone height, centred on the skull top.</summary>
    public int ZoneCm { get; init; }
    /// <summary>Height levels (v8.5): where the line starts and which way it first moves (+1 up, −1 down).</summary>
    public double MarkerStartCm { get; init; }
    public int MarkerStartDir { get; init; } = 1;
    /// <summary>The level's story partner (S1-S3, v8.4): only ever an archive card; drawn as its full-body art,
    /// never counted or measured, and always matches the request.</summary>
    public bool Partner { get; init; }

    public int LevelNumber => Level.Number;
    public Mechanic Mechanic => Level.Mechanic;
    public ItemKind Target => Level.Target;
    public bool Measures => Level.Measures;
    public int TargetCount => Items.Count(i => i.Kind == Level.Target);
    public int DistractorCount => Items.Count(i => i.Kind == ItemKind.Hat);
    public ItemPlacement? Hat => Items.FirstOrDefault(i => i.Kind == ItemKind.Hat);
    public Answer Answer => Partner ? Answer.Equal : Measures ? Level.AnswerForHeight(HeightCm) : Level.AnswerForCount(TargetCount);
    public SwipeDir CorrectDir => Answer.ToDir();
    /// <summary>Height levels: the 1-based band of the true height.</summary>
    public int Band => Measures ? HeightRules.BandOf(Level, HeightCm) : 0;

    /// <summary>Full visual identity used for "avoid recent identical card".</summary>
    public string Signature => Partner ? "partner:" + Level.StoryPartnerId : Measures
        ? $"{LookId}:{HeightCm}:{(Hat == null ? -1 : Hat.Slot)}"
        : LookId + ":" + string.Join(",", Items.OrderBy(i => i.Kind).ThenBy(i => i.Slot).Select(i => $"{(int)i.Kind}@{i.Slot}"));

    /// <summary>A counting card with the given items (tutorials / tests).</summary>
    public static CardSpec Custom(LevelDef level, int lookId, IEnumerable<ItemPlacement> items) =>
        new() { Serial = -1, Level = level, LookId = lookId, Items = items.ToList() };

    /// <summary>A height card with the given height (tutorials / tests); hat = 0 tall hat, 1 tall hair. The zone is
    /// the tutorial height unless given; the line starts per the usual rule from <paramref name="startSeed"/>.</summary>
    public static CardSpec Custom(LevelDef level, int lookId, int heightCm, int? hat = null, int? zoneCm = null, int startSeed = 0)
    {
        int zone = zoneCm ?? level.TutorialZoneHeightCm;
        var (start, dir) = HeightRules.PickStart(level, heightCm, zone, new Random(startSeed));
        return new()
        {
            Serial = -1, Level = level, LookId = lookId, HeightCm = heightCm, ZoneCm = zone,
            MarkerStartCm = start, MarkerStartDir = dir,
            Items = hat is int h ? new[] { new ItemPlacement(ItemKind.Hat, h, 0, false) } : Array.Empty<ItemPlacement>(),
        };
    }

    /// <summary>A counting card with exactly <paramref name="count"/> targets (L1 eyes / L2 ribs).</summary>
    public static CardSpec Counting(LevelDef level, int serial, int lookId, int count, bool easy, Random rng) =>
        new() { Serial = serial, Level = level, LookId = lookId, Items = CardLayout.Build(level, count, easy, rng) };

    /// <summary>A height card inside band <paramref name="band"/> (no head decoration: hats were removed in v8.3).</summary>
    public static CardSpec Height(LevelDef level, int serial, int lookId, int band, bool easy, Random rng)
    {
        var (min, max) = level.BandHeights(band, centered: easy);
        int h = rng.Next(min, max + 1);
        int zone = level.ZoneHeightsCm[rng.Next(level.ZoneHeightsCm.Length)];
        var (start, dir) = HeightRules.PickStart(level, h, zone, rng);
        return new CardSpec
        {
            Serial = serial, Level = level, LookId = lookId, HeightCm = h, ZoneCm = zone,
            MarkerStartCm = start, MarkerStartDir = dir, Items = new List<ItemPlacement>(),
        };
    }
}

public static class CardLayout
{
    /// <summary>L1 socket order used for easy cards: the two upper, then the two lower.</summary>
    private static readonly int[] EasyOrder = { 0, 1, 2, 3 };

    public static List<ItemPlacement> Build(LevelDef level, int targetCount, bool easy, Random rng)
    {
        if (level.FixedSockets) return BuildEyes(level.Sockets, targetCount, easy, rng);
        if (level.Xray) return Enumerable.Range(0, targetCount).Select(i => new ItemPlacement(ItemKind.Rib, i, 0f, false)).ToList();
        throw new NotSupportedException("No layout for target " + level.Target);
    }

    /// <summary>L1: five fixed painted sockets. Easy cards fill the face sockets first (no moving empty socket);
    /// later the empty sockets move between the five positions (CDD II.K).</summary>
    private static List<ItemPlacement> BuildEyes(int sockets, int targetCount, bool easy, Random rng)
    {
        var pupilSlots = easy
            ? EasyOrder.Take(targetCount).ToList()
            : Shuffle(Enumerable.Range(0, sockets).ToList(), rng).Take(targetCount).ToList();
        var items = new List<ItemPlacement>();
        for (int s = 0; s < sockets; s++)
            items.Add(new ItemPlacement(pupilSlots.Contains(s) ? ItemKind.EyePupil : ItemKind.EyeEmpty, s, 0f, false));
        return items;
    }

    public static List<T> Shuffle<T>(List<T> list, Random rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }
}

/// <summary>
/// Controlled-random ordinary deck (CDD II.D / II.E). Every hidden batch of 6 holds 2 fewer / 2 equal / 2 more
/// (L3: one each from bands 1, 2, 4, 5 and two from band 3), and across batches: same direction at most 2 in a row,
/// non-equal at most 3 in a row, the same base character never twice in a row (when there is more than one), and
/// recent cards avoid exact repeats (appearance is relaxed first; answers never are). Rules never change with
/// performance; the seed fully determines the deck.
/// </summary>
public sealed class DeckGenerator
{
    private readonly LevelDef _level;
    private readonly Random _rng;
    private readonly Queue<Answer> _pending = new();
    private readonly List<Answer> _history = new();
    private readonly LinkedList<string> _recentSignatures = new();
    private int _lastLook = -1;
    private int _serial;
    // L3: alternate between the two short bands and the two tall bands so every batch covers 1, 2, 4 and 5.
    private int _shortToggle, _tallToggle;

    private static readonly List<Answer[]> AllBatchOrders = BuildOrders();

    public DeckGenerator(LevelDef level, int seed)
    {
        _level = level;
        _rng = new Random(seed);
        _shortToggle = _rng.Next(2);
        _tallToggle = _rng.Next(2);
    }

    public IReadOnlyList<Answer> History => _history;
    public int Dealt => _serial;

    public CardSpec Next()
    {
        if (_pending.Count == 0) RefillBatch();
        var answer = _pending.Dequeue();
        _history.Add(answer);
        bool easy = _serial < GameConfig.EasyCardCount;

        int band = 0;
        if (_level.Measures)
        {
            int target = _level.TargetBand;
            band = answer switch
            {
                Answer.Equal => target,
                Answer.Less => target - 2 + (_shortToggle++ % 2),     // bands 1 / 2
                _ => target + 1 + (_tallToggle++ % 2),                // bands 4 / 5
            };
        }

        var looks = _level.LookIds.Where(l => l != _lastLook).ToArray();
        if (looks.Length == 0) looks = _level.LookIds;
        CardSpec? card = null;
        for (int attempt = 0; attempt < 40; attempt++)
        {
            int look = looks[_rng.Next(looks.Length)];
            card = _level.Measures
                ? CardSpec.Height(_level, _serial, look, band, easy, _rng)
                : CardSpec.Counting(_level, _serial, look, _level.CountFor(answer), easy, _rng);
            if (!_recentSignatures.Contains(card.Signature)) break;
        }
        _serial++;
        _lastLook = card!.LookId;
        _recentSignatures.AddLast(card.Signature);
        while (_recentSignatures.Count > GameConfig.RecentUniqueWindow - 1) _recentSignatures.RemoveFirst();
        return card;
    }

    private void RefillBatch()
    {
        var shuffled = CardLayout.Shuffle(new List<Answer[]>(AllBatchOrders), _rng);
        var order = shuffled.First(o => IsValidContinuation(_history, o));
        foreach (var a in order) _pending.Enqueue(a);
    }

    public static bool IsValidContinuation(IReadOnlyList<Answer> history, IReadOnlyList<Answer> next)
    {
        var seq = history.Skip(Math.Max(0, history.Count - 4)).Concat(next).ToList();
        return SatisfiesRunRules(seq);
    }

    public static bool SatisfiesRunRules(IReadOnlyList<Answer> seq)
    {
        int same = 0, notEqual = 0;
        for (int i = 0; i < seq.Count; i++)
        {
            same = i > 0 && seq[i] == seq[i - 1] ? same + 1 : 1;
            notEqual = seq[i] != Answer.Equal ? notEqual + 1 : 0;
            if (same > GameConfig.MaxSameDirectionRun || notEqual > GameConfig.MaxNotEqualRun) return false;
        }
        return true;
    }

    private static List<Answer[]> BuildOrders()
    {
        var seen = new HashSet<string>();
        var list = new List<Answer[]>();
        var bag = new[] { Answer.Less, Answer.Less, Answer.Equal, Answer.Equal, Answer.More, Answer.More };
        Permute(bag, 0, list, seen);
        return list;
    }

    private static void Permute(Answer[] a, int k, List<Answer[]> outList, HashSet<string> seen)
    {
        if (k == a.Length)
        {
            var key = string.Join("", a.Select(x => (int)x));
            if (seen.Add(key)) outList.Add((Answer[])a.Clone());
            return;
        }
        for (int i = k; i < a.Length; i++)
        {
            (a[k], a[i]) = (a[i], a[k]);
            Permute(a, k + 1, outList, seen);
            (a[k], a[i]) = (a[i], a[k]);
        }
    }
}

/// <summary>
/// Archive-stage Undead Soulmates (CDD V5.2 II.G): each time the streak target is reached, a new candidate is built
/// at random from the level's ordinary art and always meets the request (L1 exactly 3 pupils in random sockets,
/// L2 the 5-rib X-ray, L3 a height of 172-178 cm). Separate from the ordinary deck; looks avoid repeats in a run.
/// S1-S3 never appear here.
/// </summary>
public sealed class ArchiveCandidates
{
    private readonly LevelDef _level;
    private readonly Random _rng;
    private readonly HashSet<string> _used = new();

    public ArchiveCandidates(LevelDef level, int seed)
    {
        _level = level;
        _rng = new Random(seed ^ 0x5A5A);
    }

    /// <summary>v8.4: the level's partner (S1-S3) until it has been archived this run; then random valid cards.</summary>
    public CardSpec Next(bool partnerArchived)
    {
        if (!partnerArchived) return PartnerCard(_level);
        return Next();
    }

    public static CardSpec PartnerCard(LevelDef level) => new() { Serial = -1, Level = level, LookId = 0, Partner = true };

    public CardSpec Next()
    {
        CardSpec card = Build(_level, _rng);
        for (int attempt = 0; attempt < 30 && _used.Contains(card.Signature); attempt++) card = Build(_level, _rng);
        _used.Add(card.Signature);
        return card;
    }

    public static CardSpec Build(LevelDef level, Random rng)
    {
        int look = level.LookIds[rng.Next(level.LookIds.Length)];
        if (level.Measures)
        {
            var (min, max) = level.BandHeights(level.TargetBand, centered: false);
            return new CardSpec { Serial = -1, Level = level, LookId = look, HeightCm = rng.Next(min, max + 1) };
        }
        return CardSpec.Counting(level, -1, look, level.TargetCount, easy: false, rng);
    }
}
