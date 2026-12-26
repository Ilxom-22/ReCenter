using System.Text;
using EyeRest.Contracts;

namespace EyeRest.Platform;

/// <summary>Which programs have windows open, and which one is in front. Titles are never kept.</summary>
internal static class AppWindows
{
    private const string StoreAppFrame = "ApplicationFrameHost";

    public static string? FrontApp() => Owner(Native.GetForegroundWindow()) is var id and not 0 ? BusyMonitor.ProcessNameOf(id) : null;

    public static IReadOnlyList<ChosenApp> OpenApps(Func<string, string> nameOf)
    {
        var apps = new Dictionary<string, ChosenApp>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<uint> { 0, (uint)Environment.ProcessId };
        var text = new StringBuilder(2);
        Native.EnumWindows((window, _) =>
        {
            if (!Native.IsWindowVisible(window) || Native.GetWindowText(window, text.Clear(), text.Capacity) == 0) return true;
            if ((Native.GetWindowLongPtr(window, Native.GwlExStyle) & (Native.WsExToolWindow | Native.WsExNoActivate)) != 0) return true;
            if (Native.DwmGetWindowAttribute(window, Native.DwmwaCloaked, out var cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            var id = Owner(window);
            if (!seen.Add(id) || BusyMonitor.ProcessNameOf(id) is not { } process) return true;
            // The desktop and taskbar belong to Explorer, so it is "in front" whenever nothing else is.
            if (process.Equals("explorer", StringComparison.OrdinalIgnoreCase) || process.Equals(StoreAppFrame, StringComparison.OrdinalIgnoreCase)) return true;
            apps.TryAdd(process, new(process, PathOf(id) is { } path ? nameOf(path) : process));
            return true;
        }, IntPtr.Zero);
        return [.. apps.Values.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Store apps are drawn inside a frame that belongs to Windows; the app itself owns a window within it.</summary>
    private static uint Owner(IntPtr window)
    {
        if (window == IntPtr.Zero || Native.GetWindowThreadProcessId(window, out var id) == 0) return 0;
        if (!StoreAppFrame.Equals(BusyMonitor.ProcessNameOf(id), StringComparison.OrdinalIgnoreCase)) return id;
        var inner = id;
        Native.EnumChildWindows(window, (child, _) =>
        {
            if (Native.GetWindowThreadProcessId(child, out var owner) == 0 || owner == id) return true;
            inner = owner;
            return false;
        }, IntPtr.Zero);
        return inner;
    }

    private static string? PathOf(uint id)
    {
        var process = Native.OpenProcess(Native.ProcessQueryLimitedInformation, false, id);
        if (process == IntPtr.Zero) return null;
        try
        {
            var path = new StringBuilder(1024);
            var size = path.Capacity;
            return Native.QueryFullProcessImageName(process, 0, path, ref size) ? path.ToString() : null;
        }
        finally { Native.CloseHandle(process); }
    }
}
