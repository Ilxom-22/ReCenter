namespace EyeRest.Contracts;

/// <summary>What the dashboard, settings page and tray talk to. All members are used on the UI thread.</summary>
public interface IAppController
{
    AppSettings Settings { get; }
    EngineSnapshot Snapshot { get; }
    DashboardStats Stats { get; }
    RangeStats GetRange(StatsRange range);
    /// <summary>Why breaks are being held back right now (T12); null when nothing is going on.</summary>
    BusyStatus? Busy { get; }
    /// <summary>About once a second and after every change.</summary>
    event Action? Changed;

    void StartBreak(BreakType type);
    void Pause(BreakType? type, PauseKind kind);
    void Resume(BreakType? type);
    /// <summary>Returns validation errors; applies and saves only when empty.</summary>
    IReadOnlyList<string> ApplySettings(AppSettings settings);
    /// <summary>False when the history could not be deleted.</summary>
    bool DeleteHistory();
    /// <summary>To choose from for <see cref="AppSettings.HoldForApps"/>.</summary>
    IReadOnlyList<ChosenApp> OpenApps();
    void Quit();
}

/// <summary>LowPercent = T14: shown as a warning, and Skip has to be held. null = all is well.</summary>
public sealed record BreakLook(ColorTheme Theme, int? LowPercent);

/// <summary>Break screen over all monitors (PRD 3.1).</summary>
public interface IBreakOverlay
{
    /// <summary>Shows the cover and arms an independent failsafe that closes it 5 s after failsafeAfter.</summary>
    void Show(ActiveBreak current, TimeSpan failsafeAfter, BreakLook look);
    void Update(ActiveBreak current);
    void Close();
    event Action? SkipRequested;
    event Action? SnoozeRequested;
    /// <summary>The failsafe closed the screen; the app should end the break.</summary>
    event Action? FailsafeTriggered;
}

/// <summary>Merges sleep, screen lock and heartbeat gaps into single absences (PRD 5, T7).</summary>
public interface IAwayMonitor : IDisposable
{
    bool LockCountsAsAway { get; set; }
    bool IsAway { get; }
    void Start();
    /// <summary>UI-thread heartbeat about once a second with the active monotonic time since the last one.
    /// Not raised while away, and never includes away time.</summary>
    event Action<TimeSpan>? Heartbeat;
    /// <summary>Raised when an absence begins, if Windows tells us in time. Use it to save state.</summary>
    event Action? AwayStarted;
    /// <summary>Raised once per absence, with its real length.</summary>
    event Action<TimeSpan>? Returned;
}

public interface ITrayIcon : IDisposable
{
    void Start(IAppController controller);
    event Action? OpenRequested;
}

public enum BusyReason { Meeting, Microphone, Camera, Recording, FullScreen, ChosenApp }

/// <summary>App = display name of the program responsible, when known.</summary>
public sealed record BusyStatus(BusyReason Reason, string? App);

/// <summary>Smart mode's senses (T12).</summary>
public interface IBusyMonitor
{
    /// <summary>Looks only for what the settings ask for. Never throws.
    /// Our own break screen is full screen and in front, so while one is shown the last answers about those are kept.</summary>
    BusyStatus? Check(AppSettings settings, bool breakOnScreen);

    /// <summary>Programs with a window open now, by name, without Recenter.</summary>
    IReadOnlyList<ChosenApp> OpenApps();
}

public interface IAutostart
{
    bool IsEnabled { get; }
    void Set(bool enabled);
}

/// <summary>When the keyboard or mouse was last used. Never which key.</summary>
public interface IInputMonitor : IDisposable
{
    /// <summary>Keys are only noticed while this is on.</summary>
    bool WatchKeys { get; set; }
    TimeSpan SinceLastKey { get; }
    /// <summary>Keyboard, mouse or touch.</summary>
    TimeSpan SinceLastInput { get; }
}

/// <summary>Other apps' music and video. Calls return at once and never throw.</summary>
public interface IMediaPlayers
{
    void Pause();
    /// <summary>Continues only what Pause stopped and nobody has touched since.</summary>
    void Resume();
    /// <summary>Leaves what Pause stopped as it is.</summary>
    void Forget();
}

public interface IShortcut : IDisposable
{
    /// <summary>False when another app already uses it; the previous one then stays.</summary>
    bool Set(BreakShortcut shortcut);
    event Action? Pressed;
}

public interface IChime { void Play(); }
