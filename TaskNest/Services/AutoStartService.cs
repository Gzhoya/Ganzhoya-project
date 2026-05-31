using System;
using System.Diagnostics;
using Microsoft.Win32;

namespace InPro.Services;

public class AutoStartService
{
    private const string AppName = "InPro";
    private static readonly string ExePath = Process.GetCurrentProcess().MainModule?.FileName ?? "";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run", false);
            return key?.GetValue(AppName)?.ToString() == ExePath;
        }
        catch { return false; }
    }

    public static void SetEnabled(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run", true);
            if (enable)
                key?.SetValue(AppName, ExePath);
            else
                key?.DeleteValue(AppName, false);
        }
        catch { }
    }
}
