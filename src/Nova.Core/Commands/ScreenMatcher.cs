using System.Text.RegularExpressions;

namespace Nova.Core.Commands;

/// <summary>Something on screen that can be pressed: its label, what it is and roughly where.</summary>
public sealed record ScreenItem(string Name, string Kind, string Place = "");

/// <summary>
/// <paramref name="Sure"/> is the one item clearly meant, or null. <paramref name="Shortlist"/>
/// holds the plausible items, best first, for the on-device model to choose from.
/// </summary>
public sealed record ScreenMatch(int? Sure, IReadOnlyList<int> Shortlist);

/// <summary>Works out which thing on screen a description means.</summary>
public static partial class ScreenMatcher
{
    private const int LongestList = 36;
    private const int MostLists = 4;

    // Words that describe the asking, not the label.
    private static readonly HashSet<string> Filler =
    [
        "the", "a", "an", "that", "this", "my", "on", "in", "at", "of", "for", "to", "with", "about", "says",
        "say", "said", "called", "named", "labeled", "labelled", "thing", "one", "please", "where", "which",
        "it", "is", "and", "page", "screen", "me", "up", "go", "open", "click", "press",
    ];

    private static readonly Dictionary<string, string> KindWords = new()
    {
        ["button"] = "button", ["link"] = "link", ["tab"] = "tab", ["checkbox"] = "checkbox",
        ["box"] = "box", ["field"] = "box", ["menu"] = "menu", ["icon"] = "button", ["picture"] = "image",
        ["image"] = "image", ["video"] = "link",
    };

    private static readonly HashSet<string> PlaceWords = ["top", "bottom", "left", "right", "middle"];

    // How people describe icons, and what such a control is usually called.
    private static readonly (string Described, string[] Labels)[] Pictures =
    [
        ("gear", ["settings"]), ("cog", ["settings"]), ("magnifying glass", ["search"]),
        ("three dots", ["more", "options"]), ("hamburger", ["menu"]), ("three lines", ["menu"]),
        ("bell", ["notifications"]), ("pencil", ["edit", "compose"]), ("trash can", ["delete", "trash"]),
        ("plus", ["new", "add", "create"]), ("cross", ["close", "dismiss"]), ("paper plane", ["send"]),
        ("paperclip", ["attach"]), ("house", ["home"]), ("shopping cart", ["cart", "basket"]),
    ];

    public static ScreenMatch Match(string description, IReadOnlyList<ScreenItem> items)
    {
        var text = description.ToLowerInvariant();
        var extra = new List<string>();
        foreach (var (described, labels) in Pictures)
        {
            if (!Regex.IsMatch(text, $@"\b{described}\b")) continue;
            text = Regex.Replace(text, $@"\b{described}\b", " ");
            extra.AddRange(labels);
        }

        var words = Words(text);
        var kinds = words.Where(KindWords.ContainsKey).Select(w => KindWords[w]).ToHashSet();
        var places = words.Where(PlaceWords.Contains).ToList();
        var wanted = words.Where(w => !Filler.Contains(w) && !KindWords.ContainsKey(w) && !PlaceWords.Contains(w)).ToList();
        // "the Next page button" or "the Top stories link": if that leaves nothing, the words are the label.
        if (wanted.Count == 0 && extra.Count == 0) wanted = words.Where(w => w is not ("the" or "a" or "an")).ToList();

        var scored = items.Select((item, index) =>
        {
            var label = Words(item.Name.ToLowerInvariant());
            var found = wanted.Count(w => label.Any(l => Same(w, l)));
            var picture = extra.Any(e => label.Contains(e));
            double score = 0;
            if (found > 0)
            {
                score = 100.0 * found / wanted.Count + 40.0 * Math.Min(1, (double)found / Math.Max(1, label.Count));
            }

            if (picture) score = Math.Max(score, 90 + 20.0 / Math.Max(1, label.Count));
            if (score > 0 && kinds.Contains(item.Kind)) score += 8;
            if (score > 0) score += 6 * places.Count(item.Place.Contains);
            if (string.Join(' ', label) == string.Join(' ', Words(description.ToLowerInvariant()))) score = 1000;
            var all = picture || (wanted.Count > 0 && found == wanted.Count);
            return (index, score, all);
        }).ToList();

        var ranked = scored.Where(s => s.score > 0).OrderByDescending(s => s.score).ThenBy(s => items[s.index].Name.Length).ToList();

        int? sure = null;
        // Clear means every word is in the label and nothing else comes close.
        if (ranked.Count > 0 && ranked[0].all &&
            (ranked.Count == 1 || ranked[0].score - ranked[1].score >= 12 ||
             string.Equals(items[ranked[0].index].Name, items[ranked[1].index].Name, StringComparison.OrdinalIgnoreCase)))
            sure = ranked[0].index;

        var shortlist = ranked.Select(s => s.index)
            .Concat(scored.Where(s => s.score <= 0).Select(s => s.index))
            .Take(LongestList)
            .ToList();
        return new ScreenMatch(sure, shortlist);
    }

    /// <summary>The one item whose label is exactly what was said, or null.</summary>
    public static int? Exact(string said, IReadOnlyList<ScreenItem> items)
    {
        var wanted = string.Join(' ', Words(said.ToLowerInvariant()));
        if (wanted.Length == 0) return null;
        for (var i = 0; i < items.Count; i++)
            if (string.Join(' ', Words(items[i].Name.ToLowerInvariant())) == wanted) return i;
        return null;
    }

    /// <summary>
    /// Which item the request means, by asking <paramref name="choose"/> about the screen a list at a
    /// time, so that a busy page is not cut off at what one list holds. Items sharing words with the
    /// request come first. <paramref name="choose"/> returns a position in the list it is given.
    /// </summary>
    public static int? ByMeaning(string request, IReadOnlyList<ScreenItem> items,
        Func<IReadOnlyList<string>, int?> choose)
    {
        if (Exact(request, items) is { } exact) return exact;

        var words = Words(request.ToLowerInvariant()).Where(w => !Filler.Contains(w)).ToList();
        var order = Enumerable.Range(0, items.Count)
            .OrderByDescending(i => Words(items[i].Name.ToLowerInvariant()).Count(l => words.Any(w => Same(w, l))))
            .DistinctBy(i => items[i].Name, StringComparer.OrdinalIgnoreCase);

        var picked = new List<int>();
        foreach (var list in order.Take(LongestList * MostLists).Chunk(LongestList))
            if (choose([.. list.Select(i => items[i].Name)]) is { } at) picked.Add(list[at]);

        if (picked.Count <= 1) return picked.Count == 1 ? picked[0] : null;
        // Each list had a candidate, so the model chooses between those.
        return choose([.. picked.Select(i => items[i].Name)]) is { } best ? picked[best] : picked[0];
    }

    /// <summary>One line of the list the model chooses from.</summary>
    public static string Describe(ScreenItem item)
    {
        var name = item.Name.ReplaceLineEndings(" ").Replace("<", " ").Replace(">", " ").Trim();
        if (name.Length > 70) name = name[..70];
        return item.Place.Length > 0 ? $"{name} ({item.Kind}, {item.Place})" : $"{name} ({item.Kind})";
    }

    // "invoices" and "invoice", "setting" and "settings", "doc" and "document".
    private static bool Same(string said, string label) =>
        said == label ||
        (said.Length >= 4 && label.StartsWith(said, StringComparison.Ordinal)) ||
        (label.Length >= 4 && said.StartsWith(label, StringComparison.Ordinal) && said.Length - label.Length <= 3);

    private static List<string> Words(string text) => [.. Word().Matches(text).Select(m => m.Value)];

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();
}
