using Nova.Engine.Speech;

namespace Nova.Cli;

/// <summary>Reads 16-bit PCM WAV files as the 16 kHz mono floats the models expect.</summary>
internal static class Wav
{
    public static float[] Read(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        if (new string(reader.ReadChars(4)) != "RIFF") throw new InvalidDataException(path + " is not a WAV file.");
        reader.ReadInt32();
        if (new string(reader.ReadChars(4)) != "WAVE") throw new InvalidDataException(path + " is not a WAV file.");

        int channels = 1, rate = SpeechRecognizer.SampleRate, bits = 16;
        while (reader.BaseStream.Position + 8 <= reader.BaseStream.Length)
        {
            var chunk = new string(reader.ReadChars(4));
            var size = reader.ReadInt32();
            if (chunk == "fmt ")
            {
                var start = reader.BaseStream.Position;
                reader.ReadInt16();
                channels = reader.ReadInt16();
                rate = reader.ReadInt32();
                reader.ReadInt32();
                reader.ReadInt16();
                bits = reader.ReadInt16();
                reader.BaseStream.Position = start + size + size % 2;
            }
            else if (chunk == "data")
            {
                if (bits != 16) throw new InvalidDataException("Only 16-bit audio is supported.");
                var data = reader.ReadBytes(size);
                var frames = data.Length / (2 * channels);
                var mono = new float[frames];
                for (var i = 0; i < frames; i++)
                {
                    float sum = 0;
                    for (var c = 0; c < channels; c++) sum += BitConverter.ToInt16(data, (i * channels + c) * 2) / 32768f;
                    mono[i] = sum / channels;
                }

                return Resample(mono, rate);
            }
            else
            {
                reader.BaseStream.Position += size + size % 2;
            }
        }

        throw new InvalidDataException(path + " has no audio.");
    }

    private static float[] Resample(float[] input, int rate)
    {
        if (rate == SpeechRecognizer.SampleRate) return input;
        var length = (int)((long)input.Length * SpeechRecognizer.SampleRate / rate);
        var output = new float[length];
        for (var i = 0; i < length; i++)
        {
            var at = (double)i * rate / SpeechRecognizer.SampleRate;
            var index = (int)at;
            var next = Math.Min(index + 1, input.Length - 1);
            output[i] = (float)(input[index] + (input[next] - input[index]) * (at - index));
        }

        return output;
    }
}
