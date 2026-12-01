using System.Diagnostics;
using Nova.Engine.Reasoning;
using Nova.Engine.Speech;

namespace Nova.Cli;

/// <summary>Times each downloaded language model on the CPU and on the graphics card.</summary>
internal static class Bench
{
    private static readonly string[] Requests =
        ["it is way too loud in here", "I am done with this window", "could you get my calculator up", "tell me a joke"];

    private static readonly string[] Screen =
        ["Home", "Inbox", "Checkout", "Help centre", "Settings", "Sign out", "Sports news", "Weather", "Downloads", "Contact us"];

    public static int Run()
    {
        var patience = TimeSpan.FromMinutes(2);
        foreach (var pack in ModelPack.Reasoners.Where(ModelManager.IsInstalled))
        {
            foreach (var graphics in new[] { false, true })
            {
                using var model = new LocalReasoner(() => pack, useGraphics: () => graphics);
                var watch = Stopwatch.StartNew();
                model.PrepareAsync().Wait();
                var load = watch.Elapsed.TotalSeconds;
                if (!model.Loaded)
                {
                    Console.WriteLine($"{pack.Title}: {model.Problem}");
                    continue;
                }

                model.Interpret(Requests[0], patience); // the first is slower while things warm up
                watch.Restart();
                var replies = Requests.Select(r => model.Interpret(r, patience) ?? "-").ToList();
                var each = watch.Elapsed.TotalSeconds / Requests.Length;
                watch.Restart();
                var chosen = model.Choose("pay for my stuff", Screen, patience);
                var choose = watch.Elapsed.TotalSeconds;

                var where = model.OnGraphics ? "graphics card" : "CPU";
                Console.WriteLine($"{pack.Title,-14} {where,-14} start {load,5:0.0} s   command {each,5:0.00} s   " +
                                  $"find on screen {choose,5:0.00} s   [{string.Join(" | ", replies)} | {(chosen is { } c ? Screen[c] : "none")}]");
            }
        }

        Console.WriteLine("Graphics card: " + (LocalReasoner.Graphics ?? "none found"));
        return 0;
    }
}
