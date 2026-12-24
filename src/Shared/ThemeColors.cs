using System.Windows;
using System.Windows.Media;
using EyeRest.Contracts;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;

namespace EyeRest.Shared;

/// <summary>Colour themes: the palette with its hues turned. Every colour keeps its brightness as the eye sees it
/// (relative luminance), so all themes have the contrast of the original. Compiled into both the window and the break screen.</summary>
internal static class ThemeColors
{
    // These carry a meaning and stay as they are.
    private static readonly HashSet<string> Fixed = ["Good", "Alarm", "Error", "ErrorBg", "Warn", "WarnBg", "WarnEdge"];

    private static (double Turn, double Saturation) Recipe(ColorTheme theme) => theme switch
    {
        ColorTheme.Ocean => (-45, 1),
        ColorTheme.Forest => (-105, 0.7),
        ColorTheme.Rose => (75, 0.9),
        ColorTheme.Amber => (130, 0.85),
        ColorTheme.Graphite => (0, 0.12),
        _ => (0, 1),
    };

    public static ResourceDictionary Create(ResourceDictionary palette, ColorTheme theme)
    {
        var (turn, saturation) = Recipe(theme);
        var result = new ResourceDictionary();
        foreach (var key in palette.Keys.OfType<string>().Where(k => !Fixed.Contains(k)))
        {
            if (palette[key] is not Brush original) continue;
            var brush = original.Clone();
            if (brush is SolidColorBrush solid) solid.Color = Shift(solid.Color, turn, saturation);
            if (brush is GradientBrush gradient)
                foreach (var stop in gradient.GradientStops) stop.Color = Shift(stop.Color, turn, saturation);
            brush.Freeze();
            result[key] = brush;
        }
        return result;
    }

    internal static double Luminance(Color c)
    {
        static double Linear(byte v) => v / 255.0 is var x && x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
    }

    internal static Color Shift(Color c, double turn, double saturation)
    {
        double max = Math.Max(c.R, Math.Max(c.G, c.B)) / 255.0, min = Math.Min(c.R, Math.Min(c.G, c.B)) / 255.0;
        if (max == min || (turn == 0 && saturation == 1)) return c;
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, range = max - min;
        var hue = 60 * (max == r ? (g - b) / range : max == g ? 2 + (b - r) / range : 4 + (r - g) / range);
        var strength = range / (1 - Math.Abs(max + min - 1)) * saturation;
        hue = ((hue + turn) % 360 + 360) % 360;

        var wanted = Luminance(c);
        double low = 0, high = 1;
        var result = c;
        for (var i = 0; i < 20; i++)
        {
            var lightness = (low + high) / 2;
            result = FromHsl(c.A, hue, strength, lightness);
            if (Luminance(result) < wanted) low = lightness;
            else high = lightness;
        }
        return result;
    }

    private static Color FromHsl(byte alpha, double hue, double saturation, double lightness)
    {
        var a = saturation * Math.Min(lightness, 1 - lightness);
        byte Part(double n)
        {
            var k = (n + hue / 30) % 12;
            return (byte)Math.Round(255 * (lightness - a * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1))));
        }
        return Color.FromArgb(alpha, Part(0), Part(8), Part(4));
    }
}
