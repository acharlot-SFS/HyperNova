using Nova.Core.Text.Cleanup;

namespace Nova.Core.Text;

public enum CleanupLevel
{
    /// <summary>Exactly what the recogniser heard.</summary>
    Off,

    /// <summary>Fillers, repeats, spoken punctuation and capitals.</summary>
    Basic,

    /// <summary>Basic, plus changes of mind, numbers, times, lists and email layout.</summary>
    Full,
}

public enum TextTarget
{
    General,
    Terminal,
}

public sealed class CleanupOptions
{
    public CleanupLevel Level { get; init; } = CleanupLevel.Full;
    public TextTarget Target { get; init; } = TextTarget.General;
    public IReadOnlyList<DictionaryEntry> Dictionary { get; init; } = [];
    public IReadOnlyList<Snippet> Snippets { get; init; } = [];
}

/// <summary>Turns what was said into text you can send. Runs in well under a millisecond.</summary>
public static class CleanupPipeline
{
    public static string Clean(string heard, CleanupOptions options)
    {
        if (string.IsNullOrWhiteSpace(heard)) return "";

        var expanded = Vocabulary.ExpandSnippets(heard.Trim(), options.Snippets, out var wholeSnippet);
        if (wholeSnippet) return expanded;

        if (options.Target == TextTarget.Terminal && options.Level != CleanupLevel.Off)
        {
            var command = TerminalFormatter.Format(Prepare(expanded).TrimEnd('.', '!', '?'));
            if (command.Length > 0) return Vocabulary.Apply(command, options.Dictionary);
        }

        if (options.Level == CleanupLevel.Off)
            return Vocabulary.Apply(expanded, options.Dictionary);

        var tokens = Token.Tokenize(Prepare(expanded));
        var full = options.Level == CleanupLevel.Full;

        SpokenPunctuation.Apply(tokens);
        Disfluencies.RemoveFillers(tokens);
        Disfluencies.RemoveRepeats(tokens);
        if (full) SelfCorrections.Apply(tokens);
        Addresses.Apply(tokens);
        if (full)
        {
            Numbers.Apply(tokens);
            Layout.Greeting(tokens);
            Layout.Email(tokens);
            Layout.List(tokens);
        }

        Capitalization.Apply(tokens, addFinalPeriod: full && options.Target == TextTarget.General);

        var text = Token.Join(tokens);
        return Vocabulary.Apply(text, [.. options.Dictionary, .. Vocabulary.BuiltIn]);
    }

    // "4 p.m." tokenises badly, so write it "4 pm" (keeping a sentence-ending period).
    // The recogniser's spacing also varies from run to run: "for$50", "3pm".
    private static string Prepare(string text) =>
        System.Text.RegularExpressions.Regex.Replace(
            System.Text.RegularExpressions.Regex.Replace(text,
                @"(?<=\p{L})(?=[$€£]\d)|(?<=\d)(?=(?i:[ap]\.?m)(?![\p{L}\p{N}]))", " "),
            @"(?<![\p{L}])([ap])\.\s?m\.(?<rest>\s+(?=\p{Lu})|\s*$)?",
            m =>
            {
                var meridiem = m.Groups[1].Value.ToLowerInvariant() + "m";
                return m.Groups["rest"].Success ? meridiem + "." + m.Groups["rest"].Value : meridiem;
            },
            System.Text.RegularExpressions.RegexOptions.None);
}
