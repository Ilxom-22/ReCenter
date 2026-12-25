using System.Runtime.InteropServices;
using System.Windows.Interop;
using EyeRest.Contracts;

namespace EyeRest.Platform;

/// <summary>Notes when a key was last pressed (T13). Windows sends a message per key; which key is never read.</summary>
public sealed class InputMonitor : IInputMonitor
{
    private const int WmInput = 0xFF, HwndMessage = -3;
    private const uint InputSink = 0x100, Remove = 0x1;
    private readonly HwndSource _window;
    private long _lastKey = Environment.TickCount64 - (long)TimeSpan.FromDays(1).TotalMilliseconds; // none yet
    private bool _watching;

    public InputMonitor()
    {
        _window = new HwndSource(new HwndSourceParameters("Recenter input") { ParentWindow = HwndMessage, WindowStyle = 0 });
        _window.AddHook((IntPtr _, int message, IntPtr _, IntPtr _, ref bool _) =>
        {
            if (message == WmInput) _lastKey = Environment.TickCount64;
            return IntPtr.Zero;
        });
    }

    public bool WatchKeys
    {
        get => _watching;
        set
        {
            if (value == _watching) return;
            var keyboard = new RawInputDevice
            {
                UsagePage = 1, Usage = 6, Flags = value ? InputSink : Remove, Target = value ? _window.Handle : IntPtr.Zero,
            };
            if (RegisterRawInputDevices([keyboard], 1, (uint)Marshal.SizeOf<RawInputDevice>())) _watching = value;
        }
    }

    public TimeSpan SinceLastKey => TimeSpan.FromMilliseconds(Environment.TickCount64 - _lastKey);

    public TimeSpan SinceLastInput
    {
        get
        {
            var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
            // The 32-bit counter wraps after 49 days; unsigned subtraction copes with that.
            return GetLastInputInfo(ref info) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time)) : TimeSpan.Zero;
        }
    }

    public void Dispose()
    {
        WatchKeys = false;
        _window.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo { public uint Size, Time; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices([In] RawInputDevice[] devices, uint count, uint size);
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo info);
}
