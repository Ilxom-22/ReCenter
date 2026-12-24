using EyeRest.Platform;

namespace EyeRest.Platform.Tests;

public class AwayTrackerTests
{
    private sealed class Run
    {
        private readonly AwayTracker _tracker;
        private int _now;
        public readonly List<int> Returns = new();
        public int Starts;
        public double Beats;

        public Run(bool lockCounts = true) => _tracker = new AwayTracker(TimeSpan.Zero, lockCounts);

        public bool IsAway => _tracker.IsAway;

        /// <summary>One heartbeat a second.</summary>
        public Run Tick(int seconds)
        {
            for (var i = 0; i < seconds; i++) { _now++; Apply(_tracker.Process(At, AwaySignal.Tick)); }
            return this;
        }

        /// <summary>Time passes with the process frozen.</summary>
        public Run Freeze(int seconds) { _now += seconds; return this; }

        public Run Send(AwaySignal signal) { Apply(_tracker.Process(At, signal)); return this; }

        public Run Poll(SessionStatus status) { Apply(_tracker.Poll(At, status)); return this; }

        public Run LockCounts(bool value) { Apply(_tracker.SetLockCounts(At, value)); return this; }

        private TimeSpan At => TimeSpan.FromSeconds(_now);

        private void Apply(AwayResult r)
        {
            if (r.Started) Starts++;
            if (r.Returned is { } away) Returns.Add((int)away.TotalSeconds);
            if (r.Beat is { } beat) Beats += beat.TotalSeconds;
        }
    }

    [Fact]
    public void Ordinary_heartbeats_add_up()
    {
        var run = new Run().Tick(100);
        Assert.Equal(100, run.Beats);
        Assert.Empty(run.Returns);
    }

    [Fact]
    public void Gap_of_ten_seconds_is_still_active()
    {
        var run = new Run().Tick(5).Freeze(9).Tick(1);
        Assert.Empty(run.Returns);
        Assert.Equal(15, run.Beats);
    }

    [Fact]
    public void Gap_without_any_message_is_one_absence_excluded_from_beats()
    {
        var run = new Run().Tick(5).Freeze(119).Tick(3);
        Assert.Equal([120], run.Returns);
        Assert.Equal(7, run.Beats);
        Assert.Equal(0, run.Starts);
    }

    [Fact]
    public void Suspend_and_resume()
    {
        var run = new Run().Tick(5).Send(AwaySignal.Suspend).Tick(1).Freeze(600).Send(AwaySignal.Resume).Tick(2);
        Assert.Equal(1, run.Starts);
        Assert.Equal([601], run.Returns);
        Assert.Equal(7, run.Beats);
    }

    [Fact]
    public void Lock_and_sleep_overlap_is_one_absence_from_first_signal_to_last()
    {
        var run = new Run().Tick(5)
            .Send(AwaySignal.Lock).Tick(30).Send(AwaySignal.Suspend).Freeze(600)
            .Send(AwaySignal.Resume).Tick(20).Send(AwaySignal.Unlock).Tick(2);
        Assert.Equal([650], run.Returns);
        Assert.Equal(1, run.Starts);
        Assert.Equal(7, run.Beats);
    }

    [Fact]
    public void Unlock_before_resume_ends_the_absence()
    {
        var run = new Run().Send(AwaySignal.Suspend).Send(AwaySignal.Lock).Freeze(60).Send(AwaySignal.Unlock);
        Assert.Equal([60], run.Returns);
        Assert.False(run.IsAway);
    }

    [Fact]
    public void Brief_wakes_with_the_display_off_do_not_split_a_sleep()
    {
        var run = new Run().Tick(5).Send(AwaySignal.DisplayOff)
            .Freeze(1000).Tick(5).Freeze(2000).Tick(8).Freeze(500).Send(AwaySignal.DisplayOn).Tick(2);
        Assert.Equal([3513], run.Returns);
        Assert.Equal(7, run.Beats);
    }

    [Fact]
    public void Display_off_alone_is_not_an_absence()
    {
        var run = new Run().Send(AwaySignal.DisplayOff).Tick(300);
        Assert.Empty(run.Returns);
        Assert.Equal(300, run.Beats);
    }

    [Fact]
    public void Missing_display_on_ends_after_settling_without_counting_the_settle_time()
    {
        var run = new Run().Tick(5).Send(AwaySignal.DisplayOff).Freeze(599).Tick(1700);
        Assert.True(run.IsAway); // a dark screen that keeps running is most likely maintenance
        run.Tick(200);
        Assert.Equal([600], run.Returns);
        Assert.False(run.IsAway);
    }

    [Fact]
    public void Missing_resume_ends_when_heartbeats_return_after_the_gap()
    {
        var run = new Run().Tick(5).Send(AwaySignal.Suspend).Freeze(300).Tick(1);
        Assert.Equal([301], run.Returns);
    }

    [Fact]
    public void Suspend_that_never_sleeps_and_never_resumes_does_not_stick()
    {
        var run = new Run().Send(AwaySignal.Suspend).Tick(61);
        Assert.Equal([0], run.Returns);
        Assert.False(run.IsAway);
    }

