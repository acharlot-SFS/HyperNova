using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Nova.App.Overlay;

/// <summary>Keeps on-screen indicators out of the way: never focused, never clickable.</summary>
internal static class OverlayNative
{
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TRANSPARENT = 0x20;
    private const long WS_EX_TOOLWINDOW = 0x80;
    private const long WS_EX_NOACTIVATE = 0x08000000;
    private const uint SWP_NOSIZE = 0x1, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
    private static readonly nint HWND_TOPMOST = -1;

    public static void MakePassive(Window window)
    {
        var handle = new WindowInteropHelper(window).EnsureHandle();
        var style = GetWindowLongPtr(handle, GWL_EXSTYLE);
        SetWindowLongPtr(handle, GWL_EXSTYLE, style | (nint)(WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));
        // Those styles alone are not enough. Moving to a screen with different scaling makes WPF
        // resize the window in a way that activates it, so it took the keyboard and the next words
        // dictated went to it. Windows asks before activating a window; always answer no.
        Passive.Add(handle);
        if (_veto == 0) _veto = SetWindowsHookEx(WH_CBT, Veto, 0, GetCurrentThreadId());
    }

    
    /// <summary>Whether clicking <paramref name="window"/> gives it the keyboard.</summary>
    public static void TakesKeyboard(nint window, bool takes)
    {
        var style = GetWindowLongPtr(window, GWL_EXSTYLE);
        var wanted = takes ? style & ~(nint)WS_EX_NOACTIVATE : style | (nint)WS_EX_NOACTIVATE;
        if (wanted != style) SetWindowLongPtr(window, GWL_EXSTYLE, wanted);
    }

    /// <summary>
    /// Lets a passive window be clicked, or lets clicks pass through it again. Either way it never
    /// takes the keyboard.
    /// </summary>
    public static void Clickable(Window window, bool clickable)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == 0) return;
        var style = GetWindowLongPtr(handle, GWL_EXSTYLE);
        var wanted = clickable ? style & ~(nint)WS_EX_TRANSPARENT : style | (nint)WS_EX_TRANSPARENT;
        if (wanted != style) SetWindowLongPtr(handle, GWL_EXSTYLE, wanted);
    }

    private const int WH_CBT = 5, HCBT_ACTIVATE = 5, HCBT_SETFOCUS = 9;

    private delegate nint HookProc(int code, nint wParam, nint lParam);

    private static readonly HashSet<nint> Passive = [];
    private static readonly HookProc Veto = RefuseFocus; // kept alive for as long as the hook
    private static nint _veto;

    // Called on the window's own thread; a non-zero answer stops the activation.
    private static nint RefuseFocus(int code, nint wParam, nint lParam) =>
        code is HCBT_ACTIVATE or HCBT_SETFOCUS && Passive.Contains(wParam)
            ? 1
            : CallNextHookEx(_veto, code, wParam, lParam);

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW")]
    private static extern nint SetWindowsHookEx(int id, HookProc proc, nint module, uint thread);

    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    // How long focus must rest on another screen before the overlays follow it there.
    private const long Settle = 350;

    private static string? _screen;
    private static string? _candidate;
    private static long _candidateSince;

    /// <summary>
    /// The screen the overlays belong on. It changes only when focus moves to a real window on
    /// another screen and stays: not for the taskbar, the desktop, a window switcher, or the
    /// moment between one window closing and the next taking focus.
    /// </summary>
    /// <param name="immediately">Nothing is on screen yet, so there is no jump to avoid.</param>
    public static System.Windows.Forms.Screen Target(bool immediately = false)
    {
        var screens = System.Windows.Forms.Screen.AllScreens;
        var focused = FocusedScreen();
        var current = screens.FirstOrDefault(s => s.DeviceName == _screen);

        if (current is null || (immediately && focused is not null))
        {
            current = screens.FirstOrDefault(s => s.DeviceName == focused) ??
                      System.Windows.Forms.Screen.PrimaryScreen ?? screens[0];
            _candidate = null;
        }
        else if (focused is null || focused == current.DeviceName) _candidate = null;
        else if (focused != _candidate)
        {
            _candidate = focused;
            _candidateSince = Environment.TickCount64;
        }
        else if (Environment.TickCount64 - _candidateSince >= Settle)
        {
            current = screens.FirstOrDefault(s => s.DeviceName == focused) ?? current;
            _candidate = null;
        }

        _screen = current.DeviceName;
        return current;
    }

    private static string? FocusedScreen()
    {
        var window = GetForegroundWindow();
        if (window == 0 || IsIconic(window)) return null;

        var name = new System.Text.StringBuilder(64);
        _ = GetClassName(window, name, name.Capacity);
        if (name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or
            "ForegroundStaging" or "XamlExplorerHostIslandWindow" or "MultitaskingViewFrame")
            return null;

        return System.Windows.Forms.Screen.FromHandle(window).DeviceName;
    }

    /// <summary>Places a window at the bottom centre of <paramref name="screen"/> and returns that screen's name.</summary>
    public static string Place(Window window, System.Windows.Forms.Screen screen)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == 0) return screen.DeviceName;
        var area = screen.WorkingArea;

        // Coming from another screen, move there first so the size is measured at its scale.
        if (System.Windows.Forms.Screen.FromHandle(handle).DeviceName != screen.DeviceName)
            SetWindowPos(handle, HWND_TOPMOST, area.Left, area.Top, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
        window.UpdateLayout();
        GetWindowRect(handle, out var rect);
        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;

        var x = area.Left + (area.Width - width) / 2;
        var y = area.Bottom - height - 8;
        SetWindowPos(handle, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        return screen.DeviceName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(nint hWnd, int index, nint value);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hWnd, nint after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hWnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint hWnd);

    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hWnd, System.Text.StringBuilder name, int max);
}
