namespace Zinder.Core;

/// <summary>One placed object on a card. Slot meaning depends on the kind:
/// EyePupil / EyeEmpty: socket 0-3. Rib: rib row 0-5 inside the chest window. Scar: torso spot 0-3.
/// RibNecklace / SuspenderStrap: slot 0 (one per card).</summary>
public sealed record ItemPlacement(ItemKind Kind, int Slot, float RotationDeg, bool Flip);

/// <summary>
/// One candidate card. The judged answer is derived from the same data the view draws (GDD II.D:
/// "a card can never show 3 when the data says 4"):
/// - count_classify: the item list (only <see cref="LevelDef.Target"/> items count).
/// - range_measure: the zombie's true height to the top of the skull.
/// </summary>
public sealed class CardSpec
{
    public required int Serial { get; init; }
    public required LevelDef Level { get; init; }
    public required int LookId { get; init; }
    /// <summary>Counting levels: the placed items.</summary>
    public IReadOnlyList<ItemPlacement> Items { get; init; } = Array.Empty<ItemPlacement>();
    /// <summary>Height levels: true height in cm (to the top of the skull).</summary>
    public int HeightCm { get; init; }
    /// <summary>Height levels: hat or tall hair above the skull (never counts).</summary>
    public HeadExtra Extra { get; init; }

    public int LevelNumber => Level.Number;
    public Mechanic Mechanic => Level.Mechanic;
    public ItemKind Target => Level.Target;
    public bool Measures => Level.Measures;
    public int TargetCount => Items.Count(i => i.Kind == Level.Target);
    public int DistractorCount => Items.Count(i => i.Kind != Level.Target && i.Kind != ItemKind.EyeEmpty);
    public Answer Answer => Measures ? Level.AnswerForHeight(HeightCm) : Level.AnswerForCount(TargetCount);
    public SwipeDir CorrectDir => Answer.ToDir();

    /// <summary>Full visual identity used for "avoid recent identical card".</summary>
    public string Signature => Measures
        ? $"{LookId}:{HeightCm}:{(int)Extra}"
        : LookId + ":" + string.Join(",", Items.OrderBy(i => i.Kind).ThenBy(i => i.Slot).Select(i => $"{(int)i.Kind}@{i.Slot}"));

    /// <summary>A counting card with the given items (tutorials / tests).</summary>
    public static CardSpec Custom(LevelDef level, int lookId, IEnumerable<ItemPlacement> items) =>
        new() { Serial = -1, Level = level, LookId = lookId, Items = items.ToList() };

    /// <summary>A height card with the given height (tutorials / tests).</summary>
    public static CardSpec Custom(LevelDef level, int lookId, int heightCm, HeadExtra extra = HeadExtra.None) =>
        new() { Serial = -1, Level = level, LookId = lookId, HeightCm = heightCm, Extra = extra };

    /// <summary>Generation order (GDD II.D): answer -> count -> base character (caller) -> layout -> distractors.</summary>
    public static CardSpec Make(LevelDef level, int serial, int lookId, Answer answer, bool easy, Random rng)
    {
        if (level.Measures)
        {
            var (min, max) = level.HeightBand(answer);
            int h = rng.Next(min, max + 1);
            var extra = easy ? HeadExtra.None : rng.Next(4) switch { 0 => HeadExtra.Hat, 1 => HeadExtra.TallHair, _ => HeadExtra.None };
            return new CardSpec { Serial = serial, Level = level, LookId = lookId, HeightCm = h, Extra = extra };
        }
        return new CardSpec { Serial = serial, Level = level, LookId = lookId, Items = CardLayout.Build(level, level.CountFor(answer), easy, rng) };
    }
}

public static class CardLayout
{
    public const int EyeSockets = 4;
    public const int RibRows = 6;
    public const int ScarSpots = 4;

    public static List<ItemPlacement> Build(LevelDef level, int targetCount, bool easy, Random rng)
    {
        if (level.FixedSockets) return BuildEyes(targetCount, easy, rng);
        if (level.Target == ItemKind.Rib) return BuildRibs(level, targetCount, easy, rng);
        throw new NotSupportedException("No layout for target " + level.Target);
    }

