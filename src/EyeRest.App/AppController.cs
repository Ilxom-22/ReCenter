using System.IO;
using System.Windows.Threading;
using EyeRest.Contracts;
using EyeRest.Core;

namespace EyeRest.App;

/// <summary>Connects the engine to storage, the break screen and the UI. UI thread only.</summary>
public sealed class AppController : IAppController
{
    private static readonly TimeSpan SaveEvery = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan StatsMaxAge = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan CheckBusyEvery = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan TypingPause = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan FailsafeGrace = TimeSpan.FromSeconds(3);

    private readonly IAppStore _store;
    private readonly IStatsCalculator _calculator;
    private readonly IBreakOverlay _overlay;
    private readonly IAwayMonitor _away;
    private readonly IBusyMonitor _busyMonitor;
    private readonly IInputMonitor _input;
    private readonly IMediaPlayers _media;
    private readonly IShortcut _shortcut;
    private readonly IAutostart? _autostart;
    private readonly IChime _chime;
    private readonly AppClock _clock;
    private readonly ErrorLog _log;
    private readonly double _speed;
    private readonly BreakEngine _engine;
    private readonly List<HistoryEvent> _history = [];
    private readonly Queue<HistoryEvent> _unwritten = new(); // waiting for a locked file

    private bool _breakRecorded;
    private DashboardStats? _stats;
    private long _statsAt;
    private long _savedAt = Environment.TickCount64;
    private long _busyAt;
    private BreakType _shown;
    private long? _closedAt; // media waits for the user to come back since then
    private readonly Dictionary<StatsRange, RangeStats> _ranges = [];

    /// <param name="autostart">Null in test runs, so that they never touch the registry.</param>
    public AppController(IAppStore store, IStatsCalculator calculator, IBreakOverlay overlay, IAwayMonitor away, IBusyMonitor busyMonitor,
        IInputMonitor input, IMediaPlayers media, IShortcut shortcut, IAutostart? autostart, IChime chime, AppClock clock, ErrorLog log, double speed)
    {
        (_store, _calculator, _overlay, _away, _busyMonitor, _input, _media, _shortcut, _autostart, _chime, _clock, _log, _speed) =
            (store, calculator, overlay, away, busyMonitor, input, media, shortcut, autostart, chime, clock, log, speed);

        Settings = store.LoadSettings();
        foreach (var e in store.LoadHistory()) AddToHistory(e);

        _engine = new BreakEngine(Settings, store.LoadState(), _clock.Now);
        _engine.BreakStarted += OnBreakStarted;
        _engine.BreakClosed += OnBreakClosed;
        _engine.Recorded += OnRecorded;

        _overlay.SkipRequested += () => Do(() => _engine.Skip(_clock.Now));
        _overlay.SnoozeRequested += () => Do(() => _engine.Snooze(_clock.Now));
        _overlay.FailsafeTriggered += OnFailsafe;

        _input.WatchKeys = Settings.WaitWhileTyping;
        _shortcut.Pressed += () => StartBreak(Snapshot.NextType ?? BreakType.Eye);

        _away.LockCountsAsAway = Settings.LockCountsAsBreak;
        _away.Heartbeat += OnHeartbeat;
        _away.AwayStarted += () => { _overlay.Close(); WriteState(); };
        _away.Returned += time => Do(() => _engine.ReturnFromAway(time, _clock.Now));
    }

    public AppSettings Settings { get; private set; }
    public EngineSnapshot Snapshot => _engine.GetSnapshot();
    public BusyStatus? Busy { get; private set; }
    public event Action? Changed;
    public event Action? QuitRequested;

    public DashboardStats Stats
    {
        get
        {
            if (_stats is null || Environment.TickCount64 - _statsAt > StatsMaxAge.TotalMilliseconds)
            {
                _stats = _calculator.Compute(_history, Settings, _clock.Now, TimeZoneInfo.Local);
                _statsAt = Environment.TickCount64;
                _ranges.Clear();
            }
            return _stats;
        }
    }

    public RangeStats GetRange(StatsRange range)
    {
        _ = Stats; // drops outdated ranges together with itself
        if (!_ranges.TryGetValue(range, out var stats))
            _ranges[range] = stats = _calculator.ComputeRange(_history, range, _clock.Now, TimeZoneInfo.Local);
        return stats;
    }

    public void Start()
    {
        _shortcut.Set(Settings.Shortcut);
        ApplyAutostart();
        CheckBusy(); // before the first heartbeat, or a break due at start would cover a meeting
        _away.Start();
    }

    public void StartBreak(BreakType type) => Do(() => _engine.StartBreak(type, _clock.Now));
    public void Pause(BreakType? type, PauseKind kind) => Do(() => _engine.Pause(type, kind, _clock.Now));
    public void Resume(BreakType? type) => Do(() => _engine.Resume(type, _clock.Now));
    public IReadOnlyList<ChosenApp> OpenApps() => _busyMonitor.OpenApps();
    public void Quit() => QuitRequested?.Invoke();

    public IReadOnlyList<string> ApplySettings(AppSettings settings)
    {
        var errors = settings.Validate();
        if (errors.Count > 0) return errors;
        if (settings.Shortcut != Settings.Shortcut && !_shortcut.Set(settings.Shortcut))
            return ["That keyboard shortcut is already used by another app. Choose a different one."];
        try { _store.SaveSettings(settings); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.Write(e);
            _shortcut.Set(Settings.Shortcut);
            return ["The settings could not be saved. Check that the disk is not full and that no other program is using the settings file."];
        }
        Settings = settings;
        _away.LockCountsAsAway = settings.LockCountsAsBreak;
        _input.WatchKeys = settings.WaitWhileTyping;
        ApplyAutostart();
        _stats = null;
        Do(() => { _engine.UpdateSettings(settings); CheckBusy(); });
        return [];
    }

