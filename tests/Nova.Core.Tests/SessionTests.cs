using Nova.Core.Commands;
using Nova.Core.Session;

namespace Nova.Core.Tests;

public class SessionTests
{
    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly ManualClock _clock = new();

    private VoiceSession Session(SessionOptions? options = null)
    {
        var o = options ?? new SessionOptions();
        var session = new VoiceSession(() => o, _clock);
        session.SetCommandMode(true);
        return session;
    }

    private static string Did(Outcome outcome) =>
        string.Join(" | ", outcome.Actions.Select(a => a switch
        {
            TypeText t => "type:" + t.Heard,
            InsertText i => "insert:" + i.Text,
            Send => "send",
            OpenApp o => "open:" + o.Name,
            OpenUrl u => "url:" + u.Url,
            PressKeys k => "keys:" + k.Chord,
            RunSystem s => "system:" + s.Command,
            _ => a.GetType().Name,
        }));

    [Theory]
    [InlineData("Nova", "Nova.")]
    [InlineData("Nova", "Um, Nova.")]
    [InlineData("Nova", "Novah")]
    [InlineData("Nova", "No, va.")]
    [InlineData("computer take over", "Computer, take over.")]
    public void HearsTheCommandWordOnItsOwn(string word, string heard) =>
        Assert.True(Session(new SessionOptions { CommandWord = word }).IsCommandWord(heard));

    [Theory]
    [InlineData("Nova, open Chrome.")]
    [InlineData("Okay Nova.")]
    [InlineData("Hey, Nova.")]
    [InlineData("Nova Nova.")]
    [InlineData("Please tell me about Nova tomorrow.")]
    [InlineData("November is busy.")]
    [InlineData("Nova's launch went well.")]
    [InlineData("No, valid point.")]
    public void AnythingMoreThanTheWordIsNotASwitch(string heard) =>
        Assert.False(Session().IsCommandWord(heard));

    [Theory]
    [InlineData("New tab.", "keys:Ctrl+T")]
    [InlineData("Send it.", "send")]
    [InlineData("Open Slack.", "open:slack")]
    [InlineData("Nova, new tab.", "keys:Ctrl+T")]
    [InlineData("Nova, Newtab.", "keys:Ctrl+T")]
    [InlineData("Closetab", "keys:Ctrl+W")]
    [InlineData("Open Slack. Type thanks, Maya!", "open:slack | type:thanks, Maya!")]
    [InlineData("Open Wikipedia and search for black holes.", "url:https://en.wikipedia.org/w/index.php?search=black%20holes")]
    public void ObeysInCommandMode(string heard, string expected)
    {
        var session = Session();
        var outcome = session.Command(heard);
        Assert.Equal(OutcomeKind.Run, outcome.Kind);
        Assert.Equal(expected, Did(outcome));
        Assert.True(session.CommandMode);
    }

    [Theory]
    [InlineData("Scribe.")]
    [InlineData("Describe.")]
    [InlineData("Um, scribe.")]
    public void TheTypingWordOnItsOwnGoesBackToTyping(string heard)
    {
        var session = Session();
        Assert.Equal(OutcomeKind.BackToTyping, session.Command(heard).Kind);
        Assert.False(session.CommandMode);
    }

    [Theory]
    [InlineData("Describe this picture.")]
    [InlineData("Scribe a note.")]
    [InlineData("Type mode.")]
    [InlineData("Okay, scribe.")]
    [InlineData("Nova, scribe.")]
    [InlineData("Scribe please.")]
    public void ASentenceWithItDoesNotSwitch(string heard)
    {
        var session = Session();
        session.Command(heard);
        Assert.True(session.CommandMode);
    }

    [Theory]
    [InlineData("Type, see you at three.", "type:see you at three.")]
    [InlineData("Type fix the tests. Send it.", "type:fix the tests. | send")]
    [InlineData("Type remind me to send it", "type:remind me to send it")]
    public void TypeTypesAndStaysInCommandMode(string heard, string expected)
    {
        var session = Session();
        var outcome = session.Command(heard);
        Assert.Equal(OutcomeKind.Run, outcome.Kind);
        Assert.Equal(expected, Did(outcome));
        Assert.True(session.CommandMode);
    }

    [Fact]
    public void ABareTypeMakesTheNextSentenceWords()
    {
        var session = Session();
        Assert.Equal(OutcomeKind.AwaitingText, session.Command("Type.").Kind);
        Assert.True(session.AwaitingText);
        Assert.Equal("type:Nova, new tab.", Did(session.Command("Nova, new tab.")));
        Assert.False(session.AwaitingText);
        Assert.True(session.CommandMode);
        Assert.Equal("keys:Ctrl+T", Did(session.Command("New tab.")));
    }

