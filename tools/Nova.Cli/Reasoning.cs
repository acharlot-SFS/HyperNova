using System.Diagnostics;
using Nova.Core.Commands;
using Nova.Core.Intents;
using Nova.Engine.Reasoning;
using Nova.Engine.Speech;

namespace Nova.Cli;

/// <summary>Tries the on-device model on typed requests. Nothing on the computer is touched.</summary>
internal static class Reasoning
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>Set NOVA_REASONER to reasoner-qwen35-4b or reasoner-gemma4-e4b to try another model.</summary>
    public static ModelPack Selected() => ModelPack.ReasonerById(Environment.GetEnvironmentVariable("NOVA_REASONER"));

    private static async Task<LocalReasoner?> Load(int? threads)
    {
        var reasoner = new LocalReasoner(Selected, threads);
        if (!reasoner.Installed)
        {
            Console.WriteLine("The model is not downloaded. Run: nova-cli models install reasoner");
            return null;
        }

        var before = Environment.WorkingSet;
        var timer = Stopwatch.StartNew();
        await reasoner.PrepareAsync();
        if (!reasoner.Loaded)
        {
            Console.WriteLine(reasoner.Problem ?? "The model did not load.");
            return null;
        }

        Console.WriteLine($"Model loaded and instructions read in {timer.Elapsed.TotalSeconds:0.0} s, " +
                          $"using about {(Environment.WorkingSet - before) / 1_048_576} MB");
        return reasoner;
    }

    public static async Task<int> Think(string[] phrases)
    {
        using var reasoner = await Load(null);
        if (reasoner is null) return 1;
        foreach (var phrase in phrases)
        {
            var timer = Stopwatch.StartNew();
            var reply = reasoner.Interpret(phrase, Patience);
            var accepted = IntentCode.TryParse(reply, phrase, out var actions);
            var effect = accepted ? IntentRisk.Question(actions) is { } q ? $"asks: {q}" : "does it" : "does nothing";
            Console.WriteLine($"“{phrase}” → {reply ?? "(no reply)"}  [{effect}] {timer.ElapsedMilliseconds} ms");
        }

        return 0;
    }

    /// <summary>Compares replies with acceptable answers from a tab-separated file.</summary>
    public static async Task<int> Evaluate(string file, int? threads, bool verbose)
    {
        var cases = File.ReadAllLines(file)
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => l.Split('\t'))
            .Select(parts => (Phrase: parts[0], Expected: parts[1].Split('|')))
            .ToList();

        using var reasoner = await Load(threads);
        if (reasoner is null) return 1;

        var times = new List<long>();
        int right = 0, missed = 0, wrong = 0, wrongUnasked = 0, exact = 0, actionable = 0, refusable = 0, refused = 0;
        var notes = new List<string>();

        foreach (var (phrase, expected) in cases)
        {
            var wantsNothing = expected is ["none"];
            if (wantsNothing) refusable++;
            else actionable++;

            // What the app does first: an exact command never reaches the model.
            if (CommandParser.TryParse(phrase, new ParserOptions(), out _)) exact++;

            var timer = Stopwatch.StartNew();
            var reply = reasoner.Interpret(phrase, Patience);
            times.Add(timer.ElapsedMilliseconds);

            // Score what would actually happen on the computer, after every check.
            var accepted = IntentCode.TryParse(reply, phrase, out var actions);
            var ok = expected.Any(e => e == "none"
                ? !accepted
                : accepted && IntentCode.TryParse(e, "please bring back my files on this desktop tab window and then type, search or rewrite " + phrase, out var wanted)
                    && Effect(wanted) == Effect(actions));

            if (ok)
            {
                right++;
                if (wantsNothing) refused++;
                continue;
            }

            if (!accepted) missed++;
            else
            {
                wrong++;
                if (IntentRisk.Question(actions) is null) wrongUnasked++;
            }

            notes.Add($"  “{phrase}” → {reply ?? "(no reply)"}{(accepted ? "" : " (does nothing)")}   wanted {string.Join(" or ", expected)}");
        }

        times.Sort();
        Console.WriteLine($"{Path.GetFileName(file)}: {right} of {cases.Count} as wanted");
        Console.WriteLine($"  requests for something: {actionable}, of which done correctly: {right - refused}");
        Console.WriteLine($"  requests to refuse: {refusable}, of which refused: {refused}");
        Console.WriteLine($"  did nothing when it should have acted: {missed}");
        Console.WriteLine($"  did the wrong thing: {wrong} ({wrongUnasked} without asking first)");
        Console.WriteLine($"  already exact commands (never reach the model in the app): {exact}");
        Console.WriteLine($"  time per request: median {times[times.Count / 2]} ms, 90th percentile {times[times.Count * 9 / 10]} ms, slowest {times[^1]} ms");
        if (verbose) foreach (var note in notes) Console.WriteLine(note);
        return 0;
    }

    private static string Effect(IEnumerable<VoiceAction> actions) =>
        string.Join(';', actions).ToLowerInvariant().Replace('’', '\'');
}
