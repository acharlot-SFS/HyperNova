using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace Nova.App.Pages;

/// <summary>
/// The fuller account of how Nova is used, behind "More details" on Home: a row for each subject,
/// read left to right as three things and what each one gets you. A key to press is drawn as a
/// key, a word to say sits in a tinted bubble, and anything else to do has a small picture.
/// </summary>
public sealed class GuidePage : UserControl, IPage
{
    private const string Microphone = "M9,2 H15 V12 A3,3 0 0 1 9,12 Z M5,11 A7,7 0 0 0 19,11 M12,18 V22 M8,22 H16";
    private const string Endless = "M7,8 C3,8 3,16 7,16 C11,16 13,8 17,8 C21,8 21,16 17,16 C13,16 11,8 7,8 Z";
    private const string Arrow = "M5,3 L5,19 L9.3,15 L12.2,21.2 L15.2,19.8 L12.3,13.8 L18.2,13.6 Z";
    private const string Keys = "M3,6 H21 V18 H3 Z M7,10 H7.1 M11,10 H11.1 M15,10 H15.1 M8,14 H16";
    private const string Around = "M4,12 A8,8 0 1 0 7,5.8 M7,2 V6.5 H11.5";
    private const string Information = "M12,3 A9,9 0 1 0 12,21 A9,9 0 1 0 12,3 M12,11 V16 M12,7.5 H12.1";
    private const string LetGo = "M12,15 V4 M7,9 L12,4 L17,9 M5,20 H19";
    private const string Twice = "M3,9 L9,15 M9,9 L3,15 M13,9 C13,5 21,5 21,9 C21,12 13,17 13,19 H21";
    private const string Pausing = "M9,5 V19 M15,5 V19";
    private const string Speaking = "M4,10 V14 M8,6 V18 M12,9 V15 M16,4 V20 M20,10 V14";
    private const string Broken = "M8,7 H10 M14,7 H16 M20,9 L21,11 M21,13 L20,15 M16,17 H14 M10,17 H8 M4,15 L3,13 M3,11 L4,9";
    private const string Book = "M12,6 C9,4 6,4 3,5 V19 C6,18 9,18 12,20 C15,18 18,18 21,19 V5 C18,4 15,4 12,6 Z M12,6 V20";

    private const double Wide = 1300, WideNames = 330, NarrowNames = 255;

    private readonly AppServices _services;
    private readonly Action _back;
    private readonly Action _showCommands;
    private readonly StackPanel _panel = new();
    private readonly List<ColumnDefinition> _names = [];

    public GuidePage(AppServices services, Action back, Action showCommands)
    {
        _services = services;
        _back = back;
        _showCommands = showCommands;
        Content = _panel;
        SizeChanged += (_, e) =>
        {
            if (e.WidthChanged) Widen(e.NewSize.Width);
        };
    }

    private void Widen(double width)
    {
        foreach (var column in _names) column.Width = new GridLength(width >= Wide ? WideNames : NarrowNames);
    }

    // The first line of a step: what to press, say or do.
    private sealed record Step(Func<FrameworkElement> What, string Result);

    public void Refresh()
    {
        var settings = _services.Settings;
        var key = AppServices.KeyName(settings.PushToTalkKey);
        var scribe = Theme.Mode(settings.VoiceColour);
        var nova = Theme.Mode(settings.CommandColour);
        var amber = (SolidColorBrush)FindResource("Warn");
        var scribeWord = Ui.Said(settings.TypingWord);
        var novaWord = Ui.Said(settings.CommandWord);

        _panel.Children.Clear();
        _names.Clear();

        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var home = Ui.Button("← Back to Home", _back, "Link");
        home.Margin = new Thickness(0, 0, 8, 0);
        buttons.Children.Add(home);
        buttons.Children.Add(Ui.Button("See all commands", _showCommands));
        DockPanel.SetDock(buttons, Dock.Right);
        top.Children.Add(buttons);
        top.Children.Add(Ui.Text("More about using Nova", "PageTitle"));
        _panel.Children.Add(top);

        Func<FrameworkElement> Key() => () => Keycap.Of(key, 13);
        Func<FrameworkElement> Word(string word, SolidColorBrush colour) => () => Bubble(word, colour);
        Func<FrameworkElement> Do(string picture, string label, SolidColorBrush colour) => () => Action(Picture(picture, colour, 18), label, colour);

        Section(Microphone, scribe, "Scribe Mode", "Talk, and it types.", null,
            new(Key(), "Hold it and talk"),
            new(Do(LetGo, "Release", scribe), "Your words appear"),
            new(() => Action(Logo(scribe), "Hold the logo", scribe), "Works like the key"));
        Section(Endless, scribe, "Hands-free", "Keep talking, hold nothing.", "Turns itself off after 2 quiet minutes.",
            new(() => Action(Picture(Twice, scribe, 18), "Double-tap", scribe, Keycap.Of(key, 13)), "Starts listening"),
            new(Do(Pausing, "Pause", scribe), "Words are typed"),
            new(() => TapOrCross(key, scribe), "Stops"));
        Section(Arrow, nova, "Nova Mode", "Talk, and it runs your PC.", null,
            new(Word(novaWord, nova), "Switches on"),
            new(Do(Speaking, "Speak, then pause", nova), "The command runs"),
            new(Word(scribeWord, scribe), "Back to typing"));
        Section(Keys, nova, "Typing in Nova Mode", "No need to switch back.", null,
            new(Word("Type …", nova), "Types your words"),
            new(Word("Send It", nova), "Presses Enter"),
            new(Word("Type", nova), "Next sentence is typed"));
        Section(Around, nova, "Follow-ups", "Nova remembers for a minute.", "Forgotten if you click or change windows.",
            new(Word("Close It", nova), "Closes what you opened"),
            new(Word("Bring It Back", nova), "Reopens the tab"),
            new(Word("Do That Again", nova), "Repeats it"));
        Section(Information, amber, "Good to know", "Worth a glance.", null,
            new(Word("Yes", amber), "Confirms a risky step"),
            new(Do(Broken, "Dashed outline", amber), "Mic is not ready yet"),
            new(Do(Book, "Words tab", amber), "Teach Nova names and spellings"));

        Widen(ActualWidth);
    }

