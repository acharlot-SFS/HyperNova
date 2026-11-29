using System.Windows;
using System.Windows.Media;

namespace Nova.App.Pages;

/// <summary>The edge of a planet across the foot of a card, following the card's rounded corners.</summary>
internal sealed class PlanetGround : FrameworkElement
{
    public const double Rise = 34; // how far the middle stands above the two ends
    private const double Corner = 13;
    private readonly Brush _ground, _edge;

    public PlanetGround(SolidColorBrush colour)
    {
        var tint = colour.Color;
        tint.A = 0x26;
        _ground = new SolidColorBrush(tint);
        _edge = colour;
        IsHitTestVisible = false;
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var (width, height) = (ActualWidth, ActualHeight);
        if (width <= 2 * Corner || height <= Rise + Corner) return;

        var ground = new StreamGeometry();
        using (var path = ground.Open())
        {
            path.BeginFigure(new Point(0, Rise), true, true);
            path.QuadraticBezierTo(new Point(width / 2, -Rise), new Point(width, Rise), false, false);
            path.LineTo(new Point(width, height - Corner), false, false);
            path.ArcTo(new Point(width - Corner, height), new Size(Corner, Corner), 0, false, SweepDirection.Clockwise, false, false);
            path.LineTo(new Point(Corner, height), false, false);
            path.ArcTo(new Point(0, height - Corner), new Size(Corner, Corner), 0, false, SweepDirection.Clockwise, false, false);
        }

        drawing.DrawGeometry(_ground, null, ground);

        var line = new StreamGeometry();
        using (var path = line.Open())
        {
            path.BeginFigure(new Point(0, Rise), false, false);
            path.QuadraticBezierTo(new Point(width / 2, -Rise), new Point(width, Rise), true, true);
        }

        drawing.DrawGeometry(null, new Pen(_edge, 2), line);
    }
}

/// <summary>A few stars, always in the same places.</summary>
internal sealed class Stars : FrameworkElement
{
    // Across and down as shares of the room, and the radius.
    private static readonly (double X, double Y, double Size)[] Places =
    [
        (0.09, 0.05, 1.5), (0.26, 0.11, 1), (0.85, 0.045, 1.2), (0.92, 0.18, 1.6), (0.07, 0.25, 1),
        (0.78, 0.12, 1), (0.14, 0.40, 1.3), (0.91, 0.39, 1), (0.50, 0.028, 1),
    ];

    public Stars() => IsHitTestVisible = false;

    protected override void OnRender(DrawingContext drawing)
    {
        if (TryFindResource("Text") is not SolidColorBrush text) return;
        var brush = new SolidColorBrush(text.Color) { Opacity = 0.45 };
        foreach (var (x, y, size) in Places)
            drawing.DrawEllipse(brush, null, new Point(x * ActualWidth, y * ActualHeight), size, size);
    }
}
