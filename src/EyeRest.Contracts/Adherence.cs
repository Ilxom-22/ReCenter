namespace EyeRest.Contracts;

/// <summary>PRD T14: when too few breaks are taken, the app warns and Skip has to be held.</summary>
public static class Adherence
{
    public const int GoalPercent = 60;
    /// <summary>Fewer offered breaks than this say nothing yet.</summary>
    public const int MinimumOffered = 5;

    public static bool IsLow(int taken, int offered) =>
        offered >= MinimumOffered && Percent(taken, offered) < GoalPercent;

    /// <summary>Whole percent as shown, so that what is shown and what is judged always agree.</summary>
    public static int? Percent(int taken, int offered) =>
        offered == 0 ? null : (int)Math.Round(100.0 * taken / offered, MidpointRounding.AwayFromZero);
}
