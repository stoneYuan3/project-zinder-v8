namespace Zinder.Core;

public enum RoundPhase { Normal, Archive, Won, Lost }
public enum ChaosState { Normal, Active, Recovery }
public enum ArchiveStage { None, Entering, Active }
public enum EndReason { None, Won, TimeUp, Quit, Retry }

public enum RoundEvent
{
    Correct,
    Wrong,
    Mismeasure,
    CardTimeout,
    StreakReset,
    ChaosGained,
    MaggieSaved,
    ChaosStarted,
    ChaosRecoveryStarted,
    ChaosEnded,
    ArchiveStarted,
    ArchiveInputOpened,
    ArchiveTap,
    ArchiveSuccess,
    ArchiveTimeout,
    Won,
    Lost,
}

public enum SubmitOutcome { Rejected, Ignored, Correct, Wrong }

/// <summary>Employee levels snapshotted at run start (0 = not recruited).</summary>
public readonly record struct StaffLevels(int Edgar, int Maggie)
{
    public static readonly StaffLevels None = new(0, 0);
}

/// <summary>One structured log event (GDD IV.B "event logging"). <see cref="T"/> = seconds since the run started.</summary>
public sealed record LogEvent(string Type, double T, IReadOnlyDictionary<string, object?> Data);

/// <summary>
/// All in-round rules (GDD II.D-II.J). Driven by Submit / PressMeasure / ArchiveTap / Tick calls;
/// owns no visuals and no real-time clock. Inputs in a frame are processed before that frame's Tick, so an input at
/// the deadline instant is valid.
/// </summary>
public sealed class RoundSession
{
    public LevelDef Level { get; }
    public StaffLevels Staff { get; }
    public bool AssistMode { get; }
    public string RoundId { get; } = Guid.NewGuid().ToString("N");
    public int Seed { get; }

    private readonly DeckGenerator _deck;
    private readonly ArchiveCandidates _candidates;

    public RoundPhase Phase { get; private set; } = RoundPhase.Normal;
    public EndReason EndReason { get; private set; } = EndReason.None;
    public bool Paused { get; set; }
    /// <summary>Seconds of un-paused play since the run started.</summary>
    public double Elapsed { get; private set; }

    public double MainTimeLeft { get; private set; }

    // ---- Flesh (run Flesh never below 0) ----
    public int RunFlesh { get; private set; }
    public int FleshFromCorrect { get; private set; }
    public int FleshFromArchives { get; private set; }
    /// <summary>Flesh actually removed by errors (can be less than errors x 1 because of the floor at 0).</summary>
    public int FleshLost { get; private set; }

    // ---- Streak ----
    public int StreakTarget { get; }
    public int Streak { get; private set; }
    public int BestStreak { get; private set; }
    public int StreakResets { get; private set; }
    public int Correct { get; private set; }
    /// <summary>Wrong judgments + mismeasures.</summary>
    public int Wrong { get; private set; }
    public int Mismeasures { get; private set; }
    public int Timeouts { get; private set; }

    // ---- Chaos ----
    public ChaosState Chaos { get; private set; } = ChaosState.Normal;
    public int ChaosValue { get; private set; }
    public double ChaosTimeLeft { get; private set; }
    public int ChaosTriggers { get; private set; }
    public int MaggieChargesMax { get; }
    public int MaggieChargesLeft { get; private set; }
    public int MaggieSaves => MaggieChargesMax - MaggieChargesLeft;

    // ---- Cards ----
    public CardSpec? CurrentCard { get; private set; }
    /// <summary>The card that was resolved last (for the view's exit animation).</summary>
    public CardSpec? LastCard { get; private set; }
    public double CardTimeLeft { get; private set; }
    public bool CardTimerArmed { get; private set; }

    // ---- Measuring (range_measure, v8.5) ----
    /// <summary>The line's height and direction (+1 up, −1 down). It moves only while the current card is ready.</summary>
    public double MarkerCm { get; private set; }
    public int MarkerDir { get; private set; } = 1;
    /// <summary>True while the line is moving on a ready card (it stops on the press, timeout or pause).</summary>
    public bool MarkerMoving => Level.Measures && CardReady;
    public Measurement? LastMeasurement { get; private set; }

