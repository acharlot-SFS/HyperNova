using Nova.Core.Data;

namespace Nova.Core.Tests;

public class TodayTests
{
    private static readonly DateTime Day = new(2026, 11, 29, 15, 0, 0, DateTimeKind.Local);

    private static HistoryEntry Entry(DateTime at, int words, HistoryKind kind = HistoryKind.Dictation) =>
        new() { At = new DateTimeOffset(at), Words = words, Kind = kind };

    [Fact]
    public void CountsOnlyWhatWasDictatedThatDay()
    {
        var today = Today.Of(
        [
            Entry(Day, 100),
            Entry(Day.Date, 20),
            Entry(Day.Date.AddMinutes(-1), 500),
            Entry(Day, 7, HistoryKind.Command),
        ], Day);

        Assert.Equal(120, today.Words);
    }

    [Fact]
    public void TimeSavedIsTypingTimeLessSpeakingTime() =>
        Assert.Equal(24, Today.Of([Entry(Day, 1284)], Day).MinutesSaved);

    [Fact]
    public void NothingDictatedSavesNothing() => Assert.Equal(new Today(0, 0), Today.Of([], Day));
}
