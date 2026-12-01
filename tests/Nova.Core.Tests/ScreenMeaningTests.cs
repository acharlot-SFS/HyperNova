using Nova.Core.Commands;
using Nova.Core.Intents;

namespace Nova.Core.Tests;

public class ScreenMeaningTests
{
    private static List<ScreenItem> Page(int count, params string[] last) =>
        [.. Enumerable.Range(1, count).Select(i => "Article " + i).Concat(last).Select(n => new ScreenItem(n, "link"))];

    [Fact]
    public void A_label_said_word_for_word_needs_no_model()
    {
        var found = ScreenMatcher.ByMeaning("Help centre.", Page(3, "Help centre"), _ => throw new InvalidOperationException());

        Assert.Equal(3, found);
    }

    [Fact]
    public void Sharing_a_word_is_not_enough_without_the_model()
    {
        var found = ScreenMatcher.ByMeaning("stop getting these emails", Page(0, "Email settings", "Unsubscribe"),
            list => list.ToList().IndexOf("Unsubscribe"));

        Assert.Equal(1, found);
    }

    [Fact]
    public void Items_beyond_the_first_list_are_still_looked_at()
    {
        var asked = 0;
        var found = ScreenMatcher.ByMeaning("let me pay", Page(80, "Checkout"), list =>
        {
            asked++;
            var at = list.ToList().IndexOf("Checkout");
            return at < 0 ? null : at;
        });

        Assert.Equal(80, found);
        Assert.Equal(3, asked);
    }

    [Fact]
    public void Candidates_from_several_lists_are_weighed_against_each_other()
    {
        var found = ScreenMatcher.ByMeaning("the best one", Page(50, "Winner"), list =>
            list.Contains("Winner") ? list.ToList().IndexOf("Winner") : 0);

        Assert.Equal(50, found);
    }

    [Fact]
    public void Nothing_fitting_presses_nothing() =>
        Assert.Null(ScreenMatcher.ByMeaning("tell me a joke", Page(5), _ => null));

    [Theory]
    [InlineData("please don't press anything", true)]
    [InlineData("let me pay", false)]
    public void Being_told_not_to_is_noticed(string said, bool refuses) =>
        Assert.Equal(refuses, IntentCode.Refuses(said));
}
