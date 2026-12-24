using System.Globalization;
using EyeRest.Contracts;

namespace EyeRest.Ui;

internal static class Format
{
    public static string Countdown(TimeSpan t)
    {
        var s = (long)Math.Ceiling(Math.Max(0, t.TotalSeconds));
        return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60}:{s % 60:00}";
    }

    public static string Duration(TimeSpan t)
    {
        var s = (long)Math.Max(0, t.TotalSeconds);
        if (s < 60) return $"{s} s";
        var h = s / 3600;
        var m = s / 60 % 60;
        if (h == 0) return $"{m} min";
        return m == 0 ? $"{h} h" : $"{h} h {m} min";
    }

    public static string Name(BreakType type) => type switch
    {
        BreakType.Eye => "Eye",
        BreakType.Move => "Move",
        _ => "Long",
    };

    public static string Paused(PauseState pause)
    {
        if (pause.Until is not { } until) return "until resumed";
        var local = until.LocalDateTime;
        if (local.TimeOfDay == TimeSpan.Zero && local.Date == DateTime.Today.AddDays(1)) return "for the rest of today";
        return "until " + local.ToString("t", CultureInfo.CurrentCulture);
    }
}
