using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace PotPlayerOptimizer.UI;

internal static class AppIconFactory
{
    public static Icon CreateAppIcon()
    {
        const int size = 32;
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var bg = new SolidBrush(Color.FromArgb(255, 138, 0));
            g.FillEllipse(bg, 0, 0, size - 1, size - 1);
            using var fg = new SolidBrush(Color.White);
            var pts = new[]
            {
                new PointF(12, 8),
                new PointF(24, 16),
                new PointF(12, 24)
            };
            g.FillPolygon(fg, pts);
        }

        IntPtr h = bmp.GetHicon();
        try
        {
            using var tmp = Icon.FromHandle(h);
            return (Icon)tmp.Clone();
        }
        finally
        {
            DestroyIcon(h);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
