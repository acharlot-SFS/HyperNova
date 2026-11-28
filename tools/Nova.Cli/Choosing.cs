using System.Diagnostics;
using Nova.Core.Commands;
using Nova.Engine.Reasoning;

namespace Nova.Cli;

/// <summary>Scores "which thing do you mean" on a made-up screen. Nothing is pressed.</summary>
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

        int total = 0, passed = 0, wrong = 0;
        var times = new List<long>();
        foreach (var line in File.ReadAllLines(file).Where(l => l.Length > 0 && !l.StartsWith('#')))
        {
            var parts = line.Split('\t');
            var timer = Stopwatch.StartNew();
            var match = ScreenMatcher.Match(parts[0], Screen);
            var index = match.Sure;
            var by = "words";
            if (index is null)
            {
                by = "model";
                var lines = match.Shortlist.Select(i => Screen[i].Name).ToList();
                index = reasoner.Choose(parts[0], lines, TimeSpan.FromSeconds(30)) is { } c ? match.Shortlist[c] : null;
            }

            times.Add(timer.ElapsedMilliseconds);
            var got = index is { } n ? Screen[n].Name : "none";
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
