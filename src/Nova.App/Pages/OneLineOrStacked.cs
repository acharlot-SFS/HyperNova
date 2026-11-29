using System.Windows;
using System.Windows.Controls;

namespace Nova.App.Pages;

/// <summary>
/// Its children side by side if they all fit on one line, otherwise each on a line of its own.
/// Centred either way, so a long key name never leaves a ragged break.
/// </summary>
internal sealed class OneLineOrStacked : Panel
{
    private bool _oneLine;

    protected override Size MeasureOverride(Size available)
    {
        double across = 0, tallest = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            across += child.DesiredSize.Width;
            tallest = Math.Max(tallest, child.DesiredSize.Height);
        }

        _oneLine = across <= available.Width;
        if (_oneLine) return new Size(across, tallest);

        double widest = 0, down = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(available.Width, double.PositiveInfinity));
            widest = Math.Max(widest, child.DesiredSize.Width);
            down += child.DesiredSize.Height;
        }

        return new Size(widest, down);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var x = (final.Width - InternalChildren.Cast<UIElement>().Sum(c => c.DesiredSize.Width)) / 2;
        double y = 0;
        foreach (UIElement child in InternalChildren)
        {
            var size = child.DesiredSize;
            if (_oneLine)
            {
                child.Arrange(new Rect(x, (final.Height - size.Height) / 2, size.Width, size.Height));
                x += size.Width;
            }
            else
            {
                child.Arrange(new Rect((final.Width - size.Width) / 2, y, size.Width, size.Height));
                y += size.Height;
            }
        }

        return final;
    }
}
