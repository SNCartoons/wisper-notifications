using System;
using System.IO;
using System.Text;

namespace Wisper.Infrastructure;

/// <summary>
/// A small text log of what Wisper did and what went wrong.
/// It never holds notification text, only events and errors.
/// </summary>
public static class Log
{
    private static readonly object Gate = new();
    private const long MaxBytes = 1_000_000;

    public static void Info(string message) => Write("INFO ", message);

    public static void Error(string where, Exception ex) =>
        Write("ERROR", where + ": " + ex.GetType().Name + ": " + ex.Message);

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                var file = Paths.LogFile;
                var info = new FileInfo(file);
                if (info.Exists && info.Length > MaxBytes)
                {
                    File.Copy(file, file + ".old", overwrite: true);
                    File.Delete(file);
                }
                File.AppendAllText(file,
                    DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + level + " " + message + Environment.NewLine,
                    Encoding.UTF8);
            }
        }
        catch
        {
            // Logging must never take the app down.
        }
    }
}
