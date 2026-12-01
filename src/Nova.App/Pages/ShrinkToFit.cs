using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nova.App.Pages;

/// <summary>
/// Shows its child as it is where there is height for it. Otherwise only the part given as
/// <see cref="Gives"/> is made smaller, so the words keep their size; and should even that not be
/// enough, the whole is drawn smaller rather than cut off.
/// </summary>
internal sealed class ShrinkToFit : Decorator
{
    private const double Breathing = 28;  // kept above and below when space is short
    private const double Smallest = 0.35; // of the part that gives, before everything else must

    private readonly ScaleTransform _scale = new(1, 1);
    private FrameworkElement? _gives;
    private double _needs;

    /// <summary>The picture inside the child that makes room. It needs a height of its own.</summary>
    public required FrameworkElement Gives
    {
        init
        {
            _gives = value;
            value.LayoutTransform = _scale;
        }
    }

    protected override Size MeasureOverride(Size available)
    {
        if (Child is null) return default;
        Remeasure(available.Width);
        if (_gives is { Height: > 0 } gives && !double.IsInfinity(available.Height))
        {
            // What everything else takes, and so what is left for the part that gives.
            var rest = Child.DesiredSize.Height - gives.DesiredSize.Height + Breathing;
            var scale = Math.Clamp((available.Height - rest) / gives.Height, Smallest, 1);
            if (Math.Abs(scale - _scale.ScaleY) > 0.001)
            {
                _scale.ScaleX = _scale.ScaleY = scale;
                Remeasure(available.Width);
            }
        }

        _needs = Child.DesiredSize.Height + Breathing;
        // It asks for no height of its own: it takes what the window gives it.
        var height = double.IsInfinity(available.Height) ? _needs : 0;
        return new Size(Child.DesiredSize.Width, height);
    }

    // The child is not otherwise measured again until a later pass, so its size would be out of date.
    private void Remeasure(double width)
    {
        Child.InvalidateMeasure();
        Child.Measure(new Size(width, double.PositiveInfinity));
    }

    protected override Size ArrangeOverride(Size final)
    {
        if (Child is null) return final;
        var whole = _needs > 0 ? Math.Min(1, final.Height / _needs) : 1;
        // Laid out at the height it wants, then drawn (and clicked) smaller about its top middle.
        Child.Arrange(new Rect(0, 0, final.Width, whole < 1 ? _needs : final.Height));
        Child.RenderTransform = whole < 1 ? new ScaleTransform(whole, whole, final.Width / 2, 0) : Transform.Identity;
        return final;
    }
}
