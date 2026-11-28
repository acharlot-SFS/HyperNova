using Nova.Core.Text;

namespace Nova.Core.Tests;

public class CleanupTests
{
    private static string Clean(string heard, TextTarget target = TextTarget.General, CleanupLevel level = CleanupLevel.Full) =>
        CleanupPipeline.Clean(heard, new CleanupOptions { Target = target, Level = level });

    [Theory]
    // Fillers and changes of mind
    [InlineData("uh hey sam so um the demo is friday at 4 pm, no, 5 pm", "Hey Sam, the demo is Friday at 5 PM.")]
    [InlineData("Okay so, um, hmm, the plan is to, uh, finish the design first and then, like, start coding.",
        "The plan is to finish the design first and then start coding.")]
    [InlineData("Book the flight for Monday, oh actually no, Tuesday morning.", "Book the flight for Tuesday morning.")]
    [InlineData("Send it to John, no wait, send it to Jane.", "Send it to Jane.")]
    [InlineData("Tell Sam, I mean Alex, about it.", "Tell Alex about it.")]
    [InlineData("It costs twenty dollars, no, thirty dollars.", "It costs $30.")]
    [InlineData("Meet me at the office. We start at 9. Scratch that. We start at 10.", "Meet me at the office. We start at 10.")]
    // Spoken punctuation
    [InlineData("Hi team comma quick update period the build is green exclamation mark", "Hi team, quick update. The build is green!")]
    [InlineData("Are you coming question mark", "Are you coming?")]
    // Repeats
    [InlineData("I I think we need to we need to ship it.", "I think we need to ship it.")]
    [InlineData("the the report is done.", "The report is done.")]
    // Things that must be left alone
    [InlineData("No, I don't think so.", "No, I don't think so.")]
    [InlineData("I had had enough of it.", "I had had enough of it.")]
    [InlineData("The trial period ends soon.", "The trial period ends soon.")]
    [InlineData("I think so, um, maybe later.", "I think so, maybe later.")]
    [InlineData("It is actually quite good.", "It is actually quite good.")]
    [InlineData("One of the best days.", "One of the best days.")]
    [InlineData("I am here.", "I am here.")]
    public void CleansSpeech(string heard, string expected) => Assert.Equal(expected, Clean(heard));

    [Theory]
    [InlineData("let's meet at four thirty pm tomorrow", "Let's meet at 4:30 PM tomorrow.")]
    [InlineData("call me at nine oh five am please", "Call me at 9:05 AM please.")]
    [InlineData("see you at four thirty", "See you at 4:30.")]
    [InlineData("the invoice is for fifty dollars", "The invoice is for $50.")]
    [InlineData("we grew twenty five percent this year", "We grew 25% this year.")]
    [InlineData("it was released in twenty twenty six", "It was released in 2026.")]
    [InlineData("the deadline is march twenty first", "The deadline is March 21.")]
    [InlineData("we have three thousand users", "We have 3,000 users.")]
    [InlineData("there were one hundred and twenty five of them", "There were 125 of them.")]
    [InlineData("I have two cats and one dog", "I have two cats and one dog.")]
    [InlineData("they raised five million dollars", "They raised $5 million.")]
    [InlineData("set it to version three please", "Set it to version 3 please.")]
    [InlineData("The invoice is for$50 and we meet at 4:30 p.m.", "The invoice is for $50 and we meet at 4:30 PM.")]
    [InlineData("Can we move the call to 3pm?", "Can we move the call to 3 PM?")]
    [InlineData("see you at 4:30PM tomorrow", "See you at 4:30 PM tomorrow.")]
    [InlineData("the flight is at 6a.m.", "The flight is at 6 AM.")]
    [InlineData("the demo is friday at 4pm, no, 5pm", "The demo is Friday at 5 PM.")]
    [InlineData("we shot it on 35mm film", "We shot it on 35mm film.")]
    public void WritesNumbersAsTyped(string heard, string expected) => Assert.Equal(expected, Clean(heard));

