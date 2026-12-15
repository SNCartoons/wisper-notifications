using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Windows.UI.Notifications.Management;
using Wisper.Capture;
using Wisper.Data;
using Wisper.Infrastructure;
using Wisper.ViewModels;

namespace Wisper;

public partial class App : System.Windows.Application
{
    private const string MutexName = @"Local\Wisper.SNCartoons.SingleInstance";
    private const string ShowEventName = @"Local\Wisper.SNCartoons.Show";

    private Mutex? _mutex;
    private EventWaitHandle? _showSignal;
    private NoticeStore? _store;
    private NotificationWatcher? _watcher;
    private MainViewModel? _vm;
    private MainWindow? _window;
    private TrayIcon? _tray;
    private WisperIcon? _icon;

    /// <summary>True once Quit was chosen. Until then closing the window only hides it.</summary>
    public bool IsQuitting { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // One Wisper per user. A second start just brings the first one forward.
        _mutex = new Mutex(true, MutexName, out var first);
        if (!first)
        {
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
            Shutdown();
            return;
        }
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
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

        Paths.EnsureDataFolder();
        Log.Info("Wisper " + typeof(App).Assembly.GetName().Version + " starting");

        _store = new NoticeStore(Paths.DatabaseFile);
        _store.Open();

        _vm = new MainViewModel(_store);
        _vm.RetryAccess = () => _ = StartCaptureAsync();
        _vm.Load();

        _icon = new WisperIcon();
        _window = new MainWindow(_vm) { Icon = _icon.Image };
        _tray = new TrayIcon(_icon.Icon, ShowMain, Quit);
        _tray.SetNewCount(_vm.NewTotal);
        _vm.PropertyChanged += (_, a) => { if (a.PropertyName == nameof(MainViewModel.NewTotal)) _tray.SetNewCount(_vm.NewTotal); };

        _watcher = new NotificationWatcher(_store, Paths.PcName);
        _watcher.NoticeCaught += n => Dispatcher.BeginInvoke(() => _vm.Add(n));
        _watcher.AppColourFound += (key, colour) => Dispatcher.BeginInvoke(() => _vm.SetAppColour(key, colour));

        if (!e.Args.Contains("--tray")) ShowMain();
        _ = StartCaptureAsync();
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
        _watcher?.Stop();
        _tray?.Dispose();
        _window?.Close();
        _store?.Dispose();
        _icon?.Dispose();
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
