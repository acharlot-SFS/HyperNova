using Nova.Core.Commands;
using Nova.Core.Session;

namespace Nova.Core.Tests;

public class FollowUpTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly PressKeys CloseTab = new(Modifiers.Ctrl, Key.W);
    private static readonly PressKeys ReopenTab = new(Modifiers.Ctrl | Modifiers.Shift, Key.T);

    private readonly Clock _clock = new();
    private readonly VoiceSession _session;
    private Front _front = new(1, "Chrome", Browser: true);

    public FollowUpTests()
    {
        _session = new VoiceSession(() => new SessionOptions { Interpret = true }, _clock);
        _session.SetCommandMode(true);
    }

    private Outcome Say(string words) => _session.Command(words, null, () => _front);

    // Says it and, as the app would, notes what was done.
    private Outcome Do(string words, bool opening = false)
    {
        var outcome = Say(words);
        Assert.Equal(OutcomeKind.Run, outcome.Kind);
        _session.Recent.Did(outcome.Actions, _front, opening);
        return outcome;
    }

    [Theory]
    [InlineData("Close it.")]
    [InlineData("Close that.")]
    [InlineData("Shut that one.")]
    public void ItIsTheTabJustSwitchedTo(string said)
    {
        Do("Switch to the orders tab.");

        Assert.Equal([CloseTab], Do(said).Actions);
    }

    [Fact]
    public void WithNothingToReferToItSaysSoRatherThanGuessing()
    {
        var outcome = Say("Close it.");

        Assert.Equal(OutcomeKind.Unclear, outcome.Kind);
        Assert.Contains("Close it", outcome.Message);
        Assert.Empty(outcome.Actions);
    }

    [Fact]
    public void ThingsThatMoveNothingLeaveItAsItWas()
    {
        Do("Switch to the orders tab.");
        Do("Scroll down.");
        Do("Volume up.");

        Assert.Equal([CloseTab], Say("Close it.").Actions);
    }

    [Fact]
    public void AClosedTabCanBeBroughtBack()
    {
        Do("New tab.");
        Do("Close it.");

        Assert.Equal([ReopenTab], Do("Bring it back.").Actions);
        Assert.Equal([CloseTab], Say("Close it.").Actions);
    }

    [Fact]
    public void OpenItReopensAClosedTabAndNeverLooksForAnAppCalledIt()
    {
        Assert.Equal(OutcomeKind.Unclear, Say("Open it.").Kind);

        Do("Close tab.");
        Assert.Equal([ReopenTab], Say("Open it.").Actions);
    }

    [Fact]
    public void ClosingAWholeWindowIsAskedAboutByName()
    {
        _front = new Front(2, "Slack");
        Do("Open Slack.");

        var outcome = Say("Close it.");

        Assert.Equal(OutcomeKind.AskToConfirm, outcome.Kind);
        Assert.Contains("Close Slack?", outcome.Message);
        Assert.Equal([new ControlWindow(WindowCommand.Close)], Say("Yes.").Actions);
    }

    [Fact]
    public void ABrowserOpenedByNameIsAWindowNotATab()
    {
        Do("Open Chrome.");

        Assert.Equal(OutcomeKind.AskToConfirm, Say("Close it.").Kind);
    }

    [Fact]
    public void AWebsiteIsATab()
    {
        Do("Open YouTube.");

        Assert.Equal([CloseTab], Say("Close it.").Actions);
    }

    [Theory]
    [InlineData("Do that again.")]
    [InlineData("Again.")]
    [InlineData("One more time.")]
    public void TheLastCommandCanBeRepeated(string said)
    {
        Do("Scroll down.");

        Assert.Equal([new Scroll(ScrollDirection.Down)], Say(said).Actions);
    }

    [Theory]
    [InlineData("Send it.")]
    [InlineData("Type hello there.")]
    [InlineData("Close this window.")]
    public void SendingTypingAndClosingWindowsAreNotRepeated(string first)
    {
        Do("Scroll down.");
        Do(first);

        Assert.Equal(OutcomeKind.Unclear, Say("Do that again.").Kind);
    }

    [Fact]
    public void ItIsForgottenAfterAMinute()
    {
        Do("Switch to the orders tab.");
        _clock.Now += TimeSpan.FromSeconds(61);

        Assert.Equal(OutcomeKind.Unclear, Say("Close it.").Kind);
    }

    [Fact]
    public void ItIsForgottenWhenAnotherWindowComesForward()
    {
        Do("Switch to the orders tab.");
        _front = new Front(9, "Word");

        Assert.Equal(OutcomeKind.Unclear, Say("Close it.").Kind);
    }

    [Fact]
    public void ItIsForgottenWhenTheUserActsByHand()
    {
        Do("Switch to the orders tab.");
        _session.Recent.Forget();

        Assert.Equal(OutcomeKind.Unclear, Say("Close it.").Kind);
    }

    [Fact]
    public void AClickOnNovasOwnButtonDoesNotCount()
    {
        Do("Switch to the orders tab.");
        _session.Recent.Forget();
        _session.Recent.KeepAfterAll();

        Assert.Equal([CloseTab], Say("Close it.").Actions);
    }

    [Fact]
    public void LeavingCommandModeForgets()
    {
        Do("Switch to the orders tab.");
        Say("Scribe.");
        _session.SetCommandMode(true);

        Assert.Equal(OutcomeKind.Unclear, Say("Close it.").Kind);
    }

    [Fact]
    public void ClickingSomethingLeavesNothingForItToMean()
    {
        Do("Switch to the orders tab.");
        _session.Recent.Did([new ClickByName("Reply")], _front);

        Assert.Equal(OutcomeKind.Unclear, Say("Close it.").Kind);
    }

    [Fact]
    public void TheUsersOwnPhraseComesFirst()
    {
        var session = new VoiceSession(() => new SessionOptions
        {
            Custom = [new CustomCommand { Phrase = "again", Kind = CustomKind.Keys, Value = "ctrl+shift+m" }],
        }, _clock);
        session.SetCommandMode(true);

        Assert.Equal(OutcomeKind.Run, session.Command("Again.").Kind);
    }

    [Theory]
    [InlineData("Close that tab.")]
    [InlineData("Minimize it.")]
    [InlineData("Refresh it.")]
    [InlineData("Close that window.")]
    public void PhrasesThatNameTheThingNeedNoNote(string said) => Assert.Equal(OutcomeKind.Run, Say(said).Kind);
}
