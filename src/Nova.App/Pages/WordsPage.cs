using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Nova.Core.Text;

namespace Nova.App.Pages;

/// <summary>What affects typing: spellings on the left, text shortcuts on the right.</summary>
public sealed class WordsPage : UserControl, IPage
{
    private readonly AppServices _services;

    private readonly TextBox _word = new() { Tag = "Word, e.g. Kubernetes" };
    private readonly TextBox _heard = new() { Tag = "Sounds like (optional)" };
    private readonly StackPanel _spellings = new();

    private readonly TextBox _trigger = new() { Tag = "What you say, e.g. my address" };
    private readonly TextBox _text = new()
    {
        Tag = "What gets typed",
        Margin = new Thickness(0, 10, 0, 0),
        MinHeight = 82,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
    };
    private bool _anywhere;
    private readonly CheckBox _anywhereSwitch;
    private readonly StackPanel _shortcuts = new();

    public WordsPage(AppServices services)
    {
        _services = services;
        foreach (var (box, name) in new[] { (_word, "Word"), (_heard, "Sounds like"), (_trigger, "Trigger phrase"), (_text, "Shortcut text") })
            System.Windows.Automation.AutomationProperties.SetName(box, name);

        var (spellingCard, spelling) = Ui.Titled("Spellings",
            "Names and jargon, written your way. Add how Nova tends to mishear one.");
        var add = Ui.Button("Add", AddWord, "Primary");
        var entry = Ui.Columns((_word, 0), (_heard, 0));
        var line = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        add.Margin = new Thickness(Ui.Gap, 0, 0, 0);
        DockPanel.SetDock(add, Dock.Right);
        line.Children.Add(add);
        line.Children.Add(entry);
        spelling.Children.Add(line);
        spelling.Children.Add(_spellings);
        var builtIn = Ui.Text("Already known: " + string.Join(", ", Vocabulary.BuiltIn.Select(e => e.Word)) + ".", "Hint");
        builtIn.Margin = new Thickness(0, 10, 0, 0);
        spelling.Children.Add(builtIn);
        _word.KeyDown += (_, e) => { if (e.Key == Key.Enter) AddWord(); };
        _heard.KeyDown += (_, e) => { if (e.Key == Key.Enter) AddWord(); };

        var (shortcutCard, shortcut) = Ui.Titled("Text shortcuts",
            "While typing, say a short phrase on its own (or after “insert”) and get the long text.");
        shortcut.Children.Add(_trigger);
        shortcut.Children.Add(_text);
        _anywhereSwitch = Ui.Switch(false, "Expand mid-sentence", v => _anywhere = v);
        var save = Ui.Button("Save shortcut", SaveShortcut, "Primary");
        var options = new DockPanel { Margin = new Thickness(0, 10, 0, 12) };
        DockPanel.SetDock(save, Dock.Right);
        options.Children.Add(save);
        options.Children.Add(_anywhereSwitch);
        var label = Ui.Text("Also mid-sentence", "Hint");
        label.Margin = new Thickness(10, 0, 0, 0);
        label.VerticalAlignment = VerticalAlignment.Center;
        options.Children.Add(label);
        shortcut.Children.Add(options);
        shortcut.Children.Add(_shortcuts);

        spellingCard.VerticalAlignment = shortcutCard.VerticalAlignment = VerticalAlignment.Top;
        Content = Ui.Columns((spellingCard, 0), (shortcutCard, 0));
    }

    public void Refresh()
    {
        _spellings.Children.Clear();
        var words = _services.Data.Personal.Dictionary.OrderBy(e => e.Word, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (words.Count == 0) _spellings.Children.Add(Ui.Row("No words yet", ""));
        foreach (var entry in words)
        {
            var remove = Ui.Button("Remove", () =>
            {
                _services.Data.Personal.Dictionary.Remove(entry);
                _services.Data.SavePersonal();
                Refresh();
            }, "Link");
            _spellings.Children.Add(Ui.Row(entry.Word,
                entry.SoundsLike.Count > 0 ? "Heard as: " + string.Join(", ", entry.SoundsLike) : "", remove));
        }

        _shortcuts.Children.Clear();
        var snippets = _services.Data.Personal.Snippets.OrderBy(s => s.Trigger, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (snippets.Count == 0) _shortcuts.Children.Add(Ui.Row("No shortcuts yet", ""));
        foreach (var snippet in snippets)
        {
            var words2 = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words2.Children.Add(Ui.Text("“" + snippet.Trigger + "”" + (snippet.ExpandAnywhere ? "  ·  mid-sentence" : "")));
            var preview = Ui.Text(Ui.Preview(snippet.Text, 44), "Hint");
            words2.Children.Add(preview);

            var edit = Ui.Button("Edit", () =>
            {
                _trigger.Text = snippet.Trigger;
                _text.Text = snippet.Text;
                _anywhere = snippet.ExpandAnywhere;
                _anywhereSwitch.IsChecked = _anywhere;
                _trigger.Focus();
            });
            var remove = Ui.Button("Remove", () =>
            {
                _services.Data.Personal.Snippets.Remove(snippet);
                _services.Data.SavePersonal();
                Refresh();
            }, "Link");
            _shortcuts.Children.Add(Ui.Line(words2,
                new StackPanel { Orientation = Orientation.Horizontal, Children = { edit, remove } }));
        }
    }

    private void AddWord()
    {
        var word = _word.Text.Trim();
        if (word.Length == 0)
        {
            _word.Focus();
            return;
        }

        var heard = _heard.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var list = _services.Data.Personal.Dictionary;
        list.RemoveAll(entry => entry.Word.Equals(word, StringComparison.OrdinalIgnoreCase));
        list.Add(new DictionaryEntry { Word = word, SoundsLike = heard });
        _services.Data.SavePersonal();
        _word.Clear();
        _heard.Clear();
        _word.Focus();
        Refresh();
    }

    private void SaveShortcut()
    {
        var trigger = _trigger.Text.Trim();
        if (trigger.Length == 0)
        {
            _trigger.Focus();
            return;
        }

        if (_text.Text.Length == 0)
        {
            _text.Focus();
            return;
        }

        var list = _services.Data.Personal.Snippets;
        list.RemoveAll(s => s.Trigger.Equals(trigger, StringComparison.OrdinalIgnoreCase));
        list.Add(new Snippet { Trigger = trigger, Text = _text.Text.Replace("\r\n", "\n"), ExpandAnywhere = _anywhere });
        _services.Data.SavePersonal();
        _trigger.Clear();
        _text.Clear();
        _anywhere = false;
        _anywhereSwitch.IsChecked = false;
        Refresh();
    }
}
