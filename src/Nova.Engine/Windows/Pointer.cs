using System.Runtime.InteropServices;

namespace Nova.Engine.Windows;

/// <summary>The mouse as it is right now, whichever window has the keyboard.</summary>
public static class Pointer
{
    private const int VK_LBUTTON = 0x01, VK_RBUTTON = 0x02, SM_SWAPBUTTON = 23;

    /// <summary>True while the main button is held (the right one, for a left-handed mouse).</summary>
    public static bool MainButtonDown =>
        (Native.GetAsyncKeyState(GetSystemMetrics(SM_SWAPBUTTON) != 0 ? VK_RBUTTON : VK_LBUTTON) & 0x8000) != 0;

    /// <summary>The pointer's position on the screen, in pixels.</summary>
    public static (int X, int Y) Position => GetCursorPos(out var point) ? (point.X, point.Y) : (int.MinValue, int.MinValue);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
}
