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
    [InlineData(3600, "1:00 h")]
    public void Countdown_rounds_up(double seconds, string expected) =>
        Assert.Equal(expected, TimeText.BreakCountdown(TimeSpan.FromSeconds(seconds)));

    private static EngineSnapshot Snapshot(PauseState? pause = null, TimeSpan? nextIn = null) => new(
        Enum.GetValues<BreakType>().Select(t => new TypeStatus(t, true, pause, null)).ToList(),
        nextIn is null ? null : BreakType.Eye, nextIn, null, null, null);

    [Fact]
    public void Tooltip_shows_next_break() =>
        Assert.Equal("Eye break in 12 min", TrayText.Tooltip(Snapshot(nextIn: TimeSpan.FromSeconds(11 * 60 + 1))));

    [Theory]
    [InlineData(59 * 60, "Eye break in 59 min")]
    [InlineData(59 * 60 + 1, "Eye break in 1:00 h")]
    [InlineData(2 * 3600 + 11 * 60 + 59, "Eye break in 2:11 h")]
    public void Tooltip_shows_hours_from_one_hour(int seconds, string expected) =>
        Assert.Equal(expected, TrayText.Tooltip(Snapshot(nextIn: TimeSpan.FromSeconds(seconds))));

    [Fact]
    public void Tooltip_shows_pause_and_snooze()
    {
        Assert.Equal("Breaks paused until you resume", TrayText.Tooltip(Snapshot(new PauseState(null))));
        var snoozed = Snapshot() with { SnoozedType = BreakType.Move, SnoozeRemaining = TimeSpan.FromMinutes(5) };
        Assert.Equal("Move break snoozed, returns in 5 min", TrayText.Tooltip(snoozed));
    }
}
