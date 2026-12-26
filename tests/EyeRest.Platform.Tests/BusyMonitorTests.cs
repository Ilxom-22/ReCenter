using EyeRest.Contracts;
using Microsoft.Win32;

namespace EyeRest.Platform.Tests;

public sealed class BusyMonitorTests : IDisposable
{
    private readonly string _root = @"Software\EyeRest.Tests-" + Guid.NewGuid().ToString("N");
    private readonly HashSet<string> _running = new(StringComparer.OrdinalIgnoreCase);
    private int _screen = 5;
    private string? _front;
    private string? _inFront;
    private Meeting? _meeting;
    private bool _sound;
    private readonly BusyMonitor _monitor;

    public BusyMonitorTests() => _monitor = new BusyMonitor(_root, () => _screen, () => _front, () => _running, () => _meeting, _ => _sound, () => _inFront);

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_root, false);

    private void Use(string app, long stop = 0, DateTime? start = null)
    {
        using var key = Registry.CurrentUser.CreateSubKey($@"{_root}\{app}");
        key.SetValue("LastUsedTimeStart", (start ?? DateTime.UtcNow).ToFileTimeUtc(), RegistryValueKind.QWord);
        key.SetValue("LastUsedTimeStop", stop, RegistryValueKind.QWord);
    }

    private BusyStatus? Check(AppSettings? settings = null, bool onScreen = false) => _monitor.Check(settings ?? new AppSettings(), onScreen);

    [Fact]
    public void Meeting_without_microphone_lasts_while_its_window_shows_or_its_sound_goes_on()
    {
        _meeting = new Meeting("Google Meet", "chrome");
        Assert.Equal(new BusyStatus(BusyReason.Meeting, "Google Meet"), Check());
        Assert.Null(Check(new AppSettings { HoldDuringCalls = false }));
        Check();
        (_meeting, _sound) = (null, true); // another tab is in front
        Assert.NotNull(Check());
        _sound = false;
        Assert.Null(Check());
        _sound = true; // music later on is not a meeting
        Assert.Null(Check());
    }

    [Theory]
    [InlineData("Meet - abc-defg-hij - Google Chrome", "chrome", "Google Meet")]
    [InlineData("Meet – Weekly sync", "msedge", "Google Meet")]
    [InlineData("(2) Meet – abc-defg-hij - Google Chrome", "chrome", "Google Meet")]
    [InlineData("meet.google.com - Picture in picture", "chrome", "Google Meet")]
    [InlineData("Google Meet - Google Chrome", "chrome", null)] // the start page
    [InlineData("Meet the team - Google Chrome", "chrome", null)]
    [InlineData("Meet - notes.txt", "notepad", null)]
    [InlineData("Zoom Meeting", "Zoom", "Zoom")]
    [InlineData("Zoom Workplace", "Zoom", null)]
    [InlineData("Meeting with Ann | Microsoft Teams", "ms-teams", "Microsoft Teams")]
    [InlineData("Chat | Ann | Microsoft Teams", "ms-teams", null)]
    public void Meeting_titles(string title, string process, string? meeting) =>
        Assert.Equal(meeting, Meetings.Match(title, () => process)?.Name);

    [Fact]
    public void Sound_check_works_on_this_computer() => Assert.False(Meetings.IsSounding("no such program"));

    [Fact]
    public void Nothing_going_on() => Assert.Null(Check());

    [Fact]
    public void Store_app_in_a_call()
    {
        Use(@"microphone\MSTeams_8wekyb3d8bbwe");
        Assert.Equal(new BusyStatus(BusyReason.Microphone, "Microsoft Teams"), Check());
        Assert.Null(Check(new AppSettings { HoldDuringCalls = false }));
        Use(@"microphone\MSTeams_8wekyb3d8bbwe", DateTime.UtcNow.ToFileTimeUtc());
        Assert.Null(Check());
    }

    [Fact]
    public void Desktop_app_counts_only_while_it_runs()
    {
        Use(@"webcam\NonPackaged\C:#Nowhere#zoom.exe");
        Assert.Null(Check());
        _running.Add("Zoom");
        Assert.Equal(new BusyStatus(BusyReason.Camera, "zoom"), Check());
    }

    [Fact]
    public void Note_left_from_before_windows_started_is_ignored()
    {
        Use(@"microphone\MSTeams_8wekyb3d8bbwe", start: DateTime.UtcNow.AddMilliseconds(-Environment.TickCount64).AddHours(-1));
        Assert.Null(Check());
    }

    [Fact]
    public void Recording_by_capture_or_by_a_recorder_app()
    {
        _running.Add("obs64");
        Assert.Equal(new BusyStatus(BusyReason.Recording, "OBS Studio"), Check());
        Assert.Null(Check(new AppSettings { HoldDuringRecording = false }));
        _running.Clear();
        Use(@"graphicsCaptureWithoutBorder\Microsoft.ScreenSketch_8wekyb3d8bbwe");
        Assert.Equal(BusyReason.Recording, Check()?.Reason);
    }

    [Theory]
    [InlineData(2, "chrome", true)]
    [InlineData(3, "game", true)]
    [InlineData(4, "mstsc", true)]
    [InlineData(2, "mstsc", false)]
    [InlineData(5, "chrome", false)]
    [InlineData(2, null, true)]
    public void Full_screen(int state, string? front, bool busy)
    {
        (_screen, _front) = (state, front);
        Assert.Equal(busy ? BusyReason.FullScreen : null, Check()?.Reason);
        Assert.Null(Check(new AppSettings { HoldInFullScreen = false }));
    }

    [Fact]
    public void Chosen_app_counts_while_it_is_in_front()
    {
        var word = new ChosenApp("WINWORD", "Microsoft Word");
        var settings = new AppSettings { HoldForApps = [word] };
        Assert.Null(Check(settings));
        _inFront = "notepad";
        Assert.Null(Check(settings));
        _inFront = "winword";
        Assert.Equal(new BusyStatus(BusyReason.ChosenApp, "Microsoft Word"), Check(settings));
        Assert.Null(Check());
        _inFront = null; // no window at all
        Assert.Null(Check(settings));
    }

    [Fact]
    public void Chosen_app_is_remembered_under_our_own_break_screen()
    {
        var settings = new AppSettings { HoldForApps = [new("blender", "Blender")] };
        _inFront = "Recenter";
        Assert.Null(Check(settings));
        _inFront = "blender";
        Assert.Null(Check(settings, onScreen: true));
        Assert.NotNull(Check(settings));
        _inFront = "Recenter";
        Assert.NotNull(Check(settings, onScreen: true));
        Assert.Null(Check(onScreen: true)); // taken off the list meanwhile
        Assert.Null(Check(settings));
    }

    [Fact]
    public void Lists_open_apps_of_this_computer()
    {
        var apps = new BusyMonitor().OpenApps();
        Assert.All(apps, a => Assert.False(string.IsNullOrWhiteSpace(a.Process) || string.IsNullOrWhiteSpace(a.Name)));
        Assert.DoesNotContain(apps, a => a.Is("explorer") || a.Is("ApplicationFrameHost"));
        Assert.Equal(apps.Count, apps.Select(a => a.Process.ToLowerInvariant()).Distinct().Count());
    }

    [Fact]
    public void Our_own_break_screen_does_not_count_as_full_screen()
    {
        Assert.Null(Check());
        _screen = 2;
        Assert.Null(Check(onScreen: true));
        Assert.NotNull(Check());
        _screen = 5;
        Assert.NotNull(Check(onScreen: true)); // a manual break over a film: the film is still there
        Assert.Null(Check());
    }

    [Fact]
    public void Reads_this_computer_without_failing() => new BusyMonitor().Check(new AppSettings(), false);
}
