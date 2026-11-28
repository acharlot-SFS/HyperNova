using System.Text;

namespace Nova.Core.Text;

/// <summary>A word with the punctuation around it. Line breaks are tokens of their own.</summary>
public sealed class Token
{
    private const string LeadChars = "([{\"“‘";
    private const string TrailChars = ".,!?;:)]}\"”’…";

    public string Lead { get; set; } = "";
    public string Word { get; set; } = "";
    public string Trail { get; set; } = "";

    public Token() { }

    public Token(string word, string trail = "", string lead = "")
    {
        Word = word;
        Trail = trail;
        Lead = lead;
    }

    public bool IsBreak => Word is "\n" or "\n\n";

    /// <summary>Lower-cased word with straight apostrophes, for matching.</summary>
    public string Norm => Word.ToLowerInvariant().Replace('’', '\'');

    public bool EndsSentence => IsBreak || Trail.IndexOfAny(['.', '!', '?', '…']) >= 0;

    public bool HasPunctuation => Trail.Length > 0;

    public bool HasComma => Trail.Contains(',');

    public Token Clone() => new() { Lead = Lead, Word = Word, Trail = Trail };

    public override string ToString() => Lead + Word + Trail;

    public static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        var lines = text.Replace("\r\n", "\n").Split('\n');
        for (var l = 0; l < lines.Length; l++)
        {
            if (l > 0)
            {
                // Two newlines in a row become one paragraph break.
                if (tokens.Count > 0 && tokens[^1].Word == "\n") tokens[^1].Word = "\n\n";
                else if (tokens.Count == 0 || tokens[^1].Word != "\n\n") tokens.Add(new Token("\n"));
            }

            foreach (var chunk in lines[l].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries))
                tokens.Add(Split(chunk));
        }

        return tokens;
    }

    private static Token Split(string chunk)
    {
        var start = 0;
        while (start < chunk.Length && LeadChars.Contains(chunk[start])) start++;
        var end = chunk.Length;
        while (end > start && TrailChars.Contains(chunk[end - 1])) end--;

        // A chunk that is only punctuation stays a word of its own.
        if (start >= end) return new Token(chunk);

        return new Token(chunk[start..end], chunk[end..], chunk[..start]);
    }

    public static string Join(IReadOnlyList<Token> tokens)
    {
        var sb = new StringBuilder();
        var atLineStart = true;
        foreach (var token in tokens)
        {
            if (token.IsBreak)
            {
                while (sb.Length > 0 && sb[^1] == ' ') sb.Length--;
                sb.Append(token.Word);
                atLineStart = true;
                continue;
            }

            if (token.ToString().Length == 0) continue;
            if (!atLineStart) sb.Append(' ');
            sb.Append(token);
            atLineStart = false;
        }

        return sb.ToString().Trim();
    }
}
