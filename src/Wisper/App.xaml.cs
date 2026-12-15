using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.UI.Notifications.Management;
using Wisper.Capture;
using Wisper.Data;
using Wisper.Infrastructure;
using Wisper.ViewModels;

namespace Wisper;

/// <summary>
/// Start options:
///   (none)                  normal: splash, window and tray icon, catching notifications
///   --tray                  start hidden in the tray, no splash (used by Start with Windows)
///   --demo                  made-up notifications only, nothing caught, real data never opened
///   --demo --snapshot PATH  demo mode, save a PNG of the window to PATH, then exit (README screenshot)
/// </summary>
public partial class App : System.Windows.Application
{
    public const string MutexName = @"Local\Wisper.SNCartoons.SingleInstance";
    public const string DemoMutexName = @"Local\Wisper.SNCartoons.Demo";

    private Mutex? _mutex;
    private EventWaitHandle? _showSignal;
    private NoticeStore? _store;
    private NotificationWatcher? _watcher;
    private MainViewModel? _vm;
    private MainWindow? _window;
    private TrayIcon? _tray;
    private bool _demo;

    /// <summary>True once Quit was chosen (always true in demo mode). Until then closing the window only hides it.</summary>
    public bool IsQuitting { get; private set; }

    public static string Version
    {
        get
        {
            var v = typeof(App).Assembly.GetName().Version;
            return v is null ? "?" : v.Major + "." + v.Minor + "." + v.Build;
        }
    }

    /// <summary>Seconds since Windows started this process (for the startup timings in the log).</summary>
    private static double SinceStart => (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = e.Args;
        _demo = args.Contains("--demo");
        var snapshotIndex = Array.IndexOf(args, "--snapshot");
        var snapshotPath = snapshotIndex >= 0 && snapshotIndex + 1 < args.Length ? args[snapshotIndex + 1] : null;

        // One Wisper per user (demo mode has its own lock). A second start brings the first one forward.
        var showName = _demo ? @"Local\Wisper.SNCartoons.DemoShow" : @"Local\Wisper.SNCartoons.Show";
        _mutex = new Mutex(true, _demo ? DemoMutexName : MutexName, out var first);
        if (!first)
        {
            try { EventWaitHandle.OpenExisting(showName).Set(); } catch { }
            Splash.Close();
            Shutdown();
            return;
        }
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, showName);
        var listen = new Thread(() =>
        {
            while (_showSignal.WaitOne())
            {
                if (IsQuitting) return;
                Dispatcher.BeginInvoke(ShowMain);
            }
        }) { IsBackground = true, Name = "Wisper show signal" };
        listen.Start();

        DispatcherUnhandledException += OnUiError;
        AppDomain.CurrentDomain.UnhandledException += (_, a) => { if (a.ExceptionObject is Exception ex) Log.Error("unhandled", ex); };
        TaskScheduler.UnobservedTaskException += (_, a) => { Log.Error("background task", a.Exception); a.SetObserved(); };

        if (_demo) Paths.UseDemo();
        Paths.EnsureDataFolder();
        Log.Info("Wisper " + Version + " starting" + (_demo ? " in demo mode" : "") + string.Format(" (WPF ready at {0:N2} s)", SinceStart));

        _store = new NoticeStore(Paths.DatabaseFile);
        _store.Open();
        if (_demo) DemoData.Seed(_store);

        _vm = new MainViewModel(_store);
        _vm.RetryAccess = () => _ = StartCaptureAsync();
        _window = new MainWindow(_vm);
        _window.ContentRendered += (_, _) =>
        {
            Log.Info(string.Format("startup: splash shown at {0}, window shown at {1:N2} s",
                Splash.ShownAfterSeconds is { } s ? s.ToString("N2") + " s" : "(no splash)", SinceStart));
            Splash.Close();
        };

