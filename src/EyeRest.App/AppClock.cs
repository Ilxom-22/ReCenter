using System.Diagnostics;

namespace EyeRest.App;

/// <summary>Wall time; runs faster under --speed so that timestamps match accelerated durations.</summary>
public sealed class AppClock(double speed)
{
    private readonly DateTimeOffset _start = DateTimeOffset.Now;
    private readonly long _startTicks = Stopwatch.GetTimestamp();

    public DateTimeOffset Now => speed == 1
        ? DateTimeOffset.Now
        : (_start + Stopwatch.GetElapsedTime(_startTicks) * speed).ToLocalTime();
}
