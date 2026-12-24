using EyeRest.Data;

namespace EyeRest.App.Tests;

public sealed class EndToEndTests : IDisposable
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(5), "t", "t");
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "EyeRest.AppTests-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    private sealed class Tally { public double Screen; public readonly int[,] Counts = new int[3, 3]; public int Snoozes; public double Stretch, Longest; }

    private sealed class World
    {
        private readonly string _dir;
        public AppStore Store;
        public BreakEngine Engine = null!;
        public DateTimeOffset Now;
        public Tally Today = new();
        public double? SinceStood;
        private double _unstood;

        public World(string dir, DateTimeOffset start)
        {
            _dir = dir;
            Now = start;
            Store = new AppStore(dir);
            Build();
        }

        private void Build()
        {
            Engine = new BreakEngine(Store.LoadSettings(), Store.LoadState(), Now);
            Engine.Recorded += Store.Append;
        }

        public void Restart(double off)
        {
            Store.SaveState(Engine.ExportState(Now));
            Now = Now.AddSeconds(off);
            Store = new AppStore(_dir);
            Build();
        }

        public void Work()
        {
            Now = Now.AddSeconds(1);
            var onBreak = Engine.GetSnapshot().Current is not null;
            Engine.Tick(TimeSpan.FromSeconds(1), Now);
            if (onBreak) return;
            Today.Screen++;
            Today.Stretch++;
            Today.Longest = Math.Max(Today.Longest, Today.Stretch);
            _unstood++;
            if (SinceStood is not null) SinceStood++;
        }

        public void Took(BreakType type, BreakOutcome outcome)
        {
            Today.Counts[(int)type, (int)outcome]++;
            if (outcome == BreakOutcome.Skipped) return;
            Today.Stretch = 0;
            if (type != BreakType.Eye) SinceStood = 0;
        }
    }

    [Fact]
    public void Eight_days_of_use_match_independently_counted_totals()
    {
        var random = new Random(7);
        var first = new DateTimeOffset(2026, 3, 2, 9, 0, 0, TimeSpan.FromHours(5));
        var w = new World(_dir, first);
        var days = new List<Tally>();

        for (var d = 0; d < 8; d++)
        {
            w.Today = new Tally();
            if (d > 0)
            {
                // Overnight sleep: one long break on the new day, nothing added to screen time.
                var morning = first.AddDays(d);
                var away = morning - w.Now;
                w.Now = morning;
                w.Engine.ReturnFromAway(away, w.Now);
                w.Took(BreakType.Long, BreakOutcome.Full);
            }

            var work = 3 * 3600 + random.Next(3 * 3600);
            var restartAt = random.Next(work);
            for (var s = 0; s < work; s++)
            {
                if (s == restartAt) w.Restart(10);
                w.Work();
                if (w.Engine.GetSnapshot().Current is not { } shown) continue;

                var choice = random.Next(4);
                var length = (int)shown.Length.TotalSeconds;
                if (choice == 0) { w.Engine.Snooze(w.Now); w.Today.Snoozes++; continue; }
                var stay = choice switch { 1 => random.Next(length / 2), 2 => (length + 1) / 2 + random.Next(length / 2 - 1), _ => length };
                for (var i = 0; i < stay; i++) w.Work();
                if (choice == 3) w.Took(shown.Type, BreakOutcome.Full);
                else { w.Engine.Skip(w.Now); w.Took(shown.Type, choice == 1 ? BreakOutcome.Skipped : BreakOutcome.Partial); }
            }
            w.Store.SaveState(w.Engine.ExportState(w.Now));
            days.Add(w.Today);

            var stats = new StatsCalculator().Compute(new AppStore(_dir).LoadHistory(), new AppSettings(), w.Now, Zone);
            var t = w.Today;
            TypeCounts C(int i) => new(t.Counts[i, 0], t.Counts[i, 1], t.Counts[i, 2]);
            Assert.Equal(C(0), stats.Eye);
            Assert.Equal(C(1), stats.Move);
            Assert.Equal(C(2), stats.Long);
            Assert.Equal(t.Snoozes, stats.Snoozed);
            Assert.Equal(t.Screen, stats.ScreenTime.TotalSeconds, 1.0);
            Assert.Equal(t.Longest, stats.LongestStretch.TotalSeconds, 2.0);
            Assert.Equal(w.SinceStood!.Value, stats.SinceStoodUp!.Value.TotalSeconds, 2.0);

            var week = days.TakeLast(7).ToList();
            for (var i = 0; i < week.Count; i++)
            {
                var day = stats.Last7Days[7 - week.Count + i];
                var c = week[i].Counts;
                var offered = c.Cast<int>().Sum();
                var taken = offered - c[0, 2] - c[1, 2] - c[2, 2];
                Assert.Equal((taken, offered), (day.Taken, day.Offered));
                Assert.Equal(week[i].Screen, day.ScreenTime.TotalSeconds, 1.0);
                Assert.Equal(offered == 0 ? null : 100.0 * taken / offered, day.TakenPercent);
            }
            Assert.Equal(week.Average(x => x.Screen), stats.AverageDailyScreenTime.TotalSeconds, 1.0);
            var streak = 0;
            for (var i = days.Count - 1; i >= 0; i--)
            {
                var c = days[i].Counts;
                var offered = c.Cast<int>().Sum();
                if ((offered - c[0, 2] - c[1, 2] - c[2, 2]) * 10 >= offered * 7) streak++;
                else if (i != days.Count - 1) break;
            }
            Assert.Equal(streak, stats.StreakDays);
        }
    }

    private static DashboardStats Compute(IReadOnlyList<HistoryEvent> history, DateTimeOffset now) =>
        new StatsCalculator().Compute(history, new AppSettings(), now, Zone);

    private static readonly DateTimeOffset Noon = new(2026, 3, 2, 12, 0, 0, TimeSpan.FromHours(5));
    private static BreakRecord Eye(int minutesAgo, BreakOutcome o) => new(Noon.AddMinutes(-minutesAgo), BreakType.Eye, o, BreakSource.Scheduled, 1, 50);

    [Theory]
    [InlineData(0, 3, false)]  // fewer than 4 offered
    [InlineData(2, 2, false)]  // exactly half
    [InlineData(1, 3, true)]
    public void Attention_fewer_than_half(int taken, int skipped, bool shown)
    {
        var h = Enumerable.Range(0, taken).Select(i => (HistoryEvent)Eye(60 - i, BreakOutcome.Full))
            .Concat(Enumerable.Range(0, skipped).Select(i => (HistoryEvent)Eye(30 - i, BreakOutcome.Skipped))).ToList();
        Assert.Equal(shown, Compute(h, Noon).Attention.Any(m => m.Contains("offered")));
    }

    [Fact]
    public void Attention_thresholds_and_cap_of_three()
    {
        SnoozeRecord Snooze(int ago) => new(Noon.AddMinutes(-ago), BreakType.Eye);
        Assert.Empty(Compute([new ActiveRecord(Noon, 2400)], Noon).Attention);       // exactly 2 x eye interval
        Assert.Single(Compute([new ActiveRecord(Noon, 2401)], Noon).Attention);
        Assert.Empty(Compute([Snooze(121), Snooze(10), Snooze(5)], Noon).Attention);  // one is older than 2 h
        Assert.Single(Compute([Snooze(119), Snooze(10), Snooze(5)], Noon).Attention);
        var all = new List<HistoryEvent> { new ActiveRecord(Noon.AddMinutes(-100), 4000) };
        all.AddRange(Enumerable.Range(0, 4).Select(i => Eye(90 - i, BreakOutcome.Skipped)));
        all.AddRange([Snooze(10), Snooze(9), Snooze(8)]);
        Assert.Equal(3, Compute(all, Noon).Attention.Count);
    }

    [Theory]
    [InlineData("2026-03-29T12:00:00+02:00", "2026-03-28T23:30:00+01:00", "2026-03-29T00:30:00+01:00")]
    [InlineData("2026-10-25T12:00:00+01:00", "2026-10-24T23:30:00+02:00", "2026-10-25T00:30:00+02:00")]
    public void Days_are_split_at_local_midnight_around_daylight_saving(string now, string yesterday, string today)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");
        DateTimeOffset At(string s) => DateTimeOffset.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        var stats = new StatsCalculator().Compute(
            [new ActiveRecord(At(yesterday), 100), new ActiveRecord(At(today), 7)], new AppSettings(), At(now), zone);
        Assert.Equal(7, stats.ScreenTime.TotalSeconds);
        Assert.Equal(100, stats.Last7Days[5].ScreenTime.TotalSeconds);
    }

    /// <summary>T8 and PRD 3.2: after the PC was off all night, "you haven't stood up" is false.</summary>
    [Fact]
    public void A_night_switched_off_does_not_carry_the_not_stood_up_warning_into_the_next_morning()
    {
        var w = new World(_dir, new DateTimeOffset(2026, 3, 2, 15, 0, 0, TimeSpan.FromHours(5)));
        w.Engine.StartBreak(BreakType.Move, w.Now);
        for (var i = 0; i < 300; i++) w.Work();
        for (var i = 0; i < 61 * 60; i++)
        {
            w.Work();
            if (w.Engine.GetSnapshot().Current is not null) w.Engine.Skip(w.Now);
        }
        w.Restart(16 * 3600); // shut down, started again next morning
        for (var i = 0; i < 60; i++) w.Work();
        var stats = Compute(w.Store.LoadHistory(), w.Now);
        Assert.Equal(60, stats.ScreenTime.TotalSeconds, 1.0);
        Assert.DoesNotContain(stats.Attention, m => m.Contains("stood up"));
    }

    /// <summary>PRD 5: a damaged file must never prevent startup.</summary>
    [Theory]
    [InlineData("""{"activeSeconds":{"eye":1e300},"pauses":{}}""")]
    [InlineData("""{"activeSeconds":{"eye":5},"pauses":{"eye":{"until":"garbage"}}}""")]
    [InlineData("""{"activeSeconds":{"eye":-5},"pauses":{}}""")]
    [InlineData("""{"activeSeconds":null,"pauses":{}}""")]
    public void A_damaged_state_file_never_prevents_startup(string json)
    {
        var store = new AppStore(_dir);
        File.WriteAllText(Path.Combine(_dir, "state.json"), json);
        var error = Record.Exception(() => new BreakEngine(store.LoadSettings(), store.LoadState(), Noon));
        Assert.Null(error);
    }
}
