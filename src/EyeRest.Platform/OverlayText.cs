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

    public static string Skip(bool countsAsPartial, bool hold) =>
        (hold ? "Hold to skip" : "Skip") + (countsAsPartial ? " (counts as partial)" : "");

    public static string LowWarning(int percent) =>
        $"You took only {percent}% of your breaks in the last 7 days. Your eyes and back need this one.";

    public static double Progress(ActiveBreak current) =>
        current.Length <= TimeSpan.Zero ? 1 : Math.Clamp(current.Elapsed / current.Length, 0, 1);
}
