using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using EyeRest.Contracts;
using EyeRest.Shared;

namespace EyeRest.Ui;

/// <summary>The look is always dark (Palette.xaml), in the chosen colour theme. Only Windows high contrast replaces the colours.</summary>
internal static class Theme
{
    public static void Apply(Window window, bool highContrast, ColorTheme theme)
    {
        // The window's own dictionaries: palette, styles, and possibly a theme laid over the palette.
        var dictionaries = window.Resources.MergedDictionaries;
        while (dictionaries.Count > 2) dictionaries.RemoveAt(2);
        if (theme != ColorTheme.Violet) dictionaries.Add(ThemeColors.Create(dictionaries[0], theme));

        var background = SystemColors.WindowColor;
        var text = SystemColors.WindowTextColor;
        var highlight = SystemColors.HighlightColor;

        Set(background, "Bg", "PageBase", "HeroCard", "SideCard", "WideCard", "TileBg", "IconTile", "Surface", "Secondary", "NavBar", "Track", "WarnBg", "ErrorBg");
        Set(text, "CardEdge", "TileEdge", "Line", "Text", "Muted", "AccentText", "Good", "Alarm", "Error", "Edge", "SecondaryEdge", "Warn", "WarnEdge");
        Set(highlight, "AccentFill", "Accent", "NavActive", "Bar");
        Set(SystemColors.HighlightTextColor, "OnAccent", "NavActiveText");
        Set(Colors.Transparent, "GlowViolet", "GlowTeal");

        var handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero)
        {
            var dark = 1;
            _ = DwmSetWindowAttribute(handle, 20 /* immersive dark title bar */, ref dark, sizeof(int));
        }

        // Entries set on the window win over its merged palette; removing them brings the palette back.
        void Set(Color color, params string[] keys)
        {
            SolidColorBrush? brush = null;
            if (highContrast)
            {
                brush = new SolidColorBrush(color);
                brush.Freeze();
            }
            foreach (var key in keys)
                if (brush is null) window.Resources.Remove(key);
                else window.Resources[key] = brush;
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
