using System.Text.RegularExpressions;

namespace Nova.Core.Text;

/// <summary>A word the user wants spelled a particular way, with the ways it tends to be misheard.</summary>
public sealed class DictionaryEntry
{
    public string Word { get; set; } = "";
    public List<string> SoundsLike { get; set; } = [];
}

/// <summary>A spoken shortcut that expands to longer text.</summary>
public sealed class Snippet
{
    public string Trigger { get; set; } = "";
    public string Text { get; set; } = "";

    /// <summary>When off, the trigger only expands if it is the whole dictation or follows "insert".</summary>
    public bool ExpandAnywhere { get; set; }
}

public static class Vocabulary
{
    /// <summary>Names the recogniser commonly splits or mis-cases.</summary>
    public static readonly IReadOnlyList<DictionaryEntry> BuiltIn =
    [
        Entry("ChatGPT", "chat gpt", "chat g p t", "chatgpt"),
        Entry("Claude Code", "claude code", "cloud code"),
        Entry("GitHub", "git hub", "github"),
        Entry("JavaScript", "java script", "javascript"),
        Entry("TypeScript", "type script", "typescript"),
        Entry("OpenAI", "open ai", "openai"),
        Entry("VS Code", "vs code", "v s code"),
        Entry("PowerShell", "power shell", "powershell"),
        Entry("YouTube", "you tube", "youtube"),
        Entry("LinkedIn", "linked in", "linkedin"),
        Entry("macOS", "mac os", "macos"),
        Entry("iPhone", "i phone", "iphone"),
        Entry("API", "a p i"),
    ];

    private static DictionaryEntry Entry(string word, params string[] soundsLike) =>
        new() { Word = word, SoundsLike = [.. soundsLike] };

    public static string Apply(string text, IEnumerable<DictionaryEntry> entries)
    {
        foreach (var entry in entries)
        {
            if (string.IsNullOrWhiteSpace(entry.Word)) continue;
            foreach (var variant in entry.SoundsLike.Append(entry.Word)
                         .Where(v => !string.IsNullOrWhiteSpace(v))
                         .OrderByDescending(v => v.Length))
            {
                text = WholeWords(variant).Replace(text, m => IsInsideAddress(text, m) ? m.Value : entry.Word);
            }
        }

        return text;
    }

    public static string ExpandSnippets(string text, IEnumerable<Snippet> snippets, out bool expandedWhole)
    {
        expandedWhole = false;
        var bare = Bare(text);

        foreach (var snippet in snippets.OrderByDescending(s => s.Trigger.Length))
        {
            var trigger = Bare(snippet.Trigger);
            if (trigger.Length == 0) continue;

            if (bare == trigger || bare == "insert " + trigger)
            {
                expandedWhole = true;
                return snippet.Text;
            }

            var pattern = snippet.ExpandAnywhere
                ? $@"(?<![\w@])(?:insert\s+)?{Words(snippet.Trigger)}(?![\w@])"
                : $@"(?<![\w@])insert\s+{Words(snippet.Trigger)}(?![\w@])";
            text = Regex.Replace(text, pattern, _ => snippet.Text, RegexOptions.IgnoreCase);
        }

        return text;
    }

    private static string Bare(string text) =>
        string.Join(' ', Regex.Replace(text.ToLowerInvariant(), @"[^\p{L}\p{N}'\s]", " ")
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Words(string phrase) =>
        string.Join(@"\s+", phrase.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape));

    private static Regex WholeWords(string phrase) =>
        new($@"(?<![\w@]){Words(phrase)}(?![\w@])", RegexOptions.IgnoreCase);

    // Leave "github.com/me" alone.
    private static bool IsInsideAddress(string text, Match match)
    {
        var after = match.Index + match.Length;
        if (after + 1 < text.Length && text[after] is '.' or '/' && char.IsLetterOrDigit(text[after + 1])) return true;
        return match.Index > 0 && text[match.Index - 1] is '.' or '/';
    }
}