    [Fact]
    public void Lock_not_counting_leaves_locked_time_active()
    {
        var run = new Run(lockCounts: false).Send(AwaySignal.Lock).Tick(100);
        Assert.Equal(100, run.Beats);
        Assert.Equal(0, run.Starts);

        run.Freeze(299).Tick(3);
        Assert.Equal([300], run.Returns);
        Assert.Equal(102, run.Beats);
    }

    [Fact]
    public void Turning_the_setting_off_while_locked_ends_the_absence()
    {
        var run = new Run().Send(AwaySignal.Lock).Tick(40).LockCounts(false).Tick(5);
        Assert.Equal([40], run.Returns);
        Assert.Equal(5, run.Beats);
        run.Send(AwaySignal.Unlock).Tick(1);
        Assert.Single(run.Returns);
    }

    [Fact]
    public void Turning_the_setting_on_while_locked_starts_an_absence()
    {
        var run = new Run(lockCounts: false).Send(AwaySignal.Lock).Tick(10).LockCounts(true).Tick(30)
            .Send(AwaySignal.Unlock);
        Assert.Equal(1, run.Starts);
        Assert.Equal([30], run.Returns);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void Disconnect_is_treated_like_lock(bool lockCounts, int absences)
    {
        var run = new Run(lockCounts).Send(AwaySignal.Disconnect).Tick(20).Send(AwaySignal.Connect).Tick(1);
        Assert.Equal(absences, run.Returns.Count);
    }

    [Fact]
    public void Missed_unlock_is_ended_by_two_clear_polls()
    {
        var run = new Run().Send(AwaySignal.Lock).Tick(30).Poll(SessionStatus.UnlockedActive);
        Assert.True(run.IsAway);
        run.Tick(5).Poll(SessionStatus.UnlockedActive).Tick(3);
        Assert.Equal([35], run.Returns);
        Assert.Equal(3, run.Beats);
    }

    [Fact]
    public void Missed_connect_is_ended_the_same_way()
    {
        var run = new Run().Send(AwaySignal.Disconnect).Tick(5).Poll(SessionStatus.UnlockedActive)
            .Tick(5).Poll(SessionStatus.UnlockedActive);
        Assert.Equal([10], run.Returns);
    }

    [Theory]
    [InlineData(SessionStatus.Away)]
    [InlineData(SessionStatus.Unknown)]
    public void Genuine_lock_or_unknown_answer_never_ends_it(object answer)
    {
        var status = (SessionStatus)answer;
        var run = new Run().Send(AwaySignal.Lock);
        for (var i = 0; i < 100; i++) run.Tick(5).Poll(status);
        Assert.True(run.IsAway);
        Assert.Empty(run.Returns);
    }

    [Fact]
    public void Clear_polls_must_be_consecutive()
    {
        var run = new Run().Send(AwaySignal.Lock);
        foreach (var status in new[] { SessionStatus.UnlockedActive, SessionStatus.Away,
            SessionStatus.UnlockedActive, SessionStatus.Unknown, SessionStatus.UnlockedActive })
            run.Tick(5).Poll(status);
        Assert.True(run.IsAway);
    }

    [Fact]
    public void A_new_lock_or_a_sleep_restarts_the_count()
    {
        var run = new Run().Send(AwaySignal.Lock).Tick(5).Poll(SessionStatus.UnlockedActive)
            .Send(AwaySignal.Lock).Tick(5).Poll(SessionStatus.UnlockedActive);
        Assert.True(run.IsAway);
        run.Freeze(600).Tick(5).Poll(SessionStatus.UnlockedActive);
        Assert.True(run.IsAway);
    }

    [Fact]
    public void Polls_are_due_five_seconds_apart_and_only_while_locked_or_disconnected()
    {
        var tracker = new AwayTracker(TimeSpan.Zero);
        static TimeSpan S(int s) => TimeSpan.FromSeconds(s);
        Assert.False(tracker.SessionPollDue(S(9)));

        tracker.Process(S(1), AwaySignal.Lock);
        Assert.False(tracker.SessionPollDue(S(5)));
        Assert.True(tracker.SessionPollDue(S(6)));
        tracker.Poll(S(6), SessionStatus.Away);
        Assert.False(tracker.SessionPollDue(S(10)));
        Assert.True(tracker.SessionPollDue(S(11)));

        tracker.Process(S(11), AwaySignal.Unlock);
        Assert.False(tracker.SessionPollDue(S(20)));
    }

    [Theory]
    [InlineData(0, 1, SessionStatus.UnlockedActive)]
    [InlineData(0, 0, SessionStatus.Away)]
    [InlineData(4, 1, SessionStatus.Away)]
    [InlineData(0, -1, SessionStatus.Unknown)]
    public void Windows_answer_is_read_correctly(int state, int flags, object expected) =>
        Assert.Equal(expected, SessionQuery.Interpret(state, flags));

    [Fact]
    public void Repeated_signals_raise_once()
    {
        var run = new Run().Send(AwaySignal.Lock).Send(AwaySignal.Lock).Tick(5)
            .Send(AwaySignal.Unlock).Send(AwaySignal.Unlock);
        Assert.Equal(1, run.Starts);
        Assert.Single(run.Returns);
    }
}
