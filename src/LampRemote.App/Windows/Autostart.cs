using Microsoft.Win32;

namespace LampRemote.Windows;

/// <summary>Starts the app when this user signs in.</summary>
static class Autostart
{
    public const string BackgroundArgument = "--background";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "517LightControl";

    /// <summary>Also corrects the path after the program was moved.</summary>
    public static void Set(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) key.SetValue(Name, $"\"{Environment.ProcessPath}\" {BackgroundArgument}");
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }
}
