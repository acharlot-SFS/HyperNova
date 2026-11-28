using Nova.Core.Commands;
using Nova.Core.Session;
using Nova.Core.Text;

namespace Nova.Core.Tests;

/// <summary>Inputs shaped like real recogniser output, and ones that should not break anything.</summary>
public class EdgeCaseTests
{
    private static string Clean(string heard) => CleanupPipeline.Clean(heard, new CleanupOptions());

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("um")]
    [InlineData("uh, um, hmm.")]
    [InlineData("comma")]
    [InlineData("period")]
    [InlineData("new line")]
    [InlineData("no, no, no")]
    [InlineData("scratch that")]
    [InlineData("one, two, three")]
    [InlineData("at")]
    [InlineData("dot com")]
    [InlineData("at sign")]
    [InlineData("$")]
    [InlineData("...")]
    [InlineData("March")]
    [InlineData("twenty")]
    [InlineData("hi")]
    [InlineData("hi, thanks")]
    [InlineData("open quote")]
    public void NeverThrows(string heard) => Assert.NotNull(Clean(heard));

    [Theory]
    [InlineData("We need milk, eggs, and bread.", "We need milk, eggs, and bread.")]
    [InlineData("The meeting is at 4:30 PM.", "The meeting is at 4:30 PM.")]
    [InlineData("He said no, and left.", "He said no, and left.")]
    [InlineData("I actually like it.", "I actually like it.")]
    [InlineData("Sorry, I am late.", "Sorry, I am late.")]
    [InlineData("What do I mean?", "What do I mean?")]
    [InlineData("It was the best day of my life, no, really.", "It was the best day of my life, no, really.")]
    [InlineData("Version 2.5 is out.", "Version 2.5 is out.")]
    [InlineData("iPhone sales grew.", "iPhone sales grew.")]
    public void LeavesGoodTextAlone(string heard, string expected) => Assert.Equal(expected, Clean(heard));

    [Fact]
    public void RandomWordSoupNeverThrows()
    {
        string[] words =
        [
            "um", "no", "wait", "comma", "period", "at", "dot", "com", "one", "two", "three", "first", "second",
            "dollars", "percent", "pm", "am", "i", "mean", "scratch", "that", "new", "line", "hi", "thanks", "march",
            "twenty", "hundred", "and", "a", "number", "oh", "actually", "slash", "mention", "open", "close", "quote",
            "point", "like", "you", "know", "so", "the", "the", "john", "gmail", "five,", "no,", "yes.", "ok,",
        ];
        var random = new Random(1234);
        for (var run = 0; run < 4000; run++)
        {
            var sentence = string.Join(' ', Enumerable.Range(0, random.Next(1, 18)).Select(_ => words[random.Next(words.Length)]));
            var failure = Record.Exception(() =>
            {
                Clean(sentence);
                CleanupPipeline.Clean(sentence, new CleanupOptions { Target = TextTarget.Terminal });
                CommandParser.TryParse(sentence, new ParserOptions { RemoteEnabled = true }, out _);
                new VoiceSession(() => new SessionOptions()).IsCommandWord(sentence, out _);
                new VoiceSession(() => new SessionOptions()).Command(sentence);
            });
            Assert.True(failure is null, $"“{sentence}” threw {failure}");
        }
    }

    [Theory]
    [InlineData("Type. My email is here.", "My email is here.")]
    [InlineData("Type: hello", "hello")]
    [InlineData("type... and then we go", "and then we go")]
    public void StripsTheTriggerHoweverItIsPunctuated(string heard, string body)
    {
        var outcome = new VoiceSession(() => new SessionOptions()).Command(heard);
        Assert.Equal(body, Assert.IsType<TypeText>(Assert.Single(outcome.Actions)).Heard);
    }
}
