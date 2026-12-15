using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Wisper.Infrastructure;

/// <summary>
/// The Wisper mark (three mint waves on the dark ground), drawn in code so the repo needs no image files.
/// </summary>
public sealed class WisperIcon : IDisposable
{
    private readonly IntPtr _handle;

    public WisperIcon(int size = 32)
    {
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(System.Drawing.Color.Transparent);
            float s = size / 26f;
            using (var back = new SolidBrush(System.Drawing.Color.FromArgb(0x12, 0x13, 0x17)))
            using (var path = Rounded(new RectangleF(0, 0, size, size), size * 0.22f))
                g.FillPath(back, path);

            var alphas = new[] { 255, 160, 80 };
            for (int i = 0; i < 3; i++)
            {
                float y = 7 + i * 6;
                using var pen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(alphas[i], 0x8F, 0xE3, 0xC8), 2.4f * s)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                };
                g.DrawBezier(pen, 4 * s, y * s, 7 * s, (y - 3) * s, 10 * s, (y - 3) * s, 13 * s, y * s);
                g.DrawBezier(pen, 13 * s, y * s, 16 * s, (y + 3) * s, 19 * s, (y + 3) * s, 22 * s, y * s);
            }
        }
        _handle = bmp.GetHicon();
        Icon = System.Drawing.Icon.FromHandle(_handle);
        Image = Imaging.CreateBitmapSourceFromHIcon(_handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        Image.Freeze();
    }

    /// <summary>For the tray.</summary>
    public Icon Icon { get; }

    /// <summary>For the window title bar and taskbar.</summary>
    public ImageSource Image { get; }

    public void Dispose()
    {
        Icon.Dispose();
        DestroyIcon(_handle);
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);
}
