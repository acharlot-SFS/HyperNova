using Nova.Core.Audio;
using SherpaOnnx;

namespace Nova.Engine.Speech;

/// <summary>Speech to text on this computer. Nothing is sent anywhere.</summary>
public sealed class SpeechRecognizer : IDisposable
{
    public const int SampleRate = 16000;

    // The model keeps working memory sized to the longest audio it has been given: about 760 MB
    // after 5 seconds, 960 MB after 15 and 1.75 GB after 45. Longer recordings go in pieces.
    private const int ShortestPiece = SampleRate * 15 / 2, LongestPiece = SampleRate * 15, Moment = SampleRate * 3 / 10;

    // What it takes before loading the model afresh would give a worthwhile amount back: one long
    // piece, or many different ones.
    private const int LongEnough = SampleRate * 8, ManyEnough = SampleRate * 90;

    private readonly ModelPack _pack;
    private readonly Lock _gate = new();
    private OfflineRecognizer? _recognizer;
    private int _longest;
    private long _total;
    private bool _disposed;

    public SpeechRecognizer(ModelPack pack)
    {
        if (!ModelManager.IsInstalled(pack))
            throw new FileNotFoundException($"{pack.Title} is not downloaded yet.");
        _pack = pack;
        _recognizer = LoadCarefully(pack);
    }

    // A crash inside the speech library cannot be caught, so leave a note first that is removed once
    // loading has gone through. If Nova is found with it next time, the log says where it was.
    private static OfflineRecognizer LoadCarefully(ModelPack pack)
    {
        // Before anything is noted or loaded: the right copy of the runtime, or no load at all.
        SpeechLibraries.Ensure(TimeSpan.FromSeconds(90));

        var note = Path.Combine(AppPaths.Data, "loading-speech-model.txt");
        try
        {
            if (File.Exists(note))
                Log.Info("Last time Nova stopped while loading the speech model: " + File.ReadAllText(note).Trim());
            File.WriteAllText(note, $"{pack.Title}, started {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        }
        catch (IOException)
        {
            // Only a note; loading goes ahead without it.
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        ModelManager.WaitUntilReadable(pack);
        var readable = clock.ElapsedMilliseconds;
        var recognizer = Load(pack);
        Log.Info($"Speech model {pack.Title} loaded: files read in {readable} ms, started in {clock.ElapsedMilliseconds - readable} ms");
        try
        {
            File.Delete(note);
        }
        catch (IOException)
        {
            // It will be reported as a crash next time; harmless.
        }

        return recognizer;
    }

    /// <summary>True once enough has been heard that <see cref="Refresh"/> would free memory.</summary>
    public bool HoldingExtraMemory
    {
        get
        {
            lock (_gate) return _longest > LongEnough || _total > ManyEnough;
        }
    }

    /// <summary>
    /// Gives the working memory back by loading the model afresh. Takes a second or two; anything
    /// to be transcribed meanwhile waits for it.
    /// </summary>
    public void Refresh()
    {
        lock (_gate)
        {
            if (_disposed) return;
            // The old one goes first, so there are never two in memory.
            _recognizer?.Dispose();
            _recognizer = null;
            _longest = 0;
            _total = 0;
            _recognizer = Load(_pack);
        }
    }

    private static OfflineRecognizer Load(ModelPack pack)
    {
        var config = new OfflineRecognizerConfig();
        config.FeatConfig.SampleRate = SampleRate;
        config.FeatConfig.FeatureDim = 80;
        if (pack.Id == ModelPack.Canary.Id)
        {
            var canary = config.ModelConfig.Canary;
            canary.Encoder = ModelManager.FileOf(pack, 0);
            canary.Decoder = ModelManager.FileOf(pack, 1);
            canary.SrcLang = canary.TgtLang = "en";
            canary.UsePnc = 1; // punctuation and capitals, which the cleanup relies on
            config.ModelConfig.Canary = canary;
            config.ModelConfig.Tokens = ModelManager.FileOf(pack, 2);
        }
        else
        {
            config.ModelConfig.Transducer.Encoder = ModelManager.FileOf(pack, 0);
            config.ModelConfig.Transducer.Decoder = ModelManager.FileOf(pack, 1);
            config.ModelConfig.Transducer.Joiner = ModelManager.FileOf(pack, 2);
            config.ModelConfig.Tokens = ModelManager.FileOf(pack, 3);
            config.ModelConfig.ModelType = "nemo_transducer";
        }

        config.ModelConfig.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 6);
        config.ModelConfig.Provider = "cpu";
        config.ModelConfig.Debug = 0;
        config.DecodingMethod = "greedy_search";
        return new OfflineRecognizer(config);
    }

    public string Transcribe(float[] samples)
    {
        if (samples.Length < SampleRate / 10) return "";
        if (_pack.Id == ModelPack.Canary.Id) samples = SpeechOnly(samples);
        if (samples.Length == 0) return "";
        if (samples.Length <= LongestPiece) return Decode(samples);

        var parts = Pieces.Split(samples, ShortestPiece, LongestPiece, Moment)
            .Select(piece => Decode(samples[piece.Start..(piece.Start + piece.Length)]))
            .Where(text => text.Length > 0);
        return string.Join(' ', parts);
    }

    // The stretches that sound like someone speaking, a short silence apart; empty if none do.
    private static float[] SpeechOnly(float[] samples)
    {
        using var segmenter = new SpeechSegmenter(TimeSpan.FromSeconds(0.65));
        var speech = new List<float>();
        foreach (var segment in segmenter.Accept(samples).Concat(segmenter.Flush()))
        {
            if (speech.Count > 0) speech.AddRange(new float[SampleRate * 3 / 10]);
            speech.AddRange(segment.Samples);
        }

        return [.. speech];
    }

    private string Decode(float[] samples)
    {
        lock (_gate)
        {
            // The model may have been swapped out while this request was waiting.
            if (_disposed) return "";
            _recognizer ??= Load(_pack); // a reload that failed is tried again
            _longest = Math.Max(_longest, samples.Length);
            _total += samples.Length;
            using var stream = _recognizer.CreateStream();
            stream.AcceptWaveform(SampleRate, samples);
            _recognizer.Decode(stream);
            return stream.Result.Text.Trim();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _recognizer?.Dispose();
            _recognizer = null;
        }
    }
}
