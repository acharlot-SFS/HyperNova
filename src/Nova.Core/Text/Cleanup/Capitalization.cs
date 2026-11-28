namespace Nova.Core.Text.Cleanup;

internal static class Capitalization
{
    private static readonly HashSet<string> AlwaysCapital =
    [
        "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday",
        "january", "february", "april", "june", "july", "august", "september", "october",
        "november", "december",
    ];

    public static void Apply(List<Token> tokens, bool addFinalPeriod)
    {
        var sentenceStart = true;
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.IsBreak)
            {
                sentenceStart = true;
                continue;
            }

            var norm = token.Norm;
            if (norm == "i" || norm.StartsWith("i'"))
                token.Word = "I" + token.Word[1..];
            else if (AlwaysCapital.Contains(norm))
                token.Word = Upper(token.Word);

            if (sentenceStart && !KeepsLowerCase(token.Word))
                token.Word = Upper(token.Word);

            // A list number ("1.") does not end a sentence; the item after it still starts one.
            var isListNumber = token.Trail.Length == 0 && token.Word.Length is 2 or 3 && token.Word.EndsWith('.');
            sentenceStart = isListNumber || (token.EndsSentence && !IsAbbreviation(token));
        }

        if (!addFinalPeriod || tokens.Count < 4 || tokens.Any(t => t.IsBreak)) return;
        var last = tokens[^1];
        if (last.Trail.Length == 0 && last.Word.Length > 0 && char.IsLetterOrDigit(last.Word[^1]) &&
            !last.Word.Contains('@') && !LooksLikeUrl(last.Word))
            last.Trail = ".";
    }

    private static bool IsAbbreviation(Token token) =>
        token.Trail == "." && token.Norm is "e.g" or "i.e" or "mr" or "mrs" or "ms" or "dr" or "vs" or "etc";

    private static bool LooksLikeUrl(string word) =>
        word.Contains("://") || word.Contains('/') ||
        (word.IndexOf('.') is > 0 and var dot && dot < word.Length - 1 && char.IsLetter(word[dot + 1]));

    // Email addresses, web addresses and names like "iPhone" or "npm" keep their casing.
    private static bool KeepsLowerCase(string word) =>
        word.Contains('@') || LooksLikeUrl(word) || word.Skip(1).Any(char.IsUpper);

    private static string Upper(string word)
    {
        if (word.Length == 0 || !char.IsLetter(word[0])) return word;
        return char.ToUpperInvariant(word[0]) + word[1..];
    }
}
