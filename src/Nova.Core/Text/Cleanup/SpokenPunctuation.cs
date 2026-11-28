namespace Nova.Core.Text.Cleanup;

/// <summary>Turns "comma", "question mark" or "new line" into the symbol itself.</summary>
internal static class SpokenPunctuation
{
    // Words that make a following "period"/"comma"/"colon" an ordinary noun.
    private static readonly HashSet<string> NounContext =
    [
        "the", "a", "an", "this", "that", "trial", "time", "grace", "notice", "probation", "probationary",
        "billing", "waiting", "class", "first", "second", "third", "fourth", "last", "next", "long",
        "short", "same", "my", "your", "his", "her", "their", "our", "free", "cooling", "oxford",
        "each", "every", "per", "which", "one", "reporting", "rental", "holding", "of",
    ];

    public static void Apply(List<Token> tokens)
    {
        for (var i = 0; i < tokens.Count; i++)
        {
            var w = tokens[i].Norm;
            var next = i + 1 < tokens.Count ? tokens[i + 1].Norm : "";

            if (w == "new" && next is "line" or "paragraph" && IsCommandPosition(tokens, i))
            {
                var br = new Token(next == "line" ? "\n" : "\n\n");
                tokens.RemoveRange(i, 2);
                tokens.Insert(i, br);
                if (i > 0) tokens[i - 1].Trail = tokens[i - 1].Trail.TrimEnd(',');
                continue;
            }

            if (w == "question" && next == "mark" && Attach(tokens, i, 2, "?")) { i--; continue; }
            if (w == "exclamation" && next is "mark" or "point" && Attach(tokens, i, 2, "!")) { i--; continue; }
            if (w == "full" && next == "stop" && Attach(tokens, i, 2, ".")) { i--; continue; }
            if (w is "semi" && next == "colon" && Attach(tokens, i, 2, ";")) { i--; continue; }
            if (w == "semicolon" && Attach(tokens, i, 1, ";")) { i--; continue; }
            if (w == "comma" && !InNounContext(tokens, i) && Attach(tokens, i, 1, ",")) { i--; continue; }
            if (w == "colon" && !InNounContext(tokens, i) && Attach(tokens, i, 1, ":")) { i--; continue; }
            if (w == "period" && !InNounContext(tokens, i) && next != "of" && Attach(tokens, i, 1, ".")) { i--; continue; }
            if (w == "ellipsis" && !InNounContext(tokens, i) && Attach(tokens, i, 1, "…")) { i--; continue; }

            if (w is "open" && next is "paren" or "parenthesis" or "quote" && i + 2 < tokens.Count)
            {
                var symbol = next == "quote" ? "\"" : "(";
                tokens.RemoveRange(i, 2);
                tokens[i].Lead = symbol + tokens[i].Lead;
                continue;
            }

            if (i > 0 && w == "close" && next is "paren" or "parenthesis" or "quote")
            {
                var symbol = next == "quote" ? "\"" : ")";
                var trail = tokens[i + 1].Trail;
                tokens.RemoveRange(i, 2);
                tokens[i - 1].Trail = tokens[i - 1].Trail.TrimEnd(',') + symbol + trail;
                i--;
                continue;
            }

            if (i > 0 && w == "unquote")
            {
                tokens[i - 1].Trail = tokens[i - 1].Trail.TrimEnd(',') + "\"" + tokens[i].Trail;
                tokens.RemoveAt(i);
                i--;
            }
        }
    }

    // "new line" is a command at the start/end or beside a pause, not in "a new line of products".
    private static bool IsCommandPosition(List<Token> tokens, int i)
    {
        if (i > 0 && NounContext.Contains(tokens[i - 1].Norm)) return false;
        if (i + 2 < tokens.Count && tokens[i + 2].Norm == "of") return false;
        return true;
    }

    private static bool InNounContext(List<Token> tokens, int i) =>
        i > 0 && !tokens[i - 1].HasPunctuation && NounContext.Contains(tokens[i - 1].Norm);

    private static bool Attach(List<Token> tokens, int i, int count, string symbol)
    {
        if (i == 0 || tokens[i - 1].IsBreak) return false;
        var previous = tokens[i - 1];
        previous.Trail = previous.Trail.TrimEnd('.', ',', ';', ':', '!', '?', '…') + symbol;
        tokens.RemoveRange(i, count);
        return true;
    }
}
