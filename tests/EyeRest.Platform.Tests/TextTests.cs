using EyeRest.Contracts;
using EyeRest.Platform;

namespace EyeRest.Platform.Tests;

public class TextTests
{
    [Theory]
    [InlineData(50, "50")]
    [InlineData(49.01, "50")]
    [InlineData(0.001, "1")]
    [InlineData(0, "0")]
    [InlineData(59, "59")]
    [InlineData(59.5, "1:00")]
    [InlineData(300, "5:00")]
    [InlineData(3600, "60:00")]
    public void Countdown_rounds_up(double seconds, string expected) =>
        Assert.Equal(expected, OverlayText.Countdown(TimeSpan.FromSeconds(seconds)));

    private static EngineSnapshot Snapshot(PauseState? pause = null, TimeSpan? nextIn = null) => new(
        Enum.GetValues<BreakType>().Select(t => new TypeStatus(t, true, pause, null)).ToList(),
        nextIn is null ? null : BreakType.Eye, nextIn, null, null, null);

    [Fact]
    public void Tooltip_shows_next_break() =>
        Assert.Equal("Eye break in 12 min", TrayText.Tooltip(Snapshot(nextIn: TimeSpan.FromSeconds(11 * 60 + 1))));

    [Fact]
    public void Tooltip_shows_pause_and_snooze()
    {
        Assert.Equal("Breaks paused until you resume", TrayText.Tooltip(Snapshot(new PauseState(null))));
        var snoozed = Snapshot() with { SnoozedType = BreakType.Move, SnoozeRemaining = TimeSpan.FromMinutes(5) };
        Assert.Equal("Move break snoozed, returns in 5 min", TrayText.Tooltip(snoozed));
    }
}
