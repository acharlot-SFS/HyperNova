namespace Nova.Core.Text.Cleanup;

/// <summary>Writes spoken email and web addresses the way you would type them.</summary>
internal static class Addresses
{
    private static readonly HashSet<string> Tlds =
    [
        "com", "org", "net", "io", "co", "edu", "gov", "dev", "ai", "app", "so", "me", "us", "uk",
        "ca", "de", "fm", "gg", "xyz", "info", "biz", "tv", "au", "in", "fr",
    ];

    private static readonly HashSet<string> MailHosts =
        ["gmail", "outlook", "yahoo", "hotmail", "icloud", "proton", "protonmail", "aol", "live"];

    private static readonly HashSet<string> NotLocalParts =
    [
        "look", "looking", "me", "it", "available", "is", "are", "was", "be", "visit", "go", "check",
        "over", "on", "the", "us", "here", "there", "page", "site", "website", "more", "find", "meet",
        "read", "shop", "up", "out", "see", "am", "i", "you", "we", "they", "or", "and", "a", "an",
        "that", "this", "work", "works", "listed", "online", "hosted", "sign", "signed", "log",
    ];

    private static readonly HashSet<string> EmailCues =
        ["email", "e-mail", "address", "to", "is", "cc", "bcc", "at", "contact", "message"];

    private static readonly HashSet<string> Joiners = ["dot", "underscore", "dash", "hyphen", "period"];

    public static void Apply(List<Token> tokens)
    {
        JoinDomains(tokens);
        JoinPaths(tokens);
        JoinEmails(tokens);
        Mentions(tokens);
    }

    // "youtube dot com" → "youtube.com"
    private static void JoinDomains(List<Token> tokens)
    {
        for (var i = 1; i + 1 < tokens.Count; i++)
        {
            if (tokens[i].Norm != "dot" || tokens[i].HasPunctuation || tokens[i - 1].HasPunctuation) continue;
            var suffix = tokens[i + 1].Norm;
            var chained = i + 2 < tokens.Count && tokens[i + 2].Norm == "dot" && !tokens[i + 1].HasPunctuation;
            if (!Tlds.Contains(suffix) && !(chained && EndsInTld(tokens, i + 2))) continue;

            var left = tokens[i - 1];
            left.Word = left.Word + "." + tokens[i + 1].Word.ToLowerInvariant();
            left.Trail = tokens[i + 1].Trail;
            tokens.RemoveRange(i, 2);
            i--;
        }
    }

    private static bool EndsInTld(List<Token> tokens, int dotIndex)
    {
        for (var i = dotIndex; i + 1 < tokens.Count && tokens[i].Norm == "dot"; i += 2)
        {
            if (Tlds.Contains(tokens[i + 1].Norm)) return true;
        }

        return false;
    }

    // "github.com slash anthropics" → "github.com/anthropics"
    private static void JoinPaths(List<Token> tokens)
    {
        for (var i = 1; i + 1 < tokens.Count; i++)
        {
            if (tokens[i].Norm != "slash" || tokens[i - 1].HasPunctuation || !LooksLikeDomain(tokens[i - 1].Word))
                continue;
            tokens[i - 1].Word += "/" + tokens[i + 1].Word.ToLowerInvariant();
            tokens[i - 1].Trail = tokens[i + 1].Trail;
            tokens.RemoveRange(i, 2);
            i--;
        }
    }

    private static bool LooksLikeDomain(string word)
    {
        var host = word.Split('/')[0];
        var dot = host.LastIndexOf('.');
        return dot > 0 && Tlds.Contains(host[(dot + 1)..].ToLowerInvariant());
    }

    private static void JoinEmails(List<Token> tokens)
    {
        for (var i = 1; i + 1 < tokens.Count; i++)
        {
            if (tokens[i].Norm != "at" || tokens[i].HasPunctuation || tokens[i - 1].HasPunctuation) continue;
            var domain = tokens[i + 1].Word.ToLowerInvariant();
            if (!LooksLikeDomain(domain) || domain.Contains('/')) continue;

            // Walk left over "john dot smith".
            var start = i - 1;
            var separated = false;
            while (start >= 2 && Joiners.Contains(tokens[start - 1].Norm) && !tokens[start - 2].HasPunctuation)
            {
                start -= 2;
                separated = true;
            }

            var first = tokens[start].Norm;
            if (!separated && NotLocalParts.Contains(first)) continue;

            var local = "";
            for (var k = start; k < i; k++)
            {
                local += tokens[k].Norm switch
                {
                    "dot" or "period" when k > start => ".",
                    "underscore" when k > start => "_",
                    "dash" or "hyphen" when k > start => "-",
                    _ => tokens[k].Word.ToLowerInvariant(),
                };
            }

            var provider = domain.Split('.')[0];
            var cued = start > 0 && EmailCues.Contains(tokens[start - 1].Norm);
            var looksPersonal = separated || local.Any(c => char.IsDigit(c) || c is '.' or '_' or '-');
            if (!MailHosts.Contains(provider) && !looksPersonal && !cued && start != 0) continue;

            var email = new Token(local + "@" + domain, tokens[i + 1].Trail, tokens[start].Lead);
            tokens.RemoveRange(start, i + 2 - start);
            tokens.Insert(start, email);
            i = start;
        }
    }

    // "at sign maya" or "mention Maya" → "@Maya"
    private static void Mentions(List<Token> tokens)
    {
        for (var i = 0; i + 1 < tokens.Count; i++)
        {
            int count;
            if (tokens[i].Norm == "at" && tokens[i + 1].Norm == "sign" && i + 2 < tokens.Count) count = 2;
            else if (tokens[i].Norm == "mention" && i > 0 && tokens[i - 1].HasPunctuation) count = 1;
            else continue;

            tokens.RemoveRange(i, count);
            tokens[i].Word = "@" + tokens[i].Word;
        }
    }
}
