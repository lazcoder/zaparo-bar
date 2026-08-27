using System.Diagnostics;
using Microsoft.Win32;

namespace ZaparoBar.Startup;

/// <summary>
/// The per-user Run key: the documented, uninstall-free way for a desktop app to
/// come back after a reboot. A widget you have to remember to launch is a widget
/// you stop using.
/// </summary>
public static class StartupRegistration
{
    private const string RunKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "ZaparoBar";

    public static bool IsEnabled
    {
        get
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey);
                return key?.GetValue(ValueName) is not null;
            }
            catch
            {
                return false;
            }
        }
    }

    public static void Set(bool enabled)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key is null) return;

            if (!enabled)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                return;
            }

            string? path = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName;
            if (path is null) return;

            key.SetValue(ValueName, $"\"{path}\"", RegistryValueKind.String);
        }
        catch
        {
            // A locked-down Run key is the administrator's decision, not a fault.
        }
    }
}
