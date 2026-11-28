using System.Windows;
using System.Windows.Controls;
using Nova.Core.Commands;

namespace Nova.App.Pages;

/// <summary>Your own phrases for command mode: the list, and the form beside it.</summary>
public sealed class PhrasesPage : UserControl, IPage
{
    private static readonly (CustomKind Kind, string Label, string Does, string Hint)[] Kinds =
    [
        (CustomKind.Open, "Open an app or website", "Opens", "e.g. Slack, or https://mail.google.com"),
        (CustomKind.Keys, "Press keys", "Presses", "e.g. ctrl+shift+t"),
        (CustomKind.Type, "Type some text", "Types", "The text, exactly as it should appear"),
        (CustomKind.Command, "Do a Nova command", "Does", "e.g. new tab and then reload"),
    ];

    private readonly AppServices _services;
    private readonly TextBox _phrase = new() { Tag = "What you say, e.g. start my day" };
    private readonly ComboBox _kind;
    private readonly TextBox _value = new() { Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _problem = Ui.Text("", "Hint");
    private readonly TextBox _formTitle = Ui.Text("Add a phrase", "Heading");
    private readonly StackPanel _entries = new();
    private CustomCommand? _editing;

    public PhrasesPage(AppServices services)
    {
        _services = services;
        System.Windows.Automation.AutomationProperties.SetName(_phrase, "What you say");
        System.Windows.Automation.AutomationProperties.SetName(_value, "What it does");

        _kind = Ui.Choice(Kinds.Select(k => (k.Kind, k.Label)), CustomKind.Open, "Kind of action", Shape);
        _kind.Margin = new Thickness(0, 10, 0, 0);
        Shape(CustomKind.Open);

        var (listCard, list) = Ui.Titled("My phrases",
            "Your own words for things Nova should do. Say them in command mode.");
        list.Children.Add(_entries);

        var form = new StackPanel();
        _formTitle.Margin = new Thickness(0, 0, 0, 12);
        form.Children.Add(_formTitle);
        form.Children.Add(_phrase);
        form.Children.Add(_kind);
        form.Children.Add(_value);
        _problem.SetResourceReference(ForegroundProperty, "Bad");
        _problem.Margin = new Thickness(0, 8, 0, 0);
        Complain("");
        form.Children.Add(_problem);
        var save = Ui.Button("Save phrase", Save, "Primary");
        save.HorizontalAlignment = HorizontalAlignment.Right;
        save.Margin = new Thickness(0, 14, 0, 0);
        form.Children.Add(save);

        var formCard = Ui.Card(form);
        formCard.VerticalAlignment = VerticalAlignment.Top;
        listCard.VerticalAlignment = VerticalAlignment.Top;
        Content = Ui.Columns((listCard, 0), (formCard, 370));
    }

    private CustomKind Chosen => Kinds[Math.Max(0, _kind.SelectedIndex)].Kind;

    // Takes no room until there is something to say.
    private void Complain(string problem)
    {
        _problem.Text = problem;
        _problem.Visibility = problem.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // Text to type can run over several lines; the others are one line.
    private void Shape(CustomKind kind)
    {
        _value.Tag = Kinds.First(k => k.Kind == kind).Hint;
        _value.AcceptsReturn = kind == CustomKind.Type;
        _value.MinHeight = kind == CustomKind.Type ? 90 : 38;
    }

    private void Save()
    {
        var command = new CustomCommand { Phrase = _phrase.Text.Trim(), Kind = Chosen, Value = _value.Text };
        var said = CommandParser.Normalize(command.Phrase);
        if (said.Length == 0)
        {
            Complain("Write the words you will say.");
            _phrase.Focus();
            return;
        }

        if (said == "type" || said == CommandParser.Normalize(_services.Settings.CommandWord) ||
            said == CommandParser.Normalize(_services.Settings.TypingWord))
        {
            Complain("Those words switch modes, so pick others.");
            _phrase.Focus();
            return;
        }

        if (!CustomCommands.TryResolve(command, out _, out var problem))
        {
            Complain(problem);
            _value.Focus();
            return;
        }

        var list = _services.Data.Personal.Commands;
        if (_editing is not null) list.Remove(_editing);
        list.RemoveAll(c => CommandParser.Normalize(c.Phrase) == said);
        list.Add(command);
        _services.Data.SavePersonal();

        _editing = null;
        _formTitle.Text = "Add a phrase";
        Complain("");
        _phrase.Clear();
        _value.Clear();
        Refresh();
    }

    public void Refresh()
    {
        _entries.Children.Clear();
        var commands = _services.Data.Personal.Commands
            .OrderBy(c => c.Phrase, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (commands.Count == 0)
        {
            _entries.Children.Add(Ui.Row("No phrases yet", "Add your first one on the right."));
            return;
        }

        foreach (var command in commands)
        {
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(Ui.Text("“" + command.Phrase + "”", "Heading"));
            var does = Ui.Text(Ui.Preview($"{Kinds.First(k => k.Kind == command.Kind).Does}: {command.Value}", 70), "Hint");
            words.Children.Add(does);

            var edit = Ui.Button("Edit", () =>
            {
                _editing = command;
                _formTitle.Text = "Change this phrase";
                _phrase.Text = command.Phrase;
                _kind.SelectedIndex = Array.FindIndex(Kinds, k => k.Kind == command.Kind);
                _value.Text = command.Value;
                Complain("");
                _phrase.Focus();
                BringIntoView();
            });
            var remove = Ui.Button("Remove", () =>
            {
                _services.Data.Personal.Commands.Remove(command);
                _services.Data.SavePersonal();
                if (_editing == command)
                {
                    _editing = null;
                    _formTitle.Text = "Add a phrase";
                }

                Refresh();
            }, "Link");
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { edit, remove } };
            _entries.Children.Add(Ui.Line(words, buttons));
        }
    }
}
