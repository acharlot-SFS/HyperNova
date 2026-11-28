namespace Nova.Core.Commands;

/// <summary>"Open my inbox" names no program, so Nova has to work out which one is meant.</summary>
public static class Mail
{
    private static readonly string[] Words = ["inbox", "email", "e-mail", "emails", "mail", "email inbox", "mail inbox"];

    // In order of preference.
    private static readonly string[] Apps = ["Outlook", "Outlook (new)", "Outlook (classic)", "Mail", "Thunderbird"];

    /// <summary>Browser tab titles that mean web mail is already open.</summary>
    public static readonly IReadOnlyList<string> TabTitles = ["gmail", "outlook"];

    public static bool Means(string name) => Words.Contains(name.Trim().ToLowerInvariant());

    /// <summary>The installed mail program to open, or null to use the web.</summary>
    public static string? PreferredApp(IEnumerable<string> installed)
    {
        var names = installed.ToList();
        return Apps.Select(app => names.FirstOrDefault(n => n.Equals(app, StringComparison.OrdinalIgnoreCase)))
            .FirstOrDefault(match => match is not null);
    }
}
