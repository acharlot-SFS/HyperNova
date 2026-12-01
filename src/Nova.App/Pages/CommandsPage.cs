using System.Windows;
using System.Windows.Controls;

namespace Nova.App.Pages;

/// <summary>
/// Everything that can be said in Nova Mode: the built-in commands, grouped for looking things up,
/// and your own.
/// </summary>
public sealed class CommandsPage : UserControl, IPage
{
    private readonly AppServices _services;
    private readonly StackPanel _panel = new();

    private readonly PhrasesPage _own;
    private bool _yours;

    public CommandsPage(AppServices services)
    {
        _services = services;
        _own = new PhrasesPage(services);
        Content = _panel;
    }

    /// <summary>Shows your own commands, or the built-in ones.</summary>
    public void Open(bool yours)
    {
        _yours = yours;
        Refresh();
    }

    private Border Views()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (label, yours) in new[] { ("Built in", false), ("Yours", true) })
        {
            var button = new RadioButton { Content = label, GroupName = "commands", IsChecked = yours == _yours };
            button.SetResourceReference(StyleProperty, "Segment");
            if (yours) button.Margin = new Thickness(8, 0, 0, 0); // room between the two
            button.Checked += (_, _) => Open(yours);
            row.Children.Add(button);
        }

        // One track around both, so it reads as a choice between two things.
        var track = new Border
        {
            Child = row,
            Padding = new Thickness(3),
            CornerRadius = new CornerRadius(21),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(24, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        track.SetResourceReference(Border.BackgroundProperty, "SurfaceAlt");
        track.SetResourceReference(Border.BorderBrushProperty, "Line");
        return track;
    }

    public void Refresh()
    {
        var settings = _services.Settings;
        var anyWording = settings.EverydayLanguage && _services.Reasoner.Available;

        _panel.Children.Clear();
        var title = Ui.Text("Commands", "PageTitle");
        title.VerticalAlignment = VerticalAlignment.Center;
        _panel.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12), Children = { title, Views() },
        });
        if (_yours)
        {
            _own.Refresh();
            _panel.Children.Add(_own);
            return;
        }
        var intro = Ui.Sentence(
            $"Say these in Nova Mode: hold {AppServices.KeyName(settings.PushToTalkKey)} and say " +
            $"just “{Ui.Said(settings.CommandWord)}” to switch. " +
            (anyWording
                ? "You can also put things your own way."
                : "Use wording close to this, or add your own under Yours."), "Hint");
        intro.Margin = new Thickness(0, 0, 0, 16);
        _panel.Children.Add(intro);

        var left = new StackPanel
        {
            Children =
            {
                Group("Apps and websites",
                    ("Open Chrome", "Opens or switches to an app"),
                    ("Open YouTube Dot Com", "Opens a website"),
                    ("Open Wikipedia And Search For black holes", "Opens a search"),
                    ("New Window, New Terminal Tab", "New windows")),
                Group("Web browser",
                    ("New Tab, Close Tab, Reopen Tab", ""),
                    ("Next Tab, Previous Tab", ""),
                    ("Go Back, Go Forward, Reload", ""),
                    ("Go To The Gmail Tab", "Finds an open tab"),
                    ("Search For pizza near me", "Searches in this tab")),
                Group("On the screen",
                    ("Click Reply", "Presses a button or link"),
                    ("On The Screen, Click plugins", "Looks only at the screen"),
                    ("Open The First Result", "Picks from a list"),
                    ("Click In The Text Box", "Moves the cursor"),
                    ("Scroll Down, Scroll To The Top", "Moves the page")),
            },
        };

        var right = new StackPanel
        {
            Children =
            {
                Group("Typing and editing",
                    ("Type see you at three", "Types it, stays in Nova Mode"),
                    ("Send It, Press Enter", "Enter"),
                    ("New Line, New Paragraph", "Without sending"),
                    ("Scratch That", "Removes what Nova just typed"),
                    ("Select All, Copy, Paste, Undo, Save", ""),
                    ("Delete The Last Word, Delete The Line", ""),
                    ("Press Control Shift T", "Any shortcut")),
                Group("Following on",
                    ("Close It", "What you just opened or switched to"),
                    ("Bring It Back", "The tab you just closed"),
                    ("Do That Again", "Repeats the last command")),
                Group("Windows and computer",
                    ("Minimize This, Maximize, Close This", ""),
                    ("Switch Windows, Show Desktop", ""),
                    ("Quit This, Empty Trash", "Asks first"),
                    ("Lock Screen, Dark Mode, Take A Screenshot", "")),
                Group("Sound and music",
                    ("Volume Up, Volume Down, Volume 50, Mute", ""),
                    ("Next Song, Previous Song, Pause The Music", "")),
                Group("Two at once",
                    ("New Tab And Then Reload", ""),
                    ("Open Slack And Type running late", "")),
            },
        };

        _panel.Children.Add(Ui.Columns((left, 0), (right, 0)));
    }

    private static Border Group(string title, params (string Say, string Does)[] rows)
    {
        var (card, body) = Ui.Titled(title);
        foreach (var (say, does) in rows)
        {
            TextBox? explanation = null;
            if (does.Length > 0)
            {
                explanation = Ui.Text(does, "Hint");
                explanation.VerticalAlignment = VerticalAlignment.Center;
            }

            var row = Ui.Row($"“{say}”", "", explanation);
            row.Padding = new Thickness(0, 8, 0, 8);
            body.Children.Add(row);
        }

        return card;
    }
}
