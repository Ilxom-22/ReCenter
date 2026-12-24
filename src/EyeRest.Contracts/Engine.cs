namespace EyeRest.Contracts;

public enum PauseKind { Minutes30, Hour1, Hours2, RestOfToday, UntilResumed }

/// <summary>Until == null means paused until resumed.</summary>
public sealed record PauseState(DateTimeOffset? Until);

/// <summary>Everything that survives a restart (state.json). Arrays/dictionaries are keyed by BreakType.</summary>
public sealed record EngineState
{
    public Dictionary<BreakType, double> ActiveSeconds { get; init; } = new();
    public Dictionary<BreakType, PauseState> Pauses { get; init; } = new();
    public DateTimeOffset? LastHeartbeat { get; init; }
}

public sealed record ActiveBreak(BreakType Type, BreakSource Source, TimeSpan Elapsed, TimeSpan Length)
{
    public TimeSpan Remaining => Length > Elapsed ? Length - Elapsed : TimeSpan.Zero;
    /// <summary>True once Skip would count as partial (elapsed >= 50%).</summary>
    public bool SkipCountsAsPartial => Elapsed * 2 >= Length;
}

/// <summary>Remaining == null when the type is disabled or paused.</summary>
public sealed record TypeStatus(BreakType Type, bool Enabled, PauseState? Pause, TimeSpan? Remaining);

public sealed record EngineSnapshot(
    IReadOnlyList<TypeStatus> Types,          // always Eye, Move, Long in that order
    BreakType? NextType, TimeSpan? NextIn,    // break that will really be shown next, after T3 merging; null if none
    ActiveBreak? Current,
    BreakType? SnoozedType, TimeSpan? SnoozeRemaining,
    bool Held = false,                        // T12: due breaks wait
    bool Typing = false);                     // T13: a break is due and waits for the user to stop typing

/// <summary>
/// Deterministic state machine for PRD section 2. Single-threaded. It never reads a clock:
/// elapsed time arrives as monotonic deltas, wall time only as timestamps.
/// </summary>
public interface IBreakEngine
{
    /// <summary>Advance by a monotonic delta. Any size must work: a large delta behaves like many small ones,
    /// stopping at each transition.</summary>
    void Tick(TimeSpan delta, DateTimeOffset now);

    /// <summary>T10. Ignored if a break is already on screen. Cancels any snooze.</summary>
    void StartBreak(BreakType type, DateTimeOffset now);
    void Skip(DateTimeOffset now);
    void Snooze(DateTimeOffset now);

    /// <summary>type == null means all types.</summary>
    void Pause(BreakType? type, PauseKind kind, DateTimeOffset now);
    void Resume(BreakType? type, DateTimeOffset now);

    /// <summary>T12. While busy, time counts but only manual breaks are shown. May be repeated with the same value.</summary>
    void SetBusy(bool busy);

    /// <summary>T13. While typing, a due break waits, but not for long. May be repeated with the same value.</summary>
    void SetTyping(bool typing);

    /// <summary>T7. Called once when the user returns, with the total length of the absence.
    /// No Tick covers the absence itself.</summary>
    void ReturnFromAway(TimeSpan away, DateTimeOffset now);

    /// <summary>Caller guarantees settings.Validate() is empty.</summary>
    void UpdateSettings(AppSettings settings);

    EngineSnapshot GetSnapshot();
    EngineState ExportState(DateTimeOffset now);

    event Action<ActiveBreak>? BreakStarted;
    /// <summary>The break left the screen for any reason (finished, skipped, snoozed, sleep).
    /// The flag is true only when the countdown reached zero.</summary>
    event Action<bool>? BreakClosed;
    /// <summary>Append to events.jsonl.</summary>
    event Action<HistoryEvent>? Recorded;
}
