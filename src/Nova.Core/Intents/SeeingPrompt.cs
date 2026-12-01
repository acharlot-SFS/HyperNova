using System.Text;

namespace Nova.Core.Intents;

/// <summary>
/// What a model that can see is told, so that it decides in one go whether a request means pressing
/// something in the window or doing one of Nova's commands.
/// </summary>
public static class SeeingPrompt
{
    public const string Press = "press ";

    /// <summary>The unchanging part, read once.</summary>
    public static string Prefix { get; } = Build();

    /// <summary>The part for one request; <paramref name="picture"/> marks where the picture goes.</summary>
    public static string Suffix(string request, string app, IReadOnlyList<string> labels, string picture)
    {
        var names = string.Join("; ", labels.Select((label, i) =>
            $"{i + 1} {(label.Length == 0 ? "(no name)" : Plain(label, 40))}"));
        return $"<|im_start|>user\n{picture}\nApp: {Plain(app, 80)}\nThe numbers: {names}\n" +
               $"They said: {Plain(request, 300)}" + Reminder() + "<|im_end|>\n<|im_start|>assistant\n";
    }

    // Experiment only.
    private static string Reminder() => Environment.GetEnvironmentVariable("NOVA_LAST") switch
    {
        "1" => "\nIf pressing something numbered in the picture is how a person would do that here, reply press and its number. Otherwise a command, or none.",
        "2" => "\nWhat would a person click or do here to act on that? Reply press N for a numbered thing in the picture, or a command, or none.",
        "3" => "\nThey are looking at this window and want you to act. Pick the numbered button or command that does it.",
        _ => "",
    };

    /// <summary>
    /// A command, "press N" or "none". Clicking by words is left out: what is in the window is
    /// pressed by its number.
    /// </summary>
    public static string Grammar(string request, int marks)
    {
        var grammar = IntentCode.GrammarFor(request).Replace("\"click \" words | ", "");
        if (marks == 0) return grammar;
        var numbers = string.Join(" | ", Enumerable.Range(1, marks).Select(n => $"\"{n}\""));
        return grammar.Replace("root ::= \"none\" |", "root ::= \"none\" | \"press \" mark |") + "\nmark ::= " + numbers;
    }

    /// <summary>The index of the thing to press, or null if the reply is not about pressing.</summary>
    public static int? Pressed(string reply, int marks) =>
        reply.StartsWith(Press, StringComparison.Ordinal) && int.TryParse(reply[Press.Length..], out var n) &&
        n >= 1 && n <= marks
            ? n - 1
            : null;

    // Strips anything that could pass for the chat markers.
    private static string Plain(string text, int most)
    {
        var plain = text.Replace('<', ' ').Replace('>', ' ').Replace(';', ',').Replace('\n', ' ').Replace('\r', ' ').Trim();
        return plain.Length <= most ? plain : plain[..most];
    }

    private static string Build()
    {
        var system = new StringBuilder();
        if (Environment.GetEnvironmentVariable("NOVA_SHORT") == "1")
        {
            system.Append("The user is looking at the window in the picture and speaks to you instead of using the mouse. ");
            system.Append("Things that can be pressed have red numbers. People rarely name a button: they say what they feel or want, ");
            system.Append("and you work out which button does that, as a helpful person at the keyboard would. ");
            system.Append("For example, praising or agreeing means the like button; wanting to reply means the comment button.\n");
            system.Append("Reply \"press N\" for a numbered thing, or one of these commands: ");
            system.Append(string.Join(", ", IntentCode.Simple.Select(s => s.Name)));
            system.Append(", set_volume <0-100>, open <app or website>, search <words>, type <exact words>, pick <n> <kind>, switch_tab <title>. ");
            system.Append("Reply none only for small talk or a question that nothing on screen answers.");
            return $"<|im_start|>system\n{system}<|im_end|>\n";
        }

        system.Append("You work the user's Windows computer for them. You are given the app in front, a picture ");
        system.Append("of its window with red numbers on what can be pressed, and what the user said. ");
        system.Append("Work out what they are trying to do, even when they do not name any button. Reply with one of:\n");
        system.Append("press N : press the thing numbered N, when something in the window does what they want\n");
        system.Append("a command from the list, when the command does what they want\n");
        system.Append("none : when they are only chatting or asking a question, say not to do something, ");
        system.Append("or nothing here would do it\n");
        system.Append("Reply with nothing else.\n\nCommands:\n");
        foreach (var (name, meaning) in IntentCode.Simple) system.Append($"{name}: {meaning}\n");
        foreach (var (name, argument, meaning) in IntentCode.WithArgument.Where(c => c.Name != "click"))
            system.Append($"{name} <{argument}>: {meaning}\n");
        system.Append("\nExamples: \"this is deafening\" is volume_down. \"that's enough of this tab\" is close_tab. ");
        system.Append("\"I agree with them\", with a thumbs-up numbered 3, is press 3. ");
        system.Append("\"I want to change how it looks\", with a Settings button numbered 5, is press 5.");
        return $"<|im_start|>system\n{system}<|im_end|>\n";
    }
}
