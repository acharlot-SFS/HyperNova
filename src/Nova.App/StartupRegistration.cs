using Microsoft.Win32;

namespace Nova.App;

/// <summary>"Launch when Windows starts", for this user only.</summary>
internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "NovaVoice";

    public static void Apply(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled && Environment.ProcessPath is { } path)
            key.SetValue(Name, $"\"{path}\" --background");
        else
            key.DeleteValue(Name, throwOnMissingValue: false);
    }
}
