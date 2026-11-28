using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Nova.Core.Data;
using Nova.Engine.Windows;

namespace Nova.App;

internal static class Theme
{
    private static readonly Dictionary<string, (string Dark, string Light)> Colours = new()
    {
        ["Bg"] = ("#0D0E15", "#F6F7FA"),
        ["Surface"] = ("#161824", "#FFFFFF"),
        ["SurfaceAlt"] = ("#222536", "#EDEFF5"),
        ["Line"] = ("#2A2E40", "#E2E5ED"),
        ["Text"] = ("#F3F3F7", "#14151D"),
        ["Muted"] = ("#A9ABBD", "#585B6C"),
        ["Accent"] = ("#35C9D6", "#0A7F8A"),
        ["OnAccent"] = ("#04282D", "#FFFFFF"),
        ["Good"] = ("#43C78A", "#12855A"),
        ["Warn"] = ("#F2B94B", "#9A6400"),
        ["Bad"] = ("#FF6B6B", "#C0392B"),
    };

    public static bool IsDark { get; private set; }

    /// <summary>The window's colours have changed, so anything drawn in code should be redrawn.</summary>
    public static event Action? Changed;

    public static void Apply(AppTheme theme)
    {
        IsDark = theme switch
        {
            AppTheme.Dark => true,
            AppTheme.Light => false,
            _ => SystemControl.IsDarkMode(),
        };

        foreach (var (key, value) in Colours)
            Application.Current.Resources[key] = Frozen((Color)ColorConverter.ConvertFromString(IsDark ? value.Dark : value.Light));

        foreach (Window window in Application.Current.Windows) ApplyTitleBar(window);
        Changed?.Invoke();
    }

    /// <summary>
    /// A mode colour chosen for the dark marker, made strong enough to read on a light page.
    /// </summary>
    public static SolidColorBrush Mode(string hex)
    {
        var colour = (Color)ColorConverter.ConvertFromString(hex);
        if (IsDark) return Frozen(colour);
        // Darken until it stands out against white.
        double Luminance(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255;
        while (Luminance(colour) > 0.42)
            colour = Color.FromRgb((byte)(colour.R * 0.92), (byte)(colour.G * 0.92), (byte)(colour.B * 0.92));
        return Frozen(colour);
    }

    private static SolidColorBrush Frozen(Color colour)
    {
        var brush = new SolidColorBrush(colour);
        brush.Freeze();
        return brush;
    }

    /// <summary>Asks Windows to draw this window's title bar to match.</summary>
    public static void ApplyTitleBar(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == 0) return;
        var dark = IsDark ? 1 : 0;
        DwmSetWindowAttribute(handle, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