    // ---- Archive ----
    public ArchiveStage ArchiveStage { get; private set; } = ArchiveStage.None;
    public CardSpec? ArchiveCard { get; private set; }
    public int ArchiveTaps { get; private set; }
    public double ArchiveTimeLeft { get; private set; }
    public double ArchiveDuration => AssistMode ? GameConfig.ArchiveSecondsAssist : GameConfig.ArchiveSecondsStandard;
    public int ArchiveAttempts { get; private set; }
    public int ArchiveTimeouts { get; private set; }
    private readonly List<CardSpec> _archived = new();
    /// <summary>The randomly built candidates archived this run (the archive folder photos show these).</summary>
    public IReadOnlyList<CardSpec> ArchivedCards => _archived;
    public IReadOnlyList<string> ArchivedIds => _archived.Select(c => c.Signature).ToList();
    public int ArchivedCount => _archived.Count;
    /// <summary>v8.4: the level's partner (S1-S3) has been archived this run. Required to clear; resets per run.</summary>
    public bool PartnerArchived { get; private set; }

    public event Action<RoundEvent>? OnEvent;
    public event Action<LogEvent>? OnLog;

    public RoundSession(LevelDef level, int seed, StaffLevels staff = default, bool assistMode = false)
    {
        Level = level;
        Seed = seed;
        Staff = staff;
        AssistMode = assistMode;
        _deck = new DeckGenerator(level, seed);
        _candidates = new ArchiveCandidates(level, seed);
        MainTimeLeft = level.MainSeconds;
        StreakTarget = Math.Max(GameConfig.StreakMin, level.StreakTarget - GameConfig.EdgarBonus(staff.Edgar));
        MaggieChargesMax = MaggieChargesLeft = GameConfig.MaggieChargesFor(staff.Maggie);
    }

    public bool IsOver => Phase is RoundPhase.Won or RoundPhase.Lost;
    public double Accuracy => Correct + Wrong == 0 ? 0 : (double)Correct / (Correct + Wrong);
    public double StreakFraction => StreakTarget == 0 ? 0 : (double)Streak / StreakTarget;
    public IReadOnlyList<Answer> DeckHistory => _deck.History;
    /// <summary>Marker speed right now (RushOrder Chaos speeds it up).</summary>
    public double MarkerSpeed => Level.MarkerSpeedCmPerSec *
        (Level.Chaos == ChaosEffect.RushOrder && DisturbanceVisible ? Level.ChaosMarkerMultiplier : 1.0);

    private void Emit(RoundEvent e) => OnEvent?.Invoke(e);

    private void Log(string type, params (string k, object? v)[] data)
    {
        if (OnLog == null) return;
        OnLog(new LogEvent(type, Math.Round(Elapsed, 3), data.ToDictionary(d => d.k, d => d.v)));
    }

    private void AddFlesh(int amount, string why)
    {
        int before = RunFlesh;
        RunFlesh = Math.Max(0, RunFlesh + amount);
        int delta = RunFlesh - before;
        if (amount < 0) FleshLost -= delta;
        Log("flesh_change", ("delta", delta), ("reason", why), ("run_flesh", RunFlesh));
    }

    // =====================================================================
    // Cards
    // =====================================================================

    /// <summary>Deals the next ordinary card (the caller decides when it is shown and ready).</summary>
    public CardSpec? DrawCard()
    {
        if (Phase != RoundPhase.Normal || CurrentCard != null) return CurrentCard;
        var card = _deck.Next();
        CurrentCard = card;
        CardTimerArmed = false;
        CardTimeLeft = Level.AnswerWindowSeconds;
        if (card.Measures)
        {
            MarkerCm = card.MarkerStartCm;
            MarkerDir = card.MarkerStartDir;
            Log("card_shown", ("serial", card.Serial), ("look", card.LookId), ("true_value", card.HeightCm),
                ("answer", card.Answer.ToString()), ("direction", card.CorrectDir.ToString()),
                ("start_cm", Math.Round(card.MarkerStartCm, 2)), ("start_dir", card.MarkerStartDir > 0 ? "up" : "down"),
                ("zone_cm", card.ZoneCm));
        }
        else
            Log("card_shown", ("serial", card.Serial), ("look", card.LookId), ("true_value", card.TargetCount),
                ("answer", card.Answer.ToString()), ("direction", card.CorrectDir.ToString()), ("distractors", card.DistractorCount));
        return card;
    }

    /// <summary>Called by the view once the current card's entrance is done; only then its answer window runs
    /// and only then it accepts input.</summary>
    public void MarkCardReady()
    {
        if (Phase != RoundPhase.Normal || CurrentCard == null || CardTimerArmed) return;
        CardTimerArmed = true;
        CardTimeLeft = Level.AnswerWindowSeconds;
    }

    public bool CardReady => Phase == RoundPhase.Normal && CurrentCard != null && CardTimerArmed && !Paused;

    private void ResolveCurrent()
    {
        LastCard = CurrentCard;
        CurrentCard = null;          // a card is resolved exactly once
        CardTimerArmed = false;
    }

