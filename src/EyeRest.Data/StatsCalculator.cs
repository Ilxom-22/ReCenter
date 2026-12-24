using EyeRest.Contracts;

namespace EyeRest.Data;

/// <summary>PRD 3.2 items 4-6, computed in one pass over the history.</summary>
public sealed class StatsCalculator : IStatsCalculator
{
    private const int StreakPercent = 70;
    private static readonly TimeSpan RecentSnoozes = TimeSpan.FromHours(2);

    public RangeStats ComputeRange(IReadOnlyList<HistoryEvent> history, StatsRange range, DateTimeOffset now, TimeZoneInfo zone) =>
        RangeCalculator.Compute(history, range, now, zone);

    public DashboardStats Compute(IReadOnlyList<HistoryEvent> history, AppSettings settings, DateTimeOffset now, TimeZoneInfo zone)
    {
        var today = DateOf(now, zone);
        var recentSnoozes = now - RecentSnoozes;
        var days = new Dictionary<DateOnly, Day>();
        var date = default(DateOnly);
        var day = new Day();
        long from = 0, to = 0; // UTC ticks known to fall on date

        var counts = new int[3, 3]; // today: [type, outcome]
        int snoozed = 0, snoozedRecently = 0;
        long stretch = 0, longest = 0, sinceStood = 0;
        var hasStood = false;
        var standing = TimeSpan.FromSeconds(settings.Move.LengthSeconds);
        DateTimeOffset? lastEnd = null;

        foreach (var e in InOrder(history))
        {
            var ticks = e.At.UtcTicks;
            if (ticks < from || ticks >= to)
            {
                date = DateOf(e.At, zone);
                (from, to) = TicksOf(date, zone);
                if (!days.TryGetValue(date, out var known)) days[date] = known = new Day();
                day = known;
            }
            var isToday = date == today;

            // Nothing recorded for a move break's length: the app or computer was off, so nobody sat there (T8).
            if (e is not SnoozeRecord && lastEnd is { } end && StartOf(e) - end >= standing)
            {
                sinceStood = 0;
                stretch = 0;
            }
            lastEnd = e.At;

            switch (e)
            {
                case ActiveRecord active:
                    var seconds = Math.Max(0, active.Seconds);
                    day.ActiveSeconds += seconds;
                    sinceStood += seconds;
                    if (isToday) longest = Math.Max(longest, stretch += seconds);
                    break;

                case BreakRecord record:
                    var taken = record.Outcome != BreakOutcome.Skipped;
                    day.Offered++;
                    if (taken) day.Taken++;
                    if (taken && record.Type != BreakType.Eye)
                    {
                        hasStood = true;
                        sinceStood = 0;
                    }
                    if (isToday)
                    {
                        counts[(int)record.Type, (int)record.Outcome]++;
                        if (taken) stretch = 0;
                    }
                    break;

                case SnoozeRecord:
                    if (isToday) snoozed++;
                    if (e.At >= recentSnoozes && e.At <= now) snoozedRecently++;
                    break;
            }
        }

        var week = new DayStats[7];
        for (var i = 0; i < week.Length; i++)
        {
            var d = today.AddDays(i - 6);
            var found = days.GetValueOrDefault(d) ?? new Day();
            week[i] = new DayStats(d, TimeSpan.FromSeconds(found.ActiveSeconds), found.Taken, found.Offered,
                found.Offered == 0 ? null : 100.0 * found.Taken / found.Offered);
        }

        var screenDays = week.Where(d => d.ScreenTime > TimeSpan.Zero).ToList();
        var average = screenDays.Count == 0
            ? TimeSpan.Zero
            : TimeSpan.FromTicks((long)screenDays.Average(d => d.ScreenTime.Ticks));

        var screenTime = week[^1].ScreenTime;
        var longestStretch = TimeSpan.FromSeconds(longest);
        TimeSpan? sinceStoodUp = hasStood ? TimeSpan.FromSeconds(sinceStood) : null;

        TypeCounts Counts(BreakType type) => new(
            counts[(int)type, (int)BreakOutcome.Full],
            counts[(int)type, (int)BreakOutcome.Partial],
            counts[(int)type, (int)BreakOutcome.Skipped]);

        TypeCounts eye = Counts(BreakType.Eye), move = Counts(BreakType.Move), big = Counts(BreakType.Long);

        return new DashboardStats(
            screenTime, eye, move, big, snoozed, longestStretch, sinceStoodUp, week, average,
            Streak(days, today),
            Attention(settings, sinceStoodUp ?? screenTime, longestStretch,
                eye.Taken + move.Taken + big.Taken, eye.Offered + move.Offered + big.Offered, snoozedRecently));
    }

    private static DateTimeOffset StartOf(HistoryEvent e) => e.At - TimeSpan.FromSeconds(e switch
    {
        ActiveRecord a => a.Seconds,
        BreakRecord b => b.ElapsedSeconds,
        _ => 0,
    });

    private static DateOnly DateOf(DateTimeOffset at, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);

    /// <summary>Converting every event is slow, so find the day's limits once. Empty when a clock change
    /// makes midnight missing or repeated; those events are then converted one by one.</summary>
    private static (long From, long To) TicksOf(DateOnly date, TimeZoneInfo zone)
    {
        var start = date.ToDateTime(TimeOnly.MinValue);
        var end = start.AddDays(1);
        if (zone.IsInvalidTime(start) || zone.IsAmbiguousTime(start) || zone.IsInvalidTime(end) || zone.IsAmbiguousTime(end))
            return (0, 0);
        return ((start - zone.GetUtcOffset(start)).Ticks, (end - zone.GetUtcOffset(end)).Ticks);
    }

    /// <summary>Returns the list itself when already ordered; otherwise a stably sorted copy.</summary>
    private static IReadOnlyList<HistoryEvent> InOrder(IReadOnlyList<HistoryEvent> history)
    {
        for (var i = 1; i < history.Count; i++)
        {
            if (history[i].At < history[i - 1].At) return history.OrderBy(e => e.At).ToList();
        }
        return history;
    }

    private static int Streak(Dictionary<DateOnly, Day> days, DateOnly today)
    {
        var streak = 0;
        foreach (var (date, day) in days.Where(p => p.Key <= today && p.Value.Offered > 0).OrderByDescending(p => p.Key))
        {
            if ((long)day.Taken * 100 >= (long)day.Offered * StreakPercent) streak++;
            else if (date != today) break;
        }
        return streak;
    }

    private static List<string> Attention(AppSettings settings, TimeSpan sinceStood, TimeSpan longestStretch,
        int taken, int offered, int snoozedRecently)
    {
        var messages = new List<string>();
        if (settings.Move.Enabled && sinceStood.TotalSeconds > settings.Move.IntervalSeconds)
            messages.Add($"You haven't stood up for {TimeText.Duration(sinceStood)} of screen time.");
        if (settings.Eye.Enabled && longestStretch.TotalSeconds > 2.0 * settings.Eye.IntervalSeconds)
            messages.Add($"Your longest stretch without a break today was {TimeText.Duration(longestStretch)} of screen time.");
        if (offered >= 4 && taken * 2 < offered)
            messages.Add($"You have taken {taken} of {offered} breaks offered today.");
        if (snoozedRecently >= 3)
            messages.Add($"You snoozed {snoozedRecently} times in the last {TimeText.Duration(RecentSnoozes)}.");
        if (messages.Count > 3) messages.RemoveRange(3, messages.Count - 3);
        return messages;
    }

    private sealed class Day
    {
        public long ActiveSeconds;
        public int Taken;
        public int Offered;
    }
}
