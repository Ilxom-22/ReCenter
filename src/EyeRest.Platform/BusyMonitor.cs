using System.Diagnostics;
using System.IO;
using System.Security;
using EyeRest.Contracts;
using Microsoft.Win32;

namespace EyeRest.Platform;

/// <summary>Smart mode's senses (T12). Windows itself notes which app uses the microphone, camera or screen capture;
/// that note is read, never the sound or picture.</summary>
public sealed class BusyMonitor : IBusyMonitor
{
    private const string Usage = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";
    private const int FullScreenApp = 2, FullScreenGame = 3, PresentationMode = 4;

    // These have no use other than recording or streaming, so being open is taken as doing it.
    private static readonly Dictionary<string, string> Recorders = new(StringComparer.OrdinalIgnoreCase)
    {
        ["obs64"] = "OBS Studio", ["obs32"] = "OBS Studio", ["Streamlabs OBS"] = "Streamlabs", ["Streamlabs Desktop"] = "Streamlabs",
        ["bdcam"] = "Bandicam", ["CamtasiaRecorder"] = "Camtasia", ["CamRecorder"] = "Camtasia", ["XSplit.Core"] = "XSplit",
    };

    // Full screen is how people normally work in these.
    private static readonly HashSet<string> RemoteDesktops = new(StringComparer.OrdinalIgnoreCase)
    {
        "mstsc", "msrdc", "msrdcw", "Windows365", "vmconnect", "wfica32", "CDViewer", "vmware-view", "vmware-remotemks", "vmware", "VirtualBoxVM",
    };

    // A meeting in a background tab shows no title, so sound keeps it going; not for ever, as it may be music by then.
    private static readonly TimeSpan SoundOnly = TimeSpan.FromHours(1);

    private readonly string _usage;
    private readonly Func<int> _screenState;
    private readonly Func<string?> _coveringApp;
    private readonly Func<HashSet<string>> _running;
    private readonly Func<Meeting?> _onScreen;
    private readonly Func<string, bool> _isSounding;
    private readonly Func<string?> _front;
    private Meeting? _meeting;
    private long _meetingSeen;
    private readonly Dictionary<string, string> _names = [];
    private bool _fullScreen;
    private ChosenApp? _chosen;

    public BusyMonitor() : this(Usage, ScreenState, CoveringApp, RunningApps, Meetings.OnScreen, Meetings.IsSounding, AppWindows.FrontApp) { }

    internal BusyMonitor(string usage, Func<int> screenState, Func<string?> coveringApp, Func<HashSet<string>> running,
        Func<Meeting?> onScreen, Func<string, bool> isSounding, Func<string?> front) =>
        (_usage, _screenState, _coveringApp, _running, _onScreen, _isSounding, _front) =
            (usage, screenState, coveringApp, running, onScreen, isSounding, front);

    public BusyStatus? Check(AppSettings settings, bool breakOnScreen)
    {
        if (!breakOnScreen)
        {
            _fullScreen = settings.HoldInFullScreen && IsFullScreen();
            _chosen = settings.HoldForApps.Count > 0 && _front() is { } front ? settings.HoldForApps.Find(a => a.Is(front)) : null;
        }
        HashSet<string>? running = null;
        HashSet<string> Running() => running ??= _running();

        if (settings.HoldDuringCalls)
        {
            if (InMeeting() is { } meeting) return new(BusyReason.Meeting, meeting.Name);
            if (User("microphone", Running) is { } speaker) return new(BusyReason.Microphone, speaker);
            if (User("webcam", Running) is { } camera) return new(BusyReason.Camera, camera);
        }
        if (settings.HoldDuringRecording)
        {
            if ((User("graphicsCaptureProgrammatic", Running) ?? User("graphicsCaptureWithoutBorder", Running)) is { } capturer)
                return new(BusyReason.Recording, capturer);
            if (Running().Select(Recorders.GetValueOrDefault).FirstOrDefault(n => n is not null) is { } recorder)
                return new(BusyReason.Recording, recorder);
        }
        // Asked again, as the list may have changed while a break was shown.
        if (_chosen is not null && settings.HoldForApps.Contains(_chosen)) return new(BusyReason.ChosenApp, _chosen.Name);
        return settings.HoldInFullScreen && _fullScreen ? new(BusyReason.FullScreen, null) : null;
    }