    private void ResetStreak()
    {
        if (Streak == 0) return;
        Log("streak_change", ("from", Streak), ("to", 0));
        Streak = 0;
        StreakResets++;
        Emit(RoundEvent.StreakReset);
    }

    /// <summary>count_classify: a direction for the current card. Down / None never judge.</summary>
    public SubmitOutcome Submit(SwipeDir dir)
    {
        if (!CardReady || Level.Measures) return SubmitOutcome.Rejected;
        if (dir is SwipeDir.None or SwipeDir.Down) return SubmitOutcome.Ignored;

        var card = CurrentCard!;
        ResolveCurrent();
        Log("input", ("key", dir.ToString()), ("card", card.Serial));
        Log("system_judgment", ("direction", card.CorrectDir.ToString()));
        if (dir == card.CorrectDir)
        {
            Log("result", ("result", "correct"));
            ApplyCorrect();
            return SubmitOutcome.Correct;
        }
        Log("result", ("result", "wrong"));
        ApplyError(RoundEvent.Wrong);
        return SubmitOutcome.Wrong;
    }

    private void ApplyCorrect()
    {
        Correct++;
        FleshFromCorrect += GameConfig.FleshPerCorrect;
        AddFlesh(GameConfig.FleshPerCorrect, "correct");
        Streak++;
        BestStreak = Math.Max(BestStreak, Streak);
        Log("streak_change", ("from", Streak - 1), ("to", Streak));
        Emit(RoundEvent.Correct);
        if (Streak >= StreakTarget) StartArchive();
    }

    private void ApplyError(RoundEvent kind)
    {
        Wrong++;
        if (kind == RoundEvent.Mismeasure) Mismeasures++;
        AddFlesh(-GameConfig.FleshPerWrong, kind == RoundEvent.Mismeasure ? "mismeasure" : "wrong");
        Emit(kind);
        ResetStreak();
        ApplyErrorToChaos();
    }

    // =====================================================================
    // Measuring (range_measure)
    // =====================================================================

    /// <summary>
    /// W / ↑ pressed (v8.5): judges the current card by where the line is at this instant (inside the zone, edges
    /// included = correct) and files it itself. Only the first press per card counts; later ones are rejected.
    /// </summary>
    public SubmitOutcome PressMeasure()
    {
        if (!CardReady || !Level.Measures) return SubmitOutcome.Rejected;

        var card = CurrentCard!;
        var m = HeightRules.Judge(card, MarkerCm);
        LastMeasurement = m;
        ResolveCurrent();
        Log("measure_press", ("card", card.Serial), ("start_cm", Math.Round(card.MarkerStartCm, 2)),
            ("start_dir", card.MarkerStartDir > 0 ? "up" : "down"), ("zone_cm", card.ZoneCm),
            ("marker_cm", Math.Round(m.MeasuredCm, 2)), ("zone_min", m.ZoneMin), ("zone_max", m.ZoneMax),
            ("true_cm", m.TrueCm), ("result", m.Correct ? "correct" : "mismeasure"));
        Log("system_judgment", ("direction", m.FiledDir.ToString()));
        if (m.Correct)
        {
            Log("result", ("result", "correct"));
            ApplyCorrect();
            return SubmitOutcome.Correct;
        }
        Log("result", ("result", "mismeasure"));
        ApplyError(RoundEvent.Mismeasure);
        return SubmitOutcome.Wrong;
    }

    // =====================================================================
    // Chaos (GDD II.H)
    // =====================================================================

    private void ApplyErrorToChaos()
    {
        if (Chaos != ChaosState.Normal) return;               // ACTIVE / RECOVERY: no new Chaos, no insurance used
        ChaosValue++;
        Log("chaos_change", ("value", ChaosValue));
        Emit(RoundEvent.ChaosGained);
        if (ChaosValue >= Level.ChaosThreshold)
        {
            // CDD V5.2 II.I: a plate is used only when Chaos would trigger; it cancels this Chaos and resets the value.
            if (MaggieChargesLeft > 0)
            {
                MaggieChargesLeft--;
                ChaosValue = 0;
                Log("insurance_used", ("charges_left", MaggieChargesLeft));
                Emit(RoundEvent.MaggieSaved);
                return;
            }
            ChaosValue = Level.ChaosThreshold;
            Chaos = ChaosState.Active;
            ChaosTimeLeft = Level.ChaosSeconds;
            ChaosTriggers++;
            Log("chaos_change", ("state", "active"), ("effect", Level.Chaos.ToString()));
            Emit(RoundEvent.ChaosStarted);
        }
    }

