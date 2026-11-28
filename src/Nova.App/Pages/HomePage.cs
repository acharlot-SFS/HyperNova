using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Nova.Core.Data;

namespace Nova.App.Pages;

/// <summary>What Nova is doing, in the middle of its orbit, with how to use it beside it.</summary>
public sealed class HomePage : UserControl, IPage
{
    private readonly AppServices _services;
    private readonly Action _runSetup;
    private readonly Action _showCommands;

    private readonly Border _status = Ui.Card(new StackPanel());
    private readonly Border _how = Ui.Card(new StackPanel());
    private readonly Border _recent = Ui.Card(new StackPanel());
    private readonly TextBox _practice = new()
    {
        MinHeight = 62,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
    };

    // Recent entries the user has opened out to read in full.
    private readonly HashSet<Guid> _open = [];

    public HomePage(AppServices services, Action runSetup, Action showCommands)
    {
        _services = services;
        _runSetup = runSetup;
        _showCommands = showCommands;

        // The practice box is made once, so refreshing the page never wipes what is in it.
        System.Windows.Automation.AutomationProperties.SetName(_practice, "Practice box");
        var (tryCard, tryBody) = Ui.Titled("Try it here");
        tryBody.Children.Add(_practice);

        _status.VerticalAlignment = VerticalAlignment.Top;
        _status.MinHeight = 603; // level with the column beside it
        var beside = new StackPanel { Children = { _how, _recent, tryCard } };
        Content = Ui.Columns((_status, 340), (beside, 0));
    }

    public void Refresh()
    {
        _practice.Tag = $"Click here, hold {AppServices.KeyName(_services.Settings.PushToTalkKey)}, and talk.";
        UpdateStatus();
        UpdateHow();
        UpdateRecent();
    }

    private void UpdateStatus()
    {
        var engine = _services.Engine;
        var settings = _services.Settings;
        var command = engine.CommandMode;
        var mine = Theme.Mode(command ? settings.CommandColour : settings.VoiceColour);
        var broken = !engine.Loading && (!engine.Ready || engine.Problem is not null);

        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(Orbit(broken ? (Brush)FindResource("Bad") : mine));

        var title = engine.Loading ? "Getting ready…"
            : !engine.Ready ? engine.Problem ?? "Speech model not loaded"
            : engine.Problem is not null ? "Something needs attention"
            : command ? "Command mode"
            : "Ready to type";
        panel.Children.Add(Centred(title, "PageTitle", new Thickness(0, 22, 0, 6)));

        if (engine.Loading)
        {
            panel.Children.Add(Centred("This takes a few seconds.", "Hint", default));
        }
        else if (broken)
        {
            panel.Children.Add(Centred(engine.Ready ? engine.Problem! : "Nova needs its speech model before it can listen.",
                "Hint", default));
            if (!engine.Ready)
            {
                var setup = Ui.Button("Set up", _runSetup, "Primary");
                setup.HorizontalAlignment = HorizontalAlignment.Center;
                setup.Margin = new Thickness(0, 16, 0, 0);
                panel.Children.Add(setup);
            }
        }
        else
        {
            var how = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            how.Children.Add(Word("Hold"));
            how.Children.Add(Keycap(AppServices.KeyName(settings.PushToTalkKey)));
            how.Children.Add(Word(command ? "and say what to do" : "and talk"));
            panel.Children.Add(how);

        }

        _status.Child = panel;
    }

    // The logo as the status light, with two rings around it.
    private static Grid Orbit(Brush colour)
    {
        static Ellipse Ring(double size, Brush colour, double opacity) => new()
        {
            Width = size,
            Height = size,
            Stroke = colour,
            StrokeThickness = 1.5,
            Opacity = opacity,
        };

        var logo = new System.Windows.Shapes.Path { Data = Logo.Shape, Fill = colour };
        var drawing = new Canvas { Width = 48, Height = 48, Children = { logo } };
        return new Grid
        {
            Width = 236,
            Height = 236,
            Children =
            {
                Ring(234, colour, 0.2),
                Ring(180, colour, 0.42),
                new Viewbox { Width = 116, Height = 116, Child = drawing },
            },
        };
    }

    private static TextBox Centred(string text, string style, Thickness margin)
    {
        var block = Ui.Text(text, style);
        block.TextAlignment = TextAlignment.Center;
        block.TextWrapping = TextWrapping.Wrap;
        block.Margin = margin;
        return block;
    }

    private static TextBox Word(string text)
    {
        var word = Ui.Text(text);
        word.Margin = new Thickness(4, 0, 4, 0);
        word.VerticalAlignment = VerticalAlignment.Center;
        return word;
    }

