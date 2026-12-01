using Nova.Core.Commands;
using Nova.Core.Session;

namespace Nova.Core.Tests;

public class ScreenCommandTests
{
    private static VoiceSession Session()
    {
        var session = new VoiceSession(() => new SessionOptions { Interpret = true, Keywords = [new("jenna", "big")] });
        session.SetCommandMode(true);
        return session;
    }

    [Theory]
    [InlineData("On the screen, click plugins.", "plugins")]
    [InlineData("on screen plugins", "plugins")]
    [InlineData("Onscreen, press on Plugins", "Plugins")]
    [InlineData("on my screen, let me pay", "let me pay")]
    public void On_the_screen_says_what_to_press(string said, string target)
    {
        var outcome = Session().Command(said);

        Assert.Equal(OutcomeKind.OnScreen, outcome.Kind);
        Assert.Equal(target, outcome.Phrase);
        Assert.Null(outcome.Model);
    }

    [Fact]
    public void A_keyword_picks_who_looks()
    {
        var session = Session();

        Assert.Equal("big", session.Command("jenna on the screen click plugins").Model);
        session.Command("jenna");
        Assert.Equal("big", session.Command("on the screen plugins").Model);
    }

    [Fact]
    public void Said_on_its_own_it_waits_for_the_rest()
    {
        var session = Session();

        Assert.Equal(OutcomeKind.AwaitingScreen, session.Command("On the screen.").Kind);
        var outcome = session.Command("click plugins");

        Assert.Equal(OutcomeKind.OnScreen, outcome.Kind);
        Assert.Equal("plugins", outcome.Phrase);
    }

    [Theory]
    [InlineData("make it quieter in here")]
    [InlineData("turn on screen reader for me")]
    public void Other_requests_are_not_about_the_screen(string said) =>
        Assert.NotEqual(OutcomeKind.OnScreen, Session().Command(said).Kind);

    [Fact]
    public void Your_command_can_have_several_steps()
    {
        var command = new CustomCommand
        {
            Phrase = "start my day", Kind = CustomKind.Open, Value = "slack",
            Then = [new() { Kind = CustomKind.Keys, Value = "ctrl+k" }, new() { Kind = CustomKind.Type, Value = "general" }],
        };

        Assert.True(CustomCommands.TryResolve(command, out var actions, out _));
        Assert.Equal(3, actions.Count);

        command.Then.Add(new() { Kind = CustomKind.Keys, Value = "banana split" });
        Assert.False(CustomCommands.TryResolve(command, out actions, out var problem));
        Assert.Empty(actions);
        Assert.StartsWith("Step 4:", problem);
    }
}
