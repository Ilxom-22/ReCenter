using EyeRest.Contracts;

namespace EyeRest.Core;

/// <summary>PRD section 2. Time is kept in whole ticks, so one large Tick equals many small ones.</summary>
public sealed class BreakEngine : IBreakEngine
{
    private static readonly TimeSpan SnoozeLength = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan MergeWindow = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan CalmLength = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan TypingLimit = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ActiveChunk = TimeSpan.FromSeconds(60);

    private sealed record Break(BreakType Type, BreakSource Source, TimeSpan Elapsed, TimeSpan Length);
    private sealed record Snoozed(BreakType Type, BreakSource Source, TimeSpan Remaining);

    private readonly Dictionary<BreakType, TimeSpan> _counters = new();
    private readonly Dictionary<BreakType, PauseState> _pauses = new();
    private AppSettings _settings;
    private Break? _current;
    private Snoozed? _snooze;
    private bool _busy;
    private TimeSpan _calm; // time left before held breaks may appear again
    private bool _typing;
    private TimeSpan _typedOver; // how long a due break has waited for the typing to stop
    private TimeSpan _unrecorded; // active time not yet written as an ActiveRecord

    public event Action<ActiveBreak>? BreakStarted;
    public event Action<bool>? BreakClosed;
    public event Action<HistoryEvent>? Recorded;

    public BreakEngine(AppSettings settings, EngineState? saved, DateTimeOffset now)
    {
        _settings = settings;
        foreach (var type in BreakRules.Types)
        {
            var seconds = saved?.ActiveSeconds.GetValueOrDefault(type) ?? 0;
            _counters[type] = TimeSpan.FromSeconds(Math.Max(0, seconds));
        }
        if (saved is null) return;

        foreach (var (type, pause) in saved.Pauses) _pauses[type] = pause;
        ExpirePauses(now);

        // T8: the gap resets counters like an absence, but is not recorded.
        if (saved.LastHeartbeat is { } last && BreakRules.Classify(NotNegative(now - last), settings) is { } credit)
            ResetCovered(credit.Type);
    }

    public void Tick(TimeSpan delta, DateTimeOffset now)
    {
        var remaining = NotNegative(delta);
        while (true)
        {
            var wall = now - remaining;
            ExpirePauses(wall);
            ShowIfDue(wall);
            if (remaining == TimeSpan.Zero) return;

            var step = StepLength(wall, remaining);
            remaining -= step;
            Advance(step, now - remaining);
        }
    }

    public void StartBreak(BreakType type, DateTimeOffset now)
    {
        if (_current is not null) return;
        _snooze = null;
        Show(type, BreakSource.Manual, now);
    }

    public void Skip(DateTimeOffset now)
    {
        if (_current is not { } shown) return;

        var partial = shown.Elapsed * 2 >= shown.Length;
        if (partial)
        {
            ResetCovered(shown.Type);
        }
        else
        {
            foreach (var type in BreakRules.Types.Where(IsDue).ToList()) _counters[type] = TimeSpan.Zero;
            _counters[shown.Type] = TimeSpan.Zero;
        }
        _current = null;
        BreakClosed?.Invoke(false);
        Record(shown, partial ? BreakOutcome.Partial : BreakOutcome.Skipped, now);
    }

    public void Snooze(DateTimeOffset now)
    {
        if (_current is not { } shown) return;

        _current = null;
        // A scheduled break whose type was disabled while on screen must not come back.
        if (shown.Source == BreakSource.Manual || _settings.For(shown.Type).Enabled)
            _snooze = new Snoozed(shown.Type, shown.Source, SnoozeLength);
        BreakClosed?.Invoke(false);
        Recorded?.Invoke(new SnoozeRecord(now, shown.Type));
    }