    /// <summary>L1: four fixed sockets. Easy cards fill the normal positions first; later the empty sockets vary.</summary>
    private static List<ItemPlacement> BuildEyes(int targetCount, bool easy, Random rng)
    {
        List<int> pupilSlots;
        if (easy)
        {
            pupilSlots = new List<int> { 0, 1, 2, 3 }.Take(targetCount).ToList();
            if (targetCount == 3 && rng.Next(2) == 0) pupilSlots = new List<int> { 0, 1, 3 };
        }
        else pupilSlots = Shuffle(new List<int> { 0, 1, 2, 3 }, rng).Take(targetCount).ToList();

        var items = new List<ItemPlacement>();
        for (int s = 0; s < EyeSockets; s++)
            items.Add(new ItemPlacement(pupilSlots.Contains(s) ? ItemKind.EyePupil : ItemKind.EyeEmpty, s, 0f, false));
        return items;
    }

    /// <summary>L2: ribs in rows of the torn-chest window, then 0..cap distractors (each a distinct spot).</summary>
    private static List<ItemPlacement> BuildRibs(LevelDef level, int targetCount, bool easy, Random rng)
    {
        var items = new List<ItemPlacement>();
        // Easy: one solid block of ribs from the top. Later: any rows.
        var rows = easy
            ? Enumerable.Range(rng.Next(RibRows - targetCount + 1), targetCount).ToList()
            : Shuffle(Enumerable.Range(0, RibRows).ToList(), rng).Take(targetCount).OrderBy(r => r).ToList();
        float maxRot = easy ? 0f : 6f;
        foreach (int r in rows)
            items.Add(new ItemPlacement(ItemKind.Rib, r, (float)(rng.NextDouble() * 2 - 1) * maxRot, rng.Next(2) == 0));

        int cap = easy ? level.MaxDistractorsEasy : level.MaxDistractorsLater;
        int n = rng.Next(cap + 1);
        var scarSpots = Shuffle(Enumerable.Range(0, ScarSpots).ToList(), rng);
        var usedKinds = new HashSet<ItemKind>();
        int scarIdx = 0;
        for (int i = 0; i < n; i++)
        {
            var options = level.Distractors.Where(k => k == ItemKind.Scar || !usedKinds.Contains(k)).ToArray();
            var kind = options[rng.Next(options.Length)];
            usedKinds.Add(kind);
            int slot = kind == ItemKind.Scar ? scarSpots[scarIdx++] : 0;
            float rot = kind == ItemKind.Scar ? (float)(rng.NextDouble() * 2 - 1) * 35f : 0f;
            items.Add(new ItemPlacement(kind, slot, rot, rng.Next(2) == 0));
        }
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
/// Controlled-random ordinary deck (GDD II.D). Every hidden batch of 6 holds 2 fewer / 2 equal / 2 more, and across
/// batches: same direction at most 2 in a row, non-equal at most 3 in a row, the same base character never twice in a
/// row, and recent cards avoid exact repeats (appearance is relaxed first if all constraints cannot hold; answers never
/// are). Rules never change with performance; the seed fully determines the deck.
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

    private static readonly List<Answer[]> AllBatchOrders = BuildOrders();

    public DeckGenerator(LevelDef level, int seed)
    {
        _level = level;
        _rng = new Random(seed);
    }

    public IReadOnlyList<Answer> History => _history;
    public int Dealt => _serial;

    public CardSpec Next()
    {
        if (_pending.Count == 0) RefillBatch();
        var answer = _pending.Dequeue();
        _history.Add(answer);
        bool easy = _serial < GameConfig.EasyCardCount;

        var looks = _level.LookIds.Where(l => l != _lastLook).ToArray();
        CardSpec? card = null;
        for (int attempt = 0; attempt < 40; attempt++)
        {
            int look = looks[_rng.Next(looks.Length)];
            card = CardSpec.Make(_level, _serial, look, answer, easy, _rng);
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
/// Verified candidate pool (GDD II.G): separate from the ordinary deck; an archived ID never repeats in the same run;
/// a candidate who timed out may appear again.
/// </summary>
public sealed class TrueCandidatePool
{
    private readonly LevelDef _level;
    private readonly Random _rng;

    public TrueCandidatePool(LevelDef level, int seed)
    {
        _level = level;
        _rng = new Random(seed ^ 0x5A5A);
    }

    public TrueCandidateDef Pick(IReadOnlyCollection<string> archivedIds)
    {
        var choices = _level.TruePool.Where(c => !archivedIds.Contains(c.Id)).ToArray();
        return choices[_rng.Next(choices.Length)];
    }

    /// <summary>The verified card: always meets the request; stable per ID.</summary>
    public static CardSpec CardFor(LevelDef level, TrueCandidateDef def)
    {
        int hash = 17;
        foreach (char c in def.Id) hash = unchecked(hash * 31 + c);
        return CardSpec.Make(level, -1, def.LookId, Answer.Equal, easy: true, new Random(hash));
    }
}
