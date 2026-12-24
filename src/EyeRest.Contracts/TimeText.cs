namespace EyeRest.Contracts;

/// <summary>
/// How time values are shown (PRD section 3): one hour or more is "h:mm h" with the seconds cut off.
/// Never depends on the culture. Times of day are not handled here.
/// </summary>
public static class TimeText
{
    private const long Hour = 3600;

    /// <summary>Time left, rounded up to the next second; "m:ss" under an hour.</summary>
    public static string Countdown(TimeSpan left)
    {
        var s = SecondsLeft(left);
        return s >= Hour ? Hours(s) : FormattableString.Invariant($"{s / 60}:{s % 60:00}");
    }

    /// <summary>As Countdown, but plain seconds under a minute (break screen).</summary>
    public static string BreakCountdown(TimeSpan left)
    {
        var s = SecondsLeft(left);
        return s < 60 ? FormattableString.Invariant($"{s}") : Countdown(left);
    }

    /// <summary>"45 s", "42 min" or "2:11 h".</summary>
    public static string Duration(TimeSpan time)
    {
        var s = Whole(time);
        if (s < 60) return FormattableString.Invariant($"{s} s");
        return s < Hour ? FormattableString.Invariant($"{s / 60} min") : Hours(s);
    }

    /// <summary>"2:11", without a unit, for boxes that have their own unit label.</summary>
    public static string HoursMinutes(TimeSpan time)
    {
        var s = Whole(time);
        return FormattableString.Invariant($"{s / Hour}:{s / 60 % 60:00}");
    }

    public static string Range(TimeSpan from, TimeSpan to) => $"{Duration(from)} to {Duration(to)}";

    /// <summary>For screen readers, to the minute: "2 hours 11 minutes".</summary>
    public static string Words(TimeSpan time)
    {
        var s = Whole(time);
        long hours = s / Hour, minutes = s / 60 % 60;
        if (hours == 0) return Count(minutes, "minute");
        return minutes == 0 ? Count(hours, "hour") : $"{Count(hours, "hour")} {Count(minutes, "minute")}";
    }

    private static string Count(long n, string unit) => FormattableString.Invariant($"{n} {unit}{(n == 1 ? "" : "s")}");

    private static string Hours(long seconds) => HoursMinutes(TimeSpan.FromSeconds(seconds)) + " h";

    private static long Whole(TimeSpan time) => Math.Max(0, time.Ticks / TimeSpan.TicksPerSecond);

    private static long SecondsLeft(TimeSpan left) =>
        Whole(left) + (left.Ticks > 0 && left.Ticks % TimeSpan.TicksPerSecond != 0 ? 1 : 0);
}
