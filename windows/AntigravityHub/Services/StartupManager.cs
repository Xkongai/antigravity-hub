using System.IO;
using Microsoft.Win32;

namespace AntigravityHub.Services;

/// <summary>
/// Manages standard user-level Windows Run registry entry
/// (HKCU\Software\Microsoft\Windows\CurrentVersion\Run\AntigravityHub).
/// </summary>
public static class StartupManager
{
    private const string RunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "AntigravityHub";

    public static bool IsEnabled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunSubKey, writable: false);
                var val = key?.GetValue(ValueName) as string;
                return !string.IsNullOrWhiteSpace(val);
            }
            catch
            {
                return false;
            }
        }
    }

    public static bool SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunSubKey, writable: true);
            if (key == null) return false;

            if (!enabled)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                return true;
            }

            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                return false;

            key.SetValue(ValueName, $"\"{exePath}\" --startup-tray", RegistryValueKind.String);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
