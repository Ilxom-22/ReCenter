using EyeRest.Contracts;

namespace EyeRest.Data;

/// <summary>PRD 3.2 item 6: adherence over a chosen range, with bars by day, week, month or year.</summary>
internal static class RangeCalculator
{
    public static RangeStats Compute(IReadOnlyList<HistoryEvent> history, StatsRange range, DateTimeOffset now, TimeZoneInfo zone)
    {
        var today = DateOf(now, zone);
        var first = range switch
        {
            StatsRange.Today => today,
            StatsRange.Week => today.AddDays(-6),
            StatsRange.Month1 => today.AddMonths(-1).AddDays(1),
            StatsRange.Months3 => today.AddMonths(-3).AddDays(1),
            StatsRange.Months6 => today.AddMonths(-6).AddDays(1),
            StatsRange.Year => today.AddYears(-1).AddDays(1),
            _ => history.Count == 0 ? today : Min(today, DateOf(history.Min(e => e.At), zone)),
        };

        var bars = Spans(first, today).Select(s => new Bar(s.From, s.To)).ToList();
        var counts = new int[3, 3];
        var days = new HashSet<DateOnly>();
        long seconds = 0;
        foreach (var e in history)
        {
            var date = DateOf(e.At, zone);
            if (date < first || date > today) continue;
            var bar = bars[Find(bars, date)];
            if (e is ActiveRecord active)
            {
                seconds += Math.Max(0, active.Seconds);
                bar.Seconds += Math.Max(0, active.Seconds);
                days.Add(date);
            }
            else if (e is BreakRecord record)
            {
                counts[(int)record.Type, (int)record.Outcome]++;
                bar.Offered++;
                if (record.Outcome != BreakOutcome.Skipped) bar.Taken++;
            }
        }

        TypeCounts Counts(BreakType type) => new(counts[(int)type, 0], counts[(int)type, 1], counts[(int)type, 2]);
        return new RangeStats(range, first, today, Counts(BreakType.Eye), Counts(BreakType.Move), Counts(BreakType.Long),
            days.Count == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(seconds / days.Count),
            bars.Select(b => new RangeBar(b.From, b.To, b.Taken, b.Offered, TimeSpan.FromSeconds(b.Seconds))).ToList());
    }

    /// <summary>Days up to about a month, then weeks ending today, then calendar months, then years.</summary>
    private static List<(DateOnly From, DateOnly To)> Spans(DateOnly first, DateOnly last)
    {
        var length = last.DayNumber - first.DayNumber + 1;
        var spans = new List<(DateOnly, DateOnly)>();
        for (var to = last; to >= first;)
        {
            var from = length <= 31 ? to
                : length <= 190 ? to.AddDays(-6)
                : length <= 3 * 366 ? new DateOnly(to.Year, to.Month, 1)
                : new DateOnly(to.Year, 1, 1);
            if (from < first) from = first;
            spans.Add((from, to));
            if (from == DateOnly.MinValue) break;
            to = from.AddDays(-1);
        }
        spans.Reverse();
        return spans;
    }

    private static int Find(List<Bar> bars, DateOnly date)
    {
        int low = 0, high = bars.Count - 1;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (bars[middle].To < date) low = middle + 1;
            else high = middle;
        }
        return low;
    }

    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;

    private static DateOnly DateOf(DateTimeOffset at, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);

    private sealed class Bar(DateOnly from, DateOnly to)
    {
        public readonly DateOnly From = from, To = to;
        public int Taken, Offered;
        public long Seconds;
    }
}
