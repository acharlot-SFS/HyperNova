using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nova.App.Pages;

/// <summary>
/// Shows its child as it is where there is height for it, and otherwise a little smaller, so that
/// none of it is ever cut off.
/// </summary>
internal sealed class ShrinkToFit : Decorator
{
    private const double Breathing = 36; // kept above and below when space is short
    private double _needs;

    protected override Size MeasureOverride(Size available)
    {
        if (Child is null) return default;
        Child.Measure(new Size(available.Width, double.PositiveInfinity));
        _needs = Child.DesiredSize.Height + Breathing;
        // It asks for no height of its own: it takes what the window gives it.
        var height = double.IsInfinity(available.Height) ? _needs : 0;
        return new Size(Child.DesiredSize.Width, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        if (Child is null) return final;
        var scale = _needs > 0 ? Math.Min(1, final.Height / _needs) : 1;
        // Laid out at the height it wants, then drawn (and clicked) smaller about its top middle.
        Child.Arrange(new Rect(0, 0, final.Width, scale < 1 ? _needs : final.Height));
        Child.RenderTransform = scale < 1 ? new ScaleTransform(scale, scale, final.Width / 2, 0) : Transform.Identity;
        return final;
    }
}
