namespace Nova.Core.Text.Cleanup;

/// <summary>
/// Follows changes of mind: "Friday at 4 PM, no, 5 PM" keeps only the 5 PM.
/// Deliberately conservative: when it cannot tell what is being replaced, it changes nothing.
/// </summary>
internal static class SelfCorrections
{
    private sealed record Marker(string[] Words, bool NeedsPause);

    private static readonly Marker[] Markers =
    [
        new(["oh", "actually", "no"], false),
        new(["oh", "wait", "no"], false),
        new(["no", "wait"], false),
        new(["wait", "no"], false),
        new(["actually", "no"], false),
        new(["no", "actually"], false),
        new(["no", "sorry"], false),
        new(["sorry", "i", "mean"], false),
        new(["or", "rather"], false),
        new(["scratch", "that"], false),
        new(["make", "that"], true),
        new(["oh", "no"], true),
        new(["i", "mean"], true),
        new(["no"], true),
        new(["actually"], true),
        new(["sorry"], true),
    ];

    private enum Category { None, Time, Day, Month, Number, Name }

    private static readonly HashSet<string> Days =
    [
        "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday",
        "today", "tomorrow", "tonight", "yesterday",
    ];

    private static readonly HashSet<string> Months =
    [
        "january", "february", "march", "april", "may", "june", "july",
        "august", "september", "october", "november", "december",
    ];

    private static readonly HashSet<string> TimeSuffix = ["am", "pm", "o'clock"];
    private static readonly HashSet<string> TimeWords = ["noon", "midnight"];
    private static readonly HashSet<string> NumberUnits =
        ["dollars", "bucks", "percent", "euros", "minutes", "hours", "days", "weeks", "people"];

    public static void Apply(List<Token> tokens)
    {
        for (var i = 1; i < tokens.Count; i++)
        {
            foreach (var marker in Markers)
            {
                if (!Matches(tokens, i, marker)) continue;
                if (TryCorrect(tokens, i, marker)) i = 0; // restart: indexes moved
                break;
            }
        }
    }

    private static bool Matches(List<Token> tokens, int index, Marker marker)
    {
        var length = marker.Words.Length;
        if (index + length > tokens.Count) return false;
        for (var k = 0; k < length; k++)
        {
            if (tokens[index + k].Norm != marker.Words[k]) return false;
        }

        if (!marker.NeedsPause) return true;

        // A bare "no" or "actually" only counts when spoken as an aside: ", no," / "— actually,".
        if (!tokens[index - 1].HasPunctuation) return false;
        var last = tokens[index + length - 1];
        return marker.Words is ["i", "mean"] or ["make", "that"] || last.HasComma;
    }

    private static bool TryCorrect(List<Token> tokens, int markerStart, Marker marker)
    {
        var after = markerStart + marker.Words.Length;

        if (marker.Words is ["scratch", "that"]) return Scratch(tokens, markerStart, after);
        if (after >= tokens.Count) return false;

        // The replacement runs up to the next pause.
        var correctionEnd = after;
        while (correctionEnd < tokens.Count - 1 && !tokens[correctionEnd].HasPunctuation && !tokens[correctionEnd].IsBreak)
            correctionEnd++;
        var correction = tokens.GetRange(after, correctionEnd - after + 1);

        var sentenceStart = SentenceStart(tokens, markerStart - 1);

        var category = Classify(correction, 0, out var correctionSpan);
        if (category != Category.None && correction.Count <= 5)
        {
            for (var j = markerStart - 1; j >= sentenceStart; j--)
            {
                if (!TryFindSpanEndingAt(tokens, j, sentenceStart, category, out var spanStart)) continue;

                var kept = tokens.GetRange(j + 1, markerStart - j - 1)
                    .Where(t => !correction.Skip(correctionSpan).Any(c => c.Norm == t.Norm))
                    .Select(t => t.Clone())
                    .ToList();

                var replacement = new List<Token>();
                replacement.AddRange(correction);
                // The pause that closed the correction is not part of the sentence.
                if (replacement[^1].Trail == ",") replacement[^1].Trail = "";
                if (kept.Count > 0)
                {
                    // Keep trailing words of the original ("... 5 PM in the lobby").
                    var finalTrail = replacement[^1].Trail;
                    replacement[^1].Trail = "";
                    kept[^1].Trail = finalTrail.Length > 0 ? finalTrail : kept[^1].Trail.TrimEnd(',');
                    replacement.AddRange(kept);
                }

                tokens.RemoveRange(spanStart, correctionEnd - spanStart + 1);
                tokens.InsertRange(spanStart, replacement);
                return true;
            }
        }

        // "send it to John, no wait, send it to Jane": restart from the repeated word.
        var anchor = correction[0].Norm;
        for (var j = markerStart - 1; j >= sentenceStart; j--)
        {
            if (tokens[j].Norm != anchor) continue;
            if (markerStart - j > correction.Count + 3) break;
            tokens.RemoveRange(j, after - j);
            return true;
        }

        return false;
    }