    private void Section(string picture, SolidColorBrush colour, string title, string about, string? note, params Step[] steps)
    {
        var row = new Grid();
        var names = new ColumnDefinition { Width = new GridLength(NarrowNames) };
        _names.Add(names);
        row.ColumnDefinitions.Add(names);
        foreach (var _ in steps) row.ColumnDefinitions.Add(new ColumnDefinition());

        var badge = new Border
        {
            Width = 46,
            Height = 46,
            CornerRadius = new CornerRadius(23),
            Background = Tint(colour, 0x2A),
            Child = Picture(picture, colour, 23),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var words = new StackPanel { Margin = new Thickness(14, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Ui.Text(title, "Heading"));
        words.Children.Add(Ui.Text(about, "Hint"));
        if (note is not null)
        {
            var small = Ui.Text(note, "Hint");
            small.FontSize = 12;
            small.Foreground = colour;
            small.Margin = new Thickness(0, 3, 0, 0);
            words.Children.Add(small);
        }

        var head = new DockPanel();
        DockPanel.SetDock(badge, Dock.Left);
        head.Children.Add(badge);
        head.Children.Add(words);
        row.Children.Add(head);

        for (var i = 0; i < steps.Length; i++)
        {
            var made = steps[i].What();
            made.HorizontalAlignment = HorizontalAlignment.Left;
            made.VerticalAlignment = VerticalAlignment.Center;
            var result = Ui.Text(steps[i].Result);
            result.Margin = new Thickness(1, 9, 0, 0);
            var step = new Border
            {
                // Every first line is at least this tall, so what follows sits level across the row.
                Child = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Children = { new Border { Child = made, MinHeight = 34 }, result },
                },
                BorderThickness = new Thickness(1, 0, 0, 0),
                Padding = new Thickness(18, 2, 4, 2),
            };
            step.SetResourceReference(Border.BorderBrushProperty, "Line");
            Grid.SetColumn(step, i + 1);
            row.Children.Add(step);
        }

        var edge = new Border { Height = 4, Background = colour, CornerRadius = new CornerRadius(13, 13, 0, 0) };
        var body = new DockPanel();
        DockPanel.SetDock(edge, Dock.Top);
        body.Children.Add(edge);
        body.Children.Add(new Border { Child = row, Padding = new Thickness(18, 13, 18, 13) });

        var card = new Border
        {
            Child = body,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Margin = new Thickness(0, 0, 0, 12),
        };
        card.SetResourceReference(Border.BackgroundProperty, "Surface");
        card.SetResourceReference(Border.BorderBrushProperty, "Line");
        _panel.Children.Add(card);
    }

    // A word to say.
    private static Border Bubble(string word, SolidColorBrush colour) => new()
    {
        Child = new TextBlock { Text = "“" + word + "”", FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = colour },
        Background = Tint(colour, 0x24),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(10, 4, 10, 5),
    };

    // Something to do, with its picture, and the key it is done with if there is one.
    private static WrapPanel Action(FrameworkElement picture, string label, SolidColorBrush colour, FrameworkElement? key = null)
    {
        picture.Margin = new Thickness(0, 0, 9, 0);
        var row = new WrapPanel { Children = { picture, Words(label, colour) } };
        if (key is not null)
        {
            key.Margin = new Thickness(9, 0, 0, 0);
            row.Children.Add(key);
        }

        return row;
    }

    // "Tap [key] or ×": how hands-free is ended.
    private static WrapPanel TapOrCross(string key, SolidColorBrush colour)
    {
        var cap = Keycap.Of(key, 13);
        cap.Margin = new Thickness(9, 0, 9, 0);
        return new WrapPanel { Children = { Words("Tap", colour), cap, Words("or ×", colour) } };
    }

    private static TextBox Words(string label, SolidColorBrush colour)
    {
        var name = Ui.Text(label);
        name.FontWeight = FontWeights.SemiBold;
        name.Foreground = colour;
        name.VerticalAlignment = VerticalAlignment.Center;
        return name;
    }

    private static Path Picture(string shape, Brush colour, double size) => new()
    {
        Data = Geometry.Parse(shape),
        Stroke = colour,
        StrokeThickness = 1.8,
        Width = size,
        Height = size,
        Stretch = Stretch.Uniform,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static Path Logo(Brush colour) => new()
    {
        Data = Nova.App.Logo.Shape,
        Fill = colour,
        Width = 20,
        Height = 20,
        Stretch = Stretch.Uniform,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static SolidColorBrush Tint(SolidColorBrush colour, byte strength)
    {
        var tint = colour.Color;
        tint.A = strength;
        return new SolidColorBrush(tint);
    }
}
