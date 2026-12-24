namespace EyeRest.Contracts;

public interface IAppStore
{
    /// <summary>Never throw for missing or damaged files: set damaged ones aside (*.corrupt-timestamp) and return defaults.
    /// Settings that fail Validate() count as damaged.</summary>
    AppSettings LoadSettings();
    void SaveSettings(AppSettings settings);
    EngineState? LoadState();
    void SaveState(EngineState state);
    /// <summary>Oldest first. Unreadable lines are skipped, the rest kept.</summary>
    IReadOnlyList<HistoryEvent> LoadHistory();
    void Append(HistoryEvent e);
    void DeleteHistory();
}

public sealed record TypeCounts(int Full, int Partial, int Skipped)
{
    public int Taken => Full + Partial;
    public int Offered => Full + Partial + Skipped;
    public int? Percent => Adherence.Percent(Taken, Offered);
}

public enum StatsRange { Today, Week, Month1, Months3, Months6, Year, All }

/// <summary>One bar of the chart: a day, week, month or year, both dates included.</summary>
public sealed record RangeBar(DateOnly From, DateOnly To, int Taken, int Offered, TimeSpan ScreenTime)
{
    public int? Percent => Adherence.Percent(Taken, Offered);
}

public sealed record RangeStats(
    StatsRange Range, DateOnly From, DateOnly To,
    TypeCounts Eye, TypeCounts Move, TypeCounts Long,
    TimeSpan AverageDailyScreenTime,     // over the days that have data
    IReadOnlyList<RangeBar> Bars)        // oldest first, never empty
{
    public TypeCounts All => new(Eye.Full + Move.Full + Long.Full, Eye.Partial + Move.Partial + Long.Partial,
        Eye.Skipped + Move.Skipped + Long.Skipped);
}

/// <summary>TakenPercent == null when there is no data for the day.</summary>
public sealed record DayStats(DateOnly Date, TimeSpan ScreenTime, int Taken, int Offered, double? TakenPercent);

public sealed record DashboardStats(
    TimeSpan ScreenTime,
    TypeCounts Eye, TypeCounts Move, TypeCounts Long,
    int Snoozed,
    TimeSpan LongestStretch,             // most active time today between two taken breaks of any type
    TimeSpan? SinceStoodUp,              // active time since the last taken Move/Long; null if none on record
    IReadOnlyList<DayStats> Last7Days,   // oldest first, today last, always 7 entries
    TimeSpan AverageDailyScreenTime,     // over the days among those 7 that have data
    int StreakDays,
    IReadOnlyList<string> Attention)     // PRD 3.2 item 4, at most 3
{
    /// <summary>T14: the percentage taken over the last 7 days when it is too low, otherwise null.</summary>
    public int? LowPercent
    {
        get
        {
            int taken = Last7Days.Sum(d => d.Taken), offered = Last7Days.Sum(d => d.Offered);
            return Adherence.IsLow(taken, offered) ? Adherence.Percent(taken, offered) : null;
        }
    }

    public int Taken => Eye.Taken + Move.Taken + Long.Taken;
    public int Offered => Eye.Offered + Move.Offered + Long.Offered;
    public int Skipped => Eye.Skipped + Move.Skipped + Long.Skipped;
}

public interface IStatsCalculator
{
    /// <summary>Pure. A day is the local date of each event in the given zone.</summary>
    DashboardStats Compute(IReadOnlyList<HistoryEvent> history, AppSettings settings, DateTimeOffset now, TimeZoneInfo zone);
    RangeStats ComputeRange(IReadOnlyList<HistoryEvent> history, StatsRange range, DateTimeOffset now, TimeZoneInfo zone);
}