    public IReadOnlyList<ChosenApp> OpenApps() => AppWindows.OpenApps(ProgramName);

    private Meeting? InMeeting()
    {
        var now = Environment.TickCount64;
        if (_onScreen() is { } seen) (_meeting, _meetingSeen) = (seen, now);
        else if (_meeting is { } last && (now - _meetingSeen > SoundOnly.TotalMilliseconds || !_isSounding(last.Process))) _meeting = null;
        return _meeting;
    }

    private bool IsFullScreen()
    {
        var state = _screenState();
        if (state == PresentationMode) return true;
        return state is FullScreenApp or FullScreenGame && !(_coveringApp() is { } app && RemoteDesktops.Contains(app));
    }

    /// <summary>The name of an app using this right now. A start time without a stop time means "in use".</summary>
    private string? User(string capability, Func<HashSet<string>> running)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"{_usage}\{capability}");
            if (key is null) return null;
            foreach (var id in key.GetSubKeyNames())
                if (id != "NonPackaged" && InUse(key, id)) return PackageName(id);

            using var desktop = key.OpenSubKey("NonPackaged");
            if (desktop is null) return null;
            foreach (var id in desktop.GetSubKeyNames())
            {
                if (!InUse(desktop, id)) continue;
                // An app that crashed can leave its note open.
                var path = id.Replace('#', '\\');
                if (running().Contains(Path.GetFileNameWithoutExtension(path))) return ProgramName(path);
            }
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException) { }
        return null;
    }

    private static bool InUse(RegistryKey parent, string id)
    {
        using var key = parent.OpenSubKey(id);
        if (key?.GetValue("LastUsedTimeStart") is not long start || start <= 0) return false;
        if (key.GetValue("LastUsedTimeStop") is long stop && stop != 0) return false;
        // Left open by a crash or power cut before this start of Windows.
        var booted = DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);
        return start >= booted.AddMinutes(-1).ToFileTimeUtc();
    }

    // "5319275A.WhatsAppDesktop_cv1g1gvanyjgm" -> "WhatsAppDesktop"
    private static string PackageName(string id)
    {
        var name = id.Split('_')[0];
        name = name[(name.LastIndexOf('.') + 1)..];
        return name == "MSTeams" ? "Microsoft Teams" : name;
    }

    private string ProgramName(string path)
    {
        if (_names.TryGetValue(path, out var known)) return known;
        return _names[path] = ChosenApp.FromFile(path).Name;
    }

    private static int ScreenState() => Native.SHQueryUserNotificationState(out var state) == 0 ? state : 0;

    /// <summary>The app whose window fills a monitor, nearest the front. Not simply the app in front:
    /// a small window over a full-screen remote desktop leaves Windows reporting "full screen".</summary>
    private static string? CoveringApp()
    {
        var monitors = Monitors.All();
        string? found = null;
        Native.EnumWindows((window, _) =>
        {
            if (!Native.IsWindowVisible(window) || Native.IsIconic(window) || !Native.GetWindowRect(window, out var r)) return true;
            if (!monitors.Any(m => r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom)) return true;
            // Hidden store apps, click-through overlays and the desktop also have screen-sized windows.
            if (Native.DwmGetWindowAttribute(window, Native.DwmwaCloaked, out var cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            if ((Native.GetWindowLongPtr(window, Native.GwlExStyle) & (Native.WsExTransparent | Native.WsExNoActivate)) != 0) return true;
            if (ProcessName(window) is not { } name || name.Equals("explorer", StringComparison.OrdinalIgnoreCase)) return true;
            // A maximized window can fill the screen when the taskbar hides itself.
            var maximized = (Native.GetWindowLongPtr(window, Native.GwlStyle) & Native.WsCaption) == Native.WsCaption;
            if (maximized && !RemoteDesktops.Contains(name)) return true;
            found = name;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    internal static string? ProcessName(IntPtr window) =>
        Native.GetWindowThreadProcessId(window, out var id) == 0 ? null : ProcessNameOf(id);

    internal static string? ProcessNameOf(uint id)
    {
        try
        {
            using var process = Process.GetProcessById((int)id);
            return process.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return null; }
    }

    private static HashSet<string> RunningApps()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
            using (process)
            {
                try { names.Add(process.ProcessName); }
                catch (InvalidOperationException) { } // it has just ended
            }
        return names;
    }
}
