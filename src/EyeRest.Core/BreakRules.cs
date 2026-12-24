using EyeRest.Contracts;

namespace EyeRest.Core;

internal static class BreakRules
{
    public static readonly BreakType[] Types = [BreakType.Eye, BreakType.Move, BreakType.Long];

    /// <summary>T7: what an absence of this length is worth, or null for nothing.</summary>
    public static (BreakType Type, BreakOutcome Outcome)? Classify(TimeSpan away, AppSettings settings)
    {
        foreach (var type in Types.Reverse())
        {
            var s = settings.For(type);
            if (s.Enabled && away >= TimeSpan.FromSeconds(s.LengthSeconds)) return (type, BreakOutcome.Full);
        }
        if (settings.Eye.Enabled && away * 2 >= TimeSpan.FromSeconds(settings.Eye.LengthSeconds))
            return (BreakType.Eye, BreakOutcome.Partial);
        return null;
    }
}
