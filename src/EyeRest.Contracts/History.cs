using System.Text.Json.Serialization;

namespace EyeRest.Contracts;

public enum BreakOutcome { Full, Partial, Skipped }

/// <summary>Away = derived from sleep or screen lock (PRD T7).</summary>
public enum BreakSource { Scheduled, Manual, Away }

/// <summary>One line of events.jsonl. Timestamps carry the local offset in force when they were written.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(BreakRecord), "break")]
[JsonDerivedType(typeof(SnoozeRecord), "snooze")]
[JsonDerivedType(typeof(ActiveRecord), "active")]
public abstract record HistoryEvent(DateTimeOffset At);

/// <summary>
/// At = when the break ended. ElapsedSeconds = real time rested (for Away, the whole absence);
/// statistics credit at most LengthSeconds.
/// </summary>
public sealed record BreakRecord(
    DateTimeOffset At, BreakType Type, BreakOutcome Outcome, BreakSource Source,
    int ElapsedSeconds, int LengthSeconds) : HistoryEvent(At);

public sealed record SnoozeRecord(DateTimeOffset At, BreakType Type) : HistoryEvent(At);

/// <summary>Active screen time that ended at At. The engine emits one at least every 60 active seconds
/// and always before a break starts or an absence begins.</summary>
public sealed record ActiveRecord(DateTimeOffset At, int Seconds) : HistoryEvent(At);
