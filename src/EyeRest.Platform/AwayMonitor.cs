using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Threading;
using EyeRest.Contracts;
using Microsoft.Win32;

namespace EyeRest.Platform;

/// <summary>Feeds Windows signals to <see cref="AwayTracker"/>. Create and use on the UI thread.</summary>
public sealed class AwayMonitor : IAwayMonitor
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly double _speed;
    private AwayTracker _tracker = new(Now);
    private DispatcherTimer? _timer;
    private DisplayListener? _display;

    public AwayMonitor(double speed = 1) => _speed = speed;

    // GetTickCount64: monotonic, and keeps counting through sleep.
    private static TimeSpan Now => TimeSpan.FromMilliseconds(Environment.TickCount64);

    public bool LockCountsAsAway
    {
        get => _tracker.LockCounts;
        set
        {
            if (_timer is null) _tracker = new AwayTracker(Now, value);
            else Raise(_tracker.SetLockCounts(Now, value));
        }
    }

    public bool IsAway => _tracker.IsAway;

    public event Action<TimeSpan>? Heartbeat;
    public event Action? AwayStarted;
    public event Action<TimeSpan>? Returned;

    public void Start()
    {
        if (_timer is not null) return;
        _tracker = new AwayTracker(Now, _tracker.LockCounts);
        SystemEvents.PowerModeChanged += OnPowerMode;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        _display = new DisplayListener(on => Signal(on ? AwaySignal.DisplayOn : AwaySignal.DisplayOff));
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal,
            (_, _) => Signal(AwaySignal.Tick), _dispatcher);
    }

    public void Dispose()
    {
        _timer?.Stop();
        _timer = null;
        SystemEvents.PowerModeChanged -= OnPowerMode;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        _display?.Dispose();
        _display = null;
    }

    private void OnPowerMode(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend) OnUiThread(AwaySignal.Suspend);
        else if (e.Mode == PowerModes.Resume) OnUiThread(AwaySignal.Resume);
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        AwaySignal? signal = e.Reason switch
        {
            SessionSwitchReason.SessionLock => AwaySignal.Lock,
            SessionSwitchReason.SessionUnlock => AwaySignal.Unlock,
            SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect => AwaySignal.Disconnect,
            SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect => AwaySignal.Connect,
            _ => null,
        };
        if (signal is { } value) OnUiThread(value);
    }

    private void OnUiThread(AwaySignal signal)
    {
        if (_dispatcher.CheckAccess()) Signal(signal);
        else _dispatcher.BeginInvoke(DispatcherPriority.Send, () => Signal(signal));
    }

    private void Signal(AwaySignal signal)
    {
        if (_timer is null && signal != AwaySignal.DisplayOn && signal != AwaySignal.DisplayOff) return;
        Raise(_tracker.Process(Now, signal));
        if (signal == AwaySignal.Tick && _tracker.SessionPollDue(Now))
            Raise(_tracker.Poll(Now, SessionQuery.Read()));
    }

    private void Raise(AwayResult result)
    {
        if (result.Started) AwayStarted?.Invoke();
        if (result.Returned is { } away) Returned?.Invoke(away * _speed);
        if (result.Beat is { } beat) Heartbeat?.Invoke(beat * _speed);
    }

    /// <summary>Hidden window that hears the display turning on and off.</summary>
    private sealed class DisplayListener : NativeWindow, IDisposable
    {
        private static Guid _consoleDisplayState = new("6fe69556-704a-47a0-8f24-c28d936fda47");
        private readonly Action<bool> _changed;
        private IntPtr _registration;

        public DisplayListener(Action<bool> changed)
        {
            _changed = changed;
            CreateHandle(new CreateParams());
            _registration = Native.RegisterPowerSettingNotification(Handle, ref _consoleDisplayState, 0);
        }

        protected override void WndProc(ref Message m)
        {
            const int settingChange = 0x8013, dataOffset = 20; // POWERBROADCAST_SETTING: GUID, length, data
            if (m.Msg == Native.WmPowerBroadcast && m.WParam == settingChange
                && Marshal.PtrToStructure<Guid>(m.LParam) == _consoleDisplayState)
                _changed(Marshal.ReadInt32(m.LParam, dataOffset) != 0);
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (_registration != IntPtr.Zero) Native.UnregisterPowerSettingNotification(_registration);
            _registration = IntPtr.Zero;
            DestroyHandle();
        }
    }
}
