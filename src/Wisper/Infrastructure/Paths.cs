using System;
using System.IO;

namespace Wisper.Infrastructure;

/// <summary>Where Wisper keeps its files. Everything stays on this PC, outside the program folder.</summary>
public static class Paths
{
    public static string DataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wisper");

    public static string PcName { get; } = Environment.MachineName;

    public static string DatabaseFile => Path.Combine(DataFolder, "wisper-" + PcName + ".db");

    public static string LogFile => Path.Combine(DataFolder, "wisper-log.txt");

    public static void EnsureDataFolder() => Directory.CreateDirectory(DataFolder);
}
