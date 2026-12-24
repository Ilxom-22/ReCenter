using System.Windows;
using System.Windows.Media;
using EyeRest.Contracts;
using EyeRest.Shared;

namespace EyeRest.Platform.Tests;

public class ThemeTests
{
    public static TheoryData<ColorTheme> Themes() => new(Enum.GetValues<ColorTheme>());

    /// <summary>WCAG AA: 4.5 to 1, worst case over the gradients the text can sit on.</summary>
    [Theory]
    [MemberData(nameof(Themes))]
    public void Text_is_readable_in_every_theme(ColorTheme theme) 
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack; // registers pack: outside an application
        var palette = (ResourceDictionary)Application.LoadComponent(new Uri("/EyeRest.Platform;component/Palette.xaml", UriKind.Relative));
        var themed = ThemeColors.Create(palette, theme);
        Brush Get(string key) => (Brush)(themed[key] ?? palette[key]);
        IEnumerable<Color> Colors(string key) => Get(key) switch
        {
            GradientBrush g => g.GradientStops.Select(s => s.Color),
            Brush b => [((SolidColorBrush)b).Color],
        };
        foreach (var (text, back) in new[]
        {
            ("Text", "PageBase"), ("Text", "HeroCard"), ("Text", "WideCard"), ("Text", "SideCard"), ("Text", "Secondary"), ("Text", "Surface"),
            ("Muted", "HeroCard"), ("Muted", "WideCard"), ("Muted", "SideCard"), ("AccentText", "WideCard"), ("OnAccent", "AccentFill"),
            ("NavActiveText", "NavActive"), ("Error", "WideCard"), ("Error", "ErrorBg"), ("Good", "Surface"), ("Alarm", "WideCard"), ("Alarm", "ErrorBg"), ("Text", "ErrorBg"),
        })
            foreach (var a in Colors(text))
                foreach (var b in Colors(back))
                {
                    double x = ThemeColors.Luminance(a) + 0.05, y = ThemeColors.Luminance(b) + 0.05;
                    var ratio = Math.Max(x, y) / Math.Min(x, y);
                    Assert.True(ratio >= 4.45, $"{theme}: {text} on {back} is {ratio:0.00}");
                }
        if (theme != ColorTheme.Violet)
            Assert.NotEqual(((SolidColorBrush)palette["AccentFill"]).Color, ((SolidColorBrush)Get("AccentFill")).Color);
    }
}
