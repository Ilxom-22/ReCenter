using EyeRest.Contracts;
using Microsoft.Win32;

namespace EyeRest.Platform.Tests;

public sealed class BusyMonitorTests : IDisposable
{
    private readonly string _root = @"Software\EyeRest.Tests-" + Guid.NewGuid().ToString("N");
    private readonly HashSet<string> _running = new(StringComparer.OrdinalIgnoreCase);
    private int _screen = 5;
    private string? _front;
    private readonly BusyMonitor _monitor;

    public BusyMonitorTests() => _monitor = new BusyMonitor(_root, () => _screen, () => _front, () => _running);

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_root, false);

    private void Use(string app, long stop = 0, DateTime? start = null)
    {
        using var key = Registry.CurrentUser.CreateSubKey($@"{_root}\{app}");
        key.SetValue("LastUsedTimeStart", (start ?? DateTime.UtcNow).ToFileTimeUtc(), RegistryValueKind.QWord);
        key.SetValue("LastUsedTimeStop", stop, RegistryValueKind.QWord);
    }

    private BusyStatus? Check(AppSettings? settings = null, bool onScreen = false) => _monitor.Check(settings ?? new AppSettings(), onScreen);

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
