using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Nova.Engine.Windows;

/// <summary>
/// A picture of one window with a number on each thing that can be pressed, for a model that can
/// look. It is held in memory only and never written anywhere by Nova.
/// </summary>
public static partial class WindowPicture
{
    private const double Widest = 1280;

    /// <summary>
    /// PNG of the window with <paramref name="marks"/> (in screen pixels) numbered from 1, or null if
    /// the window would not draw itself.
    /// </summary>
    public static byte[]? Numbered(nint window, IReadOnlyList<Rect> marks)
    {
        if (!Native.GetWindowRect(window, out var frame)) return null;
        int width = frame.Right - frame.Left, height = frame.Bottom - frame.Top;
        if (width <= 0 || height <= 0) return null;

        return StaThread.Run(() =>
        {
            var picture = Capture(window, width, height);
            return picture is null ? null : Draw(picture, marks, frame.Left, frame.Top);
        });
    }

    /// <summary>The numbers drawn over a picture; <paramref name="left"/> and <paramref name="top"/> are where it begins.</summary>
    public static byte[] Draw(BitmapSource picture, IReadOnlyList<Rect> marks, double left, double top)
    {
        var scale = Math.Min(1, Widest / picture.PixelWidth);
        int width = (int)(picture.PixelWidth * scale), height = (int)(picture.PixelHeight * scale);
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawImage(picture, new Rect(0, 0, width, height));
            var edge = new Pen(Brushes.Red, 1.5);
            var face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
            for (var i = 0; i < marks.Count; i++)
            {
                var box = new Rect((marks[i].Left - left) * scale, (marks[i].Top - top) * scale,
                    marks[i].Width * scale, marks[i].Height * scale);
                drawing.DrawRectangle(null, edge, box);
                var number = new FormattedText((i + 1).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, face, 15, Brushes.White, 1);
                // Above the box where there is room, so the thing itself stays visible.
                var tag = new Rect(Math.Max(0, box.Left), box.Top >= 18 ? box.Top - 18 : box.Top, number.Width + 6, 18);
                drawing.DrawRectangle(Brushes.Red, null, tag);
                drawing.DrawText(number, new Point(tag.Left + 3, tag.Top - 1));
            }
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    // The window draws itself, so nothing lying over it gets into the picture.
    private static BitmapSource? Capture(nint window, int width, int height)
    {
        var screen = GetDC(0);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, width, height);
        try
        {
            var before = SelectObject(memory, bitmap);
            var drawn = PrintWindow(window, memory, 2 /* including what the graphics card draws */);
            SelectObject(memory, before);
            if (!drawn) return null;
            var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(0, screen);
        }
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint window);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint window, nint dc);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PrintWindow(nint window, nint dc, uint flags);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleDC(nint dc);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleBitmap(nint dc, int width, int height);

    [LibraryImport("gdi32.dll")]
    private static partial nint SelectObject(nint dc, nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(nint dc);
}
