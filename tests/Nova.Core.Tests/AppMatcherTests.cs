using Nova.Core.Commands;

namespace Nova.Core.Tests;

public class AppMatcherTests
{
    private static readonly string[] Installed =
    [
        "Notepad", "Calculator", "Google Chrome", "Microsoft Edge", "File Explorer", "Settings",
        "Visual Studio Code", "Visual Studio 2026", "Terminal", "Slack", "Microsoft Teams", "Outlook",
        "Windows Security", "WindowsTerminalPreview", "Microsoft Word", "WordPad", "Spotify", "Obsidian",
    ];

    private static string? Find(string spoken) => AppMatcher.Best(spoken, Installed, name => name);

    [Theory]
    [InlineData("notepad", "Notepad")]
    [InlineData("note pad", "Notepad")]
    [InlineData("chrome", "Google Chrome")]
    [InlineData("edge", "Microsoft Edge")]
    [InlineData("vs code", "Visual Studio Code")]
    [InlineData("studio code", "Visual Studio Code")]
    [InlineData("explorer", "File Explorer")]
    [InlineData("teams", "Microsoft Teams")]
    [InlineData("word", "Microsoft Word")]
    [InlineData("slack", "Slack")]
    [InlineData("Spotify", "Spotify")]
    [InlineData("spotifi", "Spotify")]
    [InlineData("obsidion", "Obsidian")]
    public void FindsWhatYouMean(string spoken, string expected) => Assert.Equal(expected, Find(spoken));

    [Theory]
    [InlineData("window")]
    [InlineData("windows")]
    [InlineData("file")]
    [InlineData("door")]
    [InlineData("it")]
    [InlineData("studio")]
    [InlineData("")]
    public void LeavesOrdinaryWordsAlone(string spoken) => Assert.Null(Find(spoken));
}