    private void TickChaos(double dt)
    {
        if (Chaos == ChaosState.Active)
        {
            ChaosTimeLeft -= dt;
            if (ChaosTimeLeft <= 0)
            {
                Chaos = ChaosState.Recovery;
                ChaosValue = 0;
                ChaosTimeLeft = Level.ChaosRecoverySeconds;
                Log("chaos_change", ("state", "recovery"));
                Emit(RoundEvent.ChaosRecoveryStarted);
            }
        }
        else if (Chaos == ChaosState.Recovery)
        {
            ChaosTimeLeft -= dt;
            if (ChaosTimeLeft <= 0)
            {
                Chaos = ChaosState.Normal;
                ChaosTimeLeft = 0;
                Log("chaos_change", ("state", "normal"));
                Emit(RoundEvent.ChaosEnded);
            }
        }
    }

    /// <summary>Visual interference is shown only while Chaos is active in the sorting phase and not paused.</summary>
    public bool DisturbanceVisible => Chaos == ChaosState.Active && Phase == RoundPhase.Normal && !Paused;

    // =====================================================================
    // Archiving: Killer Love Tapping Time (GDD II.G)
    // =====================================================================

    private void StartArchive()
    {
        Phase = RoundPhase.Archive;
        ArchiveStage = ArchiveStage.Entering;
        ArchiveCard = _candidates.Next(PartnerArchived);
        ArchiveTaps = 0;
        ArchiveTimeLeft = ArchiveDuration;
        ArchiveAttempts++;
        Log("archive_enter", ("look", ArchiveCard.LookId), ("value", ArchiveCard.Measures ? ArchiveCard.HeightCm : ArchiveCard.TargetCount),
            ("signature", ArchiveCard.Signature), ("partner", ArchiveCard.Partner));
        Emit(RoundEvent.ArchiveStarted);
    }

    /// <summary>Called by the view once the entrance animation is done; only then the tap timer runs.</summary>
    public void OpenArchiveInput()
    {
        if (Phase != RoundPhase.Archive || ArchiveStage != ArchiveStage.Entering) return;
        ArchiveStage = ArchiveStage.Active;
        ArchiveTimeLeft = ArchiveDuration;
        Emit(RoundEvent.ArchiveInputOpened);
    }

    /// <summary>One separate Space press. No cooldown.</summary>
    public bool ArchiveTap()
    {
        if (Phase != RoundPhase.Archive || ArchiveStage != ArchiveStage.Active || Paused) return false;
        ArchiveTaps++;
        Log("archive_tap", ("taps", ArchiveTaps));
        Emit(RoundEvent.ArchiveTap);
        if (ArchiveTaps >= GameConfig.ArchiveTapsNeeded) ArchiveSucceeded();
        return true;
    }

    private void ArchiveSucceeded()
    {
        FleshFromArchives += GameConfig.FleshPerArchive;
        AddFlesh(GameConfig.FleshPerArchive, "archive");
        _archived.Add(ArchiveCard!);
        if (ArchiveCard!.Partner) PartnerArchived = true;
        Streak = 0;
        ArchiveStage = ArchiveStage.None;
        Log("archive_result", ("result", "success"), ("archived", _archived.Count));
        Emit(RoundEvent.ArchiveSuccess);
        if (_archived.Count >= Level.ArchiveGoal && PartnerArchived)     // quota (with the partner) before main time
        {
            Win();
            return;
        }
        ReturnToNormal();
    }

    private void ArchiveTimedOut()
    {
        ArchiveTimeouts++;
        Streak = 0;
        ArchiveStage = ArchiveStage.None;
        ArchiveTimeLeft = 0;
        Log("archive_result", ("result", "timeout"));
        Emit(RoundEvent.ArchiveTimeout);
        ReturnToNormal();
    }

    private void ReturnToNormal()
    {
        Phase = RoundPhase.Normal;
        ArchiveCard = null;
        if (MainTimeLeft <= 0) Lose();
    }

    private void Win()
    {
        Phase = RoundPhase.Won;
        EndReason = EndReason.Won;
        Chaos = ChaosState.Normal;      // clearing removes Chaos permanently
        ChaosValue = 0;
        ChaosTimeLeft = 0;
        CurrentCard = null;
        CardTimerArmed = false;
        Log("round_end", ("reason", "won"));
        Emit(RoundEvent.Won);
    }

    private void Lose()
    {
        Phase = RoundPhase.Lost;
        EndReason = EndReason.TimeUp;
        MainTimeLeft = 0;
        CurrentCard = null;
        CardTimerArmed = false;
        Log("round_end", ("reason", "timeup"));
        Emit(RoundEvent.Lost);
    }

