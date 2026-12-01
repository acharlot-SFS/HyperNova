using System.Diagnostics;
using Nova.Core.Commands;
using Nova.Engine.Reasoning;

namespace Nova.Cli;

/// <summary>
/// Scores which thing on a made-up screen is meant, as for "on the screen, …". Set NOVA_BUSY to a number to add that many unrelated links.
/// Nothing is pressed.
/// </summary>
internal static class Choosing
{
    private static readonly ScreenItem[] Screen =
    [
        .. new[]
        {
            "Your power bill is ready", "Easy weeknight lasagna - YouTube", "Slack | #launch",
            "Q4 Budget - Google Sheets", "Austin to Denver flights - Kayak", "nova-voice: Pull requests - GitHub",
        }.Select(name => new ScreenItem(name, "tab")),
        .. new[] { "Sign in", "Checkout", "Settings", "Support centre", "Download", "Unsubscribe", "Share", "Home" }
            .Select(name => new ScreenItem(name, "button")),
    ];

    public static async Task<int> Run(string file)
    {
        using var reasoner = new LocalReasoner(Reasoning.Selected);
        await reasoner.PrepareAsync();
        if (!reasoner.Loaded)
        {
            Console.WriteLine(reasoner.Problem ?? "The model is not available.");
            return 1;
        }

        var busy = int.TryParse(Environment.GetEnvironmentVariable("NOVA_BUSY"), out var count) ? count : 0;
        string[] topics = ["Local news", "Garden tips", "Match report", "Film review", "Travel guide", "Opinion", "Podcast", "Gallery"];
        ScreenItem[] page = [.. Enumerable.Range(1, busy).Select(i => new ScreenItem($"{topics[i % topics.Length]} {i}", "link")), .. Screen];
        int total = 0, passed = 0, wrong = 0;
        var times = new List<long>();
        foreach (var line in File.ReadAllLines(file).Where(l => l.Length > 0 && !l.StartsWith('#')))
        {
            var parts = line.Split('\t');
            var timer = Stopwatch.StartNew();
            // As for "on the screen, …": only what can be seen is considered.
            var index = ScreenMatcher.ByMeaning(parts[0], page,
                list => reasoner.Choose(parts[0], list, TimeSpan.FromSeconds(30)));
            var by = "screen";
            var got = index is { } n ? page[n].Name : "none";

            times.Add(timer.ElapsedMilliseconds);
            total++;
            if (got == parts[1]) passed++;
            else if (got != "none") wrong++;
            Console.WriteLine($"{(got == parts[1] ? "PASS" : "FAIL")}  {parts[0]} → {got} ({by}, {timer.ElapsedMilliseconds} ms)");
        }

        times.Sort();
        Console.WriteLine($"{passed} of {total} as wanted, {wrong} picked the wrong thing; median {times[times.Count / 2]} ms, slowest {times[^1]} ms");
        return 0;
    }
}
