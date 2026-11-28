namespace Nova.Core.Text;

/// <summary>Reads spoken numbers ("one hundred and twenty five") as values.</summary>
public static class NumberWords
{
    private static readonly Dictionary<string, int> Units = new()
    {
        ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5,
        ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9,
    };

    private static readonly Dictionary<string, int> Teens = new()
    {
        ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14,
        ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19,
    };

    private static readonly Dictionary<string, int> Tens = new()
    {
        ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50,
        ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90,
    };

    private static readonly Dictionary<string, long> Scales = new()
    {
        ["thousand"] = 1_000, ["million"] = 1_000_000, ["billion"] = 1_000_000_000,
    };

    private static readonly Dictionary<string, int> Ordinals = new()
    {
        ["first"] = 1, ["second"] = 2, ["third"] = 3, ["fourth"] = 4, ["fifth"] = 5, ["sixth"] = 6,
        ["seventh"] = 7, ["eighth"] = 8, ["ninth"] = 9, ["tenth"] = 10, ["eleventh"] = 11,
        ["twelfth"] = 12, ["thirteenth"] = 13, ["fourteenth"] = 14, ["fifteenth"] = 15,
        ["sixteenth"] = 16, ["seventeenth"] = 17, ["eighteenth"] = 18, ["nineteenth"] = 19,
        ["twentieth"] = 20, ["thirtieth"] = 30,
    };

    public static bool IsNumberWord(string word)
    {
        word = word.ToLowerInvariant();
        if (word.Contains('-')) return word.Split('-').All(IsNumberWord);
        return word == "zero" || word == "hundred" || Units.ContainsKey(word) || Teens.ContainsKey(word)
               || Tens.ContainsKey(word) || Scales.ContainsKey(word);
    }

    /// <summary>Ordinal value of "third", "3rd" or "twenty-first".</summary>
    public static bool TryOrdinal(string word, out int value)
    {
        word = word.ToLowerInvariant();
        if (Ordinals.TryGetValue(word, out value)) return true;

        var dash = word.Split('-');
        if (dash.Length == 2 && Tens.TryGetValue(dash[0], out var tens) &&
            Ordinals.TryGetValue(dash[1], out var unit) && unit < 10)
        {
            value = tens + unit;
            return true;
        }

        if (word.Length > 2 && (word.EndsWith("st") || word.EndsWith("nd") || word.EndsWith("rd") || word.EndsWith("th")) &&
            int.TryParse(word[..^2], out value))
            return true;

        value = 0;
        return false;
    }

    /// <summary>Ordinal that may span two words ("twenty first").</summary>
    public static bool TryOrdinal(IReadOnlyList<string> words, int index, out int value, out int consumed)
    {
        consumed = 0;
        value = 0;
        if (index >= words.Count) return false;

        var word = words[index].ToLowerInvariant();
        if (index + 1 < words.Count && Tens.TryGetValue(word, out var tens) &&
            Ordinals.TryGetValue(words[index + 1].ToLowerInvariant(), out var unit) && unit < 10)
        {
            value = tens + unit;
            consumed = 2;
            return true;
        }

        if (!TryOrdinal(word, out value)) return false;
        consumed = 1;
        return true;
    }

    private enum Kind { None, Unit, Teen, Tens, Hundred, Scale, And }

    /// <summary>
    /// Reads the longest well-formed number starting at <paramref name="index"/>.
    /// "four thirty" reads as 4 (one word), because it is a time and not a single number.
    /// </summary>
    public static bool TryParse(IReadOnlyList<string> words, int index, out long value, out int consumed)
    {
        value = 0;
        consumed = 0;
        long total = 0, current = 0;
        var last = Kind.None;
        var lastScale = long.MaxValue;
        var i = index;
        var used = 0;

        while (i < words.Count)
        {
            var word = words[i].ToLowerInvariant();

            if (word.Contains('-') && word.Split('-') is [var a, var b] &&
                Tens.TryGetValue(a, out var ta) && Units.TryGetValue(b, out var ub) &&
                last is Kind.None or Kind.Hundred or Kind.Scale or Kind.And)
            {
                current += ta + ub;
                last = Kind.Unit;
            }
            else if (word == "zero" && last == Kind.None)
            {
                i++;
                used = i - index;
                break;
            }
            else if (Units.TryGetValue(word, out var unit) &&
                     last is Kind.None or Kind.Tens or Kind.Hundred or Kind.Scale or Kind.And)
            {
                current += unit;
                last = Kind.Unit;
            }
            else if (Teens.TryGetValue(word, out var teen) &&
                     last is Kind.None or Kind.Hundred or Kind.Scale or Kind.And)
            {
                current += teen;
                last = Kind.Teen;
            }
            else if (Tens.TryGetValue(word, out var ten) &&
                     last is Kind.None or Kind.Hundred or Kind.Scale or Kind.And)
            {
                current += ten;
                last = Kind.Tens;
            }
            else if (word == "hundred" && last is Kind.Unit or Kind.Teen or Kind.Tens && current < 100)
            {
                current *= 100;
                last = Kind.Hundred;
            }
            else if (Scales.TryGetValue(word, out var scale) &&
                     last is Kind.Unit or Kind.Teen or Kind.Tens or Kind.Hundred && scale < lastScale)
            {
                total += current * scale;
                current = 0;
                lastScale = scale;
                last = Kind.Scale;
            }
            else if (word is "a" or "an" && last == Kind.None && i + 1 < words.Count &&
                     (words[i + 1].Equals("hundred", StringComparison.OrdinalIgnoreCase) ||
                      Scales.ContainsKey(words[i + 1].ToLowerInvariant())))
            {
                current = 1;
                last = Kind.Unit;
            }
            else if (word == "and" && last is Kind.Hundred or Kind.Scale && i + 1 < words.Count &&
                     IsSmall(words[i + 1]))
            {
                last = Kind.And;
                i++;
                continue;
            }
            else
            {
                break;
            }

            i++;
            used = i - index;
        }

        if (used == 0) return false;
        value = total + current;
        consumed = used;
        return true;
    }

    private static bool IsSmall(string word)
    {
        word = word.ToLowerInvariant();
        return Units.ContainsKey(word) || Teens.ContainsKey(word) || Tens.ContainsKey(word.Split('-')[0]);
    }
}
