using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace EyeRest.Ui;

internal static class Theme
{
    public static bool SystemIsDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is 0;
    }

    public static void Apply(Window window, bool dark)
    {
        var r = window.Resources;
        if (SystemParameters.HighContrast)
        {
            Set("Bg", SystemColors.WindowColor);
            Set("Surface", SystemColors.ControlColor);
            Set("Hover", SystemColors.ControlColor);
            Set("Text", SystemColors.WindowTextColor);
            Set("Muted", SystemColors.WindowTextColor);
            Set("Line", SystemColors.WindowTextColor);
            Set("Edge", SystemColors.WindowTextColor);
            Set("Accent", SystemColors.HighlightColor);
            Set("AccentFill", SystemColors.HighlightColor);
            Set("OnAccent", SystemColors.HighlightTextColor);
            Set("Error", SystemColors.WindowTextColor);
        }
        else
        {
            Set("Bg", Pick("#FCFCFB", "#1B1C1D"));
            Set("Surface", Pick("#FFFFFF", "#26282A"));
            Set("Hover", Pick("#EEF4F3", "#303436"));
            Set("Text", Pick("#1B1D1E", "#F1F2F2"));
            Set("Muted", Pick("#5A6065", "#ABB0B5"));
            Set("Line", Pick("#E3E5E4", "#35383A"));
            Set("Edge", Pick("#878D92", "#70767B"));
            Set("Accent", Pick("#2F8F83", "#4FB3A5"));
            // Darker on light so that small white text on it reaches 4.5:1.
            Set("AccentFill", Pick("#26766C", "#4FB3A5"));
            Set("OnAccent", Pick("#FFFFFF", "#0C1C1A"));
            Set("Error", Pick("#B3261E", "#FFB4AB"));
        }

        var handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero)
        {
            var value = dark ? 1 : 0;
            _ = DwmSetWindowAttribute(handle, 20 /* immersive dark title bar */, ref value, sizeof(int));
        }

        Color Pick(string light, string darkColor) => (Color)ColorConverter.ConvertFromString(dark ? darkColor : light);

        void Set(string key, Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            r[key] = brush;
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
