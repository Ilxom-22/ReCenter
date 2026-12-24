using System.Drawing;
using System.Drawing.Drawing2D;

namespace EyeRest.Platform;

/// <summary>An eye drawn in code: teal body with a dark rim and a white iris, so it reads on any taskbar.</summary>
internal static class EyeIcon
{
    public static Bitmap Draw(int size)
    {
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(size / 16f, size / 16f);

        using var shape = new GraphicsPath();
        shape.AddBezier(0.5f, 8, 4, 1.5f, 12, 1.5f, 15.5f, 8);
        shape.AddBezier(15.5f, 8, 12, 14.5f, 4, 14.5f, 0.5f, 8);
        shape.CloseFigure();

        using var body = new SolidBrush(Color.FromArgb(0x4F, 0xB3, 0xA5));
        using var rim = new Pen(Color.FromArgb(0x17, 0x45, 0x40), 1f);
        using var pupil = new SolidBrush(Color.FromArgb(0x10, 0x16, 0x18));
        g.FillPath(body, shape);
        g.DrawPath(rim, shape);
        g.FillEllipse(Brushes.White, 4.5f, 4.5f, 7, 7);
        g.FillEllipse(pupil, 6, 6, 4, 4);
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
