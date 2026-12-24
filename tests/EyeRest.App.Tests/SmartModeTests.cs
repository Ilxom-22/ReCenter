namespace EyeRest.App.Tests;

public class SmartModeTests
{
    private static readonly BusyStatus Call = new(BusyReason.Microphone, "Teams");

    [Fact]
    public void A_break_due_in_a_meeting_waits_until_it_is_over()
    {
        using var r = new ControllerRig();
        r.Busy.Status = Call;
        r.Away.Beat(1300); // the check happens just before the break would appear
        Assert.Equal(0, r.Overlay.Shows);
        Assert.Equal(Call, r.Controller.Busy);
        Assert.True(r.Controller.Snapshot.Held);

        r.Busy.Status = null;
        r.Controller.ApplySettings(new AppSettings()); // looks again at once
        r.Away.Beat(29);
        Assert.False(r.Overlay.Visible);
        r.Away.Beat(1);
        Assert.True(r.Overlay.Visible);
    }

    [Fact]
    public void A_break_already_due_at_start_does_not_cover_a_meeting()
    {
        using var r = new ControllerRig(new FakeStore { State = new EngineState { ActiveSeconds = new() { [BreakType.Eye] = 5000 } } });
        r.Busy.Status = Call;
        r.Controller.Start();
        r.Away.Beat(1);
        Assert.Equal(0, r.Overlay.Shows);
    }

    [Fact]
    public void A_meeting_starting_mid_break_uncovers_the_screen_without_a_record()
    {
        using var r = new ControllerRig();
        r.Away.Beat(1200);
        Assert.True(r.Overlay.Visible);
        r.Busy.Status = Call;
        r.Controller.ApplySettings(new AppSettings());
        Assert.True(r.Busy.SawBreak);
        Assert.False(r.Overlay.Visible);
        Assert.Empty(r.Breaks);
    }

    [Fact]
    public void No_chime_while_busy()
    {
        using var r = new ControllerRig();
        r.Busy.Status = Call;
        r.Controller.Start();
        r.Controller.StartBreak(BreakType.Eye);
        Assert.True(r.Overlay.Visible);
        r.Away.Beat(50);
        Assert.Single(r.Breaks);
        Assert.Equal(0, r.Chime.Plays);
    }

    [Fact]
    public void Ordinary_heartbeats_do_not_look_every_time()
    {
        using var r = new ControllerRig();
        r.Controller.Start();
        for (var i = 0; i < 100; i++) r.Away.Beat(1);
        Assert.InRange(r.Busy.Checks, 1, 3);
    }
}
