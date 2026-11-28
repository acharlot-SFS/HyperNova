namespace Nova.Engine.Windows;

public sealed record TopWindow(nint Handle, int ProcessId, string Title);

public static class WindowTools
{
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x80;
    private const int DWMWA_CLOAKED = 14;
    private const uint GW_OWNER = 4;

    /// <summary>The windows you would see on the taskbar, front-most first.</summary>
    public static List<TopWindow> TaskbarWindows()
    {
        var windows = new List<TopWindow>();
        Native.EnumWindows((handle, _) =>
        {
            if (!Native.IsWindowVisible(handle) || Native.GetWindow(handle, GW_OWNER) != 0) return true;
            if ((Native.GetWindowLongPtr(handle, GWL_EXSTYLE) & (nint)WS_EX_TOOLWINDOW) != 0) return true;
            if (Native.DwmGetWindowAttribute(handle, DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            var title = Native.WindowTitle(handle);
            if (title.Length == 0 || title == "Program Manager") return true;
            Native.GetWindowThreadProcessId(handle, out var pid);
            windows.Add(new TopWindow(handle, (int)pid, title));
            return true;
        }, 0);
        return windows;
    }

    /// <summary>Brings a window to the front, restoring it if it was minimised.</summary>
    public static bool Focus(nint window)
    {
        if (Native.IsIconic(window)) Native.ShowWindow(window, Native.SW_RESTORE);
        if (Native.SetForegroundWindow(window) && Native.GetForegroundWindow() == window) return true;

        // Windows only lets the foreground thread hand over focus, so borrow its input queue.
        var foreground = Native.GetForegroundWindow();
        var foregroundThread = Native.GetWindowThreadProcessId(foreground, out _);
        var current = Native.GetCurrentThreadId();
        Native.AttachThreadInput(current, foregroundThread, true);
        try
        {
            Native.BringWindowToTop(window);
            Native.SetForegroundWindow(window);
        }
        finally
        {
            Native.AttachThreadInput(current, foregroundThread, false);
        }

        return Native.GetForegroundWindow() == window;
    }

    public static void Minimize(nint window) => Native.ShowWindow(window, Native.SW_MINIMIZE);

    public static void Close(nint window) => Native.PostMessage(window, Native.WM_CLOSE, 0, 0);

    /// <summary>True when the window belongs to the desktop or taskbar and must not be closed.</summary>
    public static bool IsShellWindow(nint window) =>
        Native.WindowClass(window) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
}
