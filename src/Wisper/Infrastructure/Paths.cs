using System;
using System.IO;

namespace Wisper.Infrastructure;

/// <summary>Where Wisper keeps its files. Everything stays on this PC, outside the program folder.</summary>
public static class Paths
{
    public static string DataFolder { get; private set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wisper");

    public static string PcName { get; private set; } = Environment.MachineName;

    public static string DatabaseFile => Path.Combine(DataFolder, "wisper-" + PcName + ".db");

    public static string LogFile => Path.Combine(DataFolder, "wisper-log.txt");

    public static void EnsureDataFolder() => Directory.CreateDirectory(DataFolder);

    /// <summary>
    /// Demo mode: a fresh folder under the temp folder with made-up data. Your real notifications are never opened.
    /// </summary>
    public static void UseDemo()
    {
        DataFolder = Path.Combine(Path.GetTempPath(), "Wisper-demo");
        PcName = "DEMO-PC";
        if (Directory.Exists(DataFolder)) Directory.Delete(DataFolder, recursive: true);
    }
}
