namespace EyeRest.Platform;

internal enum AwaySignal { Tick, Suspend, Resume, Lock, Unlock, Disconnect, Connect, DisplayOff, DisplayOn }

internal enum SessionStatus { Unknown, Away, UnlockedActive }

internal readonly record struct AwayResult(bool Started, TimeSpan? Returned, TimeSpan? Beat);

/// <summary>
/// Turns (time, signal) sequences into heartbeats and absences. Pure: times come from a monotonic clock
/// that includes sleep, and every processed signal proves the process was running at that time.
/// </summary>
internal sealed class AwayTracker
{
    public static readonly TimeSpan GapLimit = TimeSpan.FromSeconds(10);
    /// <summary>Uninterrupted running after which a sleep is over even if Windows never said so.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(60);

    /// <summary>How often to ask Windows while it is believed locked or disconnected.</summary>
    public static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(5);
    private const int ClearPollsNeeded = 2;

    /// <summary>The same with the display off, when long maintenance wakes are far likelier than a user.</summary>
    public static readonly TimeSpan SettleDark = TimeSpan.FromMinutes(30);

    private TimeSpan _alive, _beatFrom, _runningSince, _start, _nextPoll;
    private int _clearPolls;
    private bool _suspended, _slept, _locked, _disconnected, _displayOff;
    private bool _lockCounts;

    public AwayTracker(TimeSpan now, bool lockCounts = true)
    {
        _lockCounts = lockCounts;
        _alive = _beatFrom = now;
    }

    public bool IsAway { get; private set; }

    public bool LockCounts => _lockCounts;

    public AwayResult SetLockCounts(TimeSpan now, bool value)
    {
        _lockCounts = value;
        return Advance(now, null);
    }

    public AwayResult Process(TimeSpan now, AwaySignal signal) => Advance(now, signal);

    public bool SessionPollDue(TimeSpan now) => (_locked || _disconnected) && now >= _nextPoll;

    /// <summary>A missed unlock must not leave us away for ever: two clear answers in a row end it.</summary>
    public AwayResult Poll(TimeSpan now, SessionStatus status)
    {
        if (!_locked && !_disconnected) return default;
        _nextPoll = now + PollEvery;
        _clearPolls = status == SessionStatus.UnlockedActive ? _clearPolls + 1 : 0;
        return _clearPolls >= ClearPollsNeeded ? Advance(now, AwaySignal.Unlock) : default;
    }

    private void RestartPolling(TimeSpan now)
    {
        _clearPolls = 0;
        _nextPoll = now + PollEvery;
    }

    private AwayResult Advance(TimeSpan now, AwaySignal? signal)
    {
        if (now - _alive > GapLimit)
        {
            if (!IsAway) { IsAway = true; _start = _alive; }
            _slept = true;
            _runningSince = now;
            RestartPolling(now);
        }
        _alive = now;
        var end = now;

        switch (signal)
        {
            case AwaySignal.Suspend: _suspended = true; _runningSince = now; break;
            case AwaySignal.Resume:
                _suspended = false;
                if (!_displayOff) _slept = false;
                break;
            case AwaySignal.Lock: _locked = true; RestartPolling(now); break;
            case AwaySignal.Unlock: _locked = _disconnected = _suspended = _slept = false; break;
            case AwaySignal.Disconnect: _disconnected = true; RestartPolling(now); break;
            case AwaySignal.Connect: _disconnected = false; break;
            case AwaySignal.DisplayOff: _displayOff = true; break;
            case AwaySignal.DisplayOn: _displayOff = _suspended = _slept = false; break;
            case AwaySignal.Tick:
                // Modern Standby lets processes run now and then with the display off: still the same sleep.
                if (_slept && !_displayOff) _slept = _suspended = false;
                else if ((_slept || _suspended) && now - _runningSince >= (_displayOff ? SettleDark : Settle))
                {
                    _slept = _suspended = false;
                    end = _runningSince;
                }
                break;
        }

        var away = _suspended || _slept || (_lockCounts && (_locked || _disconnected));
        if (away)
        {
            if (IsAway) return default;
            IsAway = true;
            _start = now;
            return new AwayResult(true, null, null);
        }
        if (IsAway)
        {
            IsAway = false;
            _beatFrom = now;
            return new AwayResult(false, end > _start ? end - _start : TimeSpan.Zero, null);
        }
        if (signal != AwaySignal.Tick) return default;
        var beat = now - _beatFrom;
        _beatFrom = now;
        return new AwayResult(false, null, beat);
    }
}
