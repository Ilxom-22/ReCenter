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

    /// <summary>Why breaks are held back (T12). null = it has just ended.</summary>
    public static string Hold(BusyStatus? busy)
    {
        if (busy is null) return "Smart mode: you seem to be done. Breaks come back within 30 seconds.";
        var why = busy.Reason switch
        {
            BusyReason.Microphone => $"{busy.App ?? "An app"} is using the microphone",
            BusyReason.Camera => $"{busy.App ?? "An app"} is using the camera",
            BusyReason.Recording => $"{busy.App ?? "An app"} is recording or sharing the screen",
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
