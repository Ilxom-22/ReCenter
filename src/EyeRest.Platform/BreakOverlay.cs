using System.Windows.Input;
using System.Windows.Threading;
using EyeRest.Contracts;
using Microsoft.Win32;

namespace EyeRest.Platform;

/// <summary>Break screen over every monitor (PRD 3.1). Create and use on the UI thread.</summary>
public sealed class BreakOverlay : IBreakOverlay
{
    private static readonly TimeSpan FailsafeMargin = TimeSpan.FromSeconds(5);

    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly List<OverlayWindow> _windows = new();
    private readonly object _gate = new();
    private IntPtr[] _handles = [];          // guarded by _gate: read by the failsafe thread
    private KeyboardHook? _hook;             // guarded by _gate for writes
    private System.Threading.Timer? _failsafe;
    private int _generation;                 // guarded by _gate; a stale failsafe does nothing
    private volatile bool _failed;
    private DispatcherTimer? _keeper;
    private ActiveBreak? _current;
    private BreakLook _look = new(ColorTheme.Violet, null);
    private long _shownAt;

    // A hung window must not be swapped for a "ghost" that the failsafe cannot hide.
    static BreakOverlay() => Native.DisableProcessWindowsGhosting();

    public event Action? SkipRequested;
    public event Action? SnoozeRequested;
    public event Action? FailsafeTriggered;

    internal IReadOnlyList<OverlayWindow> Windows => _windows;
    internal bool KeyboardBlocked => _hook?.IsInstalled == true;

    private bool AcceptsInput => Environment.TickCount64 - _shownAt >= KeyFilter.InputGrace.TotalMilliseconds;

    public void Show(ActiveBreak current, TimeSpan failsafeAfter, BreakLook look)
    {
        var lifetime = (failsafeAfter > TimeSpan.Zero ? failsafeAfter : TimeSpan.Zero) + FailsafeMargin;
        if (_windows.Count > 0 && !_failed)
        {
            Arm(lifetime);
            _hook?.Extend(lifetime);
            Update(current);
            return;
        }

        Close();
        _current = current;
        _look = look;
        _failed = false;
        _shownAt = long.MaxValue;   // no input until the cover is up
        try
        {
            Arm(lifetime);
            SyncWindows();
            var hook = KeyboardHook.Start(lifetime);
            lock (_gate)
            {
                _hook = hook;
                if (_failed) hook.Stop();
            }
            _keeper = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Normal,
                (_, _) => Keep(), _dispatcher);
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            TakeForeground();
            _shownAt = Environment.TickCount64;
        }
        catch
        {
            Close();
            throw;
        }
    }

    public void Update(ActiveBreak current)
    {
        _current = current;
        foreach (var window in _windows) window.Render(current);
    }

    public void Close()
    {
        KeyboardHook? hook;
        lock (_gate)
        {
            _generation++;
            _failsafe?.Dispose();
            _failsafe = null;
            _handles = [];
            hook = _hook;
            _hook = null;
        }
        hook?.Stop();
        _keeper?.Stop();
        _keeper = null;
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        var windows = _windows.ToArray();
        _windows.Clear();
        foreach (var window in windows) window.ForceClose();
        _current = null;
    }

    private void Arm(TimeSpan due)
    {
        lock (_gate)
        {
            var generation = ++_generation;
            _failsafe?.Dispose();
            _failsafe = new System.Threading.Timer(_ => OnFailsafe(generation), null, due, Timeout.InfiniteTimeSpan);
        }
    }

    // Thread-pool thread. Nothing here may wait for the UI thread.
    private void OnFailsafe(int generation)
    {
        lock (_gate)
        {
            if (generation != _generation) return;
            _failed = true;
            _hook?.Stop();
            foreach (var handle in _handles)
            {
                // Cloaking is done by the compositor, so it works while the window's thread is stuck.
                var cloak = 1;
                Native.DwmSetWindowAttribute(handle, Native.DwmwaCloak, ref cloak, sizeof(int));
                Native.ShowWindowAsync(handle, Native.SwHide);
            }
        }
        _dispatcher.BeginInvoke(DispatcherPriority.Send, () =>
        {
            lock (_gate)
            {
                if (generation != _generation) return;
            }
            Close();
            FailsafeTriggered?.Invoke();
        });
    }

    private void SyncWindows()
    {
        if (_failed || _current is null) return;
        var monitors = Monitors.All();
        if (monitors.Count == 0) return;

        while (_windows.Count > monitors.Count)
        {
            var extra = _windows[^1];
            _windows.RemoveAt(_windows.Count - 1);
            PublishHandles();
            extra.ForceClose();
        }
        for (var i = 0; i < monitors.Count; i++)
        {
            if (i < _windows.Count)
            {
                _windows[i].Place(monitors[i]);
                continue;
            }
            var window = new OverlayWindow(i == 0, _look, () => AcceptsInput,
                () => SnoozeRequested?.Invoke(), () => SkipRequested?.Invoke());
            _windows.Add(window);
            // The second counts from when the user can actually see the screen.
            if (i == 0) window.ContentRendered += (_, _) => _shownAt = Environment.TickCount64;
            PublishHandles();
            window.Render(_current);
            window.Place(monitors[i]);
            window.Show();
            window.Place(monitors[i]);
        }
    }

    private void PublishHandles()
    {
        lock (_gate) _handles = _windows.Select(w => w.Handle).ToArray();
    }

    private void Keep()
    {
        if (_failed) return;
        SyncWindows();
        foreach (var window in _windows)
        {
            if (Native.IsIconic(window.Handle)) Native.ShowWindow(window.Handle, Native.SwRestore);
            Native.SetWindowPos(window.Handle, Native.HwndTopmost, 0, 0, 0, 0,
                Native.SwpNoMove | Native.SwpNoSize | Native.SwpNoActivate | Native.SwpNoOwnerZOrder);
        }
        TakeForeground();
    }

    private void TakeForeground()
    {
        if (_windows.Count == 0) return;
        var primary = _windows[0];
        var foreground = Native.GetForegroundWindow();
        if (foreground == primary.Handle) return;

        // Windows refuses foreground changes from background processes unless input queues are joined.
        var current = Native.GetCurrentThreadId();
        var other = foreground != IntPtr.Zero && !Native.IsHungAppWindow(foreground)
            ? Native.GetWindowThreadProcessId(foreground, out _)
            : 0;
        var attached = other != 0 && other != current && Native.AttachThreadInput(current, other, true);
        try
        {
            Native.SetForegroundWindow(primary.Handle);
        }
        finally
        {
            if (attached) Native.AttachThreadInput(current, other, false);
        }
        primary.Activate();
        // Focus stays on a button the user tabbed to; otherwise on the window, so no button is preselected.
        if (!primary.IsKeyboardFocusWithin) Keyboard.Focus(primary);
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => _dispatcher.BeginInvoke(SyncWindows);
}
