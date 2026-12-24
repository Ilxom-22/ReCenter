using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace EyeRest.Platform;

/// <summary>Process = the program the meeting runs in.</summary>
internal sealed record Meeting(string Name, string Process);

/// <summary>Finds meetings joined without microphone or camera: by the title of the meeting window, and by sound.
/// Titles are compared here and neither kept nor sent.</summary>
internal static partial class Meetings
{
    private static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
        { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "browser", "arc" };

    // "Meet - abc-defg-hij - Google Chrome", or the meeting's name after the dash. Browsers add "(1) " and the like.
    [GeneratedRegex(@"^\W*(\(\d+\)\s*)?Meet\s+[-–—]\s+\S|^meet\.google\.com\b", RegexOptions.CultureInvariant)]
    private static partial Regex GoogleMeet();

    [GeneratedRegex(@"^Zoom (Meeting|Webinar)", RegexOptions.CultureInvariant)]
    private static partial Regex Zoom();

    [GeneratedRegex(@"^Meeting\b.*\| Microsoft Teams", RegexOptions.CultureInvariant)]
    private static partial Regex Teams();

    /// <summary>Which meeting a title belongs to, whatever program shows it.</summary>
    private static string? ByTitle(string title) =>
        GoogleMeet().IsMatch(title) ? "Google Meet" : Zoom().IsMatch(title) ? "Zoom" : Teams().IsMatch(title) ? "Microsoft Teams" : null;

    internal static Meeting? Match(string title, Func<string?> process)
    {
        if (ByTitle(title) is not { } name || process() is not { } app) return null;
        var fits = name switch
        {
            "Google Meet" => Browsers.Contains(app),
            "Zoom" => app.StartsWith("Zoom", StringComparison.OrdinalIgnoreCase),
            _ => app.Contains("teams", StringComparison.OrdinalIgnoreCase) || Browsers.Contains(app),
        };
        return fits ? new Meeting(name, app) : null;
    }

    public static Meeting? OnScreen()
    {
        Meeting? found = null;
        var text = new StringBuilder(256);
        Native.EnumWindows((window, _) =>
        {
            if (!Native.IsWindowVisible(window) || Native.GetWindowText(window, text.Clear(), text.Capacity) == 0) return true;
            found = Match(text.ToString(), () => BusyMonitor.ProcessName(window));
            return found is null;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>True while a program of this name has a sound stream open on the default output.</summary>
    public static bool IsSounding(string process)
    {
        try
        {
            var devices = (IDeviceEnumerator)new DeviceEnumerator();
            foreach (var role in new[] { 1, 2 }) // media, calls
            {
                if (devices.GetDefaultAudioEndpoint(0, role, out var device) < 0) continue;
                var id = typeof(ISessionManager).GUID;
                if (device.Activate(ref id, 23, IntPtr.Zero, out var manager) < 0) continue;
                if (((ISessionManager)manager).GetSessionEnumerator(out var sessions) < 0 || sessions.GetCount(out var count) < 0) continue;
                for (var i = 0; i < count; i++)
                    if (sessions.GetSession(i, out var session) >= 0 && session.GetState(out var state) >= 0 && state == 1
                        && ((ISessionControl2)session).GetProcessId(out var owner) >= 0
                        && string.Equals(BusyMonitor.ProcessNameOf(owner), process, StringComparison.OrdinalIgnoreCase))
                        return true;
            }
        }
        catch (Exception e) when (e is COMException or InvalidCastException) { } // no sound device
        return false;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class DeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        [PreserveSig] int Activate(ref Guid id, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessionManager
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr id, int flags, out IntPtr control);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr id, int flags, out IntPtr volume);
        [PreserveSig] int GetSessionEnumerator(out ISessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, out ISessionControl session);
    }

    [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessionControl
    {
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out IntPtr name);
        [PreserveSig] int SetDisplayName(IntPtr name, IntPtr context);
        [PreserveSig] int GetIconPath(out IntPtr path);
        [PreserveSig] int SetIconPath(IntPtr path, IntPtr context);
        [PreserveSig] int GetGroupingParam(out Guid group);
        [PreserveSig] int SetGroupingParam(IntPtr group, IntPtr context);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr events);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr events);
        [PreserveSig] int GetSessionIdentifier(out IntPtr id);
        [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr id);
        [PreserveSig] int GetProcessId(out uint id);
    }
}
