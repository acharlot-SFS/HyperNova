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
    public void A_keyword_said_alone_keeps_its_model_on()
    {
        var session = Session();

        Assert.Equal(OutcomeKind.ModelOn, session.Command("Gemma.").Kind);
        foreach (var said in new[] { "make it quieter please", "and a bit more than that" })
        {
            var outcome = session.Command(said);
            Assert.Equal(OutcomeKind.NeedsInterpretation, outcome.Kind);
            Assert.Equal("big", outcome.Model);
        }

        // Exact commands need no model.
        Assert.Equal(OutcomeKind.Run, session.Command("new tab").Kind);
    }

    [Fact]
    public void A_keyword_with_a_request_is_only_for_that_request()
    {
        var session = Session();
        session.Command("gemma");

        Assert.Equal("medium", session.Command("quinn make it quieter").Model);
        Assert.Equal("big", session.Command("make it quieter please").Model);

        session.ReleaseModel();
        Assert.Equal("medium", session.Command("quinn make it quieter").Model);
        Assert.Null(session.ActiveModel);
    }

    [Fact]
    public void Saying_Nova_on_its_own_goes_back_to_plain_Nova()
    {
        var session = Session();
        Assert.Equal(OutcomeKind.Ignored, session.Command("Nova.").Kind);
        session.Command("gemma");

        Assert.Equal(OutcomeKind.ModelOff, session.Command("Nova.").Kind);
        Assert.Null(session.ActiveModel);
        Assert.True(session.CommandMode);
    }

    [Theory]
    [InlineData("never mind")]
    [InlineData("scribe")]
    public void The_model_can_be_let_go(string said)
    {
        var session = Session();
        session.Command("gemma");
        session.Command(said);

        Assert.Null(session.ActiveModel);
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
    public void Each_model_has_a_dot_colour_of_its_own_until_another_is_chosen()
    {
        var settings = new Settings();
        var defaults = new[] { "reasoner", "reasoner-qwen35-4b", "reasoner-gemma4-e4b" }.Select(settings.ModelColour).ToList();
        Assert.Equal(3, defaults.Distinct().Count());

        settings.ModelColours["reasoner"] = "#4C8DFF";
        Assert.Equal("#4C8DFF", settings.ModelColour("reasoner"));

        settings.ModelColours["reasoner"] = "blue-ish"; // a hand-edited file
        Assert.Equal(defaults[0], settings.ModelColour("reasoner"));
    }

    [Fact]
    public void No_model_has_a_keyword_until_one_is_chosen() => Assert.Empty(new Settings().ModelKeywords);

    [Theory]
    [InlineData("reasoner")]
    [InlineData("reasoner-qwen35-4b")]
    [InlineData("reasoner-gemma4-e4b")]
    public void The_first_swatch_is_the_models_default(string model)
    {
        var offered = Settings.Palette(Settings.DefaultModelColour(model));

        Assert.Equal(Settings.DefaultModelColour(model), offered[0]);
        Assert.Equal(offered.Count, offered.Distinct().Count());
        Assert.All(offered, colour => Assert.True(Settings.IsColour(colour)));
    }

    [Fact]
    public void Keywords_of_models_that_are_not_here_are_ignored()
    {
        var settings = new Settings { ModelKeywords = { ["big"] = "gemma", ["medium"] = "quinn" } };

        Assert.Null(settings.KeywordProblem("gemma", "big"));
        Assert.Equal("quinn", Assert.Single(settings.ToSessionOptions(usable: id => id == "medium").Keywords).Word);
    }
}
