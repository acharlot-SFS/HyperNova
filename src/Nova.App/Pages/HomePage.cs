using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Nova.Core.Data;

namespace Nova.App.Pages;

/// <summary>What Nova is doing, in the middle of its orbit, with what you can say beside it.</summary>
public sealed class HomePage : UserControl, IPage
{
    private readonly AppServices _services;
    private readonly Action _runSetup;

    private readonly Border _status = Ui.Card(new StackPanel());
    private readonly Border _say = Ui.Card(new StackPanel());
    private readonly Border _recent = Ui.Card(new StackPanel());
    private readonly TextBox _practice = new()
    {
        MinHeight = 62,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
    };

    private bool _allCommands;

    public HomePage(AppServices services, Action runSetup)
    {
        _services = services;
        _runSetup = runSetup;

        // The practice box is made once, so refreshing the page never wipes what is in it.
        System.Windows.Automation.AutomationProperties.SetName(_practice, "Practice box");
        var (tryCard, tryBody) = Ui.Titled("Try it here");
        tryBody.Children.Add(_practice);

        _status.VerticalAlignment = VerticalAlignment.Top;
        _status.MinHeight = 630; // level with the column beside it
        var beside = new StackPanel { Children = { _say, _recent, tryCard } };
        Content = Ui.Columns((_status, 340), (beside, 0));
    }

    /// <summary>Opens the full list of commands, as when someone asks what they can say.</summary>
    public void ShowAllCommands()
    {
        _allCommands = true;
        UpdateCommands();
        _say.BringIntoView();
    }

    public void Refresh()
    {
        _practice.Tag = $"Click here, hold {AppServices.KeyName(_services.Settings.PushToTalkKey)}, and talk.";
        UpdateStatus();
        UpdateCommands();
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

    private void UpdateCommands()
    {
        var body = new StackPanel();
        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var more = Ui.Button(_allCommands ? "Show fewer" : "Show every command", () =>
        {
            _allCommands = !_allCommands;
            UpdateCommands();
        }, "Link");
        DockPanel.SetDock(more, Dock.Right);
        heading.Children.Add(more);
        heading.Children.Add(Ui.Text("Things you can say in command mode", "Heading"));
        body.Children.Add(heading);

        var type = $"Types, stays in commands";
        List<(string Say, string Does)> rows =
        [
            ("open Chrome", "Opens an app"), ("new tab", "Works the browser"),
            ("click Reply", "Presses a button"), ("scroll down", "Moves the page"),
            ("search for …", "In this tab"), ("type …", type),
            ("volume down", "Sound and music"), ("send it", "Presses Enter"),
        ];
        if (_allCommands)
        {
            rows.AddRange(
            [
                ("close tab, reopen tab", "Browser tabs"), ("go back, reload", "Pages"),
                ("go to the Gmail tab", "Finds an open tab"), ("open the first result", "Picks from a list"),
                ("new line, press escape", "Keys"), ("select all, copy, paste", "Editing"),
                ("delete the last word", "Editing"), ("scratch that", "Removes what was typed"),
                ("press control shift t", "Any shortcut"), ("click in the text box", "Moves the cursor"),
                ("minimize this, close this", "Windows"), ("switch windows, show desktop", "Windows"),
                ("next song, mute", "Sound and music"), ("take a screenshot", "Screen"),
                ("lock screen, dark mode", "Computer"), ("empty trash", "Asks first"),
                ("new tab and then reload", "Two at once"), ("open Slack and type hi", "Two at once"),
            ]);
        }

        var grid = new UniformGrid { Columns = 2 };
        for (var i = 0; i < rows.Count; i++)
        {
            var does = Ui.Text(rows[i].Does, "Hint");
            does.VerticalAlignment = VerticalAlignment.Center;
            var row = Ui.Row($"“{rows[i].Say}”", "", does);
            row.Padding = new Thickness(0, 9, 0, 9);
            row.Margin = i % 2 == 0 ? new Thickness(0, 0, 14, 0) : new Thickness(14, 0, 0, 0);
            grid.Children.Add(row);
        }

        body.Children.Add(grid);

        var anyWording = _services.Settings.EverydayLanguage && _services.Reasoner.Available;
        var note = Ui.Text(anyWording
            ? "You can also say things your own way. Add your own under Phrases."
            : "Use wording close to this, or add your own under Phrases.", "Hint");
        note.Margin = new Thickness(0, 6, 0, 0);
        body.Children.Add(note);
        _say.Child = body;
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

        foreach (var entry in entries)
        {
            var text = Ui.Text(Ui.Preview(entry.Text, 66));
            text.TextWrapping = TextWrapping.NoWrap;
            text.VerticalAlignment = VerticalAlignment.Center;
            var row = Ui.Line(text, Ui.Button("Copy", () => Nova.Engine.Input.TextInjector.CopyToClipboard(entry.Text)));
            row.Padding = new Thickness(0, 7, 0, 7);
            body.Children.Add(row);
        }

        _recent.Child = body;
    }
}
