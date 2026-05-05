using System;
using System.Diagnostics;
using Microsoft.Win32;

namespace Clippped;

/// <summary>
/// Manages the HKCU "Run" registry value used to launch Clippped at logon.
/// Per-user (HKCU) intentionally — no admin elevation required.
/// </summary>
internal static class StartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppValueName = "Clippped";

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return key?.GetValue(AppValueName) is string s && !string.IsNullOrWhiteSpace(s);
    }

    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                        ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);

        if (key is null)
        {
            throw new InvalidOperationException("Could not access HKCU Run registry key.");
        }

        if (enabled)
        {
            // Application.ExecutablePath is the WinForms-friendly equivalent of
            // .NET 6+ Environment.ProcessPath, available on .NET Framework 4.8.
            var exePath = System.Windows.Forms.Application.ExecutablePath;
            if (string.IsNullOrEmpty(exePath))
            {
                throw new InvalidOperationException("Could not determine executable path.");
            }

            key.SetValue(AppValueName, $"\"{exePath}\"", RegistryValueKind.String);
        }
        else
        {
            if (key.GetValue(AppValueName) is not null)
            {
                key.DeleteValue(AppValueName, throwOnMissingValue: false);
            }
        }
    }
}
