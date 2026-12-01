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
    /// <param name="apply">Takes up "#RRGGBB", from a swatch or as soon as a whole code is typed.</param>
    /// <param name="done">Called once the grid is closed, if the colour changed.</param>
    public static Button Create(string name, string current, string standard, Action<string> apply, Action done)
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

        var shown = Dot(current, 16, false);
        var now = current;
        var button = new Button
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { shown, arrow } },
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
            System.Windows.Threading.DispatcherPriority.Input, () =>
            {
                button.IsHitTestVisible = true;
                if (now.Equals(current, StringComparison.OrdinalIgnoreCase)) return;
                current = now;
                done();
            });

        // The dot, and whatever the colour is for, follow at once; the grid stays open.
        void Take(string colour)
        {
            if (colour.Equals(now, StringComparison.OrdinalIgnoreCase)) return;
            now = colour;
            shown.Fill = Overlay.PillWindow.Brush(colour);
            System.Windows.Automation.AutomationProperties.SetName(button, $"{name} colour, {colour}");
            apply(colour);
        }
        button.Click += (_, _) =>
        {
            // From the keyboard, the same button closes what it opened.
            if (popup.IsOpen)
            {
                popup.IsOpen = false;
                return;
            }

            // Made afresh each time, so it shows what is chosen now.
            popup.Child = Choices(name, now, standard, picked: colour =>
            {
                Take(colour);
                popup.IsOpen = false;
            }, typed: Take, finished: () => popup.IsOpen = false);
            popup.IsOpen = true;
        };
        return button;
    }

    /// <summary>What opens under the dot.</summary>
    /// <param name="picked">A swatch was clicked.</param>
    /// <param name="typed">The code box holds a whole colour, perhaps still being typed in.</param>
    /// <param name="finished">Enter was pressed on a colour.</param>
    internal static Border Choices(string name, string current, string standard, Action<string> picked,
        Action<string>? typed = null, Action? finished = null)
    {
        var grid = new UniformGrid { Columns = 6 };
        var swatches = new List<(string Colour, Ellipse Dot)>();
        foreach (var colour in Settings.Palette(standard))
        {
            var swatch = Ui.Button("", () => picked(colour), "Link");
            var dot = Dot(colour, 20, false);
            Mark(dot, colour.Equals(current, StringComparison.OrdinalIgnoreCase));
            swatches.Add((colour, dot));
            swatch.Content = dot;
            swatch.Padding = new Thickness(4);
            if (colour.Equals(standard, StringComparison.OrdinalIgnoreCase)) swatch.ToolTip = "Default";
            System.Windows.Automation.AutomationProperties.SetName(swatch, $"{name} {colour}");
            grid.Children.Add(swatch);
        }

        var box = new TextBox { Text = current, MinWidth = 100 };
        box.ToolTip = "Any colour, as #RRGGBB";
        System.Windows.Automation.AutomationProperties.SetName(box, name + " colour code");
        var preview = Dot(current, 24, false);
        preview.Margin = new Thickness(4, 0, 10, 0);

        // The colour the box spells out, with or without its "#", or null while it is not whole.
        string? Written()
        {
            var value = box.Text.Trim();
            if (!value.StartsWith('#')) value = "#" + value;
            return Settings.IsColour(value) ? value.ToUpperInvariant() : null;
        }

        var last = current;
        box.TextChanged += (_, _) =>
        {
            if (Written() is not { } colour) return;
            last = colour;
            preview.Fill = Overlay.PillWindow.Brush(colour);
            foreach (var (offered, dot) in swatches) Mark(dot, offered.Equals(colour, StringComparison.OrdinalIgnoreCase));
            typed?.Invoke(colour);
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Written() is not null) finished?.Invoke();
        };
        // A code left unfinished goes back to the colour in use.
        box.LostKeyboardFocus += (_, _) =>
        {
            if (Written() is null) box.Text = last;
        };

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

    // The ring marks the one in use; a faint edge keeps pale colours from vanishing.
    private static void Mark(Ellipse dot, bool picked)
    {
        dot.StrokeThickness = picked ? 2.5 : 1;
        dot.SetResourceReference(Shape.StrokeProperty, picked ? "Text" : "Line");
    }

    private static Ellipse Dot(string colour, double size, bool picked)
    {
        var dot = new Ellipse
        {
            Width = size,
            Height = size,
            Fill = Overlay.PillWindow.Brush(colour),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Mark(dot, picked);
        return dot;
    }
}
