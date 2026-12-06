using Nova.Core.Text;

namespace Nova.Core.Tests;

public class SpeechCheckTests
{
    private const string Sentence = "The weather today is clear and sunny.";

    [Fact]
    public void ExactWordsScoreFully() =>
        Assert.Equal(1.0, SpeechCheck.Score(Sentence, "the weather today is clear and sunny"));

    [Fact]
    public void CapitalsAndPunctuationDoNotMatter() =>
        Assert.Equal(1.0, SpeechCheck.Score(Sentence, "The Weather, today: is CLEAR and sunny!"));

    [Fact]
    public void OneWrongWordLosesOneSeventh() =>
        Assert.Equal(6.0 / 7, SpeechCheck.Score(Sentence, "the weather today is clear and funny"), 6);

    [Fact]
    public void ExtraWordsAreNotHeldAgainstIt() =>
        Assert.Equal(1.0, SpeechCheck.Score(Sentence, "um the weather today is clear and sunny okay"));

    [Fact]
    public void WordsOutOfOrderCountOnlyOnce() =>
        Assert.True(SpeechCheck.Score(Sentence, "sunny and clear is today weather the") < 0.3);

    [Fact]
    public void NothingHeardScoresZero()
    {
        Assert.Equal(0, SpeechCheck.Score(Sentence, ""));
        Assert.Equal(0, SpeechCheck.Score(Sentence, "   "));
    }

    [Fact]
    public void NothingExpectedScoresZero() => Assert.Equal(0, SpeechCheck.Score("", "hello"));
}
