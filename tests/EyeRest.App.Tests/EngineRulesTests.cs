namespace EyeRest.App.Tests;

/// <summary>Expected values are taken from PRD section 2.</summary>
public class EngineRulesTests
{
    private sealed class Rig
    {
        public DateTimeOffset Now;
        public AppSettings Settings;
        public BreakEngine Engine = null!;
        public readonly List<HistoryEvent> Events = [];
        public readonly List<BreakType> Started = [];

        public Rig(AppSettings? settings = null, DateTimeOffset? start = null, EngineState? saved = null)
        {
            Settings = settings ?? new AppSettings();
            Now = start ?? new DateTimeOffset(2026, 3, 2, 9, 0, 0, TimeSpan.FromHours(5));
            Build(saved);
        }

        private void Build(EngineState? saved)
        {
            Engine = new BreakEngine(Settings, saved, Now);
            Engine.Recorded += Events.Add;
            Engine.BreakStarted += b => Started.Add(b.Type);
        }

        public void Run(double seconds) { var d = TimeSpan.FromSeconds(seconds); Now += d; Engine.Tick(d, Now); }
        public void Away(double seconds) { var d = TimeSpan.FromSeconds(seconds); Now += d; Engine.ReturnFromAway(d, Now); }
        public void Restart(double offSeconds) { var s = Engine.ExportState(Now); Now += TimeSpan.FromSeconds(offSeconds); Build(s); }
        public ActiveBreak? Current => Engine.GetSnapshot().Current;
        public double Counter(BreakType t) => Engine.ExportState(Now).ActiveSeconds[t];
        public List<BreakRecord> Breaks => Events.OfType<BreakRecord>().ToList();
    }

    private static AppSettings Only(bool eye, bool move, bool @long)
    {
        var d = new AppSettings();
        return d with { Eye = d.Eye with { Enabled = eye }, Move = d.Move with { Enabled = move }, Long = d.Long with { Enabled = @long } };
    }

    [Fact]
    public void T3_snooze_end_shows_the_largest_due_type()
    {
        var r = new Rig();
        r.Run(1200);
        r.Engine.Snooze(r.Now);
        r.Run(299);
        Assert.Null(r.Current);
        r.Run(1);
        Assert.Equal(BreakType.Eye, r.Current!.Type);
        Assert.Equal(TimeSpan.Zero, r.Current.Elapsed);
    }

    [Theory]
    [InlineData(10, true)]   // too short for any credit: snooze continues
    [InlineData(30, false)]  // partial eye covers the snoozed eye break
    public void T7_snooze_then_away(int away, bool stillSnoozed)
    {
        var r = new Rig();
        r.Run(1200);
        r.Engine.Snooze(r.Now);
        r.Run(60);
        r.Away(away);
        Assert.Equal(stillSnoozed ? BreakType.Eye : (BreakType?)null, r.Engine.GetSnapshot().SnoozedType);
    }

    [Theory]
    [InlineData(BreakType.Eye)]
    [InlineData(null)]
    public void T6_T9_pausing_the_snoozed_type_stops_it_from_returning(BreakType? scope)
    {
        var r = new Rig();
        r.Run(1200);
        r.Engine.Snooze(r.Now);
        r.Engine.Pause(scope, PauseKind.Hour1, r.Now);
        r.Run(900);
        Assert.Null(r.Current);
    }

    [Fact]
    public void T6_T9_pausing_another_type_keeps_the_snooze()
    {
        var r = new Rig();
        r.Run(1200);
        r.Engine.Snooze(r.Now);
        r.Engine.Pause(BreakType.Move, PauseKind.Hour1, r.Now);
        r.Run(300);
        Assert.Equal(BreakType.Eye, r.Current!.Type);
    }

    [Fact]
    public void T9_pause_survives_restart_counter_stays_frozen_and_pause_ends_on_time()
    {
        var r = new Rig();
        r.Run(600);
        r.Engine.Pause(BreakType.Move, PauseKind.Hour1, r.Now);
        r.Run(300);
        r.Restart(10);
        Assert.Equal(600, r.Counter(BreakType.Move));
        Assert.NotNull(r.Engine.GetSnapshot().Types[1].Pause);
        r.Run(3600 - 310);
        Assert.Null(r.Engine.GetSnapshot().Types[1].Pause);
        Assert.Equal(600, r.Counter(BreakType.Move), 1.0);
    }

