namespace EyeRest.App.Tests;

public class FeatureTests
{
    private static List<HistoryEvent> History(int taken, int skipped) => Enumerable.Range(0, taken + skipped)
        .Select(i => (HistoryEvent)new BreakRecord(DateTimeOffset.Now.AddMinutes(i - 100), BreakType.Eye,
            i < taken ? BreakOutcome.Full : BreakOutcome.Skipped, BreakSource.Scheduled, 50, 50)).ToList();

    [Theory]
    [InlineData(4, 6, 40)]
    [InlineData(6, 4, null)]
    [InlineData(0, 4, null)] // too few to judge
    public void The_break_screen_hears_about_low_adherence(int taken, int skipped, int? low)
    {
        using var r = new ControllerRig(new FakeStore { History = History(taken, skipped), Settings = new() { Theme = ColorTheme.Ocean } });
        r.Controller.StartBreak(BreakType.Eye);
        Assert.Equal(new BreakLook(ColorTheme.Ocean, low), r.Overlay.Look);
    }

    [Fact]
    public void A_break_waits_for_typing_only_when_that_is_wanted()
    {
        using var r = new ControllerRig();
        Assert.True(r.Input.WatchKeys);
        r.Input.SinceLastKey = TimeSpan.FromSeconds(1);
        r.Away.Beat(1210);
        Assert.False(r.Overlay.Visible);
        Assert.True(r.Controller.Snapshot.Typing);
        r.Input.SinceLastKey = TimeSpan.FromSeconds(3);
        r.Away.Beat(1);
        Assert.True(r.Overlay.Visible);

        r.Controller.ApplySettings(new AppSettings { WaitWhileTyping = false });
        Assert.False(r.Input.WatchKeys);
        r.Away.Beat(50);
        r.Input.SinceLastKey = TimeSpan.Zero;
        r.Away.Beat(1200);
        Assert.True(r.Overlay.Visible);
    }

    [Fact]
    public void Media_stops_for_a_break_and_continues_afterwards()
    {
        using var r = new ControllerRig();
        r.Controller.StartBreak(BreakType.Eye);
        r.Away.Beat(50);
        r.Controller.StartBreak(BreakType.Long);
        r.Overlay.Skip();
        Assert.Equal(["pause", "resume", "pause", "resume"], r.Media.Calls);
    }

    [Fact]
    public void After_a_finished_move_break_media_waits_for_the_user_to_return()
    {
        using var r = new ControllerRig();
        r.Controller.StartBreak(BreakType.Move);
        r.Away.Beat(300);
        r.Away.Beat(1);
        Assert.Equal(["pause"], r.Media.Calls);
        Thread.Sleep(40);
        r.Input.SinceLastInput = TimeSpan.Zero;
        r.Away.Beat(1);
        r.Away.Beat(1);
        Assert.Equal(["pause", "resume"], r.Media.Calls);
    }

    [Fact]
    public void Media_stays_quiet_when_a_meeting_ends_the_break_or_when_switched_off()
    {
        using var r = new ControllerRig();
        r.Away.Beat(1200);
        r.Busy.Status = new BusyStatus(BusyReason.Meeting, "Google Meet");
        r.Controller.ApplySettings(new AppSettings());
        Assert.Equal(["pause", "forget", "resume"], r.Media.Calls.Take(3)); // nothing is left to resume
        r.Media.Calls.Clear();
        r.Controller.StartBreak(BreakType.Eye);
        Assert.DoesNotContain("pause", r.Media.Calls);
        Assert.Equal(1, r.Chime.Plays); // none in the meeting

        using var off = new ControllerRig(new FakeStore { Settings = new() { PauseMedia = false } });
        off.Controller.StartBreak(BreakType.Eye);
        Assert.DoesNotContain("pause", off.Media.Calls);
    }

    [Fact]
    public void The_shortcut_starts_the_next_break_once()
    {
        using var r = new ControllerRig();
        r.Controller.Start();
        Assert.Equal(BreakShortcut.CtrlAltR, r.Shortcut.Current);
        r.Away.Beat(3500 - 50); // eye at 1200 shows and finishes within this one beat, so move is next
        r.Shortcut.Press();
        Assert.NotNull(r.Current);
        r.Shortcut.Press();
        Assert.Equal(BreakSource.Manual, r.Current!.Source);
    }

    [Fact]
    public void A_shortcut_another_app_uses_is_refused_and_nothing_is_saved()
    {
        using var r = new ControllerRig();
        r.Controller.Start();
        r.Shortcut.Taken = BreakShortcut.CtrlAltE;
        Assert.Contains("already used", Assert.Single(r.Controller.ApplySettings(new AppSettings { Shortcut = BreakShortcut.CtrlAltE, ChimeEnabled = false })));
        Assert.True(r.Controller.Settings.ChimeEnabled);
        Assert.Equal(BreakShortcut.CtrlAltR, r.Shortcut.Current);
        Assert.Empty(r.Controller.ApplySettings(new AppSettings { Shortcut = BreakShortcut.CtrlShiftF9 }));
        Assert.Equal(BreakShortcut.CtrlShiftF9, r.Shortcut.Current);
    }

    [Fact]
    public void A_new_break_shows_up_in_every_range_at_once()
    {
        using var r = new ControllerRig();
        Assert.Equal(0, r.Controller.GetRange(StatsRange.Year).All.Offered);
        r.Controller.StartBreak(BreakType.Eye);
        r.Away.Beat(50);
        foreach (var range in Enum.GetValues<StatsRange>())
            Assert.Equal(1, r.Controller.GetRange(range).Eye.Full);
    }
}
