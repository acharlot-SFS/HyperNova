using System.Globalization;

namespace Nova.Core.Text.Cleanup;

/// <summary>Writes times, dates, money and numbers the way you would type them.</summary>
internal static class Numbers
{
    private static readonly HashSet<string> Months =
    [
        "january", "february", "march", "april", "may", "june", "july",
        "august", "september", "october", "november", "december",
    ];

    private static readonly HashSet<string> TimeLeadIns =
        ["at", "by", "around", "until", "till", "from", "before", "after", "to"];

    // A number in front of these is always written as digits.
    private static readonly HashSet<string> Measures =
    [
        "gb", "mb", "tb", "kb", "gigabytes", "megabytes", "km", "kg", "mph", "pixels", "px",
        "degrees", "ms", "milliseconds",
    ];

    private static readonly HashSet<string> Labels =
        ["version", "chapter", "page", "step", "number", "port", "room", "level", "phase", "episode"];

    public static void Apply(List<Token> tokens)
    {
        NormalizeMeridiems(tokens);

        for (var i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].IsBreak) continue;
            if (Months.Contains(tokens[i].Norm) && Date(tokens, i)) continue;
            if (Time(tokens, i)) continue;
            if (Year(tokens, i)) continue;
            Quantity(tokens, i);
        }
    }

    private static void NormalizeMeridiems(List<Token> tokens)
    {
        for (var i = 1; i < tokens.Count; i++)
        {
            if (tokens[i].Norm is not ("am" or "pm")) continue;
            var before = tokens[i - 1].Norm;
            // "I am" must stay lower case; only a number makes it a time.
            if (before.Length > 0 && (char.IsDigit(before[0]) || NumberWords.IsNumberWord(before)))
                tokens[i].Word = tokens[i].Word.ToUpperInvariant();
        }
    }

    /// <summary>The words of a number phrase, stopping at the first pause.</summary>
    private static List<string> Phrase(List<Token> tokens, int index)
    {
        var words = new List<string>();
        for (var i = index; i < tokens.Count && words.Count < 14; i++)
        {
            if (tokens[i].IsBreak) break;
            words.Add(tokens[i].Norm);
            if (tokens[i].HasPunctuation) break;
        }

        return words;
    }

    private static bool Date(List<Token> tokens, int index)
    {
        if (tokens[index].HasPunctuation || index + 1 >= tokens.Count) return false;
        var words = Phrase(tokens, index + 1);
        if (words.Count == 0 || !NumberWords.TryOrdinal(words, 0, out var day, out var used) || day is < 1 or > 31)
            return false;

        tokens[index].Word = char.ToUpperInvariant(tokens[index].Word[0]) + tokens[index].Word[1..];
        Replace(tokens, index + 1, used, day.ToString(CultureInfo.InvariantCulture));
        return true;
    }

    private static bool Time(List<Token> tokens, int index)
    {
        var words = Phrase(tokens, index);
        if (words.Count == 0) return false;

        int hour, used;
        if (int.TryParse(words[0], out var digits) && digits is >= 1 and <= 12)
        {
            hour = digits;
            used = 1;
        }
        else if (NumberWords.TryParse(words, 0, out var value, out used) && value is >= 1 and <= 12 && used == 1)
        {
            hour = (int)value;
        }
        else
        {
            return false;
        }

        int? minutes = null;
        var next = used;
        if (next < words.Count)
        {
            if (words[next] == "oh" && next + 1 < words.Count &&
                NumberWords.TryParse(words, next + 1, out var single, out var n) && single is >= 1 and <= 9)
            {
                minutes = (int)single;
                next += 1 + n;
            }
            else if (NumberWords.TryParse(words, next, out var m, out var count) && m is >= 10 and <= 59)
            {
                minutes = (int)m;
                next += count;
            }
        }

        var meridiem = next < words.Count && words[next] is "am" or "pm" ? words[next].ToUpperInvariant() : null;

        if (meridiem is null)
        {
            // Without AM/PM, only "at four thirty" is clearly a time.
            if (minutes is null || index == 0 || !TimeLeadIns.Contains(tokens[index - 1].Norm)) return false;
            if (next < words.Count && NumberWords.IsNumberWord(words[next])) return false;
            Replace(tokens, index, next, $"{hour}:{minutes:00}");
            return true;
        }

        var clock = minutes is null ? $"{hour}" : $"{hour}:{minutes:00}";
        Replace(tokens, index, next + 1, clock + " " + meridiem);
        return true;
    }

    // "twenty twenty six" → 2026
    private static bool Year(List<Token> tokens, int index)
    {
        var words = Phrase(tokens, index);
        if (words.Count < 2 || words[0] is not ("nineteen" or "twenty")) return false;
        if (!NumberWords.TryParse(words, 1, out var rest, out var used) || rest is < 10 or > 99) return false;
        var century = words[0] == "nineteen" ? 19 : 20;
        Replace(tokens, index, 1 + used, $"{century}{rest:00}");
        return true;
    }

    private static void Quantity(List<Token> tokens, int index)
    {
        var words = Phrase(tokens, index);
        if (words.Count == 0) return;

        long value;
        int used;
        string text;
        var spoken = false;

        if (NumberWords.TryParse(words, 0, out value, out used))
        {
            if (words[0] is "a" or "an" && used == 1) return;
            spoken = true;
            var hasScale = words.Take(used).Any(w => w is "thousand" or "million" or "billion");
            if (words[used - 1] is "million" or "billion" && value % 1_000_000 == 0)
            {
                text = value >= 1_000_000_000 && value % 1_000_000_000 == 0
                    ? $"{value / 1_000_000_000} billion"
                    : $"{value / 1_000_000} million";
            }
            else
            {
                text = value.ToString(hasScale ? "#,0" : "0", CultureInfo.InvariantCulture);
            }
        }
        else if (long.TryParse(words[0], NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out value))
        {
            used = 1;
            text = words[0];
        }
        else
        {
            return;
        }

        // Decimals: "three point five"
        if (used + 1 < words.Count && words[used] == "point")
        {
            var fraction = "";
            var k = used + 1;
            while (k < words.Count && Digit(words[k]) is { } d)
            {
                fraction += d;
                k++;
            }

            if (fraction.Length > 0)
            {
                text += "." + fraction;
                used = k;
                spoken = true;
                value = Math.Max(value, 10); // decimals are always digits
            }
        }

        if (used < words.Count && words[used] is "million" or "billion" or "thousand" && text.Contains('.'))
        {
            text += " " + words[used];
            used++;
        }

        var unit = used < words.Count ? words[used] : "";
        switch (unit)
        {
            case "percent":
                Replace(tokens, index, used + 1, text + "%");
                return;
            case "dollars" or "dollar" or "bucks":
                Money(tokens, index, used, text, "$");
                return;
            case "euros" or "euro":
                Money(tokens, index, used, text, "€");
                return;
        }

        if (!spoken) return;

        var labelled = index > 0 && Labels.Contains(tokens[index - 1].Norm);
        // One to nine read better as words in ordinary prose.
        if (value >= 10 || labelled || Measures.Contains(unit))
            Replace(tokens, index, used, text);
    }

    private static string? Digit(string word)
    {
        if (word is "zero" or "oh") return "0";
        return NumberWords.TryParse([word], 0, out var v, out _) && v is >= 0 and <= 9
            ? v.ToString(CultureInfo.InvariantCulture)
            : null;
    }

    private static void Money(List<Token> tokens, int index, int used, string amount, string symbol)
    {
        var consumed = used + 1;
        var text = symbol + amount;

        // "five dollars and fifty cents"
        var unitToken = tokens[index + used];
        if (!unitToken.HasPunctuation && index + used + 2 < tokens.Count && tokens[index + used + 1].Norm == "and")
        {
            var rest = Phrase(tokens, index + used + 2);
            if (NumberWords.TryParse(rest, 0, out var cents, out var n) && cents < 100 &&
                n < rest.Count && rest[n] is "cents" or "cent")
            {
                text += $".{cents:00}";
                consumed = used + 2 + n + 1;
            }
        }

        // "five million dollars" → "$5 million"
        Replace(tokens, index, consumed, text);
    }

    private static void Replace(List<Token> tokens, int index, int count, string text)
    {
        var lead = tokens[index].Lead;
        var trail = tokens[index + count - 1].Trail;
        tokens.RemoveRange(index, count);
        var parts = text.Split(' ');
        for (var i = 0; i < parts.Length; i++)
        {
            tokens.Insert(index + i, new Token(parts[i], i == parts.Length - 1 ? trail : "", i == 0 ? lead : ""));
        }
    }
}
