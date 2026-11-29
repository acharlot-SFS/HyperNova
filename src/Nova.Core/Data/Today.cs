namespace Nova.Core.Data;

/// <summary>What was dictated on one day, for the figures on Home.</summary>
public sealed record Today(int Words, int MinutesSaved)
{
    // Ordinary speeds, in words a minute, for estimating the time saved.
    private const double Typing = 40, Speaking = 150;

    public static Today Of(IEnumerable<HistoryEntry> history, DateTime day)
    {
        var words = history
            .Where(e => e.Kind == HistoryKind.Dictation && e.At.LocalDateTime.Date == day.Date)
            .Sum(e => e.Words);
        return new Today(words, (int)Math.Round(words / Typing - words / Speaking));
    }
}
