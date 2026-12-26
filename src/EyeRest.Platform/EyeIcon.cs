using System.Drawing;
using System.Drawing.Drawing2D;

namespace EyeRest.Platform;

/// <summary>The logo: an eye whose lids turn around the pupil, "back to the centre". Android has the same shapes in ic_eye.xml and ic_launcher_foreground.xml.</summary>
internal static class EyeIcon
{
    public static Bitmap Draw(int size)
    {
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.ScaleTransform(size / 100f, size / 100f);

        using var tile = new GraphicsPath();
        const float corner = 48;
        tile.AddArc(0, 0, corner, corner, 180, 90);
        tile.AddArc(100 - corner, 0, corner, corner, 270, 90);
        tile.AddArc(100 - corner, 100 - corner, corner, corner, 0, 90);
        tile.AddArc(0, 100 - corner, corner, corner, 90, 90);
        tile.CloseFigure();
        using var violet = new LinearGradientBrush(new PointF(-1, -1), new PointF(101, 101), Color.FromArgb(0x9A, 0x6B, 0xFF), Color.FromArgb(0x4B, 0x2B, 0xC9));
        g.FillPath(violet, tile);

        // Tray sizes need a larger, bolder eye to stay readable.
        var small = size <= 24;
        var zoom = small ? 1.12f : 1;
        g.TranslateTransform(50, 50);
        g.ScaleTransform(zoom, zoom);
        g.TranslateTransform(-50, -50);
        using var lid = new Pen(Color.White, small ? 9.5f : 8.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawBezier(lid, 16, 51, 28, 26, 57, 21.5f, 75, 37.5f);
        g.DrawBezier(lid, 84, 49, 72, 74, 43, 78.5f, 25, 62.5f);
        g.FillEllipse(Brushes.White, 38.5f, 38.5f, 23, 23);
        return bitmap;
    }

    /// <summary>The returned icon owns its handle; dispose it.</summary>
    public static Icon Create(int size)
    {
        using var bitmap = Draw(size);
        var handle = bitmap.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally
        {
            Native.DestroyIcon(handle);
        }
    }
}
