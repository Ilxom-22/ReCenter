using EyeRest.Contracts;

namespace EyeRest.Platform;

internal static class OverlayText
{
    public static string Name(BreakType type) => type switch
    {
        BreakType.Eye => "Eye break",
        BreakType.Move => "Move break",
        _ => "Long break",
    };

    public static string Guidance(BreakType type) => type switch
    {
        BreakType.Eye => "Look at something at least 6 metres (20 feet) away",
        BreakType.Move => "Stand up, stretch or walk around",
        _ => "Step away from the computer for a while",
    };

    public static string Countdown(TimeSpan remaining)
    {
        var seconds = (remaining.Ticks + TimeSpan.TicksPerSecond - 1) / TimeSpan.TicksPerSecond;
        if (seconds <= 0) return "0";
        return seconds < 60 ? $"{seconds}" : $"{seconds / 60}:{seconds % 60:00}";
    }

    public static string Skip(bool countsAsPartial) => countsAsPartial ? "Skip (counts as partial)" : "Skip";

    public static double Progress(ActiveBreak current) =>
        current.Length <= TimeSpan.Zero ? 1 : Math.Clamp(current.Elapsed / current.Length, 0, 1);
}
