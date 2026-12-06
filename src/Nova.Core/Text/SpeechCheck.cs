namespace Nova.Core.Text;

/// <summary>
/// Compares what someone was asked to say with what was heard, to tell how well a microphone
/// does its job. Capitals, punctuation and a missed or added word do not make it fail outright.
/// </summary>
public static class SpeechCheck
{
    /// <summary>
    /// How much of the expected sentence was heard, in order, from 0 to 1: the longest run of its
    /// words that also appears, in the same order, in what was heard.
    /// </summary>
    public static double Score(string expected, string heard)
    {
        var want = Words(expected);
        var got = Words(heard);
        if (want.Count == 0) return 0;
        if (got.Count == 0) return 0;

        var best = new int[want.Count + 1, got.Count + 1];
        for (var i = 1; i <= want.Count; i++)
        {
            for (var j = 1; j <= got.Count; j++)
            {
                best[i, j] = want[i - 1] == got[j - 1]
                    ? best[i - 1, j - 1] + 1
                    : Math.Max(best[i - 1, j], best[i, j - 1]);
            }
        }

        return best[want.Count, got.Count] / (double)want.Count;
    }

    private static List<string> Words(string text)
    {
        var words = new List<string>();
        var current = new System.Text.StringBuilder();
        foreach (var c in text.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || c == '\'' || c == '’') current.Append(c == '’' ? '\'' : c);
            else Flush();
        }

        Flush();
        return words;

        void Flush()
        {
            if (current.Length == 0) return;
            words.Add(current.ToString());
            current.Clear();
        }
    }
}
