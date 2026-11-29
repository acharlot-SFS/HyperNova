using System.Windows;
using System.Windows.Controls;

namespace Nova.App.Pages;

/// <summary>The fuller account of how Nova is used, behind "More details" on Home.</summary>
public sealed class GuidePage : UserControl, IPage
{
    private readonly AppServices _services;
    private readonly Action _back;
    private readonly Action _showCommands;
    private readonly StackPanel _panel = new();

    public GuidePage(AppServices services, Action back, Action showCommands)
    {
        _services = services;
        _back = back;
        _showCommands = showCommands;
        Content = _panel;
    }

    public void Refresh()
    {
        var settings = _services.Settings;
        var key = AppServices.KeyName(settings.PushToTalkKey).Replace(' ', '\u00A0');
        var nova = Ui.Said(settings.CommandWord);
        var scribe = Ui.Said(settings.TypingWord);

        _panel.Children.Clear();
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var home = Ui.Button("\u2190 Back to Home", _back, "Link");
        home.Margin = new Thickness(0, 0, 8, 0);
        buttons.Children.Add(home);
        buttons.Children.Add(Ui.Button("See all commands", _showCommands));
        DockPanel.SetDock(buttons, Dock.Right);
        top.Children.Add(buttons);
        top.Children.Add(Ui.Text("More about using Nova", "PageTitle"));
        _panel.Children.Add(top);

        var left = new StackPanel
        {
            Children =
            {
                Card("Scribe Mode",
                    $"Click where the words should go, hold {key}, talk, then release.",
                    "You can also click and hold the logo on Home.",
                    "If there is nowhere to type, the words are copied so you can paste them."),
                Card("Hands-free",
                    $"Double-tap {key} to keep listening with nothing held.",
                    "Your words are typed, or your commands run, at each pause.",
                    "Tap once more, or click the \u00D7 on the marker, to stop.",
                    "It switches itself off after two minutes with nothing said, and when the screen locks."),
                Card("Nova Mode",
                    $"Hold {key}, say just “{nova}” and pause. Then say what to do; each command runs when you pause.",
                    $"Say “{scribe}” by itself to go back to Scribe Mode.",
                    "The switch at the top of the window does the same."),
            },
        };

        var right = new StackPanel
        {
            Children =
            {
                Card("Typing while in Nova Mode",
                    "Say “Type” and your words. They are typed without pressing Enter.",
                    "Say “Send It” to press Enter.",
                    "Say “Type” on its own to make your next sentence the words."),
                Card("Following on",
                    "“Close It” closes what you just opened or switched to.",
                    "“Bring It Back” reopens the tab you just closed.",
                    "“Do That Again” repeats your last command.",
                    "Nova forgets what “it” was after a minute, or when you click, type or change windows."),
                Card("Good to know",
                    "Before something hard to undo, Nova asks. Say “Yes” or “No”.",
                    "A marker with a broken outline means the microphone is not ready yet.",
                    "Programs running as administrator, such as Task Manager, are closed to Nova by Windows."),
            },
        };

        _panel.Children.Add(Ui.Columns((left, 0), (right, 0)));
    }

    private static Border Card(string title, params string[] lines)
    {
        var (card, body) = Ui.Titled(title);
        foreach (var words in lines)
        {
            var line = Ui.Line(Ui.Sentence(words));
            line.Padding = new Thickness(0, 9, 0, 9);
            body.Children.Add(line);
        }

        return card;
    }
}
