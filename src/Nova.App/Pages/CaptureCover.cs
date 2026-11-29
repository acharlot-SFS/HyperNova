using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Nova.App.Pages;

/// <summary>
/// Covers the window while Nova waits for a new button, so there is no mistaking that the next
/// keys pressed are the ones it will take.
/// </summary>
internal sealed class CaptureCover : Grid
{
    private readonly TextBox _title = Centred("Press your new button", "PageTitle");
    private readonly Border _keys = new() { MinHeight = 76, Margin = new Thickness(0, 18, 0, 14) };
    private readonly TextBox _hint = Centred("Hold one key, or up to four together, then let go. " +
        "A middle or side mouse button works too.", "Body");
    private readonly Button _cancel;
    private readonly Border _glow = new() { BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(18) };

    public CaptureCover(Action cancel)
    {
        // Dims everything behind, and takes the clicks meant for it.
        Background = new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0));

        _cancel = Ui.Button("Cancel (Esc)", cancel);
        _cancel.HorizontalAlignment = HorizontalAlignment.Center;
        _cancel.Margin = new Thickness(0, 18, 0, 0);
        Waiting();

        var card = new Border
        {
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(34, 30, 34, 26),
            Child = new StackPanel { Children = { _title, _keys, _hint, _cancel } },
        };
        card.SetResourceReference(Border.BackgroundProperty, "Surface");
        _glow.SetResourceReference(Border.BorderBrushProperty, "Accent");
        _glow.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.25, TimeSpan.FromSeconds(0.8))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
        });

        Children.Add(new Grid
        {
            Width = 480,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { card, _glow },
        });
        _glow.IsHitTestVisible = false;
    }

    // Nothing pressed yet.
    private void Waiting()
    {
        var waiting = Centred("Waiting for keys\u2026", "Hint");
        waiting.VerticalAlignment = VerticalAlignment.Center;
        _keys.Child = waiting;
    }

    /// <summary>Shows the keys as they go down.</summary>
    public void Holding(string name) => _keys.Child = Keycap.Of(name, 24);

    /// <summary>The button has been taken, or could not be.</summary>
    public void Finished(string title, string? name, string hint)
    {
        _title.Text = title;
        if (name is not null) Holding(name);
        _hint.Text = hint;
        _cancel.Visibility = Visibility.Hidden;
        _glow.BeginAnimation(OpacityProperty, null);
    }

    private static TextBox Centred(string text, string style)
    {
        var box = Ui.Text(text, style);
        box.TextAlignment = TextAlignment.Center;
        box.TextWrapping = TextWrapping.Wrap;
        return box;
    }
}
