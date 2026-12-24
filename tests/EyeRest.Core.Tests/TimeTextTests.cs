using System.Globalization;
using EyeRest.Contracts;

namespace EyeRest.Core.Tests;

public class TimeTextTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    [Theory]
    [InlineData(-5, "0:00")]
    [InlineData(0, "0:00")]
    [InlineData(59, "0:59")]
    [InlineData(60, "1:00")]
    [InlineData(3599, "59:59")]
    [InlineData(3599.5, "1:00 h")]
    [InlineData(3600, "1:00 h")]
    [InlineData(7199, "1:59 h")]
    [InlineData(7919, "2:11 h")]
    [InlineData(36300, "10:05 h")]
    [InlineData(90000, "25:00 h")]
    public void Countdown(double seconds, string expected) => Assert.Equal(expected, TimeText.Countdown(S(seconds)));

    [Theory]
    [InlineData(0, "0")]
    [InlineData(59, "59")]
    [InlineData(59.5, "1:00")]
    [InlineData(3599, "59:59")]
    [InlineData(3600, "1:00 h")]
    public void BreakCountdown(double seconds, string expected) =>
        Assert.Equal(expected, TimeText.BreakCountdown(S(seconds)));

    [Theory]
    [InlineData(-5, "0 s")]
    [InlineData(59, "59 s")]
    [InlineData(59.9, "59 s")]
    [InlineData(60, "1 min")]
    [InlineData(3599, "59 min")]
    [InlineData(3600, "1:00 h")]
    [InlineData(5400, "1:30 h")]
    [InlineData(7199, "1:59 h")]
    [InlineData(86400, "24:00 h")]
    [InlineData(363000, "100:50 h")]
    public void Duration(double seconds, string expected) => Assert.Equal(expected, TimeText.Duration(S(seconds)));

    [Theory]
    [InlineData(60, "1 minute")]
    [InlineData(3600, "1 hour")]
    [InlineData(3660, "1 hour 1 minute")]
    [InlineData(7919, "2 hours 11 minutes")]
    public void Words(double seconds, string expected) => Assert.Equal(expected, TimeText.Words(S(seconds)));

    [Fact]
    public void Does_not_follow_the_culture()
    {
        var before = CultureInfo.CurrentCulture;
        var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        odd.DateTimeFormat.TimeSeparator = ".";
        odd.NumberFormat.NegativeSign = "~";
        try
        {
            CultureInfo.CurrentCulture = odd;
            Assert.Equal("2:11 h", TimeText.Duration(S(7860)));
            Assert.Equal("30 min to 8:00 h", TimeText.Range(S(1800), S(28800)));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
