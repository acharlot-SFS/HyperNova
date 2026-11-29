using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace Nova.App.Pages;

/// <summary>A key's name drawn as a key, with the Windows key shown by its four panes.</summary>
internal static class Keycap
{
    public static Border Of(string key, double size = 15)
    {
        var cap = new Border
        {
            Child = key.Contains(AppServices.WindowsKey) ? WithWindowsIcon(key, size) : Plain(key, size),
            BorderThickness = new Thickness(1.5, 1.5, 1.5, 3),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(size * 0.6, 2, size * 0.6, 3),
            Margin = new Thickness(2, 4, 2, 4),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        cap.SetResourceReference(Border.BorderBrushProperty, "Line");
        return cap;
    }

    private static FrameworkElement Plain(string key, double size)
    {
        var name = Ui.Text(key);
        name.FontSize = size;
        name.FontWeight = FontWeights.SemiBold;
        name.TextAlignment = TextAlignment.Center;
        name.TextWrapping = TextWrapping.Wrap; // a four-key combination can be wider than its card
        return name;
    }

    // A text box cannot hold a drawing, so a name with the Windows key in it is a text block.
    private static FrameworkElement WithWindowsIcon(string key, double size)
    {
        var name = new TextBlock
        {
            FontSize = size,
            FontWeight = FontWeights.SemiBold,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };
        name.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        System.Windows.Automation.AutomationProperties.SetName(name, key.Replace(AppServices.WindowsKey, "Windows"));

        name.Inlines.AddRange(Inlines(key, name, size * 0.86));
        return name;
    }

    /// <summary>A key that sits in a line of text like a word, its name level with the words around it.</summary>
    public static Border InLine(string key)
    {
        // Its own line height: the paragraph's taller one would push the name to the top of the box.
        var words = new TextBlock
        {
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            LineHeight = double.NaN,
            LineStackingStrategy = LineStackingStrategy.MaxHeight,
        };
        words.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        words.Inlines.AddRange(Inlines(key, words, 10));
        var cap = new Border
        {
            Child = words,
            BorderThickness = new Thickness(1.5, 1.5, 1.5, 2.5),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 2, 7, 1),
            Margin = new Thickness(1, 0, 1, -7),
        };
        cap.SetResourceReference(Border.BorderBrushProperty, "Line");
        return cap;
    }

    /// <summary>A line for somewhere that takes any element, with the Windows key drawn small.</summary>
    public static TextBlock Line(string sentence, double size)
    {
        var line = new TextBlock { FontSize = size, TextWrapping = TextWrapping.Wrap };
        line.Inlines.AddRange(Inlines(sentence, line, size * Blended));
        return line;
    }

    /// <summary>The icon's height against the text's: that of a capital letter, so it sits in the line.</summary>
    public const double Blended = 0.7;

    /// <summary>
    /// The words, with the four panes drawn wherever the Windows key is named, in whatever colour
    /// <paramref name="owner"/> writes its words.
    /// </summary>
    public static List<Inline> Inlines(string words, FrameworkElement owner, double icon)
    {
        var inlines = new List<Inline>();
        var parts = words.Split(AppServices.WindowsKey);
        for (var i = 0; i < parts.Length; i++)
        {
            if (i > 0)
            {
                var panes = new Path
                {
                    Data = Geometry.Parse("M0,0H6V6H0Z M7,0H13V6H7Z M0,7H6V13H0Z M7,7H13V13H7Z"),
                    Width = icon,
                    Height = icon,
                    Stretch = Stretch.Uniform,
                    // A solid square looks crowded against the word before it, so it gets a
                    // little more room on that side.
                    Margin = parts[i - 1].Length > 0 ? new Thickness(2, 0, 0.7, 0) : new Thickness(0, 0, 0.7, 0),
                };
                panes.SetBinding(Shape.FillProperty, new System.Windows.Data.Binding("Foreground")
                {
                    Source = owner,
                });
                System.Windows.Automation.AutomationProperties.SetName(panes, "Windows");
                // The big key's icon sits on the middle of the line; in a sentence, on the baseline.
                inlines.Add(new InlineUIContainer(panes)
                {
                    BaselineAlignment = owner is TextBlock { FontWeight: var w } && w == FontWeights.SemiBold
                        ? BaselineAlignment.Center
                        : BaselineAlignment.Baseline,
                });
            }

            inlines.Add(new Run(parts[i]));
        }

        return inlines;
    }
}
