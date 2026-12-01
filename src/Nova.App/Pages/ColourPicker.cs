using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Shapes;
using Nova.Core.Data;

namespace Nova.App.Pages;

/// <summary>
/// One dot showing the colour in use. Clicking it opens a grid of colours, the default first, with a
/// box for any other colour code.
/// </summary>
internal static class ColourPicker
{
    /// <param name="name">What the colour is of, for screen readers.</param>
    /// <param name="chosen">Called with "#RRGGBB" when another colour is picked.</param>
    public static Button Create(string name, string current, string standard, Action<string> chosen)
    {
        var arrow = new System.Windows.Shapes.Path
        {
            Data = System.Windows.Media.Geometry.Parse("M0,0 L4,4 L8,0"),
            StrokeThickness = 1.4,
            Width = 9,
            Height = 6,
            Margin = new Thickness(7, 1, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        arrow.SetResourceReference(Shape.StrokeProperty, "Muted");

        var button = new Button
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Dot(current, 16, false), arrow } },
            Padding = new Thickness(9, 7, 9, 7),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Change the colour",
        };
        System.Windows.Automation.AutomationProperties.SetName(button, $"{name} colour, {current}");

        var popup = new Popup
        {
            PlacementTarget = button,
            Placement = PlacementMode.Bottom,
            VerticalOffset = 4,
            StaysOpen = false,
            AllowsTransparency = true,
        };
        // While the grid is open, a press on the dot counts as a press outside the grid, which closes
        // it. The dot must not also take that press, or it would open it straight away again.
        popup.Opened += (_, _) => button.IsHitTestVisible = false;
        popup.Closed += (_, _) => button.Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Input, () => button.IsHitTestVisible = true);
        button.Click += (_, _) =>
        {
            // From the keyboard, the same button closes what it opened.
            if (popup.IsOpen)
            {
                popup.IsOpen = false;
                return;
            }

            // Made afresh each time, so it shows what is chosen now.
            popup.Child = Choices(name, current, standard, colour =>
            {
                popup.IsOpen = false;
                if (!colour.Equals(current, StringComparison.OrdinalIgnoreCase)) chosen(colour);
            });
            popup.IsOpen = true;
        };
        return button;
    }

    /// <summary>What opens under the dot.</summary>
    internal static Border Choices(string name, string current, string standard, Action<string> chosen)
    {
        var grid = new UniformGrid { Columns = 6 };
        foreach (var colour in Settings.Palette(standard))
        {
            var swatch = Ui.Button("", () => chosen(colour), "Link");
            swatch.Content = Dot(colour, 20, colour.Equals(current, StringComparison.OrdinalIgnoreCase));
            swatch.Padding = new Thickness(4);
            if (colour.Equals(standard, StringComparison.OrdinalIgnoreCase)) swatch.ToolTip = "Default";
            System.Windows.Automation.AutomationProperties.SetName(swatch, $"{name} {colour}");
            grid.Children.Add(swatch);
        }

        var box = new TextBox { Text = current, MinWidth = 100 };
        box.ToolTip = "Any colour, as #RRGGBB";
        System.Windows.Automation.AutomationProperties.SetName(box, name + " colour code");

        // A code that is not a colour is put back as it was.
        void Enter()
        {
            var value = box.Text.Trim();
            if (!value.StartsWith('#')) value = "#" + value;
            if (Settings.IsColour(value)) chosen(value.ToUpperInvariant());
            else box.Text = current;
        }

        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Enter();
        };
        box.LostKeyboardFocus += (_, _) =>
        {
            if (!box.Text.Trim().Equals(current, StringComparison.OrdinalIgnoreCase)) Enter();
        };

        var preview = Dot(current, 24, false);
        preview.Margin = new Thickness(4, 0, 10, 0);
        var line = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(preview, Dock.Left);
        line.Children.Add(preview);
        line.Children.Add(box);

        var card = new Border
        {
            Child = new StackPanel { Children = { grid, line } },
            Padding = new Thickness(10),
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Width = 214,
        };
        card.SetResourceReference(Border.BackgroundProperty, "Surface");
        card.SetResourceReference(Border.BorderBrushProperty, "Line");
        card.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Text");
        return card;
    }

    private static Ellipse Dot(string colour, double size, bool picked)
    {
        var dot = new Ellipse
        {
            Width = size,
            Height = size,
            Fill = Overlay.PillWindow.Brush(colour),
            StrokeThickness = picked ? 2.5 : 1,
            VerticalAlignment = VerticalAlignment.Center,
        };
        // The ring marks the one in use; a faint edge keeps pale colours from vanishing.
        dot.SetResourceReference(Shape.StrokeProperty, picked ? "Text" : "Line");
        return dot;
    }
}