    private static Border Keycap(string key)
    {
        var name = Ui.Text(key);
        name.FontWeight = FontWeights.SemiBold;
        var cap = new Border
        {
            Child = name,
            BorderThickness = new Thickness(1.5, 1.5, 1.5, 3),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(9, 2, 9, 3),
            Margin = new Thickness(2),
        };
        cap.SetResourceReference(Border.BorderBrushProperty, "Line");
        return cap;
    }

    private void UpdateHow()
    {
        var settings = _services.Settings;
        var key = AppServices.KeyName(settings.PushToTalkKey);

        var body = new StackPanel();
        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var all = Ui.Button("See all commands", _showCommands);
        DockPanel.SetDock(all, Dock.Right);
        heading.Children.Add(all);
        var title = Ui.Text("How to use Nova", "Heading");
        title.VerticalAlignment = VerticalAlignment.Center;
        heading.Children.Add(title);
        body.Children.Add(heading);

        var steps = new UniformGrid { Columns = 2 };
        (string Title, string Detail)[] told =
        [
            ("Type with your voice", $"Click where the words should go, hold {key}, talk, then let go."),
            ("Give commands", $"Hold {key}, say just “{settings.CommandWord}” and pause. Then each command runs when you pause."),
            ("Type without leaving", "In command mode, say “type” and your words. Say “send it” to send."),
            ("Go back to typing", $"Say “{settings.TypingWord}” on its own."),
        ];
        for (var i = 0; i < told.Length; i++)
        {
            var words = new StackPanel();
            words.Children.Add(Ui.Text($"{i + 1}. {told[i].Title}"));
            words.Children.Add(Ui.Text(told[i].Detail, "Hint"));
            var step = Ui.Line(words);
            step.Padding = new Thickness(0, 10, 0, 6);
            step.Margin = i % 2 == 0 ? new Thickness(0, 0, 14, 0) : new Thickness(14, 0, 0, 0);
            steps.Children.Add(step);
        }

        body.Children.Add(steps);
        _how.Child = body;
    }

    // One line, cut to fit however wide the window is, with the rest a click away.
    private Border Recent(HistoryEntry entry)
    {
        var text = Ui.Text("");
        text.VerticalAlignment = VerticalAlignment.Center;
        var more = Ui.Button("Show more", () => { }, "Link");
        var copy = Ui.Button("Copy", () => Nova.Engine.Input.TextInjector.CopyToClipboard(entry.Text));
        copy.Margin = new Thickness(6, 0, 0, 0);

        void Show()
        {
            var open = _open.Contains(entry.Id);
            var line = entry.Text.Replace("\r", "").Replace("\n", " ");
            var shown = open ? entry.Text : Fit(line, text);
            text.TextWrapping = open ? TextWrapping.Wrap : TextWrapping.NoWrap;
            if (text.Text != shown) text.Text = shown;
            more.Content = open ? "Show less" : "Show more";
            // Hidden rather than gone, so the room for the words does not change under them.
            more.Visibility = open || shown != entry.Text ? Visibility.Visible : Visibility.Hidden;
        }

        more.Click += (_, _) =>
        {
            if (!_open.Remove(entry.Id)) _open.Add(entry.Id);
            Show();
        };
        text.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged) Show();
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Top,
            Children = { more, copy },
        };
        var row = Ui.Line(text, buttons);
        row.Padding = new Thickness(0, 7, 0, 7);
        return row;
    }

    // The words as they are if they fit on one line, otherwise as many as do, followed by dots.
    private static string Fit(string line, TextBox box)
    {
        var room = box.ActualWidth - 4;
        if (room <= 0) return line;

        var face = new Typeface(box.FontFamily, box.FontStyle, box.FontWeight, box.FontStretch);
        double Width(string words) => new FormattedText(words, System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, face, box.FontSize, Brushes.Black,
            VisualTreeHelper.GetDpi(box).PixelsPerDip).WidthIncludingTrailingWhitespace;

        if (Width(line) <= room) return line;
        var (low, high) = (0, line.Length);
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (Width(line[..middle].TrimEnd() + "…") <= room) low = middle;
            else high = middle - 1;
        }

        return line[..low].TrimEnd() + "…";
    }

    private void UpdateRecent()
    {
        var body = new StackPanel();
        var heading = Ui.Text("Recently typed", "Heading");
        heading.Margin = new Thickness(0, 0, 0, 8);
        body.Children.Add(heading);

        var entries = _services.Data.History.Search().Where(e => e.Kind == HistoryKind.Dictation).Take(3).ToList();
        if (entries.Count == 0)
        {
            body.Children.Add(Ui.Text(_services.Settings.SaveHistory
                ? "What you dictate shows up here. It stays on this computer, encrypted."
                : "History is switched off.", "Hint"));
        }

        foreach (var entry in entries) body.Children.Add(Recent(entry));

        _recent.Child = body;
    }
}
