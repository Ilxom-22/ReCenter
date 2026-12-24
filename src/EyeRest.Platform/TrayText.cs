using System.Globalization;
using EyeRest.Contracts;

namespace EyeRest.Platform;

internal static class TrayText
{
    public const int MaxLength = 127;

    public static string Tooltip(EngineSnapshot s)
    {
        var text = Describe(s);
        return text.Length <= MaxLength ? text : text[..MaxLength];
    }

    private static string Describe(EngineSnapshot s)
    {
        if (s.Current is { } current) return $"{OverlayText.Name(current.Type)} in progress";
        if (s.Held && (s.SnoozeRemaining ?? s.NextIn) is { } due)
            return due > TimeSpan.Zero ? $"Smart mode: breaks on hold, next one due {In(due)}" : "Smart mode: a break is waiting";
        if (s.Typing) return "A break starts when you stop typing";
        if (s.SnoozedType is { } snoozed)
            return $"{OverlayText.Name(snoozed)} snoozed, returns {In(s.SnoozeRemaining ?? TimeSpan.Zero)}";

        var enabled = s.Types.Where(t => t.Enabled).ToList();
        if (enabled.Count == 0) return "All breaks are off";
        var paused = enabled.Where(t => t.Pause is not null).ToList();
        if (paused.Count == enabled.Count)
        {
            if (paused.Any(t => t.Pause!.Until is null)) return "Breaks paused until you resume";
            var until = paused.Min(t => t.Pause!.Until!.Value).ToLocalTime();
            return until.TimeOfDay == TimeSpan.Zero
                ? "Breaks paused for the rest of today"
                : $"Breaks paused until {until.ToString("t", CultureInfo.CurrentCulture)}";
        }
        if (s.NextType is not { } next || s.NextIn is not { } wait) return "No break scheduled";
        var some = paused.Count > 0 ? " (some paused)" : "";
        return $"{OverlayText.Name(next)} {In(wait)}{some}";
    }

    // Minutes round up under an hour; from an hour on, the seconds are cut off (PRD section 3).
    private static string In(TimeSpan wait)
    {
        if (wait < TimeSpan.FromMinutes(1)) return "in less than 1 min";
        var shown = wait < TimeSpan.FromHours(1) ? TimeSpan.FromMinutes(Math.Ceiling(wait.TotalMinutes)) : wait;
        return $"in {TimeText.Duration(shown)}";
    }
}
