using EyeRest.Contracts;
using EyeRest.Data;

namespace EyeRest.Data.Tests;

public class RangeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 15, 0, 0, TimeSpan.FromHours(5));
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(5), "t", "t");

    private static BreakRecord Break(int daysAgo, BreakType type, bool taken = true) =>
        new(Now.AddDays(-daysAgo), type, taken ? BreakOutcome.Full : BreakOutcome.Skipped, BreakSource.Scheduled, 50, 50);

    private static RangeStats Compute(StatsRange range, params HistoryEvent[] history) =>
        new StatsCalculator().ComputeRange(history, range, Now, Zone);

    [Theory]
    [InlineData(StatsRange.Today, 1, "2026-12-24")]
    [InlineData(StatsRange.Week, 7, "2026-12-18")]
    [InlineData(StatsRange.Month1, 30, "2026-11-25")]
    [InlineData(StatsRange.Months3, 13, "2026-09-25")]
    [InlineData(StatsRange.Months6, 27, "2026-06-25")]
    [InlineData(StatsRange.Year, 13, "2025-12-25")]
    [InlineData(StatsRange.All, 1, "2026-12-24")]
    public void Bars_cover_the_range_without_gaps(StatsRange range, int bars, string first)
    {
        var s = Compute(range);
        Assert.Equal(bars, s.Bars.Count);
        Assert.Equal(DateOnly.Parse(first), s.From);
        Assert.Equal(s.From, s.Bars[0].From);
        Assert.Equal(new DateOnly(2026, 12, 24), s.Bars[^1].To);
        for (var i = 1; i < s.Bars.Count; i++) Assert.Equal(s.Bars[i - 1].To.AddDays(1), s.Bars[i].From);
        Assert.Null(s.All.Percent);
    }

    [Fact]
    public void Each_range_counts_its_own_days_by_type()
    {
        HistoryEvent[] h =
        [
            Break(4000, BreakType.Long), Break(364, BreakType.Long, false), Break(300, BreakType.Move), Break(100, BreakType.Move, false),
            Break(29, BreakType.Eye), Break(6, BreakType.Eye, false), Break(0, BreakType.Eye), new SnoozeRecord(Now, BreakType.Eye),
        ];
        int Offered(StatsRange r) => Compute(r, h).All.Offered;
        Assert.Equal([1, 2, 3, 3, 4, 6, 7], Enum.GetValues<StatsRange>().Select(Offered));
        var year = Compute(StatsRange.Year, h);
        Assert.Equal((67, 50, 0, 50), (year.Eye.Percent, year.Move.Percent, year.Long.Percent, year.All.Percent));
        Assert.Equal(6, year.Bars.Sum(b => b.Offered));
        Assert.Equal(7, Compute(StatsRange.All, h).Bars.Sum(b => b.Offered));
        Assert.InRange(Compute(StatsRange.All, h).Bars.Count, 11, 12); // by year
    }

    [Fact]
    public void Average_screen_time_uses_days_with_data()
    {
        var s = Compute(StatsRange.Month1, new ActiveRecord(Now, 3600), new ActiveRecord(Now.AddDays(-1), 7200), new ActiveRecord(Now.AddDays(-40), 9999));
        Assert.Equal(TimeSpan.FromMinutes(90), s.AverageDailyScreenTime);
    }

    [Theory]
    [InlineData(59, 100, true)]
    [InlineData(60, 100, false)]
    [InlineData(119, 200, false)] // shown as 60%
    [InlineData(0, 4, false)]
    [InlineData(0, 5, true)]
    [InlineData(0, 0, false)]
    public void Low_adherence(int taken, int offered, bool low) => Assert.Equal(low, Adherence.IsLow(taken, offered));

    [Fact]
    public void Three_years_of_history_are_quick()
    {
        var h = Enumerable.Range(0, 60_000).Select(i => (HistoryEvent)new ActiveRecord(Now.AddMinutes(-26 * (60_000 - i)), 60)).ToArray();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Compute(StatsRange.All, h);
        Assert.True(watch.ElapsedMilliseconds < 1000, $"{watch.ElapsedMilliseconds} ms");
    }
}
