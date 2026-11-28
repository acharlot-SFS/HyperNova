using Nova.Core.Commands;
using Nova.Core.Intents;

namespace Nova.Core.Tests;

public class ScreenMatcherTests
{
    private static readonly ScreenItem[] Page =
    [
        new("Sign in", "button", "top right"),
        new("Settings", "button", "top right"),
        new("More options", "button", "top right"),
        new("Pricing and plans", "link", "top left"),
        new("Download the latest invoice", "link", "middle left"),
        new("Weekly team update - Priya", "item", "middle left"),
        new("Add to cart", "button", "middle right"),
        new("Subscribe", "button", "bottom right"),
        new("Reply", "button", "bottom left"),
        new("Reply all", "button", "bottom left"),
        new("Next page", "link", "bottom right"),
    ];

    private static string? Sure(string description) =>
        ScreenMatcher.Match(description, Page).Sure is { } i ? Page[i].Name : null;

    [Theory]
    [InlineData("sign in", "Sign in")]
    [InlineData("the sign in button at the top", "Sign in")]
    [InlineData("pricing", "Pricing and plans")]
    [InlineData("the invoice link", "Download the latest invoice")]
    [InlineData("the one about the team update", "Weekly team update - Priya")]
    [InlineData("the email from priya", null)]
    [InlineData("gear icon", "Settings")]
    [InlineData("the three dots", "More options")]
    [InlineData("shopping cart", "Add to cart")]
    [InlineData("reply", "Reply")]
    [InlineData("reply all", "Reply all")]
    [InlineData("next page", "Next page")]
    [InlineData("unicorn", null)]
    public void FindsWhatIsDescribed(string description, string? expected) => Assert.Equal(expected, Sure(description));

    [Fact]
    public void TwoEquallyGoodMatchesAreLeftToTheModel()
    {
        ScreenItem[] items = [new("Budget 2025 spreadsheet", "link"), new("Budget 2026 spreadsheet", "link")];
        var match = ScreenMatcher.Match("budget spreadsheet", items);
        Assert.Null(match.Sure);
        Assert.Equal(2, match.Shortlist.Count);
    }

    [Fact]
    public void ShortlistIsShortAndPutsLikelyItemsFirst()
    {
        var many = Enumerable.Range(0, 200).Select(i => new ScreenItem("Item " + i, "link")).Append(new ScreenItem("Invoices", "link")).ToList();
        var match = ScreenMatcher.Match("my invoices from last month", many);
        Assert.True(match.Shortlist.Count <= 36);
        Assert.Equal(200, match.Shortlist[0]);
    }

    // "new" must not mean "new tab" unless a tab was asked for.
    [Theory]
    [InlineData("new_tab", "start a new document", false)]
    [InlineData("new_tab", "write a new message", false)]
    [InlineData("new_tab", "give me a new tab", true)]
    [InlineData("new_window", "make a new folder", false)]
    [InlineData("new_window", "a new window please", true)]
    [InlineData("reopen_tab", "bring back what I deleted", false)]
    public void NewDoesNotAssumeATab(string reply, string spoken, bool accepted) =>
        Assert.Equal(accepted, IntentCode.TryParse(reply, spoken, out _));

    [Theory]
    [InlineData("go to the tab about taxes", "taxes")]
    [InlineData("switch to the tab with the lasagna recipe", "lasagna recipe")]
    [InlineData("pull up the youtube tab", "youtube")]
    [InlineData("show me my bank tab", "bank")]
    [InlineData("find the tab called project plan", "project plan")]
    public void TabsCanBeAskedForInSeveralWays(string phrase, string title)
    {
        Assert.True(CommandParser.TryParse(phrase, new ParserOptions(), out var actions));
        Assert.Equal(title, Assert.IsType<SwitchBrowserTab>(Assert.Single(actions)).Title);
    }
}
