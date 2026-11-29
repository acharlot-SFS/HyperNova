using System.Windows;
using System.Windows.Controls;

namespace Nova.App.Pages;

/// <summary>Everything that can be said in command mode, grouped, for looking things up.</summary>
public sealed class CommandsPage : UserControl, IPage
{
    private readonly AppServices _services;
    private readonly StackPanel _panel = new();

    public CommandsPage(AppServices services)
    {
        _services = services;
        Content = _panel;
    }

    public void Refresh()
    {
        var settings = _services.Settings;
        var anyWording = settings.EverydayLanguage && _services.Reasoner.Available;

        _panel.Children.Clear();
        var title = Ui.Text("Commands", "PageTitle");
        _panel.Children.Add(title);
        var intro = Ui.Sentence(
            $"Say these in command mode: hold {AppServices.KeyName(settings.PushToTalkKey)} and say " +
            $"just “{settings.CommandWord}” to switch. " +
            (anyWording
                ? "You can also put things your own way."
                : "Use wording close to this, or add your own under Phrases."), "Hint");
        intro.Margin = new Thickness(0, 0, 0, 16);
        _panel.Children.Add(intro);

        var left = new StackPanel
        {
            Children =
            {
                Group("Apps and websites",
                    ("open Chrome", "Opens or switches to an app"),
                    ("open youtube dot com", "Opens a website"),
                    ("open Wikipedia and search for black holes", "Opens a search"),
                    ("new window, new terminal tab", "New windows")),
                Group("Web browser",
                    ("new tab, close tab, reopen tab", ""),
                    ("next tab, previous tab", ""),
                    ("go back, go forward, reload", ""),
                    ("go to the Gmail tab", "Finds an open tab"),
                    ("search for pizza near me", "Searches in this tab")),
                Group("On the screen",
                    ("click Reply", "Presses a button or link"),
                    ("open the first result", "Picks from a list"),
                    ("click in the text box", "Moves the cursor"),
                    ("scroll down, scroll to the top", "Moves the page")),
            },
        };

        var right = new StackPanel
        {
            Children =
            {
                Group("Typing and editing",
                    ("type see you at three", "Types it, stays in commands"),
                    ("send it, press enter", "Enter"),
                    ("new line, new paragraph", "Without sending"),
                    ("scratch that", "Removes what Nova just typed"),
                    ("select all, copy, paste, undo, save", ""),
                    ("delete the last word, delete the line", ""),
                    ("press control shift t", "Any shortcut")),
                Group("Windows and computer",
                    ("minimize this, maximize, close this", ""),
                    ("switch windows, show desktop", ""),
                    ("quit this, empty trash", "Asks first"),
                    ("lock screen, dark mode, take a screenshot", "")),
                Group("Sound and music",
                    ("volume up, volume down, volume 50, mute", ""),
                    ("next song, previous song, pause the music", "")),
                Group("Two at once",
                    ("new tab and then reload", ""),
                    ("open Slack and type running late", "")),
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
