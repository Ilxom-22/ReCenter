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
    public int Taken => Eye.Taken + Move.Taken + Long.Taken;
    public int Offered => Eye.Offered + Move.Offered + Long.Offered;
    public int Skipped => Eye.Skipped + Move.Skipped + Long.Skipped;
}

public interface IStatsCalculator
{
    /// <summary>Pure. A day is the local date of each event in the given zone.</summary>
    DashboardStats Compute(IReadOnlyList<HistoryEvent> history, AppSettings settings, DateTimeOffset now, TimeZoneInfo zone);
}
