using Nova.Core.Data;
using Nova.Core.Session;

namespace Nova.Core.Tests;

public class KeywordTests
{
    private static VoiceSession Session()
    {
        var session = new VoiceSession(() => new SessionOptions
        {
            Interpret = false,
            Keywords = [new("gemma", "big"), new("quinn", "medium")],
        });
        session.SetCommandMode(true);
        return session;
    }

    [Theory]
    [InlineData("Gemma, it's too loud.", "big", "it's too loud.")]
    [InlineData("Quinn open my email", "medium", "open my email")]
    [InlineData("Nova, gemma it's too loud", "big", "it's too loud")]
    public void A_keyword_hands_the_rest_to_its_model(string said, string model, string request)
    {
        var outcome = Session().Command(said);

        Assert.Equal(OutcomeKind.Delegate, outcome.Kind);
        Assert.Equal(model, outcome.Model);
        Assert.Equal(request, outcome.Phrase);
    }

    [Fact]
    public void A_keyword_said_alone_waits_for_the_request()
    {
        var session = Session();

        Assert.Equal(OutcomeKind.AwaitingRequest, session.Command("Gemma.").Kind);
        var next = session.Command("close this window");

        Assert.Equal(OutcomeKind.Delegate, next.Kind);
        Assert.Equal("big", next.Model);
    }

    [Fact]
    public void The_wait_can_be_cancelled()
    {
        var session = Session();
        session.Command("gemma");

        Assert.Equal(OutcomeKind.Cancelled, session.Command("never mind").Kind);
        Assert.NotEqual(OutcomeKind.Delegate, session.Command("reload").Kind);
    }

    [Theory]
    [InlineData("gemmas are nice")]
    [InlineData("open gemma")]
    public void Only_the_word_itself_at_the_start_counts(string said) =>
        Assert.NotEqual(OutcomeKind.Delegate, Session().Command(said).Kind);

    [Theory]
    [InlineData("gem")]
    [InlineData("Nova")]
    [InlineData("scribe")]
    [InlineData("open sesame")]
    [InlineData("reload")]
    [InlineData("quinn")]
    public void Some_words_cannot_be_keywords(string word)
    {
        var settings = new Settings { ModelKeywords = { ["medium"] = "quinn" } };

        Assert.NotNull(settings.KeywordProblem(word, "big"));
    }

    [Fact]
    public void Keywords_of_models_that_are_not_here_are_ignored()
    {
        var settings = new Settings { ModelKeywords = { ["big"] = "gemma", ["medium"] = "quinn" } };

        Assert.Null(settings.KeywordProblem("gemma", "big"));
        Assert.Equal("quinn", Assert.Single(settings.ToSessionOptions(usable: id => id == "medium").Keywords).Word);
    }
}
