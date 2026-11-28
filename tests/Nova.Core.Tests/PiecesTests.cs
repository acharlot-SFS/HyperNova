using Nova.Core.Audio;

namespace Nova.Core.Tests;

public class PiecesTests
{
    // Loud throughout, with silence over the given stretches.
    private static float[] Recording(int length, params (int From, int To)[] pauses)
    {
        var samples = Enumerable.Range(0, length).Select(i => i % 2 == 0 ? 0.5f : -0.5f).ToArray();
        foreach (var (from, to) in pauses) Array.Clear(samples, from, to - from);
        return samples;
    }

    [Fact]
    public void AShortRecordingIsLeftWhole() =>
        Assert.Equal([(0, 1000)], Pieces.Split(Recording(1000), 500, 1000, 30));

    [Fact]
    public void CutsInThePauses()
    {
        var pieces = Pieces.Split(Recording(2500, (700, 760), (1500, 1560)), 500, 1000, 30);
        Assert.Equal(3, pieces.Count);
        Assert.InRange(pieces[1].Start, 700, 760);
        Assert.InRange(pieces[2].Start, 1500, 1560);
    }

    [Theory]
    [InlineData(1001)]
    [InlineData(2000)]
    [InlineData(48_000)]
    public void NothingIsLostOrTooLong(int length)
    {
        var pieces = Pieces.Split(Recording(length), 500, 1000, 30);
        var next = 0;
        foreach (var (start, size) in pieces)
        {
            Assert.Equal(next, start);
            Assert.InRange(size, 250, 1000);
            next += size;
        }

        Assert.Equal(length, next);
    }
}
