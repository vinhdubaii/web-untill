using Microsoft.Win32;

namespace WebUntill;

/// <summary>Start when this user signs in to Windows (no admin rights needed).</summary>
public static class Autostart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "web-untill";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            return key?.GetValue(Name) is string;
        }
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        if (enabled) key.SetValue(Name, $"\"{Environment.ProcessPath}\"");
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }

    /// <summary>The app is portable: repair the path if the folder was moved or updated.</summary>
    public static void Refresh()
    {
        if (IsEnabled) Set(true);
    }
}
