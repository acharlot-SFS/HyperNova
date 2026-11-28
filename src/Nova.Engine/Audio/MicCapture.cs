using NAudio.Wave;
using Nova.Engine.Speech;

namespace Nova.Engine.Audio;

/// <summary>A source of 16 kHz mono audio. Tests substitute recordings.</summary>
public interface IMicrophone : IDisposable
{
    /// <summary>Samples, about every 32 ms while open.</summary>
    event Action<float[]>? Samples;

    /// <summary>Raised when the device stops on its own (unplugged, sleep, taken away).</summary>
    event Action<Exception?>? Failed;

    bool IsOpen { get; }
    void Start(string deviceName);
    void Stop();
}

/// <summary>
/// The microphone. It is only open while the button is held (or during the microphone test).
/// </summary>
public sealed class MicCapture : IMicrophone
{
    private readonly Lock _gate = new();
    private WaveIn? _device;

    /// <summary>16 kHz mono samples, about every 32 ms.</summary>
    public event Action<float[]>? Samples;

    /// <summary>Raised when the device stops on its own (unplugged, sleep, taken away).</summary>
    public event Action<Exception?>? Failed;

    public bool IsOpen
    {
        get
        {
            lock (_gate) return _device is not null;
        }
    }

    public static IReadOnlyList<string> DeviceNames()
    {
        var names = new List<string>();
        for (var i = 0; i < WaveIn.DeviceCount; i++) names.Add(WaveIn.GetCapabilities(i).ProductName);
        return names;
    }

    /// <summary>Opens the named microphone, or the Windows default when the name is empty or gone.</summary>
    public void Start(string deviceName)
    {
        lock (_gate)
        {
            if (_device is not null) return;
            if (WaveIn.DeviceCount == 0) throw new InvalidOperationException("No microphone is connected.");

            var number = -1;
            if (!string.IsNullOrEmpty(deviceName))
            {
                var names = DeviceNames();
                for (var i = 0; i < names.Count; i++)
                {
                    if (names[i] == deviceName) number = i;
                }
            }

            // NAudio posts audio back to whichever thread created the device. Created from a button
            // click, that would be the UI thread, so create it with no synchronisation context.
            var context = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            WaveIn device;
            try
            {
                device = new WaveIn
                {
                    DeviceNumber = number,
                    WaveFormat = new WaveFormat(SpeechRecognizer.SampleRate, 16, 1),
                    BufferMilliseconds = 32,
                    NumberOfBuffers = 4,
                };
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(context);
            }

            device.DataAvailable += OnData;
            device.RecordingStopped += OnStopped;
            try
            {
                device.StartRecording();
            }
            catch
            {
                device.Dispose();
                throw;
            }

            _device = device;
        }
    }

    public void Stop()
    {
        WaveIn? device;
        lock (_gate)
        {
            device = _device;
            _device = null;
        }

        if (device is null) return;
        device.DataAvailable -= OnData;
        device.RecordingStopped -= OnStopped;
        try { device.StopRecording(); }
        catch (Exception e) { Log.Error("Stopping the microphone", e); }

        device.Dispose();
    }

    private void OnData(object? sender, WaveInEventArgs e)
    {
        var count = e.BytesRecorded / 2;
        var samples = new float[count];
        var buffer = e.Buffer.AsSpan();
        for (var i = 0; i < count; i++)
            samples[i] = BitConverter.ToInt16(buffer.Slice(i * 2, 2)) / 32768f;
        Samples?.Invoke(samples);
    }

    private void OnStopped(object? sender, StoppedEventArgs e)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(sender, _device)) return;
            _device = null;
        }

        Failed?.Invoke(e.Exception);
    }

    public void Dispose() => Stop();
}
