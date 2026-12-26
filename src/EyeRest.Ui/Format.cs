using System.Globalization;
using EyeRest.Contracts;

namespace EyeRest.Ui;

internal static class Format
{
    public static string Name(BreakType type) => type switch
    {
        BreakType.Eye => "Eye",
        BreakType.Move => "Move",
        _ => "Long",
    };

    public static string Name(StatsRange range) => range switch
    {
        StatsRange.Today => "Today",
        StatsRange.Week => "7 days",
        StatsRange.Month1 => "1 month",
        StatsRange.Months3 => "3 months",
        StatsRange.Months6 => "6 months",
        StatsRange.Year => "1 year",
        _ => "All time",
    };

    public static string Name(BreakShortcut shortcut) => shortcut switch
    {
        BreakShortcut.CtrlAltR => "Ctrl+Alt+R",
        BreakShortcut.CtrlAltE => "Ctrl+Alt+E",
        BreakShortcut.CtrlShiftF9 => "Ctrl+Shift+F9",
        _ => "Off",
    };

    public static string Dates(DateOnly from, DateOnly to)
    {
        static string Day(DateOnly d, string format) => d.ToString(format, System.Globalization.CultureInfo.InvariantCulture);
        return from == to ? Day(from, "ddd d MMM yyyy") : $"{Day(from, from.Year == to.Year ? "d MMM" : "d MMM yyyy")} to {Day(to, "d MMM yyyy")}";
    }

    /// <summary>Under a bar: the day, or where its week, month or year begins.</summary>
    public static string BarLabel(RangeBar bar, IReadOnlyList<RangeBar> all)
    {
        var last = all[^1];
        var span = last.To.DayNumber - all[0].From.DayNumber + 1;
        var format = span <= 7 ? "ddd" : span <= 190 ? "d MMM" : span <= 3 * 366 ? "MMM" : "yyyy";
        return span <= 7 && bar == last ? "Today" : bar.From.ToString(format, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Why breaks are held back (T12). null = it has just ended.</summary>
    public static string Hold(BusyStatus? busy)
    {
        if (busy is null) return "Smart mode: you seem to be done. Breaks come back within 30 seconds.";
        var why = busy.Reason switch
        {
            BusyReason.Meeting => $"you are in a {busy.App} meeting",
            BusyReason.Microphone => $"{busy.App ?? "An app"} is using the microphone",
            BusyReason.Camera => $"{busy.App ?? "An app"} is using the camera",
            BusyReason.Recording => $"{busy.App ?? "An app"} is recording or sharing the screen",
            BusyReason.ChosenApp => $"you are using {busy.App}",
            _ => "an app is full screen",
        };
        return $"Smart mode: {why}. Time still counts, and breaks wait until you are done.";
    }

    public static string Guidance(BreakType type) => type switch
    {
        BreakType.Eye => "Look at something 20 ft (6 m) away.",
        BreakType.Move => "Stand, stretch or walk.",
        _ => "Leave the computer.",
    };

    public static string Paused(PauseState pause)
    {
        if (pause.Until is not { } until) return "until resumed";
        var local = until.LocalDateTime;
        if (local.TimeOfDay == TimeSpan.Zero && local.Date == DateTime.Today.AddDays(1)) return "for the rest of today";
        return "until " + local.ToString("t", CultureInfo.CurrentCulture);
    }
}