    // =====================================================================
    // Time
    // =====================================================================

    /// <summary>Advance time. Main time, the answer window and Chaos are frozen during archiving and pause.</summary>
    public void Tick(double dt)
    {
        if (Paused || IsOver || dt <= 0) return;
        Elapsed += dt;

        if (Phase == RoundPhase.Archive)
        {
            if (ArchiveStage != ArchiveStage.Active) return;
            ArchiveTimeLeft -= dt;
            if (ArchiveTimeLeft <= 0) ArchiveTimedOut();
            return;
        }

        if (MarkerMoving)
            (MarkerCm, MarkerDir) = HeightRules.Advance(MarkerCm, MarkerDir, MarkerSpeed * dt, Level.MarkerMinCm, Level.MarkerMaxCm);
        MainTimeLeft -= dt;
        TickChaos(dt);
        TickCardTimer(dt);
        if (MainTimeLeft <= 0)
        {
            MainTimeLeft = 0;
            Lose();
        }
    }

    /// <summary>No input within the window: the streak resets, the card drops away. No Chaos, no Flesh change.</summary>
    private void TickCardTimer(double dt)
    {
        if (!CardTimerArmed || CurrentCard == null) return;
        CardTimeLeft -= dt;
        if (CardTimeLeft > 0) return;
        CardTimeLeft = 0;
        var card = CurrentCard;
        ResolveCurrent();
        Timeouts++;
        if (card.Measures)
            Log("result", ("result", "timeout"), ("card", card.Serial), ("start_cm", Math.Round(card.MarkerStartCm, 2)),
                ("start_dir", card.MarkerStartDir > 0 ? "up" : "down"), ("zone_cm", card.ZoneCm), ("marker_cm", Math.Round(MarkerCm, 2)));
        else Log("result", ("result", "timeout"), ("card", card.Serial));
        Emit(RoundEvent.CardTimeout);
        ResetStreak();
    }

    public RoundResult BuildResult(EndReason reasonIfAbandoned = EndReason.Quit) => new()
    {
        RoundId = RoundId,
        Seed = Seed,
        LevelNumber = Level.Number,
        Reason = IsOver ? EndReason : reasonIfAbandoned,
        RunFlesh = RunFlesh,
        FleshFromCorrect = FleshFromCorrect,
        FleshFromArchives = FleshFromArchives,
        FleshLost = FleshLost,
        Correct = Correct,
        Wrong = Wrong,
        Mismeasures = Mismeasures,
        Timeouts = Timeouts,
        ArchivedCount = ArchivedCount,
        ArchiveGoal = Level.ArchiveGoal,
        ArchiveAttempts = ArchiveAttempts,
        ArchiveTimeouts = ArchiveTimeouts,
        TimeLeft = MainTimeLeft,
        BaseTime = Level.MainSeconds,
        BestStreak = BestStreak,
        StreakTarget = StreakTarget,
        StreakResets = StreakResets,
        ChaosTriggers = ChaosTriggers,
        MaggieSaves = MaggieSaves,
        AssistMode = AssistMode,
        ArchivedIds = _archived.Select(c => c.Signature).ToList(),
    };
}

public sealed class RoundResult
{
    public required string RoundId { get; init; }
    public int Seed { get; init; }
    public required int LevelNumber { get; init; }
    public required EndReason Reason { get; init; }
    public required int RunFlesh { get; init; }
    public int FleshFromCorrect { get; init; }
    public int FleshFromArchives { get; init; }
    public int FleshLost { get; init; }
    public required int Correct { get; init; }
    public required int Wrong { get; init; }
    public int Mismeasures { get; init; }
    public int Timeouts { get; init; }
    public required int ArchivedCount { get; init; }
    public required int ArchiveGoal { get; init; }
    public int ArchiveAttempts { get; init; }
    public int ArchiveTimeouts { get; init; }
    public double TimeLeft { get; init; }
    public double BaseTime { get; init; }
    public int BestStreak { get; init; }
    public int StreakTarget { get; init; }
    public int StreakResets { get; init; }
    public int ChaosTriggers { get; init; }
    public int MaggieSaves { get; init; }
    public bool AssistMode { get; init; }
    public List<string> ArchivedIds { get; init; } = new();
    public bool Won => Reason == EndReason.Won;
    /// <summary>Correct judgments / all judgments. Timeouts are not judgments.</summary>
    public double Accuracy => Correct + Wrong == 0 ? 0 : (double)Correct / (Correct + Wrong);
}
