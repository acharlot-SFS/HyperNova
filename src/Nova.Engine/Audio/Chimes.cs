using NAudio.Wave;

namespace Nova.Engine.Audio;

public enum Chime { On, Off, Heard, Error }

/// <summary>Short, quiet tones so you know what happened without looking.</summary>
public static class Chimes
{
    private const int Rate = 44100;

    public static void Play(Chime chime)
    {
        var notes = chime switch
        {
            Chime.On => new[] { 587.3, 880.0 },
            Chime.Off => [880.0, 587.3],
            Chime.Heard => [987.8],
            _ => [330.0, 262.0],
        };

        Task.Run(async () =>
        {
            try
            {
                var bytes = Render(notes);
                using var stream = new RawSourceWaveStream(new MemoryStream(bytes), new WaveFormat(Rate, 16, 1));
                using var output = new WaveOut();
                output.Init(stream);
                output.Play();
                await Task.Delay(notes.Length * 80 + 200);
            }
            catch (Exception e)
            {
                Log.Error("Playing a sound", e);
            }
        });
    }

    private static byte[] Render(double[] notes)
    {
        var perNote = Rate * 70 / 1000;
        var data = new byte[notes.Length * perNote * 2];
        for (var n = 0; n < notes.Length; n++)
        {
            for (var i = 0; i < perNote; i++)
            {
                var envelope = Math.Sin(Math.PI * i / perNote);
                var value = (short)(Math.Sin(2 * Math.PI * notes[n] * i / Rate) * envelope * 0.12 * short.MaxValue);
                BitConverter.TryWriteBytes(data.AsSpan((n * perNote + i) * 2), value);
            }
        }

        return data;
    }
}
