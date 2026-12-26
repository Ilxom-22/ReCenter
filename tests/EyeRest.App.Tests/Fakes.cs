using System.Windows.Threading;
using EyeRest.Data;

namespace EyeRest.App.Tests;

internal sealed class FakeStore : IAppStore
{
    public AppSettings Settings = new();
    public EngineState? State;
    public List<HistoryEvent> History = [];
    public Exception? Fail;
    public int StateSaves, SettingsSaves;

    private void Guard() { if (Fail is not null) throw Fail; }
    public AppSettings LoadSettings() => Settings;
    public void SaveSettings(AppSettings s) { Guard(); Settings = s; SettingsSaves++; }
    public EngineState? LoadState() => State;
    public void SaveState(EngineState s) { Guard(); State = s; StateSaves++; }
    public IReadOnlyList<HistoryEvent> LoadHistory() => History.ToList();
    public void Append(HistoryEvent e) { Guard(); History.Add(e); }
    public void DeleteHistory() { Guard(); History.Clear(); }
}

internal sealed class FakeOverlay : IBreakOverlay
{
    public bool Visible, FailOnShow;
    public int Shows, Closes;
    public TimeSpan FailsafeAfter;
    public BreakLook? Look;
    public event Action? SkipRequested;
    public event Action? SnoozeRequested;
    public event Action? FailsafeTriggered;
    public void Show(ActiveBreak current, TimeSpan failsafeAfter, BreakLook look)
    {
        Shows++;
        Look = look;
        FailsafeAfter = failsafeAfter;
        if (FailOnShow) throw new InvalidOperationException("window could not be created");
        Visible = true;
    }
    public void Update(ActiveBreak current) { }
    public void Close() { Closes++; Visible = false; }
    public void Skip() => SkipRequested?.Invoke();
    public void Snooze() => SnoozeRequested?.Invoke();
    public void Failsafe() { Visible = false; FailsafeTriggered?.Invoke(); }
}

internal sealed class FakeAway : IAwayMonitor
{
    public bool LockCountsAsAway { get; set; }
    public bool IsAway { get; set; }
    public bool Started;
    public event Action<TimeSpan>? Heartbeat;
    public event Action? AwayStarted;
    public event Action<TimeSpan>? Returned;
    public void Start() => Started = true;
    public void Dispose() { }
    public void Beat(double seconds) => Heartbeat?.Invoke(TimeSpan.FromSeconds(seconds));
    public void Leave() { IsAway = true; AwayStarted?.Invoke(); }
    public void Return(double seconds) { IsAway = false; Returned?.Invoke(TimeSpan.FromSeconds(seconds)); }
}

internal sealed class FakeBusy : IBusyMonitor
{
    public BusyStatus? Status;
    public int Checks;
    public bool SawBreak;
    public BusyStatus? Check(AppSettings settings, bool breakOnScreen) { Checks++; SawBreak = breakOnScreen; return Status; }
    public IReadOnlyList<ChosenApp> OpenApps() => [];
}

internal sealed class FakeInput : IInputMonitor
{
    public bool WatchKeys { get; set; }
    public TimeSpan SinceLastKey { get; set; } = TimeSpan.FromHours(1);
    public TimeSpan SinceLastInput { get; set; } = TimeSpan.FromHours(1);
    public void Dispose() { }
}

internal sealed class FakeMedia : IMediaPlayers
{
    public readonly List<string> Calls = [];
    public void Pause() => Calls.Add("pause");
    public void Resume() => Calls.Add("resume");
    public void Forget() => Calls.Add("forget");
}

internal sealed class FakeShortcut : IShortcut
{
    public BreakShortcut Current;
    public BreakShortcut? Taken;
    public event Action? Pressed;
    public bool Set(BreakShortcut shortcut)
    {
        if (shortcut == Taken) return false;
        Current = shortcut;
        return true;
    }
    public void Press() => Pressed?.Invoke();
    public void Dispose() { }
}

internal sealed class FakeChime : IChime { public int Plays; public void Play() => Plays++; }

internal sealed class FakeAutostart : IAutostart
{
    public bool IsEnabled { get; private set; }
    public int Sets;
    public void Set(bool enabled) { IsEnabled = enabled; Sets++; }
}

internal sealed class ControllerRig : IDisposable
{
    public readonly string Dir = Path.Combine(Path.GetTempPath(), "EyeRest.AppTests-" + Guid.NewGuid().ToString("N"));
    public readonly FakeStore Store;
    public readonly FakeOverlay Overlay = new();
    public readonly FakeAway Away = new();
    public readonly FakeBusy Busy = new();
    public readonly FakeInput Input = new();
    public readonly FakeMedia Media = new();
    public readonly FakeShortcut Shortcut = new();
    public readonly FakeChime Chime = new();
    public readonly FakeAutostart Autostart = new();
    public readonly AppController Controller;

    public ControllerRig(FakeStore? store = null, double speed = 1)
    {
        Directory.CreateDirectory(Dir);
        Store = store ?? new FakeStore();
        Controller = new AppController(Store, new StatsCalculator(), Overlay, Away, Busy, Input, Media, Shortcut, Autostart, Chime,
            new AppClock(speed), new ErrorLog(Dir), speed);
    }

    public ActiveBreak? Current => Controller.Snapshot.Current;
    public List<BreakRecord> Breaks => Store.History.OfType<BreakRecord>().ToList();
    public void Dispose() => Directory.Delete(Dir, true);

    public static void Pump(TimeSpan time)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = time };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}
