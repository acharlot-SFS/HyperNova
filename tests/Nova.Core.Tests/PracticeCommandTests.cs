using Nova.Core.Commands;

namespace Nova.Core.Tests;

// The three commands the first-run practice step asks for must read as what that step expects.
public class PracticeCommandTests
{
    private static List<VoiceAction> Parse(string phrase)
    {
        Assert.True(CommandParser.TryParse(phrase, new ParserOptions(), out var actions), phrase);
        return actions;
    }

    [Theory]
    [InlineData("Click Play.", "play")]
    [InlineData("click play", "play")]
    [InlineData("Click Done.", "done")]
    [InlineData("click the pause button", "pause")]
    public void ClickingAButtonByName(string said, string name)
    {
        var click = Assert.IsType<ClickByName>(Assert.Single(Parse(said)));
        var items = new List<ScreenItem> { new("Play", "button"), new("Pause", "button"), new("Done", "button") };
        var found = ScreenMatcher.Match(click.Name, items).Sure;
        Assert.NotNull(found);
        Assert.Equal(name, items[found!.Value].Name.ToLowerInvariant());
    }

    [Fact]
    public void ScrollingDown() =>
        Assert.Equal(ScrollDirection.Down, Assert.IsType<Scroll>(Assert.Single(Parse("Scroll down."))).Direction);
}
