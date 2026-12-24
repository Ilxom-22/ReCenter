using System.Globalization;

namespace EyeRest.App.Tests;

public class ControllerTests
{
    [Fact]
    public void Cover_follows_the_engine_through_finish_skip_and_snooze()
    {
        using var r = new ControllerRig();
        r.Away.Beat(1200);
        Assert.True(r.Overlay.Visible);
        r.Away.Beat(50);
        Assert.False(r.Overlay.Visible);
        Assert.Null(r.Current);

        r.Controller.StartBreak(BreakType.Move);
        Assert.True(r.Overlay.Visible);
        r.Overlay.Skip();
        Assert.False(r.Overlay.Visible);

        r.Controller.StartBreak(BreakType.Eye);
        r.Overlay.Snooze();
        Assert.False(r.Overlay.Visible);
        r.Away.Beat(300);
        Assert.True(r.Overlay.Visible);
        r.Controller.Pause(null, PauseKind.Hour1); // manual break survives a pause
        Assert.True(r.Overlay.Visible);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void Chime_at_every_start_and_at_the_end_of_a_completed_break(bool enabled, int each)
    {
        using var r = new ControllerRig(new FakeStore { Settings = new AppSettings { ChimeEnabled = enabled } });
        r.Controller.StartBreak(BreakType.Eye);
        r.Away.Beat(30);
        r.Overlay.Skip();
        r.Controller.StartBreak(BreakType.Eye);
        r.Overlay.Snooze();
        r.Controller.StartBreak(BreakType.Eye);
        r.Away.Leave();
        r.Away.Return(600);
        Assert.Equal(3 * each, r.Chime.Plays);
        r.Controller.StartBreak(BreakType.Eye);
        r.Away.Beat(50);
        Assert.Equal(5 * each, r.Chime.Plays);
    }

    [Fact]
    public void Away_closes_the_cover_saves_and_records_one_break_on_return()
    {
        using var r = new ControllerRig();
        r.Away.Beat(1200);
        var saves = r.Store.StateSaves;
        r.Away.Leave();
        Assert.False(r.Overlay.Visible);
        Assert.True(r.Store.StateSaves > saves);
        r.Away.Return(2400);
        var record = Assert.Single(r.Breaks);
        Assert.Equal((BreakType.Long, BreakOutcome.Full, BreakSource.Away), (record.Type, record.Outcome, record.Source));
        r.Away.Beat(1);
        Assert.Null(r.Current);
    }

    [Fact]
    public void A_short_absence_during_a_break_brings_the_cover_back()
    {
        using var r = new ControllerRig();
        r.Away.Beat(1200);
        r.Away.Leave();
        r.Away.Return(5);
        r.Away.Beat(1);
        Assert.True(r.Overlay.Visible);
        Assert.Empty(r.Breaks);
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public void Store_failures_never_stop_the_app(Type type)
    {
        using var r = new ControllerRig();
        r.Store.Fail = (Exception)Activator.CreateInstance(type)!;
        r.Away.Beat(1200);
        r.Away.Beat(50);
        r.Controller.Pause(null, PauseKind.Hour1);
        r.Controller.Resume(null);
        r.Controller.DeleteHistory();
        r.Away.Leave();
        r.Away.Return(100);
        r.Controller.SaveState();
        Assert.Equal(2, r.Controller.Stats.Offered); // kept in memory although nothing could be written
        Assert.NotEmpty(r.Controller.ApplySettings(new AppSettings { ChimeEnabled = false }));
        Assert.True(r.Controller.Settings.ChimeEnabled);
        Assert.True(File.Exists(Path.Combine(r.Dir, "errors.log")));
    }

    [Fact]
    public void Invalid_settings_are_rejected_without_saving_or_applying()
    {
        using var r = new ControllerRig();
        var errors = r.Controller.ApplySettings(new AppSettings { Eye = new(true, 30, 400), LockCountsAsBreak = false });
        Assert.NotEmpty(errors);
        Assert.Equal(0, r.Store.SettingsSaves);
        Assert.Equal(new AppSettings(), r.Controller.Settings);
        Assert.True(r.Away.LockCountsAsAway);
    }

    [Fact]
    public void Valid_settings_apply_at_once()
    {
        using var r = new ControllerRig();
        r.Controller.Start();
        Assert.True(r.Autostart.IsEnabled);
        r.Away.Beat(600);
        var changed = 0;
        r.Controller.Changed += () => changed++;
        var settings = new AppSettings { Eye = new(true, 300, 20), LockCountsAsBreak = false, StartWithWindows = false };
        Assert.Empty(r.Controller.ApplySettings(settings));
        Assert.False(r.Away.LockCountsAsAway);
        Assert.False(r.Autostart.IsEnabled);
        Assert.True(changed > 0);
        r.Away.Beat(1);
        Assert.Equal(20, r.Current!.Length.TotalSeconds);
    }

    [Fact]
    public void Delete_history_empties_statistics_and_a_failed_delete_keeps_them()
    {
        using var r = new ControllerRig();
        r.Controller.StartBreak(BreakType.Eye);
        r.Away.Beat(50);
        r.Store.Fail = new IOException("locked");
        r.Controller.DeleteHistory();
        Assert.Equal(1, r.Controller.Stats.Offered);
        r.Store.Fail = null;
        r.Controller.DeleteHistory();
        Assert.Equal(0, r.Controller.Stats.Offered);
        Assert.Empty(r.Store.History);
    }

    [Fact]
    public void Joined_active_history_gives_the_same_statistics_as_the_raw_lines()
    {
        var now = DateTimeOffset.Now;
        var noon = new DateTimeOffset(now.Date.AddHours(0), now.Offset);
        var store = new FakeStore();
        for (var i = 0; i < 600; i++) store.History.Add(new ActiveRecord(noon.AddDays(-1).AddHours(10).AddSeconds(60 * i), 60));
        for (var i = 1; i <= 600; i++) store.History.Add(new ActiveRecord(noon.AddSeconds(i), 1));
        var raw = store.History.ToList();
        using var r = new ControllerRig(store);
        var expected = new Data.StatsCalculator().Compute(raw, new AppSettings(), DateTimeOffset.Now, TimeZoneInfo.Local);
        Assert.Equal(expected.ScreenTime, r.Controller.Stats.ScreenTime);
        Assert.Equal(expected.LongestStretch, r.Controller.Stats.LongestStretch);
        Assert.Equal(expected.Last7Days, r.Controller.Stats.Last7Days);
    }

    [Theory]
    [InlineData(1, 50)]
    [InlineData(10, 5)]
    [InlineData(1000, 0.05)]
    public void Speed_shortens_the_failsafe_time(double speed, double seconds)
    {
        using var r = new ControllerRig(speed: speed);
        r.Controller.StartBreak(BreakType.Eye);
        Assert.Equal(seconds, r.Overlay.FailsafeAfter.TotalSeconds, 6);
    }

    [Theory]
    [InlineData("2.5", 2.5)]
    [InlineData("2,5", 1)]
    [InlineData("0", 1)]
    [InlineData("1001", 1)]
    [InlineData("NaN", 1)]
    public void Speed_option_is_culture_independent_and_bounded(string text, double speed)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            var options = AppOptions.Parse(["--speed", text]);
            Assert.Equal(speed, options.Speed);
            if (speed != 1) Assert.False(options.IsDefaultDirectory); // never touches real data or the registry
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    /// <summary>PRD 3.1: a fault must not be recorded as rest. A cover that failed to appear must not count as Full.</summary>
    [Fact]
    public void A_cover_that_could_not_be_shown_is_not_recorded_as_a_taken_break()
    {
        using var r = new ControllerRig();
        r.Overlay.FailOnShow = true;
        try { r.Away.Beat(1200); }
        catch (InvalidOperationException) { r.Overlay.Close(); } // what App's DispatcherUnhandledException handler does
        for (var i = 0; i < 60; i++) r.Away.Beat(1);
        Assert.DoesNotContain(r.Breaks, b => b.Outcome == BreakOutcome.Full);
    }
}

// The 3 s grace period is a real DispatcherTimer inside AppController, so these have to wait for it.
public class FailsafeFinishTests
{
    [Fact]
    public void Absence_reported_within_the_grace_time_is_credited_and_nothing_is_skipped()
    {
        using var r = new ControllerRig();
        r.Away.Beat(1200);
        r.Overlay.Failsafe();
        r.Away.Return(3600);
        ControllerRig.Pump(TimeSpan.FromSeconds(3.5));
        var record = Assert.Single(r.Breaks);
        Assert.Equal((BreakType.Long, BreakSource.Away), (record.Type, record.Source));
    }

    [Fact]
    public void A_stuck_break_is_ended_as_skipped_and_a_finished_one_is_left_alone()
    {
        using var stuck = new ControllerRig();
        using var finishing = new ControllerRig();
        stuck.Away.Beat(1200);
        finishing.Away.Beat(1200);
        stuck.Overlay.Failsafe();
        finishing.Overlay.Failsafe();
        finishing.Away.Beat(50);
        ControllerRig.Pump(TimeSpan.FromSeconds(3.5));
        Assert.Null(stuck.Current);
        Assert.Equal(BreakOutcome.Skipped, Assert.Single(stuck.Breaks).Outcome);
        Assert.Equal(BreakOutcome.Full, Assert.Single(finishing.Breaks).Outcome);
    }
}

public class FailsafeAwayTests
{
    /// <summary>Modern Standby brief wake: the monitor still says away (display off) and reports the absence
    /// much later. The failsafe must not turn that sleep into a "Skipped" record.</summary>
    [Fact]
    public void Absence_reported_after_the_grace_time_does_not_leave_a_skipped_record()
    {
        using var r = new ControllerRig();
        r.Away.Beat(1200);
        r.Away.IsAway = true; // detected from a heartbeat gap: no AwayStarted
        r.Overlay.Failsafe();
        ControllerRig.Pump(TimeSpan.FromSeconds(3.5));
        r.Away.Return(8 * 3600);
        Assert.DoesNotContain(r.Breaks, b => b.Outcome == BreakOutcome.Skipped);
    }
}
