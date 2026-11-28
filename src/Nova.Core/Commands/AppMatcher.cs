namespace Nova.Core.Commands;

/// <summary>Decides which installed app a spoken name means.</summary>
public static class AppMatcher
{
    private static readonly Dictionary<string, string> Aliases = new()
    {
        ["chrome"] = "google chrome",
        ["edge"] = "microsoft edge",
        ["vs code"] = "visual studio code",
        ["vscode"] = "visual studio code",
        ["code"] = "visual studio code",
        ["explorer"] = "file explorer",
        ["files"] = "file explorer",
        ["file manager"] = "file explorer",
        ["finder"] = "file explorer",
        ["word"] = "microsoft word",
        ["excel"] = "microsoft excel",
        ["powerpoint"] = "microsoft powerpoint",
        ["power point"] = "microsoft powerpoint",
        ["teams"] = "microsoft teams",
        ["store"] = "microsoft store",
    };

    // A partial name has to be this long, so "open the file" or "open the window"
    // overheard in conversation does not start some program that merely begins that way.
    private const int ShortestPartial = 8;

    /// <summary>Lower case, with punctuation turned into single spaces.</summary>
    public static string Key(string name) =>
        string.Join(' ', new string([.. name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ')])
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The item a spoken name most plausibly means, or default when none is close enough.</summary>
    public static T? Best<T>(string spoken, IEnumerable<T> apps, Func<T, string> nameOf) where T : class
    {
        var wanted = Key(spoken);
        if (wanted.Length == 0) return null;
        var alias = Aliases.GetValueOrDefault(wanted);

        return apps
            .Select(app => (app, name: nameOf(app)))
            .Select(x => (x.app, x.name, score: Score(Key(x.name), wanted, alias)))
            .Where(x => x.score > 0)
            .OrderByDescending(x => x.score)
            .ThenBy(x => x.name.Length)
            .Select(x => x.app)
            .FirstOrDefault();
    }

    private static int Score(string name, string wanted, string? alias)
    {
        var compact = wanted.Replace(" ", "");
        if (name == wanted) return 100;
        if (alias is not null && name == alias) return 95;
        if (name.Replace(" ", "") == compact) return 90;
        var stripped = name.StartsWith("microsoft ") ? name["microsoft ".Length..] : name;
        if (stripped == wanted) return 85;
        if (alias is not null && name.StartsWith(alias + " ")) return 65;
        if (wanted.Length >= ShortestPartial)
        {
            if (stripped.StartsWith(wanted + " ")) return 70;
            // "open studio code" should find "Visual Studio Code".
            if ((" " + name + " ").Contains(" " + wanted + " ")) return 60;
        }

        // One letter out in a longer name is a mishearing, not another app.
        if (wanted.Length >= 6 && Distance(stripped, wanted) == 1) return 40;
        return 0;
    }

    private static int Distance(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 1) return 2;
        var row = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) row[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            var diagonal = row[0];
            row[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var above = row[j];
                row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = above;
            }
        }

        return row[b.Length];
    }
}
