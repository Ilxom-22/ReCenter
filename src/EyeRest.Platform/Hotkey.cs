using System.Runtime.InteropServices;
using System.Windows.Interop;
using EyeRest.Contracts;

namespace EyeRest.Platform;

/// <summary>One system-wide key combination that starts a break.</summary>
public sealed class Hotkey : IShortcut
{
    private const int WmHotkey = 0x312, HwndMessage = -3;
    private const uint Alt = 1, Ctrl = 2, Shift = 4, NoRepeat = 0x4000;
    private readonly HwndSource _window;
    private BreakShortcut _current;
    private int _id;

    public Hotkey()
    {
        _window = new HwndSource(new HwndSourceParameters("Recenter shortcut") { ParentWindow = HwndMessage, WindowStyle = 0 });
        _window.AddHook((IntPtr _, int message, IntPtr _, IntPtr _, ref bool _) =>
        {
            if (message == WmHotkey) Pressed?.Invoke();
            return IntPtr.Zero;
        });
    }

    public event Action? Pressed;

    public bool Set(BreakShortcut shortcut)
    {
        if (shortcut == _current) return true;
        var id = _id + 1;
        if (shortcut != BreakShortcut.None)
        {
            var (modifiers, key) = shortcut switch
            {
                BreakShortcut.CtrlAltE => (Ctrl | Alt, (uint)'E'),
                BreakShortcut.CtrlShiftF9 => (Ctrl | Shift, 0x78u),
                _ => (Ctrl | Alt, (uint)'R'),
            };
            if (!RegisterHotKey(_window.Handle, id, modifiers | NoRepeat, key)) return false;
        }
        if (_current != BreakShortcut.None) UnregisterHotKey(_window.Handle, _id);
        (_current, _id) = (shortcut, id);
        return true;
    }

    public void Dispose()
    {
        Set(BreakShortcut.None);
        _window.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr window, int id);
}