    public bool DeleteHistory()
    {
        if (!TryIo(_store.DeleteHistory)) return false;
        _history.Clear();
        _unwritten.Clear();
        _stats = null;
        Changed?.Invoke();
        return true;
    }

    /// <summary>After a fault: uncover the screen and end the break, so nobody is credited for a break they did not see.</summary>
    public void AbandonBreak()
    {
        _overlay.Close();
        if (_engine.GetSnapshot().Current is not null) _engine.Skip(_clock.Now);
    }

    /// <summary>Does nothing while away: the state saved when the absence began must keep its time (T8).</summary>
    public void SaveState()
    {
        if (!_away.IsAway) WriteState();
    }

    private void WriteState()
    {
        TryIo(() => _store.SaveState(_engine.ExportState(_clock.Now)));
        _savedAt = Environment.TickCount64;
        _breakRecorded = false;
    }

    private void Do(Action action)
    {
        action();
        SaveState();
        Changed?.Invoke();
    }

    private void OnHeartbeat(TimeSpan delta)
    {
        // Looked at every few seconds, and always just before a break would appear.
        if (Environment.TickCount64 - _busyAt >= CheckBusyEvery.TotalMilliseconds
            || _engine.GetSnapshot() is { Held: false, NextIn: { } next } && next <= delta + TimeSpan.FromSeconds(1))
            CheckBusy();
        _engine.SetTyping(Settings.WaitWhileTyping && _input.SinceLastKey < TypingPause);
        _engine.Tick(delta, _clock.Now);
        if (_closedAt is { } closed && _input.SinceLastInput.TotalMilliseconds < Environment.TickCount64 - closed)
        {
            _closedAt = null;
            _media.Resume();
        }
        if (_engine.GetSnapshot().Current is { } current) _overlay.Update(current);
        if (_breakRecorded || Environment.TickCount64 - _savedAt >= SaveEvery.TotalMilliseconds) SaveState();
        Changed?.Invoke();
    }

    private void CheckBusy()
    {
        _busyAt = Environment.TickCount64;
        Busy = _busyMonitor.Check(Settings, _engine.GetSnapshot().Current is not null);
        if (Busy is not null)
        {
            _media.Forget(); // music must not start in a meeting
            _closedAt = null;
        }
        _engine.SetBusy(Busy is not null);
    }

    private void OnBreakStarted(ActiveBreak current)
    {
        _shown = current.Type;
        _closedAt = null;
        try { _overlay.Show(current, current.Length / _speed, new BreakLook(Settings.Theme, Stats.LowPercent)); }
        catch (Exception e)
        {
            _log.Write(e);
            AbandonBreak();
            return;
        }
        if (_engine.GetSnapshot().Held) return; // the user started it during a meeting
        if (Settings.ChimeEnabled) _chime.Play();
        if (Settings.PauseMedia) _media.Pause();
    }

    private void OnBreakClosed(bool completed)
    {
        _overlay.Close();
        // After a finished move or long break the user may still be away; wait until they touch something.
        if (completed && _shown != BreakType.Eye) _closedAt = Environment.TickCount64;
        else _media.Resume();
        if (completed && Settings.ChimeEnabled && !_engine.GetSnapshot().Held) _chime.Play();
    }

    private void OnRecorded(HistoryEvent e)
    {
        AddToHistory(e);
        _stats = null;
        _breakRecorded |= e is BreakRecord;
        _unwritten.Enqueue(e);
        while (_unwritten.Count > 0 && TryIo(() => _store.Append(_unwritten.Peek()))) _unwritten.Dequeue();
    }

    /// <summary>After an unannounced sleep the failsafe can fire just before the absence is reported.
    /// Wait briefly so the absence is credited instead of recording a skip.</summary>
    private void OnFailsafe()
    {
        var stuck = _engine.GetSnapshot().Current;
        if (stuck is null) return;
        var timer = new DispatcherTimer { Interval = FailsafeGrace };
        timer.Tick += (_, _) =>
        {
            if (_away.IsAway) return; // keep waiting; the return settles it
            timer.Stop();
            if (_engine.GetSnapshot().Current is { } now && now.Type == stuck.Type && now.Elapsed >= stuck.Elapsed)
                Do(() => _engine.Skip(_clock.Now));
        };
        timer.Start();
    }

    /// <summary>Joins neighbouring active spans of one day, so memory and statistics stay small over years.</summary>
    private void AddToHistory(HistoryEvent e)
    {
        if (e is ActiveRecord a && _history.Count > 0 && _history[^1] is ActiveRecord last
            && last.At.LocalDateTime.Date == a.At.LocalDateTime.Date
            && (a.At - last.At).TotalSeconds - a.Seconds is > -5 and < 5) // a gap means the app was not running
            _history[^1] = a with { Seconds = a.Seconds + last.Seconds };
        else
            _history.Add(e);
    }

    private void ApplyAutostart()
    {
        if (_autostart is null || _autostart.IsEnabled == Settings.StartWithWindows) return;
        try { _autostart.Set(Settings.StartWithWindows); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { _log.Write(e); }
    }

    private bool TryIo(Action action)
    {
        try { action(); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _log.Write(e); return false; }
    }
}
