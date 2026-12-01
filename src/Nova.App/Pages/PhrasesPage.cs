using System.Windows;
using System.Windows.Controls;
using Nova.Core.Commands;

namespace Nova.App.Pages;

/// <summary>Your own commands for Nova Mode: the list, and beside it the form that builds one.</summary>
public sealed class PhrasesPage : UserControl, IPage
{
    private static readonly (CustomKind Kind, string Label, string Does, string Hint)[] Kinds =
    [
        (CustomKind.Open, "Open an app or website", "Opens", "e.g. Slack, or https://mail.google.com"),
        (CustomKind.Keys, "Press keys", "Presses", "e.g. ctrl+shift+t"),
        (CustomKind.Type, "Type some text", "Types", "The text, exactly as it should appear"),
        (CustomKind.Command, "Do a Nova command", "Does", "e.g. new tab and then reload"),
    ];

    // The boxes for one step.
    private sealed record Step(ComboBox Kind, TextBox Value, FrameworkElement Row, Button Remove);

    private readonly AppServices _services;
    private readonly TextBox _phrase = new() { Tag = "What you say, e.g. start my day" };
    private readonly StackPanel _stepRows = new();
    private readonly List<Step> _steps = [];
    private readonly TextBox _problem = Ui.Text("", "Hint");
    private readonly TextBox _formTitle = Ui.Text("New command", "Heading");
    private readonly StackPanel _entries = new();
    private CustomCommand? _editing;

    public PhrasesPage(AppServices services)
    {
        _services = services;
        System.Windows.Automation.AutomationProperties.SetName(_phrase, "What you say");
        AddStep();

        var (listCard, list) = Ui.Titled("Your commands",
            "Your own words for things Nova should do. Say them in Nova Mode.");
        list.Children.Add(_entries);

        var form = new StackPanel();
        _formTitle.Margin = new Thickness(0, 0, 0, 12);
        form.Children.Add(_formTitle);
        form.Children.Add(_phrase);
        form.Children.Add(_stepRows);
        _problem.SetResourceReference(ForegroundProperty, "Bad");
        _problem.Margin = new Thickness(0, 8, 0, 0);
        Complain("");
        form.Children.Add(_problem);

        var another = Ui.Button("+ Add a step", () => AddStep().Value.Focus(), "Link");
        another.HorizontalAlignment = HorizontalAlignment.Left;
        var save = Ui.Button("Save command", Save, "Primary");
        var buttons = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        DockPanel.SetDock(save, Dock.Right);
        buttons.Children.Add(save);
        buttons.Children.Add(another);
        form.Children.Add(buttons);

        var formCard = Ui.Card(form);
        formCard.VerticalAlignment = VerticalAlignment.Top;
        listCard.VerticalAlignment = VerticalAlignment.Top;
        Content = Ui.Columns((listCard, 0), (formCard, 440));
    }

    private static CustomKind KindOf(ComboBox box) => Kinds[Math.Max(0, box.SelectedIndex)].Kind;

    private Step AddStep(CustomKind kind = CustomKind.Open, string text = "")
    {
        var value = new TextBox { Text = text, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
        var choice = Ui.Choice(Kinds.Select(k => (k.Kind, k.Label)), kind, "Kind of step", chosen => Shape(value, chosen));
        Shape(value, kind);

        var remove = Ui.Button("Remove", () => { }, "Link");
        remove.Margin = new Thickness(8, 0, 0, 0);
        var top = new DockPanel();
        DockPanel.SetDock(remove, Dock.Right);
        top.Children.Add(remove);
        top.Children.Add(choice);
        var row = new StackPanel { Margin = new Thickness(0, 12, 0, 0), Children = { top, value } };

        var step = new Step(choice, value, row, remove);
        remove.Click += (_, _) =>
        {
            _steps.Remove(step);
            _stepRows.Children.Remove(row);
            Number();
        };
        _steps.Add(step);
        _stepRows.Children.Add(row);
        Number();
        return step;
    }

    // Each box says which step it is, and a lone step cannot be taken away.
    private void Number()
    {
        for (var i = 0; i < _steps.Count; i++)
        {
            System.Windows.Automation.AutomationProperties.SetName(_steps[i].Value, $"Step {i + 1}");
            _steps[i].Remove.Visibility = _steps.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    // Takes no room until there is something to say.
    private void Complain(string problem)
    {
        _problem.Text = problem;
        _problem.Visibility = problem.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // Text to type can run over several lines; the others are one line.
    private static void Shape(TextBox value, CustomKind kind)
    {
        value.Tag = Kinds.First(k => k.Kind == kind).Hint;
        value.AcceptsReturn = kind == CustomKind.Type;
        value.MinHeight = kind == CustomKind.Type ? 70 : 38;
    }

    // Empties the form, with this many steps to fill in.
    private void Clear(IEnumerable<CustomStep>? steps = null)
    {
        _editing = null;
        _formTitle.Text = "New command";
        Complain("");
        _phrase.Clear();
        _steps.Clear();
        _stepRows.Children.Clear();
        foreach (var step in steps ?? [new CustomStep()]) AddStep(step.Kind, step.Value);
    }

    private void Save()
    {
        var command = new CustomCommand
        {
            Phrase = _phrase.Text.Trim(),
            Kind = KindOf(_steps[0].Kind),
            Value = _steps[0].Value.Text,
            Then = [.. _steps.Skip(1).Select(s => new CustomStep { Kind = KindOf(s.Kind), Value = s.Value.Text })],
        };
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
            return;
        }

        var list = _services.Data.Personal.Commands;
        if (_editing is not null) list.Remove(_editing);
        list.RemoveAll(c => CommandParser.Normalize(c.Phrase) == said);
        list.Add(command);
        _services.Data.SavePersonal();

        Clear();
        Refresh();
    }

    public void Refresh()
    {
        _entries.Children.Clear();
        var commands = _services.Data.Personal.Commands
            .OrderBy(c => c.Phrase, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (commands.Count == 0)
        {
            _entries.Children.Add(Ui.Row("No commands yet", "Build your first one on the right."));
            return;
        }

        foreach (var command in commands)
        {
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(Ui.Text("“" + command.Phrase + "”", "Heading"));
            var does = Ui.Text(Ui.Preview(string.Join(", then ",
                command.Steps().Select((s, i) =>
            {
                var does = Kinds.First(k => k.Kind == s.Kind).Does;
                return $"{(i == 0 ? does : does.ToLowerInvariant())}: {s.Value}";
            })), 90), "Hint");
            words.Children.Add(does);

            var edit = Ui.Button("Edit", () =>
            {
                Clear(command.Steps());
                _editing = command;
                _formTitle.Text = "Change this command";
                _phrase.Text = command.Phrase;
                _phrase.Focus();
                BringIntoView();
            });
            var remove = Ui.Button("Remove", () =>
            {
                _services.Data.Personal.Commands.Remove(command);
                _services.Data.SavePersonal();
                if (_editing == command) Clear();

                Refresh();
            }, "Link");
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { edit, remove } };
            _entries.Children.Add(Ui.Line(words, buttons));
        }
    }
}