    [Theory]
    [InlineData("my email is john dot smith at gmail dot com", "My email is john.smith@gmail.com")]
    [InlineData("write to sarah at outlook dot com today", "Write to sarah@outlook.com today.")]
    [InlineData("go to github dot com slash anthropics", "Go to github.com/anthropics")]
    [InlineData("take a look at google dot com", "Take a look at google.com")]
    [InlineData("please check youtube dot com", "Please check youtube.com")]
    public void WritesAddresses(string heard, string expected) => Assert.Equal(expected, Clean(heard));

    [Fact]
    public void LaysOutSpokenLists()
    {
        var result = Clean("Three things I need from you: one, the logo files, two, the brand colors, and three, the final homepage copy.");
        Assert.Equal("Three things I need from you:\n1. The logo files\n2. The brand colors\n3. The final homepage copy", result);
    }

    [Fact]
    public void LaysOutEmails()
    {
        var result = Clean("Hi Sam, the report is attached. Let me know what you think. Thanks, Alex.");
        Assert.Equal("Hi Sam,\n\nThe report is attached. Let me know what you think.\n\nThanks,\nAlex", result);
    }

    [Theory]
    [InlineData("Git commit dash m quote fix the bug quote.", "git commit -m \"fix the bug\"")]
    [InlineData("npm run dev", "npm run dev")]
    [InlineData("cd dot dot slash src", "cd ../src")]
    [InlineData("git log dash dash oneline", "git log --oneline")]
    public void WritesTerminalCommands(string heard, string expected) =>
        Assert.Equal(expected, Clean(heard, TextTarget.Terminal));

    [Fact]
    public void PromptsInATerminalAreTreatedAsProse()
    {
        // Claude Code runs in a terminal; a prompt is not a shell command.
        Assert.Equal("Refactor the login flow.", Clean("um refactor the login flow.", TextTarget.Terminal));
    }

    [Fact]
    public void OffLevelLeavesWordsAlone() =>
        Assert.Equal("um the the thing", Clean("um the the thing", level: CleanupLevel.Off));

    [Fact]
    public void DictionaryFixesSpelling()
    {
        var options = new CleanupOptions
        {
            Dictionary = [new DictionaryEntry { Word = "Kubernetes", SoundsLike = ["cuber netties"] }],
        };
        Assert.Equal("We use Kubernetes daily.", CleanupPipeline.Clean("we use cuber netties daily", options));
    }

    [Fact]
    public void BuiltInNamesAreSpelledRight() =>
        Assert.Equal("Ask ChatGPT and push to GitHub.", Clean("ask chat gpt and push to git hub"));

    [Fact]
    public void SnippetExpandsWhenItIsTheWholeDictation()
    {
        var options = new CleanupOptions { Snippets = [new Snippet { Trigger = "my sign off", Text = "Cheers,\nAlex" }] };
        Assert.Equal("Cheers,\nAlex", CleanupPipeline.Clean("My sign off.", options));
    }

    [Fact]
    public void SnippetStaysAsWordsMidSentenceUnlessAskedFor()
    {
        var options = new CleanupOptions { Snippets = [new Snippet { Trigger = "my email", Text = "a@b.com" }] };
        Assert.Equal("I will check my email tomorrow.", CleanupPipeline.Clean("I will check my email tomorrow.", options));
        Assert.Equal("Reach me at a@b.com", CleanupPipeline.Clean("reach me at insert my email", options));
    }
}

public class NumberWordTests
{
    [Theory]
    [InlineData("seven", 7, 1)]
    [InlineData("twenty five", 25, 2)]
    [InlineData("one hundred and five", 105, 4)]
    [InlineData("two thousand three hundred", 2300, 4)]
    [InlineData("a hundred", 100, 2)]
    [InlineData("four thirty", 4, 1)]
    [InlineData("twenty twenty", 20, 1)]
    public void ReadsNumbers(string words, long value, int consumed)
    {
        Assert.True(NumberWords.TryParse(words.Split(' '), 0, out var v, out var c));
        Assert.Equal(value, v);
        Assert.Equal(consumed, c);
    }

    [Fact]
    public void RejectsOrdinaryWords() => Assert.False(NumberWords.TryParse(["apple"], 0, out _, out _));
}
