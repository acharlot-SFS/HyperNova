using System.Text.RegularExpressions;

namespace Nova.Core.Commands;

/// <summary>Well-known sites that "open …" understands.</summary>
public static partial class Sites
{
    public sealed record Site(string Name, string Url, string? SearchUrl = null);

    public static readonly IReadOnlyList<Site> Known =
    [
        new("youtube", "https://www.youtube.com", "https://www.youtube.com/results?search_query={0}"),
        new("gmail", "https://mail.google.com", "https://mail.google.com/mail/u/0/#search/{0}"),
        new("github", "https://github.com", "https://github.com/search?q={0}"),
        new("google", "https://www.google.com", "https://www.google.com/search?q={0}"),
        new("google drive", "https://drive.google.com", "https://drive.google.com/drive/search?q={0}"),
        new("google docs", "https://docs.google.com"),
        new("google sheets", "https://sheets.google.com"),
        new("google calendar", "https://calendar.google.com"),
        new("google maps", "https://maps.google.com", "https://www.google.com/maps/search/{0}"),
        new("google meet", "https://meet.google.com"),
        new("wikipedia", "https://www.wikipedia.org", "https://en.wikipedia.org/w/index.php?search={0}"),
        new("linkedin", "https://www.linkedin.com", "https://www.linkedin.com/search/results/all/?keywords={0}"),
        new("reddit", "https://www.reddit.com", "https://www.reddit.com/search/?q={0}"),
        new("amazon", "https://www.amazon.com", "https://www.amazon.com/s?k={0}"),
        new("netflix", "https://www.netflix.com", "https://www.netflix.com/search?q={0}"),
        new("twitter", "https://x.com", "https://x.com/search?q={0}"),
        new("x", "https://x.com", "https://x.com/search?q={0}"),
        new("chatgpt", "https://chatgpt.com"),
        new("claude", "https://claude.ai"),
        new("gemini", "https://gemini.google.com"),
        new("perplexity", "https://www.perplexity.ai", "https://www.perplexity.ai/search?q={0}"),
        new("stack overflow", "https://stackoverflow.com", "https://stackoverflow.com/search?q={0}"),
        new("hacker news", "https://news.ycombinator.com"),
        new("figma", "https://www.figma.com"),
        new("notion", "https://www.notion.so"),
        new("linear", "https://linear.app"),
        new("whatsapp web", "https://web.whatsapp.com"),
        new("instagram", "https://www.instagram.com"),
        new("facebook", "https://www.facebook.com"),
        new("spotify web", "https://open.spotify.com", "https://open.spotify.com/search/{0}"),
    ];

    public static Site? Find(string spoken)
    {
        var name = spoken.Trim().ToLowerInvariant();
        name = name switch
        {
            "you tube" => "youtube",
            "git hub" => "github",
            "chat gpt" => "chatgpt",
            "g mail" => "gmail",
            "linked in" => "linkedin",
            "drive" => "google drive",
            "docs" => "google docs",
            "calendar" => "google calendar",
            "maps" => "google maps",
            _ => name,
        };
        return Known.FirstOrDefault(s => s.Name == name);
    }

    /// <summary>Turns "youtube.com" or "youtube dot com" into a URL; null if it is not a web address.</summary>
    public static string? AsAddress(string spoken)
    {
        var text = spoken.Trim().ToLowerInvariant()
            .Replace(" dot ", ".")
            .Replace(" slash ", "/")
            .TrimEnd('.', '/');
        if (text.StartsWith("https://") || text.StartsWith("http://")) return Address().IsMatch(text[(text.IndexOf("//") + 2)..]) ? text : null;
        return Address().IsMatch(text) ? "https://" + text : null;
    }

    public static string WebSearch(string query) =>
        "https://www.google.com/search?q=" + Uri.EscapeDataString(query);

    [GeneratedRegex(@"^[a-z0-9-]+(\.[a-z0-9-]+)*\.(com|org|net|io|co|edu|gov|dev|ai|app|so|me|us|uk|ca|de|fm|gg|xyz|info|biz|tv|au|in|fr)(/\S*)?$")]
    private static partial Regex Address();
}