    public void Pause(BreakType? type, PauseKind kind, DateTimeOffset now)
    {
        DateTimeOffset? until = kind switch
        {
            PauseKind.Minutes30 => now.AddMinutes(30),
            PauseKind.Hour1 => now.AddHours(1),
            PauseKind.Hours2 => now.AddHours(2),
            PauseKind.RestOfToday => new DateTimeOffset(now.Date.AddDays(1), now.Offset),
            PauseKind.UntilResumed => null,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        foreach (var t in Selected(type)) _pauses[t] = new PauseState(until);

        if (_snooze is { } snooze && snooze.Source != BreakSource.Manual && Covers(type, snooze.Type))
            _snooze = null;
        if (_current is { } shown && shown.Source != BreakSource.Manual && Covers(type, shown.Type))
        {
            _current = null;
            BreakClosed?.Invoke(false);
        }
    }

    public void Resume(BreakType? type, DateTimeOffset now)
    {
        foreach (var t in Selected(type)) _pauses.Remove(t);
    }

    public void SetBusy(bool busy)
    {
        if (busy == _busy) return;
        _busy = busy;
        _calm = busy ? TimeSpan.Zero : CalmLength;
        // The break stays due, so it comes back afterwards. A manual one was asked for and stays.
        if (busy && _current is { } shown && shown.Source != BreakSource.Manual)
        {
            _current = null;
            BreakClosed?.Invoke(false);
        }
    }

    public void SetTyping(bool typing) => _typing = typing;

    public void ReturnFromAway(TimeSpan away, DateTimeOffset now)
    {
        away = NotNegative(away);
        _calm = NotNegative(_calm - away);
        FlushActive(now - away);

        var closed = _current;
        if (closed is not null)
        {
            away += closed.Elapsed;
            _current = null;
        }

        var credit = BreakRules.Classify(away, _settings);
        if (credit is { } c)
        {
            ResetCovered(c.Type);
            if (_snooze is { } snooze && c.Type >= snooze.Type) _snooze = null;
        }

        if (closed is not null) BreakClosed?.Invoke(false);
        if (credit is { } r)
        {
            Recorded?.Invoke(new BreakRecord(
                now, r.Type, r.Outcome, BreakSource.Away, WholeSeconds(away), _settings.For(r.Type).LengthSeconds));
        }
    }

    public void UpdateSettings(AppSettings settings)
    {
        if (_snooze is { } snooze && _settings.For(snooze.Type).Enabled && !settings.For(snooze.Type).Enabled)
            _snooze = null;
        // A type that is switched on again starts afresh.
        foreach (var type in BreakRules.Types)
            if (settings.For(type).Enabled && !_settings.For(type).Enabled) _counters[type] = TimeSpan.Zero;
        _settings = settings;
    }

    public EngineSnapshot GetSnapshot()
    {
        var types = BreakRules.Types
            .Select(t => new TypeStatus(
                t, _settings.For(t).Enabled, _pauses.GetValueOrDefault(t), IsCounting(t) ? TimeLeft(t) : null))
            .ToList();
        var next = PredictNext();
        var current = _current is { } c ? Describe(c) : null;
        return new EngineSnapshot(types, next?.Type, next?.In, current, _snooze?.Type, _snooze?.Remaining, IsHeld,
            WaitsForTyping);
    }

    public EngineState ExportState(DateTimeOffset now)
    {
        FlushActive(now);
        return new EngineState
        {
            ActiveSeconds = _counters.ToDictionary(p => p.Key, p => p.Value.TotalSeconds),
            Pauses = new Dictionary<BreakType, PauseState>(_pauses),
            LastHeartbeat = now,
        };
    }

    /// <summary>Time to the next transition, capped at the time left in this Tick.</summary>
    private TimeSpan StepLength(DateTimeOffset wall, TimeSpan limit)
    {
        var step = limit;
        void Consider(TimeSpan candidate)
        {
            if (candidate > TimeSpan.Zero && candidate < step) step = candidate;
        }

        foreach (var pause in _pauses.Values)
            if (pause.Until is { } until) Consider(until - wall);

        Consider(_calm);
        if (_current is { } shown)
        {
            Consider(shown.Length - shown.Elapsed);
        }
        else
        {
            if (WaitsForTyping) Consider(TypingLimit - _typedOver);
            Consider(ActiveChunk - _unrecorded);
            if (_snooze is { } snooze) Consider(snooze.Remaining);
            foreach (var type in BreakRules.Types.Where(IsCounting)) Consider(TimeLeft(type));
        }
        return step;
    }

    private void Advance(TimeSpan step, DateTimeOffset wall)
    {
        _typedOver = WaitsForTyping ? _typedOver + step : TimeSpan.Zero;
        _calm = NotNegative(_calm - step);
        if (_current is { } shown)
        {
            shown = shown with { Elapsed = shown.Elapsed + step };
            _current = shown;
            if (shown.Elapsed >= shown.Length) Finish(shown, wall);
            return;
        }

        foreach (var type in BreakRules.Types.Where(IsCounting)) _counters[type] += step;
        if (_snooze is { } snooze) _snooze = snooze with { Remaining = NotNegative(snooze.Remaining - step) };
        _unrecorded += step;
        if (_unrecorded >= ActiveChunk) FlushActive(wall);
    }

    private void Finish(Break shown, DateTimeOffset wall)
    {
        _current = null;
        ResetCovered(shown.Type);
        BreakClosed?.Invoke(true);
        Record(shown, BreakOutcome.Full, wall);
    }

    private void ShowIfDue(DateTimeOffset wall)
    {
        if (_current is not null || IsHeld || WaitsForTyping) return;

        if (_snooze is { } snooze)
        {
            if (snooze.Remaining > TimeSpan.Zero) return;
            var largest = BreakRules.Types.Where(t => t == snooze.Type || IsDue(t)).Max();
            _snooze = null;
            Show(largest, largest == snooze.Type ? snooze.Source : BreakSource.Scheduled, wall);
            return;
        }

        if (PredictNext() is { } next && next.In == TimeSpan.Zero) Show(next.Type, BreakSource.Scheduled, wall);
    }

    /// <summary>The break that will appear next and the active time until then (T3 and snooze included).</summary>
    private (BreakType Type, TimeSpan In)? PredictNext()
    {
        if (_current is not null) return null;

        var counting = BreakRules.Types.Where(IsCounting).ToList();
        if (_snooze is { } snooze)
        {
            var type = counting.Where(t => TimeLeft(t) <= snooze.Remaining).Append(snooze.Type).Max();
            return (type, snooze.Remaining);
        }
        if (counting.Count == 0) return null;

        var at = counting.Min(TimeLeft);
        while (true)
        {
            var largest = counting.Where(t => TimeLeft(t) <= at).Max();
            var soon = counting.Where(t => t > largest && TimeLeft(t) - at <= MergeWindow).ToList();
            if (soon.Count == 0) return (largest, at);
            at = soon.Min(TimeLeft);
        }
    }

    private void Show(BreakType type, BreakSource source, DateTimeOffset wall)
    {
        FlushActive(wall);
        _typedOver = TimeSpan.Zero;
        var shown = new Break(type, source, TimeSpan.Zero, TimeSpan.FromSeconds(_settings.For(type).LengthSeconds));
        _current = shown;
        BreakStarted?.Invoke(Describe(shown));
    }

    private void Record(Break shown, BreakOutcome outcome, DateTimeOffset at) =>
        Recorded?.Invoke(new BreakRecord(
            at, shown.Type, outcome, shown.Source, WholeSeconds(shown.Elapsed), WholeSeconds(shown.Length)));

    private void FlushActive(DateTimeOffset at)
    {
        var seconds = WholeSeconds(_unrecorded);
        if (seconds == 0) return;
        _unrecorded -= TimeSpan.FromSeconds(seconds);
        Recorded?.Invoke(new ActiveRecord(at, seconds));
    }

    private void ExpirePauses(DateTimeOffset wall)
    {
        foreach (var type in BreakRules.Types)
            if (_pauses.TryGetValue(type, out var pause) && pause.Until <= wall) _pauses.Remove(type);
    }

    /// <summary>T4.</summary>
    private void ResetCovered(BreakType taken)
    {
        foreach (var type in BreakRules.Types.Where(t => t <= taken)) _counters[type] = TimeSpan.Zero;
    }

    /// <summary>T13. Once the limit is reached the break appears anyway.</summary>
    private bool WaitsForTyping =>
        _typing && !IsHeld && _typedOver < TypingLimit && PredictNext() is { } next && next.In == TimeSpan.Zero;

    private bool IsHeld => _busy || _calm > TimeSpan.Zero;

    private bool IsCounting(BreakType type) => _settings.For(type).Enabled && !_pauses.ContainsKey(type);

    private bool IsDue(BreakType type) => IsCounting(type) && TimeLeft(type) == TimeSpan.Zero;

    private TimeSpan TimeLeft(BreakType type) =>
        NotNegative(TimeSpan.FromSeconds(_settings.For(type).IntervalSeconds) - _counters[type]);

    private static ActiveBreak Describe(Break b) => new(b.Type, b.Source, b.Elapsed, b.Length);

    private static IEnumerable<BreakType> Selected(BreakType? type) => type is { } t ? [t] : BreakRules.Types;

    private static bool Covers(BreakType? selection, BreakType type) => selection is null || selection == type;

    private static int WholeSeconds(TimeSpan time) => (int)(time.Ticks / TimeSpan.TicksPerSecond);

    private static TimeSpan NotNegative(TimeSpan time) => time > TimeSpan.Zero ? time : TimeSpan.Zero;
}
