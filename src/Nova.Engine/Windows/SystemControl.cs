using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Nova.Core.Commands;
using Nova.Engine.Input;

namespace Nova.Engine.Windows;

public static class SystemControl
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static void SetVolume(int percent) => WithEndpoint(v =>
    {
        var context = Guid.Empty;
        v.SetMasterVolumeLevelScalar(Math.Clamp(percent, 0, 100) / 100f, ref context);
        v.SetMute(false, ref context);
    });

    public static int GetVolume()
    {
        var level = 0f;
        WithEndpoint(v => v.GetMasterVolumeLevelScalar(out level));
        return (int)Math.Round(level * 100);
    }

    public static void StepVolume(int delta) => SetVolume(GetVolume() + delta);

    public static void SetMute(bool mute) => WithEndpoint(v =>
    {
        var context = Guid.Empty;
        v.SetMute(mute, ref context);
    });

    public static void Media(MediaCommand command) => InputSender.Tap(command switch
    {
        MediaCommand.NextTrack => 0xB0,
        MediaCommand.PreviousTrack => 0xB1,
        _ => 0xB3, // play/pause toggles
    });

    public static void Lock()
    {
        if (!Native.LockWorkStation()) throw new InvalidOperationException("Windows would not lock the screen.");
    }

    public static bool IsDarkMode()
    {
        using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
        return key?.GetValue("AppsUseLightTheme") is 0;
    }

    public static void SetDarkMode(bool dark)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(PersonalizeKey))
        {
            key.SetValue("AppsUseLightTheme", dark ? 0 : 1, RegistryValueKind.DWord);
            key.SetValue("SystemUsesLightTheme", dark ? 0 : 1, RegistryValueKind.DWord);
        }

        // Tell open windows and the taskbar to repaint.
        const nint broadcast = 0xFFFF;
        Native.SendMessageTimeout(broadcast, Native.WM_SETTINGCHANGE, 0, "ImmersiveColorSet", 0x0002, 200, out _);
    }

    // Win+PrintScreen saves a file to Pictures\Screenshots.
    public static void Screenshot() => InputSender.Press(new KeyChord(Modifiers.Win, Key.PrintScreen));

    public static void ShowDesktop() => InputSender.Press(new KeyChord(Modifiers.Win, Key.D));

    public static void EmptyRecycleBin()
    {
        const uint noConfirmation = 0x1, noProgress = 0x2;
        const int alreadyEmpty = unchecked((int)0x8000FFFF);
        var result = Native.SHEmptyRecycleBin(0, null, noConfirmation | noProgress);
        if (result != 0 && result != alreadyEmpty) Marshal.ThrowExceptionForHR(result);
    }

    public static void OpenUrl(string url, string? browser = null)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("Only web addresses can be opened.");

        var executable = browser?.ToLowerInvariant() switch
        {
            "chrome" or "google chrome" => "chrome.exe",
            "edge" or "microsoft edge" => "msedge.exe",
            "firefox" => "firefox.exe",
            "brave" => "brave.exe",
            _ => null,
        };

        var start = executable is null
            ? new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }
            : new ProcessStartInfo(executable, "\"" + uri.AbsoluteUri.Replace("\"", "%22") + "\"") { UseShellExecute = true };
        using var _ = Process.Start(start);
    }

    private static void WithEndpoint(Action<IAudioEndpointVolume> action)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        IMMDevice? device = null;
        object? endpoint = null;
        try
        {
            Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(0 /* render */, 1 /* multimedia */, out device));
            var id = typeof(IAudioEndpointVolume).GUID;
            Marshal.ThrowExceptionForHR(device.Activate(ref id, 23 /* CLSCTX_ALL */, 0, out endpoint));
            action((IAudioEndpointVolume)endpoint);
        }
        finally
        {
            if (endpoint is not null) Marshal.ReleaseComObject(endpoint);
            if (device is not null) Marshal.ReleaseComObject(device);
            Marshal.ReleaseComObject(enumerator);
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out nint devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, nint activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    }

    // Method order matches the Windows header; unused entries are placeholders.
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify(nint notify);
        void UnregisterControlChangeNotify(nint notify);
        void GetChannelCount(out uint count);
        void SetMasterVolumeLevel(float level, ref Guid context);
        void SetMasterVolumeLevelScalar(float level, ref Guid context);
        void GetMasterVolumeLevel(out float level);
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(uint channel, float level, ref Guid context);
        void SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        void GetChannelVolumeLevel(uint channel, out float level);
        void GetChannelVolumeLevelScalar(uint channel, out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