    private static bool Scratch(List<Token> tokens, int markerStart, int after)
    {
        var start = SentenceStart(tokens, markerStart - 1);
        tokens.RemoveRange(start, after - start);
        return true;
    }

    private static int SentenceStart(List<Token> tokens, int from)
    {
        var start = from;
        while (start > 0 && !tokens[start - 1].EndsSentence) start--;
        return start;
    }

    private static Category Classify(IReadOnlyList<Token> tokens, int index, out int length)
    {
        length = 1;
        var t = tokens[index];
        var w = t.Norm;
        var next = index + 1 < tokens.Count ? tokens[index + 1].Norm : "";

        if (Days.Contains(w)) return Category.Day;
        if (Months.Contains(w))
        {
            length = next.Any(char.IsDigit) || NumberWords.IsNumberWord(next) || NumberWords.TryOrdinal(next, out _) ? 2 : 1;
            return Category.Month;
        }

        if (TimeWords.Contains(w) || w.Contains(':')) return Category.Time;
        if (IsNumeric(w))
        {
            var k = index + 1;
            while (k < tokens.Count && NumberWords.IsNumberWord(tokens[k].Norm)) k++;
            if (k < tokens.Count && TimeSuffix.Contains(tokens[k].Norm))
            {
                length = k - index + 1;
                return Category.Time;
            }

            length = k < tokens.Count && NumberUnits.Contains(tokens[k].Norm) ? k - index + 1 : k - index;
            return Category.Number;
        }

        if (t.Word.Length > 1 && char.IsUpper(t.Word[0]) && !t.Word.StartsWith('I')) return Category.Name;
        return Category.None;
    }

    private static bool IsNumeric(string word) =>
        word.Length > 0 && (char.IsDigit(word[0]) || word[0] == '$' || NumberWords.IsNumberWord(word));

    private static bool TryFindSpanEndingAt(List<Token> tokens, int end, int floor, Category category, out int start)
    {
        start = end;
        var w = tokens[end].Norm;

        switch (category)
        {
            case Category.Day:
                return Days.Contains(w);

            case Category.Month:
                if (Months.Contains(w)) return true;
                if (end > floor && Months.Contains(tokens[end - 1].Norm))
                {
                    start = end - 1;
                    return true;
                }

                return false;

            case Category.Time:
                if (TimeWords.Contains(w) || w.Contains(':')) return true;
                if (!TimeSuffix.Contains(w) && !IsNumeric(w)) return false;
                while (start > floor && (IsNumeric(tokens[start - 1].Norm) || tokens[start - 1].Norm.Contains(':')))
                    start--;
                return start < end || IsNumeric(w);

            case Category.Number:
                var numberEnd = end;
                if (NumberUnits.Contains(w) && end > floor) numberEnd = end - 1;
                if (!IsNumeric(tokens[numberEnd].Norm)) return false;
                start = numberEnd;
                while (start > floor && IsNumeric(tokens[start - 1].Norm)) start--;
                return true;

            case Category.Name:
                if (end == floor) return false; // a sentence's first capital proves nothing
                var token = tokens[end];
                return token.Word.Length > 1 && char.IsUpper(token.Word[0]) && !token.Word.StartsWith("I'") &&
                       !Days.Contains(w) && !Months.Contains(w);

            default:
                return false;
        }
    }
}
