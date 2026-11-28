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
        "winword" => "Word",
        "olk" => "Outlook",
        _ => char.ToUpperInvariant(Process[0]) + Process[1..],
    };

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
