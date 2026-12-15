using System;
using Microsoft.Win32;

namespace Wisper.Infrastructure;

/// <summary>The "Start with Windows" switch: one entry under the current user's Run key. Off until the user turns it on.</summary>
public static class StartWithWindows
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Wisper";

    public static bool IsOn
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey);
                return key?.GetValue(ValueName) is string;
            }
            catch (Exception ex)
            {
                Log.Error("read start with Windows", ex);
                return false;
            }
        }
    }

    public static void Set(bool on)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (on)
            {
                var exe = Environment.ProcessPath ?? throw new InvalidOperationException("No program path.");
                key.SetValue(ValueName, "\"" + exe + "\" --tray");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            Log.Info("start with Windows " + (on ? "on" : "off"));
        }
        catch (Exception ex)
        {
            Log.Error("set start with Windows", ex);
        }
    }
}
