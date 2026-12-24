using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using EyeRest.Contracts;
using EyeRest.Platform;

namespace UiDemo;

/// <summary>Draws the break screen's content into a bitmap. The window is never shown.</summary>
internal static class BreakShot
{
    public static int Save(BreakType type, double elapsed, bool primary, string sizeText, string path, BreakLook look)
    {
        var size = sizeText.Split('x').Select(int.Parse).ToArray();
        var window = new OverlayWindow(primary, look, () => false, () => { }, () => { });
        var length = TimeSpan.FromSeconds(type switch { BreakType.Eye => 50, BreakType.Move => 300, _ => 900 });
        window.Render(new ActiveBreak(type, BreakSource.Scheduled, length * elapsed, length));

        var content = (UIElement)window.Content;
        window.Content = null;
        var host = new Border { Child = content, Background = window.Background, Resources = window.Resources };
        TextElement.SetForeground(host, window.Foreground);
        TextElement.SetFontFamily(host, window.FontFamily);
        host.Measure(new Size(size[0], size[1]));
        host.Arrange(new Rect(0, 0, size[0], size[1]));
        host.UpdateLayout();
        Program.Pump();

        var bitmap = new RenderTargetBitmap(size[0], size[1], 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(host);
        Program.Write(bitmap, path);
        window.ForceClose();
        return 0;
    }
}
