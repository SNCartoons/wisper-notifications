using System;
using System.Linq;
using System.Threading;

namespace Wisper;

/// <summary>
/// Wisper's own entry point, so the splash can start before WPF loads.
/// </summary>
public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // No splash when starting hidden with Windows, when making the README screenshot,
        // or when Wisper is already running (that start only brings the open one forward).
        var quiet = args.Contains("--tray") || args.Contains("--snapshot") || AlreadyRunning(args.Contains("--demo"));
        if (!quiet) Splash.Start();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    private static bool AlreadyRunning(bool demo)
    {
        if (!Mutex.TryOpenExisting(demo ? App.DemoMutexName : App.MutexName, out var existing)) return false;
        existing.Dispose();
        return true;
    }
}
