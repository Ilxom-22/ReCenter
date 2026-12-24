using System.Runtime.InteropServices;

namespace EyeRest.Platform;

internal static class Monitors
{
    /// <summary>Full monitor bounds in physical pixels, primary first.</summary>
    public static List<Native.Rect> All()
    {
        var list = new List<Native.Rect>();
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
        {
            var info = new Native.MonitorInfo { Size = Marshal.SizeOf<Native.MonitorInfo>() };
            if (Native.GetMonitorInfo(monitor, ref info))
                list.Insert((info.Flags & 1) != 0 ? 0 : list.Count, info.Monitor);
            return true;
        }, IntPtr.Zero);
        return list;
    }
}
