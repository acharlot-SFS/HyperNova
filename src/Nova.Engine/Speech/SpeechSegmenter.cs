using SherpaOnnx;

namespace Nova.Engine.Speech;

public sealed record SpeechSegmentAudio(float[] Samples, TimeSpan Duration);

/// <summary>Cuts a continuous microphone stream into utterances.</summary>
public sealed class SpeechSegmenter : IDisposable
{
    private const int Window = 512;

    // A short "type" followed by a breath can end before the detector has made up its mind,
    // so each utterance reaches back far enough to include it.
    private const int PreRoll = SpeechRecognizer.SampleRate * 9 / 10;
    private const int HistorySamples = SpeechRecognizer.SampleRate * 90;

    private readonly VoiceActivityDetector _vad;
    private readonly float[] _history = new float[HistorySamples];
    private readonly float[] _window = new float[Window];
    private int _filled;
    private long _total;
    private long _lastEnd;

    public SpeechSegmenter(TimeSpan endOfSpeechSilence)
    {
        if (!ModelManager.IsInstalled(ModelPack.Vad))
            throw new FileNotFoundException("The speech detector is not downloaded yet.");

        SpeechLibraries.Ensure(TimeSpan.FromSeconds(90));

        var config = new VadModelConfig();
        config.SileroVad.Model = ModelManager.FileOf(ModelPack.Vad);
        config.SileroVad.Threshold = 0.5f;
        config.SileroVad.MinSilenceDuration = (float)endOfSpeechSilence.TotalSeconds;
        config.SileroVad.MinSpeechDuration = 0.1f;
        config.SileroVad.MaxSpeechDuration = 60f;
        config.SileroVad.WindowSize = Window;
        config.SampleRate = SpeechRecognizer.SampleRate;
        config.NumThreads = 1;
        config.Provider = "cpu";
        _vad = new VoiceActivityDetector(config, 90);
    }

    public bool IsSpeaking => _vad.IsSpeechDetected();

    /// <summary>Feeds audio and returns any utterances that have just finished.</summary>
    public IReadOnlyList<SpeechSegmentAudio> Accept(ReadOnlySpan<float> samples)
    {
        var finished = new List<SpeechSegmentAudio>();
        foreach (var sample in samples)
        {
            _history[_total % HistorySamples] = sample;
            _total++;
            _window[_filled++] = sample;
            if (_filled < Window) continue;
            _vad.AcceptWaveform(_window);
            _filled = 0;
            Drain(finished);
        }

        return finished;
    }

    /// <summary>Ends the current utterance, e.g. when listening stops mid-sentence.</summary>
    public IReadOnlyList<SpeechSegmentAudio> Flush()
    {
        var finished = new List<SpeechSegmentAudio>();
        _vad.Flush();
        Drain(finished);
        return finished;
    }

    private void Drain(List<SpeechSegmentAudio> finished)
    {
        while (!_vad.IsEmpty())
        {
            var segment = _vad.Front();
            var samples = segment.Samples;
            long start = segment.Start;
            _vad.Pop();

            // Put a little of the audio before the detected start back, so the first sound is not clipped.
            var from = Math.Max(Math.Max(0, start - PreRoll), Math.Max(_lastEnd, _total - HistorySamples));
            var lead = (int)Math.Max(0, start - from);
            var padded = new float[lead + samples.Length];
            for (var i = 0; i < lead; i++) padded[i] = _history[(from + i) % HistorySamples];
            samples.CopyTo(padded, lead);
            _lastEnd = start + samples.Length;

            finished.Add(new SpeechSegmentAudio(padded, TimeSpan.FromSeconds((double)samples.Length / SpeechRecognizer.SampleRate)));
        }
    }

    public void Dispose() => _vad.Dispose();
}
