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
