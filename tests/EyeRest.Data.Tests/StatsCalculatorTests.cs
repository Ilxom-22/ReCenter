using System.Diagnostics;
using EyeRest.Contracts;
using EyeRest.Data;
using Xunit.Abstractions;

namespace EyeRest.Data.Tests;

public sealed class StatsCalculatorTests(ITestOutputHelper output)
{
    private static readonly DateTimeOffset Noon = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);

    private static DashboardStats Compute(IEnumerable<HistoryEvent> history, AppSettings? settings = null,
        DateTimeOffset? now = null, TimeZoneInfo? zone = null) =>
        new StatsCalculator().Compute(history.ToList(), settings ?? new AppSettings(), now ?? Noon, zone ?? TimeZoneInfo.Utc);

    private static ActiveRecord Active(int minutesAgo, int seconds) => new(Noon.AddMinutes(-minutesAgo), seconds);

    private static BreakRecord Break(int minutesAgo, BreakType type = BreakType.Eye,
        BreakOutcome outcome = BreakOutcome.Full, BreakSource source = BreakSource.Scheduled) =>
        new(Noon.AddMinutes(-minutesAgo), type, outcome, source, 50, 50);

    private static SnoozeRecord Snooze(int minutesAgo) => new(Noon.AddMinutes(-minutesAgo), BreakType.Eye);

    private static IEnumerable<HistoryEvent> Day(int daysAgo, int taken, int skipped) =>
        Enumerable.Range(0, taken + skipped).Select(i => (HistoryEvent)Break(
            daysAgo * 24 * 60 + 100 - i, outcome: i < taken ? BreakOutcome.Full : BreakOutcome.Skipped));

    [Fact]
    public void EmptyHistory()
    {
        var s = Compute([]);
        Assert.Equal(TimeSpan.Zero, s.ScreenTime);
        Assert.Equal(new TypeCounts(0, 0, 0), s.Eye);
        Assert.Equal(0, s.Offered);
        Assert.Equal(0, s.Snoozed);
        Assert.Equal(TimeSpan.Zero, s.LongestStretch);
        Assert.Null(s.SinceStoodUp);
        Assert.Equal(TimeSpan.Zero, s.AverageDailyScreenTime);
        Assert.Equal(0, s.StreakDays);
        Assert.Empty(s.Attention);
        Assert.Equal(Enumerable.Range(4, 7).Select(d => new DateOnly(2026, 3, d)), s.Last7Days.Select(d => d.Date));
        Assert.All(s.Last7Days, d => Assert.Null(d.TakenPercent));
    }

    [Fact]
    public void CountsPerTypeAndOutcomeFromAnySource()
    {
        var s = Compute(
        [
            Break(9, source: BreakSource.Away), Break(8, source: BreakSource.Manual),
            Break(7, outcome: BreakOutcome.Partial), Break(6, outcome: BreakOutcome.Skipped),
            Break(5, BreakType.Move), Break(4, BreakType.Long, BreakOutcome.Skipped), Snooze(3),
        ]);
        Assert.Equal(new TypeCounts(2, 1, 1), s.Eye);
        Assert.Equal(new TypeCounts(1, 0, 0), s.Move);
        Assert.Equal(new TypeCounts(0, 0, 1), s.Long);
        Assert.Equal(1, s.Snoozed);
        Assert.Equal((4, 6, 2), (s.Taken, s.Offered, s.Skipped));
        Assert.Equal(400.0 / 6, s.Last7Days[^1].TakenPercent!.Value, 6);
    }

    [Fact]
    public void LongestStretchEndsOnlyAtTakenBreaks()
    {
        var s = Compute(
        [
            Active(60, 100), Break(59, outcome: BreakOutcome.Skipped), Active(58, 100), Snooze(57),
            Active(56, 100), Break(55, BreakType.Long, BreakOutcome.Partial), Active(54, 200),
        ]);
        Assert.Equal(TimeSpan.FromSeconds(300), s.LongestStretch);
        Assert.Equal(TimeSpan.FromSeconds(500), s.ScreenTime);
    }

    [Fact]
    public void LongestStretchIncludesUnfinishedOne()
    {
        var s = Compute([Active(30, 60), Break(29), Active(28, 60), Active(27, 60)]);
        Assert.Equal(TimeSpan.FromSeconds(120), s.LongestStretch);
    }

    [Fact]
    public void StretchStartsAtZeroAtMidnight()
    {
        var midnight = Noon.AddHours(-12);
        var s = Compute([new ActiveRecord(midnight.AddSeconds(-1), 60), new ActiveRecord(midnight, 30)]);
        Assert.Equal(TimeSpan.FromSeconds(30), s.LongestStretch);
        Assert.Equal(TimeSpan.FromSeconds(30), s.ScreenTime);
        Assert.Equal(TimeSpan.FromSeconds(60), s.Last7Days[^2].ScreenTime);
    }

    [Fact]
    public void SinceStoodUpLooksThroughAllHistory()
    {
        // Stood up at 23:00 yesterday, then worked without a gap until noon.
        var work = Enumerable.Range(0, 780).Select(i => (HistoryEvent)Active(779 - i, 60));
        var s = Compute(work.Prepend(Break(780, BreakType.Move))
            .Append(Break(400, BreakType.Move, BreakOutcome.Skipped)).Append(Break(300)));
        Assert.Equal(TimeSpan.FromMinutes(780), s.SinceStoodUp);
    }

    [Theory]
    [InlineData(299, 120)]
    [InlineData(300, 60)]
    public void AGapOfAMoveBreakWithNothingRecordedCountsAsHavingLeft(int gapSeconds, int expected)
    {
        var s = Compute(
        [
            new BreakRecord(Noon.AddSeconds(-2000), BreakType.Move, BreakOutcome.Full, BreakSource.Scheduled, 300, 300),
            new ActiveRecord(Noon.AddSeconds(-1940), 60),
            new ActiveRecord(Noon.AddSeconds(-1940 + gapSeconds + 60), 60),
        ]);
        Assert.Equal(TimeSpan.FromSeconds(expected), s.SinceStoodUp);
        Assert.Equal(TimeSpan.FromSeconds(expected), s.LongestStretch);
    }

    [Fact]
    public void LongBreakCountsAsStandingUp() =>
        Assert.Equal(TimeSpan.FromSeconds(10), Compute([Active(9, 60), Break(8, BreakType.Long), Active(7, 10)]).SinceStoodUp);

    [Fact]
    public void SinceStoodUpIsNullWithoutATakenOne() =>
        Assert.Null(Compute([Break(8, BreakType.Move, BreakOutcome.Skipped), Break(7), Active(6, 60)]).SinceStoodUp);

    [Fact]
    public void AverageCoversOnlyDaysWithScreenTimeInTheLastSeven()
    {
        var s = Compute([Active(7 * 24 * 60, 9999), Active(6 * 24 * 60, 100), Break(2 * 24 * 60), Active(0, 300)]);
        Assert.Equal(TimeSpan.FromSeconds(200), s.AverageDailyScreenTime);
        Assert.Equal(TimeSpan.FromSeconds(100), s.Last7Days[0].ScreenTime);
    }

    [Fact]
    public void StreakIgnoresEmptyDaysAndStopsAtBadDay()
    {
        var history = Day(12, 1, 0).Concat(Day(11, 0, 1)).Concat(Day(9, 7, 3)).Concat(Day(2, 1, 0)).Concat(Day(0, 1, 0))
            .Append(Active(5 * 24 * 60, 60));
        Assert.Equal(3, Compute(history).StreakDays);
    }

    [Theory]
    [InlineData(7, 3, 2)]
    [InlineData(69, 31, 0)] // yesterday below 70 ends the streak before the older good day
    public void SeventyPercentIsTheBoundary(int taken, int skipped, int expected) =>
        Assert.Equal(expected, Compute(Day(2, 1, 0).Concat(Day(1, taken, skipped)).OrderBy(e => e.At)).StreakDays);

    [Fact]
    public void UnfinishedBadTodayIsIgnored() =>
        Assert.Equal(2, Compute(Day(2, 1, 0).Concat(Day(1, 1, 0)).Concat(Day(0, 0, 3))).StreakDays);

    [Fact]
    public void OutOfOrderEventsAreSorted()
    {
        var s = Compute([Active(1, 30), Break(5, BreakType.Move), Active(10, 100), Active(3, 20)]);
        Assert.Equal(TimeSpan.FromSeconds(50), s.SinceStoodUp);
        Assert.Equal(TimeSpan.FromSeconds(100), s.LongestStretch);
    }

    [Fact]
    public void DayFollowsTheGivenZoneNotTheStoredOffset()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("t5", TimeSpan.FromHours(5), "t5", "t5");
        var now = new DateTimeOffset(2026, 3, 10, 1, 0, 0, TimeSpan.FromHours(5));
        var s = Compute(
        [
            new ActiveRecord(new DateTimeOffset(2026, 3, 9, 18, 59, 59, TimeSpan.Zero), 10),
            new ActiveRecord(new DateTimeOffset(2026, 3, 9, 19, 0, 0, TimeSpan.Zero), 20),
        ], now: now, zone: zone);
        Assert.Equal(new DateOnly(2026, 3, 10), s.Last7Days[^1].Date);
        Assert.Equal(TimeSpan.FromSeconds(20), s.ScreenTime);
        Assert.Equal(TimeSpan.FromSeconds(10), s.Last7Days[^2].ScreenTime);
    }

    [Theory]
    [InlineData(3, 29)] // clocks go forward, 23-hour day
    [InlineData(10, 25)] // clocks go back, 25-hour day
    public void DaylightSavingDays(int month, int dayOfMonth)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        DateTimeOffset Local(int day, int hour, int minute) =>
            new(new DateTime(2026, month, day, hour, minute, 0), zone.GetUtcOffset(new DateTime(2026, month, day, hour, minute, 0)));

        var s = Compute(
        [
            new ActiveRecord(Local(dayOfMonth - 1, 23, 59), 1),
            new ActiveRecord(Local(dayOfMonth, 0, 0), 2),
            new ActiveRecord(Local(dayOfMonth, 23, 59), 4),
            new ActiveRecord(Local(dayOfMonth + 1, 0, 0), 8),
        ], now: Local(dayOfMonth + 1, 12, 0), zone: zone);

        Assert.Equal([1, 6, 8], s.Last7Days.Skip(4).Select(d => (int)d.ScreenTime.TotalSeconds));
        Assert.Equal(7, s.Last7Days.Select(d => d.Date).Distinct().Count());
    }

    [Theory]
    [InlineData(3600, false)]
    [InlineData(3601, true)]
    public void StandUpMessageNeedsMoreThanTheInterval(int seconds, bool shown) =>
        Assert.Equal(shown, Compute([Break(62, BreakType.Move), Active(2, seconds), Break(1)]).Attention
            .Any(m => m.Contains("stood up")));

    [Fact]
    public void StandUpMessageUsesTodayWhenNoneOnRecordAndRespectsEnabled()
    {
        HistoryEvent[] history = [Active(50, 85 * 60), Break(1)];
        Assert.Contains("You haven't stood up for 1 h 25 min of screen time.", Compute(history).Attention);
        var off = new AppSettings { Move = new(false, 3600, 300) };
        Assert.DoesNotContain(Compute(history, off).Attention, m => m.Contains("stood up"));
    }

    [Theory]
    [InlineData(2400, false)]
    [InlineData(2401, true)]
    public void StretchMessageNeedsMoreThanTwiceTheEyeInterval(int seconds, bool shown)
    {
        var attention = Compute([Active(5, seconds)]).Attention;
        Assert.Equal(shown, attention.Contains("Your longest stretch without a break today was 40 min of screen time."));
        Assert.Empty(Compute([Active(5, seconds)], new AppSettings { Eye = new(false, 1200, 50) }).Attention);
    }

    [Theory]
    [InlineData(0, 3, false)]
    [InlineData(2, 2, false)]
    [InlineData(1, 3, true)]
    public void FewTakenMessage(int taken, int skipped, bool shown) =>
        Assert.Equal(shown, Compute(Day(0, taken, skipped)).Attention
            .Contains($"You have taken {taken} of {taken + skipped} breaks offered today."));

    [Fact]
    public void SnoozeMessageCountsTheLastTwoHours()
    {
        Assert.Empty(Compute([Snooze(121), Snooze(10), Snooze(5)]).Attention);
        Assert.Equal(["You snoozed 3 times in the last 2 hours."], Compute([Snooze(120), Snooze(10), Snooze(0)]).Attention);
    }

    [Fact]
    public void AtMostThreeMessagesInOrder()
    {
        var history = Day(0, 0, 4).Concat([Active(3, 7200), Snooze(2), Snooze(2), Snooze(2)]);
        var attention = Compute(history).Attention;
        Assert.Equal(3, attention.Count);
        Assert.Contains("2 h of", attention[0]);
        Assert.Contains("longest stretch", attention[1]);
        Assert.Contains("breaks offered", attention[2]);
    }

    /// <summary>Every half hour around real clock changes, including zones that change at midnight.</summary>
    [Theory]
    [InlineData("Europe/Berlin", 2026, 3, 29)]
    [InlineData("Europe/Berlin", 2026, 10, 25)]
    [InlineData("America/Santiago", 2026, 4, 5)]
    [InlineData("America/Santiago", 2026, 9, 6)]
    [InlineData("America/Havana", 2026, 3, 8)]
    [InlineData("America/Havana", 2026, 11, 1)]
    public void EachEventLandsOnItsConvertedDate(string id, int year, int month, int dayOfMonth)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(id);
        var first = new DateTimeOffset(year, month, dayOfMonth, 0, 0, 0, TimeSpan.Zero).AddDays(-3);
        var history = Enumerable.Range(0, 6 * 48).Select(i => new ActiveRecord(first.AddMinutes(i * 30), 1)).ToList();
        var now = first.AddDays(6);

        var s = Compute(history, now: now, zone: zone);

        foreach (var d in s.Last7Days)
        {
            var expected = history.Count(e => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(e.At, zone).DateTime) == d.Date);
            Assert.Equal(expected, (int)d.ScreenTime.TotalSeconds);
        }
    }

    /// <summary>Reports the time for years of data; deliberately no timing assertion.</summary>
    [Fact]
    public void LargeHistory()
    {
        var start = Noon.AddMinutes(-200_000 * 8);
        var history = Enumerable.Range(1, 200_000).Select(i => (HistoryEvent)(i % 20 == 0
            ? new BreakRecord(start.AddMinutes(i * 8), BreakType.Eye, BreakOutcome.Full, BreakSource.Scheduled, 50, 50)
            : new ActiveRecord(start.AddMinutes(i * 8), 60))).ToList();
        var calculator = new StatsCalculator();
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

        var times = new List<double>();
        DashboardStats? stats = null;
        for (var i = 0; i < 25; i++)
        {
            var watch = Stopwatch.StartNew();
            stats = calculator.Compute(history, new AppSettings(), Noon, zone);
            if (i >= 5) times.Add(watch.Elapsed.TotalMilliseconds);
        }
        times.Sort();
        output.WriteLine($"200k events: median {times[10]:F1} ms, max {times[^1]:F1} ms");
        Assert.Null(stats!.SinceStoodUp);
        Assert.True(stats.StreakDays > 1000);
    }
}
