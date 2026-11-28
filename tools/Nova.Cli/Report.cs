using System.Text;
using Nova.Core.Commands;
using Nova.Core.Intents;
using Nova.Core.Session;
using Nova.Engine.Reasoning;

namespace Nova.Cli;

/// <summary>
/// Writes every test request, what Nova would do with it and whether that was wanted. It follows
/// the app's own route: the session first (exact commands), the model only when that says so.
/// Nothing on the computer is touched.
/// </summary>
internal static class Report
{
    // Gives every guarded command a reason, so that expected answers can be read back.
    private const string Anything = "please bring back my files on this desktop tab window and then type or search ";

    public static async Task<int> Write(string output, string[] files)
    {
        using var reasoner = new LocalReasoner(Reasoning.Selected);
        await reasoner.PrepareAsync();
        if (!reasoner.Loaded)
        {
            Console.WriteLine(reasoner.Problem ?? "The model is not available.");
            return 1;
        }

        var report = new StringBuilder();
        foreach (var file in files)
        {
            var rows = new List<string>();
            int total = 0, passed = 0, nothing = 0, wrong = 0;
            foreach (var line in File.ReadAllLines(file).Where(l => l.Length > 0 && !l.StartsWith('#')))
            {
                var parts = line.Split('\t');
                var (phrase, expected) = (parts[0], parts[1].Split('|'));

                var outcome = new VoiceSession(() => new SessionOptions { Interpret = true }).Command(phrase);
                var actions = new List<VoiceAction>();
                var asks = false;
                var by = "model";
                if (outcome.Kind == OutcomeKind.NeedsInterpretation)
                {
                    var reply = reasoner.Interpret(outcome.Phrase!, TimeSpan.FromSeconds(30));
                    if (IntentCode.TryParse(reply, phrase, out actions))
                        asks = IntentRisk.Question(actions) is not null || actions.Any(a => a.ConfirmationPrompt is not null);
                }
                else
                {
                    by = "exact";
                    if (outcome.Kind is OutcomeKind.Run or OutcomeKind.AskToConfirm)
                        actions = [.. outcome.Actions];
                    asks = outcome.Kind == OutcomeKind.AskToConfirm;
                }

                var ok = expected.Any(e => e == "none"
                    ? actions.Count == 0
                    : IntentCode.TryParse(e, Anything + phrase, out var wanted) && Same(wanted, actions));
                total++;
                var result = ok ? "PASS" : actions.Count == 0 ? "FAIL (did nothing)" : "FAIL (wrong action)";
                if (ok) passed++;
                else if (actions.Count == 0) nothing++;
                else wrong++;

                var did = actions.Count == 0 ? "nothing" : Describe(actions) + (asks ? " (asks first)" : "");
                var should = expected[0] == "none" ? "nothing" : expected[0].Replace('_', ' ');
                rows.Add($"| {total} | {phrase} | {should} | {did} | {by} | {result} |");
            }

            report.AppendLine($"## {Path.GetFileNameWithoutExtension(file)}: {passed} of {total} passed ({nothing} did nothing, {wrong} wrong action)");
            report.AppendLine();
            report.AppendLine("| # | Said in command mode | Wanted | What it did | Handled by | Result |");
            report.AppendLine("|---|---|---|---|---|---|");
            foreach (var row in rows) report.AppendLine(row);
            report.AppendLine();
            Console.WriteLine($"{Path.GetFileNameWithoutExtension(file)}: {passed}/{total}, did nothing {nothing}, wrong {wrong}");
            foreach (var row in rows.Where(r => r.Contains("FAIL") || r.Contains("| exact |"))) Console.WriteLine(row);
        }

        File.WriteAllText(output, report.ToString());
        return 0;
    }

    private static bool Same(IEnumerable<VoiceAction> a, IEnumerable<VoiceAction> b) =>
        string.Equals(string.Join(';', a).Replace('’', '\''), string.Join(';', b).Replace('’', '\''),
            StringComparison.OrdinalIgnoreCase);

    private static string Describe(IReadOnlyList<VoiceAction> actions)
    {
        // The model's own command names are the plainest description of what a set of keys does.
        var names = new Dictionary<string, string>();
        foreach (var (name, _) in IntentCode.Simple)
        {
            if (IntentCode.TryParse(name, Anything, out var known))
                names[string.Join(';', known)] = name.Replace('_', ' ');
        }

        if (names.TryGetValue(string.Join(';', actions), out var whole)) return whole;
        return string.Join(", then ", actions.Select(a => names.GetValueOrDefault(a.ToString()!) ?? a switch
        {
            TypeText t => $"type “{t.Heard}”",
            OpenApp o => "open " + o.Name,
            SearchSite s => "search " + s.Query,
            ClickByName c => $"press “{c.Name}”",
            SwitchBrowserTab t => $"switch to a tab called “{t.Title}”",
            Volume { Change: VolumeChange.Set } v => $"set volume {v.Level}",
            _ => a.Describe(),
        }));
    }
}