        if (_demo)
        {
            // No tray icon and no capture in demo mode. Closing the window ends it.
            IsQuitting = true;
            _window.Title = "Wisper (demo)";
            _window.Closed += (_, _) => Shutdown();
            _vm.Load();
            _vm.OpenById(DemoData.SelectedId);
            ShowMain();
            if (snapshotPath is not null) _window.ContentRendered += (_, _) => SaveSnapshotLater(snapshotPath);
            return;
        }

        _tray = new TrayIcon(TrayIconImage(), Version, ShowMain, Quit, () => _vm.MutedApps.ToList(), key => _vm.Unmute(key));
        _tray.SetNewCount(_vm.NewTotal);
        _vm.PropertyChanged += (_, a) => { if (a.PropertyName == nameof(MainViewModel.NewTotal)) _tray.SetNewCount(_vm.NewTotal); };

        _watcher = new NotificationWatcher(_store, Paths.PcName);
        _watcher.NoticeCaught += n => Dispatcher.BeginInvoke(() => _vm.Add(n));
        _watcher.AppColourFound += (key, colour) => Dispatcher.BeginInvoke(() => _vm.SetAppColour(key, colour));

        // Window first; the cards fill in a moment later.
        if (!args.Contains("--tray")) ShowMain();
        _ = LoadThenCaptureAsync();
    }

    private async Task LoadThenCaptureAsync()
    {
        try
        {
            var store = _store!;
            var saved = await Task.Run(() => MainViewModel.ReadSaved(store));
            _vm!.Apply(saved);
            Log.Info(string.Format("startup: {0} notifications loaded at {1:N2} s; splash {2}", saved.Notices.Count, SinceStart,
                Splash.ShownAfterSeconds is { } s ? "shown at " + s.ToString("N2") + " s" : "not shown"));
        }
        catch (Exception ex)
        {
            Log.Error("load saved notifications", ex);
        }
        await StartCaptureAsync();
    }

    /// <summary>The icon by the clock (the app's own art), at the size Windows wants for this screen.</summary>
    private static System.Drawing.Icon TrayIconImage()
    {
        using var stream = typeof(App).Assembly.GetManifestResourceStream("Wisper.Assets.wisper-tray.ico")!;
        return new System.Drawing.Icon(stream, System.Windows.Forms.SystemInformation.SmallIconSize);
    }

    /// <summary>Waits until the window has settled, saves it as a PNG at 1.5x, then exits.</summary>
    private void SaveSnapshotLater(string path)
    {
        // Ignore the mouse, so no hover highlight ends up in the picture.
        _window!.IsHitTestVisible = false;
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, async () =>
        {
            await Task.Delay(800);
            try
            {
                var root = (FrameworkElement)VisualTreeHelper.GetChild(_window!, 0);
                const double scale = 1.5;
                var bmp = new RenderTargetBitmap(
                    (int)Math.Round(root.ActualWidth * scale), (int)Math.Round(root.ActualHeight * scale),
                    96 * scale, 96 * scale, PixelFormats.Pbgra32);
                bmp.Render(root);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bmp));
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
                using (var file = File.Create(path)) png.Save(file);
                Log.Info("demo snapshot saved");
            }
            catch (Exception ex)
            {
                Log.Error("demo snapshot", ex);
            }
            Quit();
        });
    }

    private async Task StartCaptureAsync()
    {
        if (_watcher is null || _vm is null) return;
        var status = await NotificationWatcher.EnsureAccessAsync();
        var allowed = status == UserNotificationListenerAccessStatus.Allowed;
        _vm.AccessProblem = !allowed;
        if (allowed)
        {
            _watcher.Start();
        }
        else
        {
            ShowMain();
        }
    }

    private void ShowMain()
    {
        if (_window is null) return;
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void Quit()
    {
        IsQuitting = true;
        Splash.Close();
        _watcher?.Stop();
        _tray?.Dispose();
        _window?.Close();
        _store?.Dispose();
        _showSignal?.Set();
        Log.Info("Wisper quit");
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        try { _mutex?.ReleaseMutex(); } catch { }
        _mutex?.Dispose();
        base.OnExit(e);
    }

    private void OnUiError(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("window", e.Exception);
        e.Handled = true;
    }
}