    [Fact]
    public void T10_manual_break_cancels_snooze()
    {
        var r = new Rig();
        r.Run(1200);
        r.Engine.Snooze(r.Now);
        r.Engine.StartBreak(BreakType.Move, r.Now);
        Assert.Null(r.Engine.GetSnapshot().SnoozedType);
        r.Run(300);
        Assert.Null(r.Current);
        Assert.Equal(1200, r.Engine.GetSnapshot().NextIn!.Value.TotalSeconds);
    }

    [Theory]
    [InlineData(50, 24.999, BreakOutcome.Skipped)]
    [InlineData(50, 25, BreakOutcome.Partial)]
    [InlineData(11, 5.499, BreakOutcome.Skipped)]
    [InlineData(11, 5.5, BreakOutcome.Partial)]
    public void T5_skip_around_exactly_half(int length, double elapsed, BreakOutcome outcome)
    {
        var d = new AppSettings();
        var r = new Rig(d with { Eye = d.Eye with { LengthSeconds = length } });
        r.Engine.StartBreak(BreakType.Eye, r.Now);
        r.Run(elapsed);
        r.Engine.Skip(r.Now);
        Assert.Equal(outcome, r.Breaks.Single().Outcome);
    }

    [Fact]
    public void Settings_changed_mid_break_apply_length_from_the_next_break()
    {
        var r = new Rig();
        r.Run(1200);
        r.Run(10);
        r.Engine.UpdateSettings(r.Settings with { Eye = new(true, 600, 200) });
        Assert.Equal(50, r.Current!.Length.TotalSeconds);
        r.Run(40);
        Assert.Null(r.Current);
        r.Run(600);
        Assert.Equal(200, r.Current!.Length.TotalSeconds);
    }

    [Fact]
    public void Shorter_interval_during_a_snooze_does_not_end_the_snooze_early()
    {
        var r = new Rig();
        r.Run(1200);
        r.Engine.Snooze(r.Now);
        r.Engine.UpdateSettings(r.Settings with { Move = new(true, 600, 300) });
        r.Run(299);
        Assert.Null(r.Current);
        r.Run(1);
        Assert.Equal(BreakType.Move, r.Current!.Type); // largest due type when the snooze ends
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, true)]
    [InlineData(false, false, false)]
    public void Disabled_types_never_appear_by_schedule(bool eye, bool move, bool @long)
    {
        var r = new Rig(Only(eye, move, @long));
        for (var i = 0; i < 24 * 60; i++) r.Run(60);
        Assert.DoesNotContain(r.Started, t => !r.Settings.For(t).Enabled);
        Assert.Equal(eye || move || @long, r.Started.Count > 0);
    }

    [Theory]
    [InlineData("2026-12-31T23:59:30+05:00", "2027-01-01T00:00:00+05:00")]
    [InlineData("2026-03-02T00:00:00+05:00", "2026-03-03T00:00:00+05:00")]
    public void T9_rest_of_today_ends_at_the_next_local_midnight(string from, string until)
    {
        var r = new Rig(start: DateTimeOffset.Parse(from, System.Globalization.CultureInfo.InvariantCulture));
        r.Engine.Pause(null, PauseKind.RestOfToday, r.Now);
        var end = DateTimeOffset.Parse(until, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(end, r.Engine.GetSnapshot().Types[0].Pause!.Until);
        r.Run((end - r.Now).TotalSeconds + 1);
        Assert.Null(r.Engine.GetSnapshot().Types[0].Pause);
        Assert.Equal(1, r.Counter(BreakType.Eye), 0.001);
    }

    [Fact]
    public void T11_offset_jump_between_ticks_changes_no_counter()
    {
        var r = new Rig(start: new DateTimeOffset(2026, 3, 29, 1, 59, 0, TimeSpan.FromHours(1)));
        r.Run(600);
        r.Now = r.Now.ToOffset(TimeSpan.FromHours(2)).AddHours(1); // clock jumps
        r.Run(600);
        Assert.Equal(BreakType.Eye, r.Current!.Type);
        Assert.Single(r.Started);
    }

    [Fact]
    public void A_thirty_day_tick_equals_one_second_ticks()
    {
        var total = TimeSpan.FromDays(30);
        var big = new Rig();
        var small = new Rig();
        big.Run(total.TotalSeconds);
        for (var i = 0; i < total.TotalSeconds; i++) small.Run(1);
        Assert.Equal(small.Events, big.Events);
        Assert.Equal(small.Started, big.Started);
    }

    [Fact]
    public void T8_restart_during_a_break_with_a_short_gap_shows_it_again()
    {
        var r = new Rig();
        r.Run(1200);
        r.Restart(5);
        r.Run(0);
        Assert.Equal(BreakType.Eye, r.Current!.Type);
    }
}
