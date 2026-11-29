using System.Runtime.InteropServices;
using System.Diagnostics;

namespace Nova.Engine.Windows;

public enum AppKind { Other, Terminal, Browser, Chat, Shell }

/// <summary>The window that will receive what Nova types.</summary>
public sealed record ForegroundApp(nint Window, int ProcessId, string Process, string Title, AppKind Kind)
{
    private static readonly HashSet<string> Terminals = new(StringComparer.OrdinalIgnoreCase)
    {
        "WindowsTerminal", "cmd", "powershell", "pwsh", "conhost", "OpenConsole", "wezterm-gui",
        "alacritty", "mintty", "Warp", "Tabby", "kitty", "hyper",
    };

    private static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc",
    };

    private static readonly HashSet<string> Chats = new(StringComparer.OrdinalIgnoreCase)
    {
        "slack", "discord", "Teams", "ms-teams", "WhatsApp", "Telegram", "Signal",
    };

    public static readonly ForegroundApp None = new(0, 0, "", "", AppKind.Other);

    /// <summary>A friendly name for history and notices.</summary>
    public string DisplayName => Process.ToLowerInvariant() switch
    {
        "" => "",
        "msedge" => "Edge",
        "chrome" => "Chrome",
        "firefox" => "Firefox",
        "windowsterminal" => "Terminal",
        "code" => "VS Code",
        "ms-teams" => "Teams",
        "explorer" => "File Explorer",
        "taskmgr" => "Task Manager",
        "systemsettings" => "Settings",
        "winword" => "Word",
        "olk" => "Outlook",
        _ => char.ToUpperInvariant(Process[0]) + Process[1..],
    };

    /// <summary>
    /// True when the window belongs to a program running as administrator and Nova is not, so
    /// Windows blocks reading it, pressing its buttons and typing into it.
    /// </summary>
    public bool OutOfReach => ProcessId != 0 && !Environment.IsPrivilegedProcess && Elevated(ProcessId);

    private static bool Elevated(int pid)
    {
        const uint QueryLimited = 0x1000, TokenQuery = 8;
        const int TokenElevation = 20, AccessDenied = 5;
        var process = OpenProcess(QueryLimited, false, pid);
        if (process == 0) return Marshal.GetLastWin32Error() == AccessDenied;
        try
        {
            // An ordinary program is not even allowed to look at an administrator's token.
            if (!OpenProcessToken(process, TokenQuery, out var token)) return Marshal.GetLastWin32Error() == AccessDenied;
            try { return GetTokenInformation(token, TokenElevation, out var elevated, 4, out _) && elevated != 0; }
            finally { CloseHandle(token); }
        }
        finally
        {
            CloseHandle(process);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(nint process, uint access, out nint token);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(nint token, int kind, out int value, int length, out int needed);

    public static ForegroundApp Current() => For(Native.GetForegroundWindow());

    public static ForegroundApp For(nint window)
    {
        if (window == 0) return None;
        Native.GetWindowThreadProcessId(window, out var pid);

        // Store apps are hosted by a frame process; the real app is a child window.
        if (ProcessName(pid) == "ApplicationFrameHost")
        {
            Native.EnumChildWindows(window, (child, _) =>
            {
                Native.GetWindowThreadProcessId(child, out var childPid);
                if (childPid == pid) return true;
                pid = childPid;
                return false;
            }, 0);
        }

        var name = ProcessName(pid);
        var kind = Terminals.Contains(name) || Native.WindowClass(window) == "ConsoleWindowClass" ? AppKind.Terminal
            : Browsers.Contains(name) ? AppKind.Browser
            : Chats.Contains(name) ? AppKind.Chat
            : Native.WindowClass(window) is "Progman" or "WorkerW" or "Shell_TrayWnd" ? AppKind.Shell
            : AppKind.Other;
        return new ForegroundApp(window, (int)pid, name, Native.WindowTitle(window), kind);
    }

    private static string ProcessName(uint pid)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return "";
        }
    }
}
