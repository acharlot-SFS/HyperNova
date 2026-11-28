namespace Nova.Core.Text.Cleanup;

/// <summary>Lays out spoken lists and emails, one item per line.</summary>
internal static class Layout
{
    private static readonly string[][] Sequences =
    [
        ["one", "two", "three", "four", "five", "six", "seven", "eight", "nine"],
        ["1", "2", "3", "4", "5", "6", "7", "8", "9"],
        ["first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth"],
        ["firstly", "secondly", "thirdly", "fourthly", "fifthly"],
    ];

    private static readonly HashSet<string> Greetings = ["hi", "hey", "hello", "dear"];
    private static readonly HashSet<string> NotNames = ["everyone", "all", "there", "team", "guys", "folks", "again"];
    private static readonly HashSet<string> NotGreeted =
        ["i", "the", "a", "is", "can", "could", "would", "will", "what", "how", "do", "did", "are", "it", "we", "you", "and", "to", "so"];

    private sealed record Mark(int Start, int Length);

    /// <summary>Adds the comma and capital in "Hey Sam, ..." when the recogniser left them out.</summary>
    public static void Greeting(List<Token> tokens)
    {
        if (tokens.Count < 3 || !Greetings.Contains(tokens[0].Norm) || tokens[0].HasPunctuation) return;
        var name = tokens[1];
        if (NotGreeted.Contains(name.Norm) || name.Norm.Length < 2 || !name.Norm.All(c => char.IsLetter(c) || c == '\'')) return;
        if (!NotNames.Contains(name.Norm)) name.Word = char.ToUpperInvariant(name.Word[0]) + name.Word[1..];
        if (!name.HasPunctuation) name.Trail = ",";
    }

    public static void Email(List<Token> tokens)
    {
        if (tokens.Count < 5 || !Greetings.Contains(tokens[0].Norm)) return;

        var greetingEnd = -1;
        for (var i = 1; i <= 3 && i < tokens.Count; i++)
        {
            if (tokens[i].HasPunctuation)
            {
                greetingEnd = i;
                break;
            }
        }

        var signOff = FindSignOff(tokens);
        if (greetingEnd < 0 || signOff <= greetingEnd + 1) return;

        var nameStart = signOff + (tokens[signOff].Norm is "thank" or "best" or "kind" or "many" &&
                                   signOff + 1 < tokens.Count &&
                                   tokens[signOff + 1].Norm is "you" or "regards" or "thanks"
            ? 2
            : 1);

        if (nameStart < tokens.Count)
        {
            tokens[nameStart - 1].Trail = ",";
            tokens.Insert(nameStart, new Token("\n"));
            var last = tokens[^1];
            last.Trail = last.Trail.TrimEnd('.');
            last.Word = char.ToUpperInvariant(last.Word[0]) + last.Word[1..];
        }

        var bodyEnd = tokens[signOff - 1];
        if (!bodyEnd.EndsSentence) bodyEnd.Trail = bodyEnd.Trail.TrimEnd(',') + ".";
        tokens.Insert(signOff, new Token("\n\n"));
        tokens[greetingEnd].Trail = ",";
        tokens.Insert(greetingEnd + 1, new Token("\n\n"));
    }

    private static int FindSignOff(List<Token> tokens)
    {
        for (var i = tokens.Count - 1; i >= Math.Max(1, tokens.Count - 5); i--)
        {
            if (!tokens[i - 1].HasPunctuation) continue;
            var w = tokens[i].Norm;
            var next = i + 1 < tokens.Count ? tokens[i + 1].Norm : "";
            if (w is "thanks" or "cheers" or "regards" or "sincerely") return i;
            if (w == "thank" && next == "you") return i;
            if (w is "best" or "kind" or "warm" && (next == "regards" || w == "best" && i >= tokens.Count - 3)) return i;
        }

        return -1;
    }

    public static void List(List<Token> tokens)
    {
        foreach (var sequence in Sequences)
        {
            var marks = FindMarks(tokens, sequence);
            if (marks.Count < 3) continue;
            Format(tokens, marks);
            return;
        }
    }

    private static List<Mark> FindMarks(List<Token> tokens, string[] sequence)
    {
        var marks = new List<Mark>();
        var next = 0;
        for (var i = 0; i < tokens.Count && next < sequence.Length; i++)
        {
            if (tokens[i].Norm != sequence[next]) continue;

            var start = i;
            var spokenNumber = start > 0 && tokens[start - 1].Norm == "number";
            if (spokenNumber) start--;
            if (start > 0 && tokens[start - 1].Norm == "and") start--;

            // A marker follows a pause and is itself followed by one ("one, ...").
            var afterPause = start == 0 || tokens[start - 1].HasPunctuation || tokens[start - 1].IsBreak;
            if (!afterPause || (!tokens[i].HasPunctuation && !spokenNumber)) continue;

            marks.Add(new Mark(start, i - start + 1));
            next++;
        }

        return marks;
    }

    private static void Format(List<Token> tokens, List<Mark> marks)
    {
        var output = new List<Token>();
        output.AddRange(tokens.Take(marks[0].Start));
        if (output.Count > 0)
            output[^1].Trail = output[^1].Trail.TrimEnd('.', ',', ';', ':') + ":";

        var remainderStart = tokens.Count;
        for (var m = 0; m < marks.Count; m++)
        {
            var from = marks[m].Start + marks[m].Length;
            var to = m + 1 < marks.Count ? marks[m + 1].Start : tokens.Count;
            if (m == marks.Count - 1)
            {
                for (var k = from; k < tokens.Count; k++)
                {
                    if (!tokens[k].EndsSentence) continue;
                    to = k + 1;
                    break;
                }

                remainderStart = to;
            }

            var item = tokens.GetRange(from, to - from);
            if (item.Count == 0) continue;
            item[^1].Trail = item[^1].Trail.TrimEnd('.', ',', ';', ':');
            var first = item[0];
            if (first.Word.Length > 0) first.Word = char.ToUpperInvariant(first.Word[0]) + first.Word[1..];

            if (output.Count > 0) output.Add(new Token("\n"));
            output.Add(new Token($"{m + 1}."));
            output.AddRange(item);
        }

        if (remainderStart < tokens.Count)
        {
            output.Add(new Token("\n\n"));
            output.AddRange(tokens.Skip(remainderStart));
        }

        tokens.Clear();
        tokens.AddRange(output);
    }
}
