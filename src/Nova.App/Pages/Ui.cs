using System.Windows;
using System.Windows.Controls;

namespace Nova.App.Pages;

/// <summary>Small builders, so every page is laid out the same way.</summary>
internal static class Ui
{
    /// <summary>The space between cards and between columns.</summary>
    public const double Gap = 18;

    /// <summary>Words on a page. They can be highlighted and copied.</summary>
    public static TextBox Text(string text, string style = "Body")
    {
        var box = new TextBox { Text = text };
        box.SetResourceReference(FrameworkElement.StyleProperty, style + "Text");
        return box;
    }

    /// <summary>A word to be said, as it is written on screen: with a capital.</summary>
    public static string Said(string word) =>
        string.Join(' ', word.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpper(w[0]) + w[1..]));

    /// <summary>A file size as people say it.</summary>
    public static string FileSize(long bytes) =>
        bytes >= 1_000_000_000 ? $"{bytes / 1_073_741_824.0:0.0} GB" : $"{bytes / 1_048_576.0:0} MB";

    /// <summary>Where a download has got to.</summary>
    public static string Downloading(Nova.Engine.Speech.DownloadProgress progress) =>
        progress.Stage == "Downloading"
            ? $"{FileSize(progress.Received)} of {FileSize(progress.Total)} downloaded"
            : $"{progress.Stage}\u2026";

    /// <summary>
    /// Like <see cref="Text"/>, for a sentence that may name the Windows key: that is drawn as a
    /// small icon, which a text box cannot hold, so such a sentence goes in a rich text box.
    /// </summary>
    public static Control Sentence(string text, string style = "Body")
    {
        if (!text.Contains(AppServices.WindowsKey)) return Text(text, style);

        var box = new RichTextBox();
        box.SetResourceReference(FrameworkElement.StyleProperty, style + "Sentence");
        var size = style == "Hint" ? 13.5 : 15;
        var paragraph = new System.Windows.Documents.Paragraph { Margin = default };
        paragraph.Inlines.AddRange(Keycap.Inlines(text, box, size * Keycap.Blended));
        box.Document = new System.Windows.Documents.FlowDocument(paragraph)
        {
            PagePadding = default,
            TextAlignment = TextAlignment.Left,
        };
        return box;
    }

    /// <summary>
    /// For a one-line preview of something long. A text box cannot trim with dots by itself.
    /// </summary>
    public static string Preview(string text, int most)
    {
        var line = text.Replace("\r", "").Replace("\n", " ");
        return line.Length <= most ? line : line[..(most - 1)].TrimEnd() + "…";
    }

    public static Border Card(UIElement child)
    {
        var card = new Border { Child = child };
        card.SetResourceReference(FrameworkElement.StyleProperty, "Card");
        return card;
    }

    /// <summary>A titled card. Returns the card and the stack its contents go in.</summary>
    public static (Border Card, StackPanel Body) Titled(string title, string hint = "")
    {
        var body = new StackPanel();
        var heading = Text(title, "Heading");
        heading.Margin = new Thickness(0, 0, 0, hint.Length > 0 ? 2 : 8);
        body.Children.Add(heading);
        if (hint.Length > 0)
        {
            var explanation = Text(hint, "Hint");
            explanation.Margin = new Thickness(0, 0, 0, 10);
            body.Children.Add(explanation);
        }

        return (Card(body), body);
    }

    public static StackPanel Section(Panel parent, string title)
    {
        var (card, body) = Titled(title);
        parent.Children.Add(card);
        return body;
    }

    /// <summary>Side by side. A width of 0 takes an equal share of what is left.</summary>
    public static Grid Columns(params (UIElement Content, double Width)[] columns)
    {
        var grid = new Grid();
        for (var i = 0; i < columns.Length; i++)
        {
            if (i > 0) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gap) });
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = columns[i].Width > 0 ? new GridLength(columns[i].Width) : new GridLength(1, GridUnitType.Star),
            });
            Grid.SetColumn(columns[i].Content, i * 2);
            grid.Children.Add(columns[i].Content);
        }

        return grid;
    }

    public static Button Button(string label, Action click, string style = "")
    {
        var button = new Button { Content = label, VerticalAlignment = VerticalAlignment.Center };
        if (style.Length > 0) button.SetResourceReference(FrameworkElement.StyleProperty, style);
        button.Click += (_, _) => click();
        return button;
    }

    public static CheckBox Switch(bool value, string name, Action<bool> changed)
    {
        var toggle = new CheckBox { IsChecked = value, VerticalAlignment = VerticalAlignment.Center };
        toggle.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
        System.Windows.Automation.AutomationProperties.SetName(toggle, name);
        toggle.Click += (_, _) => changed(toggle.IsChecked == true);
        return toggle;
    }

    public static ComboBox Choice<T>(IEnumerable<(T Value, string Label)> options, T current, string name, Action<T> changed)
    {
        var list = options.ToList();
        var box = new ComboBox { VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        foreach (var (_, label) in list) box.Items.Add(new ComboBoxItem { Content = label });
        box.SelectedIndex = Math.Max(0, list.FindIndex(o => EqualityComparer<T>.Default.Equals(o.Value, current)));
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0) changed(list[box.SelectedIndex].Value);
        };
        return box;
    }

    /// <summary>One line of a list: words on the left, a control on the right, a rule above.</summary>
    public static Border Row(string title, string hint, UIElement? control = null)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Text(title));
        if (hint.Length > 0) words.Children.Add(Text(hint, "Hint"));
        return Line(words, control);
    }

    public static Border Line(UIElement content, UIElement? control = null)
    {
        var row = new DockPanel();
        if (control is FrameworkElement element)
        {
            element.Margin = new Thickness(16, 0, 0, 0);
            DockPanel.SetDock(element, Dock.Right);
            row.Children.Add(element);
        }

        row.Children.Add(content);
        var line = new Border { Child = row, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 11, 0, 11) };
        line.SetResourceReference(Border.BorderBrushProperty, "Line");
        return line;
    }
}
