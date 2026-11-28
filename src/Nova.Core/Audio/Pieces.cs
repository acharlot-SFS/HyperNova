namespace Nova.Core.Audio;

/// <summary>
/// Cuts a long recording into shorter pieces at its pauses. The speech model's working memory
/// grows with the longest audio it is given and is not handed back, so it is never given much.
/// </summary>
public static class Pieces
{
    /// <summary>
    /// Where to cut, as start and length. Each piece is at most <paramref name="longest"/>
    /// samples, and ends at the quietest moment found after <paramref name="shortest"/>.
    /// </summary>
    /// <param name="moment">The width of the stretch judged for quietness.</param>
    public static List<(int Start, int Length)> Split(ReadOnlySpan<float> samples, int shortest, int longest, int moment)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(moment, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(shortest, moment);
        ArgumentOutOfRangeException.ThrowIfLessThan(longest, shortest + moment);

        var pieces = new List<(int, int)>();
        var start = 0;
        while (samples.Length - start > longest)
        {
            // Never leave a scrap at the end too short to mean anything.
            var last = Math.Min(start + longest, samples.Length - shortest / 2);
            var best = last;
            var quietest = double.MaxValue;
            for (var from = start + shortest; from + moment <= last; from += moment / 4 + 1)
            {
                double energy = 0;
                foreach (var sample in samples.Slice(from, moment)) energy += sample * sample;
                if (energy >= quietest) continue;
                quietest = energy;
                best = from + moment / 2;
            }

            pieces.Add((start, best - start));
            start = best;
        }

        pieces.Add((start, samples.Length - start));
        return pieces;
    }
}
