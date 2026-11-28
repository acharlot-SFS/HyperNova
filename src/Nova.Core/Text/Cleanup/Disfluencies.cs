namespace Nova.Core.Text.Cleanup;

/// <summary>Removes ums, stumbles and repeated words.</summary>
internal static class Disfluencies
{
    private static readonly HashSet<string> Fillers =
    [
        "um", "uh", "umm", "uhh", "uhm", "um-hm", "er", "erm", "hmm", "hm", "mm", "mmm",
    ];

    // "I think so" must survive even next to an "um".
    private static readonly HashSet<string> SoPredecessors =
    [
        "think", "hope", "guess", "believe", "suppose", "did", "do", "does", "say", "said", "and",
        "or", "is", "was", "even", "not", "why", "if", "do", "thought", "told", "doing", "be",
    ];

    // Words a comma would not naturally follow: "to, uh, finish" becomes "to finish".
    private static readonly HashSet<string> DanglingWords =
    [
        "to", "the", "a", "an", "and", "or", "but", "of", "is", "are", "was", "were", "in", "on", "at",
        "for", "with", "that", "we", "i", "you", "they", "my", "our", "your", "this", "like", "then",
        "be", "it's", "i'm", "can", "will", "would", "should", "just", "very", "really", "from", "into",
    ];

    // Words that may legitimately repeat.
    private static readonly HashSet<string> MayRepeat =
    [
        "had", "that", "very", "really", "so", "no", "bye", "ha", "many", "much", "more", "far",
        "long", "night", "knock", "chop", "yada", "blah", "never", "is",
    ];

    public static bool IsFiller(string normalized) => Fillers.Contains(normalized);

    public static void RemoveFillers(List<Token> tokens)
    {
        MarkLeadingOpeners(tokens);
        RemoveFillerSo(tokens);

        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];

            if (Fillers.Contains(token.Norm))
            {
                Remove(tokens, i, 1);
                i--;
                continue;
            }

            // ", like," and ", you know," are verbal padding only when set off by pauses.
            if (token.Norm == "like" && token.HasComma && i > 0 && tokens[i - 1].HasComma)
            {
                Remove(tokens, i, 1);
                i--;
                continue;
            }

            if (token.Norm == "you" && i + 1 < tokens.Count && tokens[i + 1].Norm == "know" &&
                tokens[i + 1].HasComma && i > 0 && tokens[i - 1].HasComma)
            {
                Remove(tokens, i, 2);
                i--;
            }
        }
    }

    private static void MarkLeadingOpeners(List<Token> tokens)
    {
        // "Okay so, um, the plan..." → "The plan..."
        while (tokens.Count > 2)
        {
            var first = tokens[0].Norm;
            var second = tokens[1].Norm;
            if (first is "okay" or "ok" && second == "so" &&
                (tokens[1].HasComma || Fillers.Contains(tokens[2].Norm)))
            {
                tokens.RemoveRange(0, 2);
                continue;
            }

            if (first == "so" && (tokens[0].HasComma || Fillers.Contains(second)))
            {
                tokens.RemoveAt(0);
                continue;
            }

            break;
        }
    }

    private static void RemoveFillerSo(List<Token> tokens)
    {
        for (var i = 1; i < tokens.Count; i++)
        {
            if (tokens[i].Norm != "so") continue;
            var nextIsFiller = i + 1 < tokens.Count && Fillers.Contains(tokens[i + 1].Norm);
            var previousIsFiller = Fillers.Contains(tokens[i - 1].Norm);
            if (!nextIsFiller && !previousIsFiller) continue;
            if (SoPredecessors.Contains(tokens[i - 1].Norm)) continue;
            Remove(tokens, i, 1);
            i--;
        }
    }

    private static void Remove(List<Token> tokens, int index, int count)
    {
        var last = tokens[index + count - 1];
        var previous = index > 0 ? tokens[index - 1] : null;

        if (previous is { IsBreak: false })
        {
            var end = new string(last.Trail.Where(c => c is '.' or '!' or '?').ToArray());
            if (end.Length > 0)
                previous.Trail = previous.Trail.TrimEnd(',', ';', ':', '.') + end;
            else if (last.HasComma && previous.HasComma && DanglingWords.Contains(previous.Norm))
                previous.Trail = previous.Trail.TrimEnd(',');
        }

        var lead = tokens[index].Lead;
        tokens.RemoveRange(index, count);
        if (lead.Length > 0 && index < tokens.Count) tokens[index].Lead = lead + tokens[index].Lead;
    }

    public static void RemoveRepeats(List<Token> tokens)
    {
        // Longest phrases first, so "we need to we need to" collapses as one unit.
        for (var size = 4; size >= 1; size--)
        {
            for (var i = 0; i + 2 * size <= tokens.Count; i++)
            {
                if (!IsRepeat(tokens, i, size)) continue;
                tokens.RemoveRange(i, size);
                i--;
            }
        }
    }

    private static bool IsRepeat(List<Token> tokens, int start, int size)
    {
        for (var k = 0; k < size; k++)
        {
            var a = tokens[start + k];
            var b = tokens[start + size + k];
            if (a.IsBreak || b.IsBreak) return false;
            if (a.Norm != b.Norm) return false;
            if (a.Norm.Any(char.IsDigit) || NumberWords.IsNumberWord(a.Norm)) return false;
            if (a.EndsSentence) return false; // "Done. Done." is two sentences.
        }

        return size > 1 || !MayRepeat.Contains(tokens[start].Norm);
    }
}