    [Fact]
    public void ABareTypeCanBeCalledOffAndWearsOff()
    {
        var session = Session();
        session.Command("Type.");
        Assert.Equal(OutcomeKind.Cancelled, session.Command("Never mind.").Kind);

        session.Command("Type.");
        _clock.Now += TimeSpan.FromMinutes(1);
        Assert.False(session.AwaitingText);
        Assert.Equal("keys:Ctrl+T", Did(session.Command("New tab.")));

        session.Command("Type.");
        Assert.Equal(OutcomeKind.BackToTyping, session.Command("Scribe.").Kind);
    }

    [Fact]
    public void UnknownRequestsAreNeverTyped()
    {
        var outcome = Session().Command("make me a sandwich.");
        Assert.Equal(OutcomeKind.NotUnderstood, outcome.Kind);
        Assert.Empty(outcome.Actions);
    }

    [Fact]
    public void YourPhrasesComeBeforeTheBuiltInOnes()
    {
        var session = Session(new SessionOptions
        {
            Interpret = true,
            Custom =
            [
                new CustomCommand { Phrase = "Start my day", Kind = CustomKind.Open, Value = "https://Example.com/Inbox" },
                new CustomCommand { Phrase = "new tab", Kind = CustomKind.Keys, Value = "ctrl+shift+n" },
                new CustomCommand { Phrase = "sign off", Kind = CustomKind.Type, Value = "Thanks,\r\nJordan" },
                new CustomCommand { Phrase = "tidy up", Kind = CustomKind.Command, Value = "close tab and then reload" },
            ],
        });

        Assert.Equal("url:https://Example.com/Inbox", Did(session.Command("Please start my day.")));
        Assert.Equal("keys:Ctrl+Shift+N", Did(session.Command("New tab.")));
        Assert.Equal("insert:Thanks,\nJordan", Did(session.Command("sign off")));
        Assert.Equal("keys:Ctrl+W | keys:F5", Did(session.Command("tidy up")));
    }

    [Theory]
    [InlineData(CustomKind.Keys, "banana split")]
    [InlineData(CustomKind.Command, "make me a sandwich")]
    [InlineData(CustomKind.Open, "  ")]
    public void APhraseThatCannotWorkIsRefused(CustomKind kind, string value)
    {
        Assert.False(CustomCommands.TryResolve(new CustomCommand { Phrase = "x", Kind = kind, Value = value }, out var actions, out var problem));
        Assert.Empty(actions);
        Assert.NotEqual("", problem);
    }

    [Fact]
    public void DestructiveCommandWaitsForYes()
    {
        var session = Session();
        Assert.Equal(OutcomeKind.AskToConfirm, session.Command("Empty trash.").Kind);
        Assert.True(session.Asking);
        var done = session.Command("Yes.");
        Assert.Equal(OutcomeKind.Run, done.Kind);
        Assert.Equal("Confirmed", done.Message);
        Assert.Equal("system:EmptyTrash", Did(done));
    }

    [Fact]
    public void NoCancels()
    {
        var session = Session();
        session.Command("Empty trash.");
        Assert.Equal(OutcomeKind.Cancelled, session.Command("No.").Kind);
        Assert.Equal(OutcomeKind.NotUnderstood, session.Command("Yes.").Kind);
    }

    [Fact]
    public void ALateYesPressesNothing()
    {
        var session = Session();
        session.Command("Empty trash.");
        _clock.Now += TimeSpan.FromSeconds(30);
        Assert.False(session.Asking);
        Assert.NotEqual("Confirmed", session.Command("Yes.").Message);
    }

    [Fact]
    public void AYesThatStartedInTimeCountsEvenIfTranscribedLate()
    {
        var session = Session();
        session.Command("Empty trash.");
        var started = _clock.Now + TimeSpan.FromSeconds(5);
        _clock.Now += TimeSpan.FromSeconds(30);
        Assert.Equal("Confirmed", session.Command("Yes.", started).Message);
    }

    [Fact]
    public void AYesSaidBeforeTheQuestionDoesNotAnswerIt()
    {
        var session = Session();
        session.AskToConfirm([new Send()]);
        Assert.Equal(OutcomeKind.Ignored, session.Command("yes", _clock.Now - TimeSpan.FromSeconds(1)).Kind);
        Assert.True(session.Asking);
    }

    [Fact]
    public void AskingForSomethingElseDropsTheQuestion()
    {
        var session = Session();
        session.AskToConfirm([new Send()]);
        var other = session.Command("new tab");
        Assert.Equal(OutcomeKind.Run, other.Kind);
        Assert.DoesNotContain(other.Actions, a => a is Send);
        Assert.False(session.Asking);
    }

    [Fact]
    public void ConfirmationCanBeTurnedOff() =>
        Assert.Equal(OutcomeKind.Run, Session(new SessionOptions { ConfirmDestructive = false }).Command("Empty trash.").Kind);

    [Theory]
    [InlineData("Um.", true)]
    [InlineData("Uh, uh.", true)]
    [InlineData("Um, hello.", false)]
    public void KnowsWhenNothingWasReallySaid(string heard, bool noise) => Assert.Equal(noise, VoiceSession.IsOnlyNoise(heard));
}
