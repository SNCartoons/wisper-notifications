using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.UI.Notifications;
using Wisper.Infrastructure;

namespace Wisper.Capture;

/// <summary>Reads an app's icon from a notification and picks its main colour.</summary>
public static class IconColour
{
    public static async Task<Color?> FromAsync(UserNotification item)
    {
        try
        {
            var logo = item.AppInfo?.DisplayInfo?.GetLogo(new Windows.Foundation.Size(64, 64));
            if (logo is null) return null;
            using var winStream = await logo.OpenReadAsync();
            using var stream = winStream.AsStreamForRead();
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            copy.Position = 0;
            return Pick(copy);
        }
        catch (Exception ex)
        {
            Log.Error("read app icon", ex);
            return null;
        }
    }

    /// <summary>
    /// The most common colourful hue in the icon, weighted by how colourful each pixel is.
    /// Null when the icon is all grey, black or white.
    /// </summary>
    private static Color? Pick(Stream png)
    {
        var decoder = BitmapDecoder.Create(png, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        BitmapSource frame = decoder.Frames[0];
        if (frame.Format != PixelFormats.Bgra32) frame = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        int w = frame.PixelWidth, h = frame.PixelHeight, stride = w * 4;
        var px = new byte[stride * h];
        frame.CopyPixels(px, stride, 0);

        const int Bins = 24;
        var weight = new double[Bins];
        var sumR = new double[Bins];
        var sumG = new double[Bins];
        var sumB = new double[Bins];

        for (int i = 0; i < px.Length; i += 4)
        {
            byte b = px[i], g = px[i + 1], r = px[i + 2], a = px[i + 3];
            if (a < 128) continue;
            var c = Color.FromRgb(r, g, b);
            Models.AppTheme.ToHsl(c, out var hue, out var sat, out var light);
            if (sat < 0.25 || light < 0.12 || light > 0.92) continue;
            var bin = (int)(hue / 360 * Bins) % Bins;
            var wgt = sat * (a / 255.0);
            weight[bin] += wgt;
            sumR[bin] += r * wgt;
            sumG[bin] += g * wgt;
            sumB[bin] += b * wgt;
        }

        int best = -1;
        for (int i = 0; i < Bins; i++)
            if (weight[i] > 0 && (best < 0 || weight[i] > weight[best])) best = i;
        if (best < 0 || weight[best] < 4) return null;

        return Color.FromRgb(
            (byte)(sumR[best] / weight[best]),
            (byte)(sumG[best] / weight[best]),
            (byte)(sumB[best] / weight[best]));
    }
}
