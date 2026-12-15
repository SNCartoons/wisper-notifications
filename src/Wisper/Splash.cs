using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using Wisper.Infrastructure;

namespace Wisper;

/// <summary>
/// The loading splash: the whispering star, bottom right of the main screen just above the taskbar.
/// A plain Windows layered window on its own thread, so it can show before WPF has even loaded.
/// No frame, no background, not in the taskbar, always on top, never takes focus, clicks pass through.
/// Fades in, bobs gently while loading, fades out once the main window is up (after at least a second).
/// </summary>
public static class Splash
{
    private const double SizeAt100 = 256;     // px at 100% scaling
    private const double MarginAt100 = 12;    // gap from the taskbar and screen edge
    private const double BobAt100 = 5;        // bob height either way
    private const double BobSeconds = 2.4;    // one slow bob
    private const double FadeInSeconds = 0.30;
    private const double FadeOutSeconds = 0.35;
    private const double MinVisibleSeconds = 1.0;
    private const double GiveUpSeconds = 30;  // never hang around if something goes wrong

    private static volatile bool _closeRequested;
    private static Thread? _thread;
    private static WndProc? _wndProc; // kept alive while the window exists

    /// <summary>Seconds from process start until the splash was on screen; null if it never showed.</summary>
    public static double? ShownAfterSeconds { get; private set; }

    public static void Start()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "Wisper splash" };
        _thread.Start();
    }

    /// <summary>Main window is ready: fade out (after the minimum time on screen).</summary>
    public static void Close() => _closeRequested = true;

    private static void Run()
    {
        IntPtr hwnd = IntPtr.Zero, screenDc = IntPtr.Zero, memDc = IntPtr.Zero, hBitmap = IntPtr.Zero, oldBitmap = IntPtr.Zero;
        try
        {
            // Work in real screen pixels so the star is sharp at any scaling.
            SetThreadDpiAwarenessContext(new IntPtr(-4)); // PER_MONITOR_AWARE_V2

            var monitor = MonitorFromPoint(new POINT(0, 0), 1 /* MONITOR_DEFAULTTOPRIMARY */);
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            GetMonitorInfo(monitor, ref info);
            double scale = GetDpiForMonitor(monitor, 0, out var dpiX, out _) == 0 ? dpiX / 96.0 : 1.0;

            int size = (int)Math.Round(SizeAt100 * scale);
            int margin = (int)Math.Round(MarginAt100 * scale);
            double bob = BobAt100 * scale;

            // The 512 px star, scaled to size, as a premultiplied bitmap the layered window can use.
            using (var stream = typeof(Splash).Assembly.GetManifestResourceStream("Wisper.Assets.wisper-star-512.png")!)
            using (var source = new Bitmap(stream))
            using (var star = new Bitmap(size, size, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(star))
                {
                    g.Clear(Color.Transparent);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(source, 0, 0, size, size);
                }
                hBitmap = star.GetHbitmap(Color.FromArgb(0));
            }

            int x = info.rcWork.Right - size - margin;
            int baseY = info.rcWork.Bottom - size - margin - (int)Math.Ceiling(bob);

            _wndProc = (h, m, w, l) => DefWindowProc(h, m, w, l);
            var cls = new WNDCLASSEX
            {
                cbSize = Marshal.SizeOf<WNDCLASSEX>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
                hInstance = GetModuleHandle(null),
                lpszClassName = "WisperSplash",
            };
            RegisterClassEx(ref cls);
            const int exStyle = 0x00080000 /* LAYERED */ | 0x00000008 /* TOPMOST */ | 0x00000080 /* TOOLWINDOW */
                              | 0x08000000 /* NOACTIVATE */ | 0x00000020 /* TRANSPARENT: clicks pass through */;
            hwnd = CreateWindowEx(exStyle, "WisperSplash", "Wisper", unchecked((int)0x80000000) /* POPUP */,
                x, baseY, size, size, IntPtr.Zero, IntPtr.Zero, cls.hInstance, IntPtr.Zero);
            if (hwnd == IntPtr.Zero) return;

            screenDc = GetDC(IntPtr.Zero);
            memDc = CreateCompatibleDC(screenDc);
            oldBitmap = SelectObject(memDc, hBitmap);

            var clock = Stopwatch.StartNew();
            double closeAt = -1;
            bool shown = false;

            while (true)
            {
                double t = clock.Elapsed.TotalSeconds;
                if ((_closeRequested || t > GiveUpSeconds) && closeAt < 0) closeAt = Math.Max(t, MinVisibleSeconds);

                double alpha = Math.Min(1, t / FadeInSeconds);
                if (closeAt >= 0 && t >= closeAt) alpha = Math.Min(alpha, 1 - (t - closeAt) / FadeOutSeconds);
                if (closeAt >= 0 && t >= closeAt + FadeOutSeconds) break;

                // Ease the fades so they feel gentle.
                double eased = alpha * alpha * (3 - 2 * alpha);
                var blend = new BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = (byte)Math.Round(255 * eased), AlphaFormat = 1 };
                var pos = new POINT(x, baseY + (int)Math.Round(Math.Sin(t * 2 * Math.PI / BobSeconds) * bob));
                var sz = new SIZE(size, size);
                var src = new POINT(0, 0);
                UpdateLayeredWindow(hwnd, screenDc, ref pos, ref sz, memDc, ref src, 0, ref blend, 2 /* ULW_ALPHA */);

                if (!shown)
                {
                    ShowWindow(hwnd, 4 /* SW_SHOWNOACTIVATE */);
                    shown = true;
                    ShownAfterSeconds = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds;
                }

                while (PeekMessage(out var msg, IntPtr.Zero, 0, 0, 1 /* PM_REMOVE */))
                {
                    TranslateMessage(ref msg);
                    DispatchMessage(ref msg);
                }
                Thread.Sleep(15);
            }
        }
        catch (Exception ex)
        {
            Log.Error("splash", ex);
        }
        finally
        {
            if (memDc != IntPtr.Zero) { SelectObject(memDc, oldBitmap); DeleteDC(memDc); }
            if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
            if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
            if (hwnd != IntPtr.Zero) DestroyWindow(hwnd);
        }
    }

    // ----- Windows API -----

    private delegate IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE { public int Cx, Cy; public SIZE(int cx, int cy) { Cx = cx; Cy = cy; } }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public int cbSize; public uint style; public IntPtr lpfnWndProc; public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground;
        public string? lpszMenuName; public string lpszClassName; public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; }

    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassEx(ref WNDCLASSEX cls);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(int exStyle, string cls, string name, int style, int x, int y, int w, int h,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] private static extern IntPtr DefWindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")]
    private static extern bool UpdateLayeredWindow(IntPtr hWnd, IntPtr dst, ref POINT pos, ref SIZE size, IntPtr src,
        ref POINT srcPos, int key, ref BLENDFUNCTION blend, int flags);
    [DllImport("user32.dll")] private static extern bool PeekMessage(out MSG msg, IntPtr hWnd, uint min, uint max, uint remove);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}
