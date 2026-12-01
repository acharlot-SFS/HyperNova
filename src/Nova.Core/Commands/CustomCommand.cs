namespace Nova.Core.Commands;

public enum CustomKind
{
    /// <summary>Open an app, website or web address.</summary>
    Open,

    /// <summary>Press a key or shortcut, such as "ctrl+shift+t".</summary>
    Keys,

    /// <summary>Type some text exactly as written.</summary>
    Type,

    /// <summary>Do what a built-in command does, such as "new tab and then reload".</summary>
    Command,
}

/// <summary>One more thing a command of yours does, after the first.</summary>
public sealed class CustomStep
{
    public CustomKind Kind { get; set; }
    public string Value { get; set; } = "";
}

/// <summary>A phrase you chose for something you want done, said in Nova Mode.</summary>
public sealed class CustomCommand
{
    public string Phrase { get; set; } = "";
    public CustomKind Kind { get; set; }
    public string Value { get; set; } = "";

    /// <summary>The steps after the first, in order.</summary>
    public List<CustomStep> Then { get; set; } = [];

    /// <summary>Every step, the first included.</summary>
    public IEnumerable<CustomStep> Steps() => Then.Prepend(new CustomStep { Kind = Kind, Value = Value });
}

public static class CustomCommands
{
    /// <summary>The one whose phrase was said, allowing for "please" and the like around it.</summary>
    public static CustomCommand? Find(IEnumerable<CustomCommand> commands, string spoken)
    {
        var said = CommandParser.Normalize(spoken);
        var bare = CommandParser.Bare(spoken);
        var list = commands.ToList();
        return list.FirstOrDefault(c => CommandParser.Normalize(c.Phrase) == said) ??
               list.FirstOrDefault(c => bare.Length > 0 && CommandParser.Bare(c.Phrase) == bare);
    }

    /// <summary>Works out what it does. If it cannot, <paramref name="problem"/> says why.</summary>
    public static bool TryResolve(CustomCommand command, out List<VoiceAction> actions, out string problem)
    {
        actions = [];
        problem = "";
        var steps = command.Steps().ToList();
        for (var i = 0; i < steps.Count; i++)
        {
            if (TryStep(steps[i], out var done, out var wrong))
            {
                actions.AddRange(done);
                continue;
            }

            actions = [];
            problem = steps.Count > 1 ? $"Step {i + 1}: {wrong}" : wrong;
            return false;
        }

        return true;
    }

    private static bool TryStep(CustomStep command, out List<VoiceAction> actions, out string problem)
    {
        actions = [];
        problem = "";
        var value = command.Value.Trim();
        if (value.Length == 0)
        {
            problem = "Say what it should do.";
            return false;
        }

        switch (command.Kind)
        {
            case CustomKind.Open:
                // A full address is kept as written: parts of it can be case-sensitive.
                actions.Add(Uri.TryCreate(value, UriKind.Absolute, out var url) && url.Scheme is "http" or "https"
                    ? new OpenUrl(value)
                    : CommandParser.OpenTarget(value));
                return true;

            case CustomKind.Keys:
                if (KeyChord.TryParseSpoken(value, out var chord))
                {
                    actions.Add(new PressKeys(chord));
                    return true;
                }

                problem = "Write the keys like ctrl+shift+t, alt+f4 or enter.";
                return false;

            case CustomKind.Type:
                actions.Add(new InsertText(command.Value.Replace("\r\n", "\n")));
                return true;

            default:
                if (CommandParser.TryParse(value, new ParserOptions(), out actions)) return true;
                actions = [];
                problem = "That is not a command Nova knows. Try one from the Commands page.";
                return false;
        }
    }
}
