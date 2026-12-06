using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Win32;
using Nova.Core.Commands;
using Nova.Core.Data;
using Nova.Core.Input;
using Nova.Core.Intents;
using Nova.Core.Session;
using Nova.Core.Text;
using Nova.Engine.Audio;
using Nova.Engine.Reasoning;
using Nova.Engine.Speech;
using Nova.Engine.Windows;

namespace Nova.Engine;

/// <summary>
/// <c>Listening</c> is for words that will be typed, <c>Command</c> for words that will be obeyed.
/// </summary>
public enum NoticeKind { Listening, Command, Working, Success, Question, Warning, Error }

/// <param name="Duration">How long to show it; null to leave it until something replaces it.</param>
public sealed record Notice(NoticeKind Kind, string Text, TimeSpan? Duration = null)
{
    /// <summary>The mode at the time, which gives "working" its colour.</summary>
    public bool InCommandMode { get; init; }

    /// <summary>The button is down but the microphone is not delivering sound yet.</summary>
    public bool NotReady { get; init; }

    /// <summary>Listening without the button held, until it is tapped again or the X is clicked.</summary>
    public bool HandsFree { get; init; }

    /// <summary>A language model is switched on, or is being asked: the marker carries a dot.</summary>
    public bool Model { get; init; }

    /// <summary>The dot's colour, which says which model it is.</summary>
    public string? ModelColour { get; init; }
}

/// <summary>
/// Ties the microphone, the speech models, the session and the computer together.
/// Audio is held in memory only while it is being turned into text, then dropped.
/// </summary>
public sealed class NovaEngine : IDisposable
{
    private static readonly TimeSpan LongestHold = TimeSpan.FromMinutes(6);
    private static readonly TimeSpan LongestWake = TimeSpan.FromSeconds(1);
    private const float Asleep = 2.5f / 32768; // two steps of a 16-bit recording, and a little over

    // A press shorter than this is a tap, and a second press this soon after it goes hands-free.
    private const long TapAtMost = 300, SecondTapWithin = 400;

    /// <summary>Hands-free listening switches itself off after this long with nothing said.</summary>
    public TimeSpan HandsFreeQuiet { get; set; } = TimeSpan.FromMinutes(2);

    private readonly Timer _tap;

    // How long nothing must have been said before the speech model is loaded afresh to free memory.
    private static readonly TimeSpan Lull = TimeSpan.FromSeconds(30);

    // How long to wait for the language model.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(8);

    /// <summary>Where one press of the button has got to. Only the speech thread moves it on.</summary>
    private enum Phase
    {
        /// <summary>Nothing has been understood yet.</summary>
        Start,

        /// <summary>The whole recording will be typed when the button is let go.</summary>
        Typing,

        /// <summary>Each thing said is carried out as soon as there is a pause.</summary>
        Commands,

        /// <summary>"Type" was said part-way through: what follows is typed at the end.</summary>
        TypingTheRest,
    }

    private sealed class Hold(SpeechSegmenter segmenter, DateTimeOffset at) : IDisposable
    {
        // Used by the microphone thread, under the audio lock.
        public SpeechSegmenter Segmenter => segmenter;
        public DateTimeOffset At => at;
        public List<float> Audio { get; } = [];
        public float Peak { get; set; }

        // Set once sound is really arriving; until then, what is said is lost.
        public bool Hearing { get; set; }
        public int Silent { get; set; } // samples of pure silence delivered while waking

        // A press let go at once may be the first of two. These times are in the clock of the events.
        public long PressedAt { get; init; }
        public long? TappedAt { get; set; }
        public bool HandsFree { get; set; }
        public int Quiet { get; set; } // samples since anything was last said, hands-free
        public bool Speaking { get; set; }
        public bool Ending { get; set; }

        // Used by the speech thread.
        public Phase Phase { get; set; }
        public int Commands { get; set; }
        public bool SwitchedOn { get; set; } // this press is the one that turned Nova Mode on
        public List<float> Rest { get; } = [];

        public void Dispose() => segmenter.Dispose();
    }

    /// <param name="Last">The button was let go, and <paramref name="Samples"/> is everything said.</param>
    private sealed record Job(Hold Hold, float[] Samples, bool Last, DateTimeOffset StartedAt);

    private readonly DataStore _data;
    private readonly IActionExecutor _executor;

    /// <summary>
    /// While set, commands go to this and not to the computer, and nothing is saved to the history.
    /// Used for practising Nova Mode in first-run setup.
    /// </summary>
    public IActionExecutor? Practice { get; set; }

    /// <summary>
    /// False while someone is still being shown round: saying the command word then switches nothing
    /// on, and neither does the tray or the window. First-run setup holds Nova Mode back until it
    /// teaches it.
    /// </summary>
    public bool CommandModeAllowed { get; set; } = true;

    private IActionExecutor Exec => Practice ?? _executor;

    /// <summary>
    /// Starts practising Nova Mode: commands now go to a stand-in that can only press the named
    /// buttons and scroll, and Nova is in typing mode to begin with. Returns the stand-in, so the
    /// practice area can follow what is said.
    /// </summary>
    public PracticeExecutor StartPractice(IReadOnlyList<string> buttons)
    {
        SetCommandMode(false);
        var practice = new PracticeExecutor(_executor, buttons);
        Practice = practice;
        return practice;
    }

    /// <summary>Back to the real computer, in typing mode.</summary>
    public void EndPractice()
    {
        if (Practice is null) return;
        Practice = null;
        SetCommandMode(false);
    }
    private readonly ICommandInterpreter? _interpreter;
    private readonly DelegateModels? _delegates;
    private readonly VoiceSession _session;
    private readonly IMicrophone _mic;
    private readonly BlockingCollection<Job> _jobs = [];
    private readonly Thread _worker;
    private readonly Timer _lull;
    private readonly Lock _audio = new();

    private SpeechRecognizer? _recognizer;
    private (string Model, string Mic) _loaded;
    private List<float>? _recording;
    private volatile Hold? _hold;

    // The pause detector for the next press, made ahead so pressing the button is not delayed.
    private (bool Thinking, SpeechSegmenter Segmenter)? _spare;
    private int _waiting;
    private volatile bool _noticeStays;

    // Words on the marker, and since when: talking again puts the listening lines back.
    private volatile bool _words;
    private long _wordsSince;
    private const long ReadingTime = 1200;
    private bool _disposed;
    private volatile bool _loadAgain;

    public event Action<Notice>? Notified;
    public event Action? StateChanged;
    public event Action<float>? Level;
    public event Action? HelpRequested;

    public NovaEngine(DataStore data, IActionExecutor executor, IMicrophone? microphone = null,
        ICommandInterpreter? interpreter = null, DelegateModels? delegates = null)
    {
        _delegates = delegates;
        _data = data;
        _executor = executor;
        _interpreter = interpreter;
        _mic = microphone ?? new MicCapture();
        _session = new VoiceSession(() => _data.Settings.ToSessionOptions(_interpreter?.Available == true,
            [.. _data.Personal.Commands], id => _delegates?.Has(id) == true));
        _mic.Samples += OnSamples;
        _mic.Failed += OnMicFailed;
        _data.SettingsChanged += OnSettingsChanged;
        SystemEvents.PowerModeChanged += OnPowerChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        _lull = new Timer(_ => FreeMemory());
        _tap = new Timer(_ => TapAlone());
        _worker = new Thread(Process) { IsBackground = true, Name = "Nova speech" };
        _worker.Start();
    }

    public bool Ready => _recognizer is not null;
    public bool Loading { get; private set; }
    public bool Talking => _hold is not null;

    /// <summary>True while listening with no button held.</summary>
    public bool HandsFree => _hold is { HandsFree: true };

    /// <summary>True while what is said is obeyed rather than typed.</summary>
    public bool CommandMode => _session.CommandMode;

    /// <summary>
    /// What should stay on screen when there is no newer message: the button is held, or speech
    /// is still being handled. Null when there is nothing going on.
    /// </summary>
    public Notice? Resting
    {
        get
        {
            // No words: the marker's colour and shape say enough while nothing needs reading.
            if (_hold is { } hold)
                return new Notice(Hearing, "")
                {
                    NotReady = !hold.Hearing, HandsFree = hold.HandsFree, InCommandMode = CommandMode, Model = ModelOn,
                    ModelColour = Dot(ModelOn),
                };

            return Volatile.Read(ref _waiting) > 0
                ? new Notice(NoticeKind.Working, _asking ?? "")
                {
                    InCommandMode = CommandMode, Model = _asking is not null || ModelOn,
                    ModelColour = Dot(_asking is not null || ModelOn),
                }
                : null;
        }
    }

    // What becomes of what is being said right now.
    private NoticeKind Hearing => CommandMode && !_session.AwaitingText ? NoticeKind.Command : NoticeKind.Listening;

    // What the marker says while a language model is working something out.
    private volatile string? _asking;

    // Which model is being asked, while one is.
    private volatile string? _askingModel;

    // The colour of whichever model the dot stands for: the one being asked, else the one switched
    // on by keyword, else the everyday one.
    private string? Dot(bool shown)
    {
        if (!shown) return null;
        var id = (_asking is not null ? _askingModel : null) ?? _session.ActiveModel ?? _interpreter?.Id;
        return id is null ? null : _data.Settings.ModelColour(id);
    }

    // Everyday phrasing is on, or a keyword has been said and its request is awaited.
    private bool ModelOn => CommandMode && !_session.AwaitingText &&
        (_session.ActiveModel is not null || _data.Settings.EverydayLanguage && _interpreter is { Available: true });

    /// <summary>A standing problem to show, such as a missing microphone; null when all is well.</summary>
    public string? Problem { get; private set; }

    public static bool ModelsInstalled(Settings settings) =>
        ModelManager.IsInstalled(ModelPack.Vad) && ModelManager.IsInstalled(ModelPack.ChosenRecognizer(settings.SpeechModel));

    /// <summary>Loads the speech models. Takes a few seconds.</summary>
    public async Task<bool> LoadAsync()
    {
        if (Loading)
        {
            // Settings changed while loading: go round once more when this load finishes.
            _loadAgain = true;
            return false;
        }

        Loading = true;
        StateChanged?.Invoke();
        try
        {
            do
            {
                _loadAgain = false;
                await Task.Run(Load);
            } while (_loadAgain && !_disposed);

            Problem = null;
            return true;
        }
        catch (Exception e)
        {
            Log.Error("Loading the speech models", e);
            Problem = e is FileNotFoundException ? "Speech models are not downloaded yet" : "The speech models could not be loaded";
            return false;
        }
        finally
        {
            Loading = false;
            StateChanged?.Invoke();
        }
    }

    private void Load()
    {
        var settings = _data.Settings;
        var model = ModelPack.ChosenRecognizer(settings.SpeechModel);
        if (_recognizer is not null && _loaded.Model == model.Id) return;
        var recognizer = new SpeechRecognizer(model);

        lock (_audio)
        {
            _recognizer?.Dispose();
            _recognizer = recognizer;
            _loaded = (model.Id, settings.Microphone);
        }

        PrepareSegmenter();
    }

    private void PrepareSegmenter()
    {
        var thinking = _data.Settings.ThinkingPauses;
        lock (_audio)
        {
            if (_disposed || _spare?.Thinking == thinking) return;
        }

        var made = new SpeechSegmenter(Pause(thinking));
        lock (_audio)
        {
            if (_disposed || _spare?.Thinking == thinking)
            {
                made.Dispose();
                return;
            }

            _spare?.Segmenter.Dispose();
            _spare = (thinking, made);
        }
    }

    private SpeechSegmenter TakeSegmenter()
    {
        var thinking = _data.Settings.ThinkingPauses;
        lock (_audio)
        {
            if (_spare is { } spare && spare.Thinking == thinking)
            {
                _spare = null;
                return spare.Segmenter;
            }
        }

        return new SpeechSegmenter(Pause(thinking));
    }

    // With thinking pauses on, a longer silence is needed before a sentence is over.
    private static TimeSpan Pause(bool thinkingPauses) => TimeSpan.FromSeconds(thinkingPauses ? 1.5 : 0.65);

    private void OnSettingsChanged()
    {
        var settings = _data.Settings;
        if (!settings.EverydayLanguage) _ = Task.Run(() => _interpreter?.Unload());
        if (!Ready) return;

        if (settings.Microphone != _loaded.Mic && _mic.IsOpen)
        {
            _mic.Stop();
            TryOpenMic();
        }

        _loaded.Mic = settings.Microphone;
        if (ModelsInstalled(settings) && ModelPack.ChosenRecognizer(settings.SpeechModel).Id != _loaded.Model) _ = LoadAsync();
        StateChanged?.Invoke();
    }

    /// <summary>
    /// While set, the button only reports to this and does not start Nova. Used to let someone check
    /// the button they have chosen.
    /// </summary>
    public Action<HotkeyEvent>? HotkeyObserver { get; set; }

    public void HandleHotkey(HotkeyEvent e) => HandleHotkey(e, Environment.TickCount64);

    /// <param name="at">
    /// When the key moved. Opening a sleeping microphone holds up the events behind it, so taps are
    /// timed by when they happened rather than when they are handled.
    /// </param>
    public void HandleHotkey(HotkeyEvent e, long at)
    {
        // Someone is only trying the button, as in first-run setup: show them it was seen, and do nothing.
        if (HotkeyObserver is { } observer)
        {
            observer(e);
            return;
        }

        switch (e)
        {
            case HotkeyEvent.Started: StartTalking(at); break;
            case HotkeyEvent.Stopped: StopTalking(at); break;
            // Hands-free, other keys are the user getting on with things.
            case HotkeyEvent.Cancelled when !HandsFree: CancelTalking(); break;
        }
    }

    /// <summary>
    /// Switches mode from the window or the tray. Nothing is shown or sounded: the marker belongs
    /// to the button, and appears the next time it is held.
    /// </summary>
    public void SetCommandMode(bool on)
    {
        if (on == CommandMode || on && !CommandModeAllowed) return;
        _session.SetCommandMode(on);
        if (on) PrepareInterpreter();
        StateChanged?.Invoke();
    }

    private void AnnounceMode()
    {
        // The model takes a few seconds to load, so start before the first request needs it.
        if (CommandMode) PrepareInterpreter();
        Cue(CommandMode ? Chime.On : Chime.Off);
        Notify(CommandMode ? NoticeKind.Command : NoticeKind.Listening, "", 1.2);
        StateChanged?.Invoke();
    }

    private void PrepareInterpreter()
    {
        if (_data.Settings.EverydayLanguage && _interpreter is { Available: true }) _ = _interpreter.PrepareAsync();
    }

    public void StartTalking() => StartTalking(Environment.TickCount64);

    private void StartTalking(long at)
    {
        Hold? current;
        var again = false;
        lock (_audio)
        {
            current = _hold;
            if (current is { TappedAt: { } tapped } && at - tapped <= SecondTapWithin)
            {
                // The second of two taps: carry on listening with nothing held.
                _tap.Change(Timeout.Infinite, Timeout.Infinite);
                current.TappedAt = null;
                current.HandsFree = again = true;
            }
        }

        if (again)
        {
            Cue(Chime.On);
            Notify(Hearing, "", null);
            StateChanged?.Invoke();
            return;
        }

        if (current is { HandsFree: true })
        {
            StopHandsFree(); // one more tap ends it
            return;
        }

        // A tap that was not followed in time, and has not been tidied away yet.
        if (current is { TappedAt: not null }) TapAlone();
        if (Talking) return;
        if (!Ready)
        {
            Notify(NoticeKind.Warning, Loading ? "Getting ready…" : "Download the speech models first", 3);
            return;
        }

        // A model switched on by keyword lasts only as long as the press it was said in.
        if (Volatile.Read(ref _waiting) == 0) _session.ReleaseModel();
        var hold = new Hold(TakeSegmenter(), DateTimeOffset.UtcNow) { PressedAt = at };
        lock (_audio) _hold = hold;

        // Said before the microphone is opened, which can itself take a moment.
        _noticeStays = true;
        Notified?.Invoke(new Notice(Hearing, "") { NotReady = true, InCommandMode = CommandMode, Model = ModelOn, ModelColour = Dot(ModelOn) });

        if (!TryOpenMic())
        {
            _hold = null;
            hold.Dispose();
            return;
        }

        Log.Info($"Microphone open {Environment.TickCount64 - at} ms after the key went down");

        // Loading while the command is still being said saves waiting for it afterwards.
        if (CommandMode) PrepareInterpreter();
        StateChanged?.Invoke();
    }

    public void StopTalking() => StopTalking(Environment.TickCount64);

    private void StopTalking(long at)
    {
        lock (_audio)
        {
            // Hands-free, letting go means nothing: it ends with another press or the X.
            if (_hold is not { HandsFree: false, TappedAt: null } hold) return;
            if (at - hold.PressedAt < TapAtMost)
            {
                // Keep listening a moment in case a second tap follows.
                hold.TappedAt = at;
                _tap.Change(SecondTapWithin + 50, Timeout.Infinite);
                return;
            }
        }

        Finished(tapped: false);
    }

    // No second tap came.
    private void TapAlone()
    {
        lock (_audio)
        {
            if (_hold is not { TappedAt: not null }) return;
        }

        Finished(tapped: true);
    }

    /// <summary>Ends hands-free listening. What was being said is still typed or obeyed.</summary>
    public void StopHandsFree()
    {
        if (HandsFree) Finished(tapped: false);
    }

    // Listening is over, however it was started.
    private void Finished(bool tapped)
    {
        Hold? hold;
        float[] samples;
        List<SpeechSegmentAudio> rest;
        lock (_audio)
        {
            hold = _hold;
            if (hold is null) return;
            // Whatever was being said when the button came up is the last thing said.
            rest = [.. hold.Segmenter.Flush()];
            samples = [.. hold.Audio];
            hold.Dispose();
            _hold = null;
        }

        _mic.Stop();
        _ = Task.Run(PrepareSegmenter);

        if (hold.HandsFree)
        {
            // Everything before this was handled at its pause.
            Cue(Chime.Off);
            foreach (var segment in rest) Queue(hold, segment, TimeSpan.Zero);
            Notify(rest.Count > 0 || Volatile.Read(ref _waiting) > 0 ? NoticeKind.Working : NoticeKind.Success, "",
                rest.Count > 0 || Volatile.Read(ref _waiting) > 0 ? null : 0.01);
            Add(new Job(hold, [], Last: true, hold.At));
            StateChanged?.Invoke();
            return;
        }

        var duration = Duration(samples.Length);
        string? complaint = tapped || duration < TimeSpan.FromMilliseconds(250) ? "Hold the key while you talk"
            : hold.Peak < 0.002f ? "Heard nothing. Is your mic muted?"
            : null;
        if (complaint is not null)
        {
            Notify(NoticeKind.Warning, complaint, 3);
        }
        else
        {
            foreach (var segment in rest) Queue(hold, segment, TimeSpan.Zero);
            // Nothing else may replace "listening", so say that it is being worked on.
            if (_noticeStays) Notify(NoticeKind.Working, "", null);
            Add(new Job(hold, samples, Last: true, hold.At));
        }

        StateChanged?.Invoke();
    }

    /// <summary>Another key was pressed, so this was a shortcut and not speech.</summary>
    public void CancelTalking()
    {
        lock (_audio)
        {
            if (_hold is null) return;
            // Commands already finished still run; nothing more is typed.
            _hold.Dispose();
            _hold = null;
        }

        _mic.Stop();
        _ = Task.Run(PrepareSegmenter);
        Notify(NoticeKind.Success, "", 0.01);
        StateChanged?.Invoke();
    }

    private static TimeSpan Duration(int samples) => TimeSpan.FromSeconds((double)samples / SpeechRecognizer.SampleRate);

    private void Queue(Hold hold, SpeechSegmentAudio segment, TimeSpan silenceAfter) =>
        Add(new Job(hold, segment.Samples, Last: false, DateTimeOffset.UtcNow - segment.Duration - silenceAfter));

    private void Add(Job job)
    {
        Interlocked.Increment(ref _waiting);
        _jobs.Add(job);
    }

    /// <summary>Records for a fixed time, for the microphone test.</summary>
    /// <summary>
    /// What the speech model hears in a recording, for checking a microphone. Nothing is typed or
    /// kept. Null if the model is not loaded yet.
    /// </summary>
    public Task<string?> HearAsync(float[] samples)
    {
        SpeechRecognizer? recognizer;
        lock (_audio) recognizer = _recognizer;
        return recognizer is null ? Task.FromResult<string?>(null) : Task.Run<string?>(() => recognizer.Transcribe(samples));
    }

    public async Task<float[]> RecordAsync(TimeSpan duration, CancellationToken ct = default)
    {
        var buffer = new List<float>();
        lock (_audio) _recording = buffer;
        try
        {
            if (!TryOpenMic()) return [];
            try
            {
                await Task.Delay(duration, ct);
            }
            catch (OperationCanceledException)
            {
                // Stopped early: what was heard so far is what comes back.
            }
        }
        finally
        {
            lock (_audio) _recording = null;
            if (!Talking) _mic.Stop();
        }

        lock (_audio) return [.. buffer];
    }

    private bool TryOpenMic()
    {
        try
        {
            _mic.Start(_data.Settings.Microphone);
            if (Problem?.Contains("mic", StringComparison.OrdinalIgnoreCase) == true) Problem = null;
            return true;
        }
        catch (Exception e)
        {
            Log.Error("Opening the microphone", e);
            Notify(NoticeKind.Error, "Can't open the microphone", 4);
            Problem = "No microphone. Check it is plugged in and allowed in Windows privacy settings";
            StateChanged?.Invoke();
            return false;
        }
    }

    private void OnSamples(float[] samples)
    {
        var peak = 0f;
        foreach (var s in samples) peak = Math.Max(peak, Math.Abs(s));
        Level?.Invoke(peak);

        var woke = false;
        var enough = false;
        var talkingAgain = false;
        string? timing = null;
        lock (_audio)
        {
            _recording?.AddRange(samples);
            if (_hold is not { } hold) return;
            if (!hold.HandsFree && Duration(hold.Audio.Count) >= LongestHold) return;

            if (!hold.Hearing)
            {
                // A microphone that is still waking sends zeros, or as good as. An awake one in a quiet
                // room is several times louder than that; one that gates the room out altogether is
                // taken to be awake after a second.
                hold.Silent += samples.Length;
                if (peak > Asleep || Duration(hold.Silent) >= LongestWake)
                {
                    woke = hold.Hearing = true;
                    timing = $"Sound came {Environment.TickCount64 - hold.PressedAt} ms after the key went down"
                        + (peak > Asleep ? "" : " (nothing but silence, so the wait was cut off)");
                }
            }

            // Hands-free can run a long while, and everything is handled at its pause, so none is kept.
            if (!hold.HandsFree) hold.Audio.AddRange(samples);
            hold.Peak = Math.Max(hold.Peak, peak);
            var silence = Pause(_data.Settings.ThinkingPauses);
            // Queued under the lock, so things are carried out in the order they were said.
            var said = hold.Segmenter.Accept(samples);
            foreach (var segment in said) Queue(hold, segment, silence);

            // A message gives way as soon as speech starts. One that arrives while the speaker is
            // already going on is left up long enough to be read first.
            var speaking = hold.Segmenter.IsSpeaking;
            talkingAgain = _words && speaking && (!hold.Speaking || Environment.TickCount64 - _wordsSince > ReadingTime);
            if (talkingAgain) _words = false;
            hold.Speaking = speaking;

            if (hold.HandsFree)
            {
                hold.Quiet = said.Count > 0 || hold.Segmenter.IsSpeaking ? 0 : hold.Quiet + samples.Length;
                if (!hold.Ending && Duration(hold.Quiet) >= HandsFreeQuiet) hold.Ending = enough = true;
            }
        }

        if (timing is not null) Log.Info(timing);
        if (woke || talkingAgain) Notify(Hearing, "", null);
        // Not on this thread: stopping the microphone from its own callback can hang.
        if (enough)
        {
            _ = Task.Run(() =>
            {
                StopHandsFree();
                Notify(NoticeKind.Warning, "Hands-free off: nothing heard for a while", 4);
            });
        }
    }

    private void Process()
    {
        foreach (var job in _jobs.GetConsumingEnumerable())
        {
            try
            {
                if (job.Last)
                {
                    Finish(job);
                    _session.ReleaseModel(); // the button is up, or hands-free is over
                }
                else Said(job);
            }
            catch (Exception e)
            {
                Log.Error("Handling speech", e);
                Notify(NoticeKind.Error, "Something went wrong. See the log.", 4);
            }
            finally
            {
                Interlocked.Decrement(ref _waiting);
                AwaitLull();
            }
        }
    }

    // Starts the wait for a quiet spell over again.
    private void AwaitLull()
    {
        if (!_disposed) _lull.Change(Lull, Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// Gives back the memory long dictation leaves behind, if nothing is going on. A press made
    /// while this runs records as usual; its words appear once the model is back.
    /// </summary>
    public void FreeMemory()
    {
        if (_disposed) return;
        if (Talking || Volatile.Read(ref _waiting) > 0)
        {
            AwaitLull();
            return;
        }

        try
        {
            if (_recognizer is { HoldingExtraMemory: true } recognizer) recognizer.Refresh();
        }
        catch (Exception e)
        {
            Log.Error("Reloading the speech model", e);
        }
    }

    // Something was said and then there was a pause (or the button was let go).
    private void Said(Job job)
    {
        var hold = job.Hold;
        if (hold.Phase == Phase.Start && CommandMode) hold.Phase = Phase.Commands;

        // Hands-free, there is no letting go to wait for: words are typed at each pause.
        if (hold.HandsFree && hold.Phase is Phase.Start or Phase.Typing)
        {
            var spoken = Transcribe(job.Samples);
            if (spoken.Length == 0 || VoiceSession.IsOnlyNoise(spoken)) return;
            if (_session.IsCommandWord(spoken)) SwitchToCommands(hold);
            else Dictate(spoken, Duration(job.Samples.Length));
            return;
        }

        switch (hold.Phase)
        {
            case Phase.Start:
                // The word that switches to commands, said on its own before anything else.
                var first = Transcribe(job.Samples);
                if (VoiceSession.IsOnlyNoise(first)) return;
                if (_session.IsCommandWord(first)) SwitchToCommands(hold);
                else hold.Phase = Phase.Typing;
                return;

            case Phase.Commands:
                Notify(NoticeKind.Working, "", null);
                var said = Transcribe(job.Samples);
                // Right after switching on, an "um" or the word said again is not a command that failed.
                var echo = hold is { SwitchedOn: true, Commands: 0 } &&
                           (VoiceSession.IsOnlyNoise(said) || _session.IsCommandWord(said));
                if (said.Length > 0 && !echo) Obey(hold, said, job);
                // A breath, or a command with nothing to say about it: working is over all the same.
                if (_noticeStays) Notify(NoticeKind.Success, "", 0.01);
                return;

            case Phase.TypingTheRest:
                hold.Rest.AddRange(job.Samples);
                hold.Rest.AddRange(new float[SpeechRecognizer.SampleRate / 4]);
                return;
        }
    }

    private void SwitchToCommands(Hold hold)
    {
        if (!CommandModeAllowed)
        {
            // Said too early: that word is not typed, nothing is switched on, and what follows is typed as usual.
            hold.Phase = hold.HandsFree ? Phase.Typing : Phase.TypingTheRest;
            Cue(Chime.Heard);
            Notify(NoticeKind.Warning, "Please continue with the setup.", 3);
            return;
        }

        hold.Phase = Phase.Commands;
        hold.SwitchedOn = true;
        _session.SetCommandMode(true);
        AnnounceMode();
    }

    private void Obey(Hold hold, string heard, Job job)
    {
        hold.Commands++;
        heard = Vocabulary.Apply(heard, _data.Personal.NovaDictionary.ToList());
        Handle(_session.Command(heard, job.StartedAt, InFront), heard, Duration(job.Samples.Length));
        // Back to typing: hands-free carries straight on, a held button types the rest at the end.
        if (!CommandMode) hold.Phase = hold.HandsFree ? Phase.Typing : Phase.TypingTheRest;
    }

    // The button was let go.
    private void Finish(Job job)
    {
        var hold = job.Hold;
        if (hold.HandsFree)
        {
            if (_noticeStays) Notify(NoticeKind.Success, "", 0.01);
            return;
        }

        // A mode switched from the tray while nothing had been understood yet.
        if (hold.Phase == Phase.Start && CommandMode) hold.Phase = Phase.Commands;

        switch (hold.Phase)
        {
            case Phase.Start:
            case Phase.Typing:
                var heard = Transcribe(job.Samples);
                if (heard.Length == 0)
                {
                    Notify(NoticeKind.Warning, "Didn't catch that", 2.5);
                    return;
                }

                // Said too quietly or quickly to have been picked out on its own.
                if (hold.Phase == Phase.Start && _session.IsCommandWord(heard))
                {
                    SwitchToCommands(hold);
                    return;
                }

                Dictate(heard, Duration(job.Samples.Length));
                return;

            case Phase.TypingTheRest:
                var rest = hold.Rest.Count > 0 ? Transcribe([.. hold.Rest]) : "";
                if (rest.Length > 0) Dictate(rest, Duration(hold.Rest.Count));
                else if (_noticeStays) Notify(NoticeKind.Success, "", 0.01);
                return;

            case Phase.Commands:
                // Switching on and letting go is a whole thing to have done, not a command that was missed.
                // As when switching back to typing, the marker for the new mode stays a moment after the button.
                if (hold is { Commands: 0, SwitchedOn: true }) Notify(NoticeKind.Command, "", 1.2);
                else if (hold.Commands == 0) Notify(NoticeKind.Warning, "Didn't catch a command", 2.5);
                else if (_noticeStays) Notify(NoticeKind.Success, "", 0.01);
                return;
        }
    }

    private string Transcribe(float[] samples) => _recognizer?.Transcribe(samples) ?? "";

    private void Handle(Outcome outcome, string heard, TimeSpan duration)
    {
        // Practising: the model is never asked, and nothing but the practice area's own buttons is pressed.
        if (Practice is { } practice && outcome.Kind is OutcomeKind.NeedsInterpretation or OutcomeKind.Delegate or
                OutcomeKind.OnScreen or OutcomeKind.ModelOn or OutcomeKind.AwaitingScreen &&
            !(outcome.Actions is [ClickByName named] && practice.CanSee(named.Name)))
        {
            Cue(Chime.Heard);
            Notify(NoticeKind.Warning, $"Heard “{Trim(heard.TrimEnd('.', '!', '?'))}”. That works after setup.", 3.5);
            return;
        }

        switch (outcome.Kind)
        {
            case OutcomeKind.BackToTyping:
                AnnounceMode();
                if (outcome.Actions.Count > 0) Run(outcome.Actions, heard, duration, confirmed: false);
                return;
            case OutcomeKind.Unclear:
                Cue(Chime.Heard);
                Notify(NoticeKind.Warning, outcome.Message, 3.5);
                return;
            case OutcomeKind.AwaitingText:
                Cue(Chime.Heard);
                Notify(NoticeKind.Listening, "", Talking ? null : 4);
                return;
            case OutcomeKind.AskToConfirm:
                Cue(Chime.Heard);
                Notify(NoticeKind.Question, outcome.Message, 12);
                return;
            case OutcomeKind.Cancelled:
                Notify(NoticeKind.Success, "Cancelled", 1.5);
                return;
            case OutcomeKind.NotUnderstood:
                NotUnderstood(outcome.Message);
                return;
            case OutcomeKind.NeedsInterpretation:
                Interpret(outcome, heard, duration);
                return;
            case OutcomeKind.ModelOn:
                // Starting it now saves waiting once a request has been said.
                _delegates?.Prepare(outcome.Model!);
                Cue(Chime.Heard);
                Notify(Hearing, "", Talking ? null : 4);
                return;
            case OutcomeKind.OnScreen:
                PressOnScreen(outcome, heard, duration);
                return;
            case OutcomeKind.AwaitingScreen:
                Cue(Chime.Heard);
                Notify(Hearing, "", Talking ? null : 4);
                return;
            case OutcomeKind.ModelOff:
                // The marker losing its dot says it was heard.
                Cue(Chime.Heard);
                Notify(Hearing, "", Talking ? null : 1.2);
                return;
            case OutcomeKind.Delegate:
                Delegate(outcome, heard, duration);
                return;
            case OutcomeKind.Run:
                Run(outcome.Actions, heard, duration, confirmed: outcome.Message == "Confirmed", retryPhrase: outcome.Phrase);
                return;
        }
    }

    private Front InFront()
    {
        var app = Exec.Foreground();
        return new Front(app.Window, app.DisplayName, app.Kind == AppKind.Browser);
    }

    /// <summary>
    /// The user pressed a key or clicked, so "it" may no longer be what was last acted on. Called
    /// from the keyboard hook, so it must return at once.
    /// </summary>
    public void UserActed() => _session.Recent.Forget();

    /// <summary>The click just reported was on Nova's own talk button, and changes nothing.</summary>
    public void ClickedNova() => _session.Recent.KeepAfterAll();

    private void NotUnderstood(string phrase) =>
        Notify(NoticeKind.Warning, $"Didn't understand “{Trim(phrase.TrimEnd('.', '!', '?'))}”", 3.5);

    // Everyday wording. A button said by its own name is pressed at once; otherwise the model is
    // asked for a command. The screen is only searched for "on the screen, …".
    // Nothing is remembered: a guess that was right once is not assumed to be right again.
    private void Interpret(Outcome outcome, string heard, TimeSpan duration)
    {
        var phrase = outcome.Phrase!;

        // With press-by-name on, a button of exactly that name beats the model's opinion.
        if (outcome.Actions is [ClickByName click] && Exec.CanSee(click.Name))
        {
            Run(outcome.Actions, heard, duration, confirmed: false);
            return;
        }

        // A model switched on by its keyword stands in for the everyday one.
        if (outcome.Model is not null) Delegate(outcome, heard, duration);
        else if (_interpreter is { } model) Understand(model, phrase, heard, duration, asking: null);
        else NotUnderstood(phrase);
    }

    // A keyword was said: only the model it belongs to is asked.
    private void Delegate(Outcome outcome, string heard, TimeSpan duration)
    {
        var (id, phrase) = (outcome.Model!, outcome.Phrase!);
        if (_delegates?.For(id) is not { } model)
        {
            NotUnderstood(phrase);
            return;
        }

        var name = Called(id, _delegates.Name(id));
        // Should the model name something to click, it is also the one to find it.
        using (_delegates.Choosing(model))
            Understand(model, phrase, heard, duration,
                _delegates.Loaded(id) ? $"Asking {name}" : $"Starting {name}…");
    }

    private void Understand(ICommandInterpreter model, string phrase, string heard, TimeSpan duration, string? asking)
    {
        var saying = asking ?? $"Asking {Called(model.Id, model.Name)}";
        var reply = Ask(model, phrase, saying);
        if (!model.Available)
        {
            Notify(NoticeKind.Error, $"{Called(model.Id, model.Name)} could not be started", 3.5);
            return;
        }

        if (IntentCode.TryParse(reply, phrase, out var actions)) Guess(actions, reply!, heard, duration);
        else NotUnderstood(phrase);
    }

    // "On the screen, …": only what can be seen is considered. With no model to ask, the words
    // are matched against the labels.
    private void PressOnScreen(Outcome outcome, string heard, TimeSpan duration)
    {
        var target = outcome.Phrase!;
        // "On the screen, don't press anything" must press nothing.
        if (IntentCode.Refuses(heard))
        {
            NotUnderstood(target);
            return;
        }

        var model = outcome.Model is { } id ? _delegates?.For(id)
            : _data.Settings.EverydayLanguage && _interpreter is { Available: true } ? _interpreter
            : null;
        if (model is null)
        {
            Run([new ClickByName(target)], heard, duration, confirmed: false);
            return;
        }

        using var choosing = outcome.Model is null ? null : _delegates!.Choosing(model);
        _askingModel = model.Id;
        if (Look(target, $"Asking {Called(model.Id, model.Name)}") is { } label)
            Run([new ClickByName(label, ByMeaning: true)], heard, duration, confirmed: false);
        else Notify(NoticeKind.Warning, $"Nothing on screen fits “{Trim(target)}”", 3.5);
    }

    // Looking through a screen takes the model a moment, so the marker keeps saying who is busy.
    private string? Look(string target, string saying)
    {
        _asking = saying;
        try
        {
            Notify(NoticeKind.Working, saying, null);
            return Exec.OnScreen(target);
        }
        finally
        {
            _asking = null;
        }
    }

    // A model that has a keyword goes by it; otherwise by its own name.
    private string Called(string id, string name) =>
        _data.Settings.ModelKeywords.TryGetValue(id, out var keyword) && keyword.Length > 0 ? keyword : name;

    // Asks, with the marker saying which model for as long as it takes.
    private string? Ask(ICommandInterpreter model, string phrase, string saying)
    {
        _askingModel = model.Id;
        _asking = saying;
        try
        {
            Notify(NoticeKind.Working, saying, null);
            return model.Interpret(phrase, Patience);
        }
        finally
        {
            _asking = null;
        }
    }

    private bool AskModel(string phrase, out string code, out List<VoiceAction> actions)
    {
        var model = _session.ActiveModel is { } on ? _delegates?.For(on) : _interpreter;
        var reply = model is null ? null : Ask(model, phrase, $"Asking {Called(model.Id, model.Name)}");
        code = reply ?? "";
        return IntentCode.TryParse(reply, phrase, out actions);
    }

    // A guess that sends, deletes, closes or quits is always asked about first.
    private void Guess(List<VoiceAction> actions, string code, string heard, TimeSpan duration)
    {
        var question = IntentRisk.Question(actions)
                       ?? actions.Select(a => a.ConfirmationPrompt).FirstOrDefault(p => p is not null);
        if (question is not null)
        {
            _session.AskToConfirm(actions);
            Cue(Chime.Heard);
            Notify(NoticeKind.Question, question + " Say “yes” or “no”.", 12);
            return;
        }

        if (Run(actions, heard, duration, confirmed: false))
            Notify(NoticeKind.Success, "Understood: " + code.Replace(" ; ", ", then ").Replace('_', ' '), 2.5);
    }

    /// <param name="retryPhrase">Wording to hand to the model if an exact reading finds nothing.</param>
    /// <returns>True if every step was carried out.</returns>
    private bool Run(IReadOnlyList<VoiceAction> actions, string heard, TimeSpan duration, bool confirmed,
        string? retryPhrase = null)
    {
        nint before = 0;
        var launching = false;
        for (var i = 0; i < actions.Count; i++)
        {
            var action = actions[i];

            // "Open Slack. Type hello." must not type into the old window while Slack starts.
            if (i > 0 && actions[i - 1] is OpenApp or OpenUrl && action is TypeText or InsertText or Send or PressKeys &&
                !WaitForNewWindow(before, launching))
            {
                if (action is TypeText pending) Exec.Copy(Clean(pending.Heard, Exec.Foreground()));
                Notify(NoticeKind.Warning, "Still opening. Your words are copied, press Ctrl+V", 5);
                return false;
            }

            if (action is OpenApp or OpenUrl) before = Exec.Foreground().Window;

            ActionResult result;
            switch (action)
            {
                case TypeText text:
                    if (!Dictate(text.Heard, duration)) return false;
                    continue;

                case InsertText own:
                    result = Exec.Insert(own.Text);
                    break;

                case RunApp { Command: AppCommand.ShowHelp } when Practice is null:
                    HelpRequested?.Invoke();
                    Notify(NoticeKind.Success, "Here are the commands", 1.5);
                    continue;

                default:
                    result = Exec.Execute(action, confirmed);
                    break;
            }

            if (result.ConfirmPrompt is { } prompt)
            {
                _session.AskToConfirm(actions.Skip(i));
                Notify(NoticeKind.Question, prompt, 12);
                return false;
            }

            // "Open my email" names no app, but the model may know what was meant.
            if (!result.Ok && i == 0 && retryPhrase is not null && action is OpenApp or ClickByName &&
                (_session.ActiveModel is not null || _data.Settings.EverydayLanguage && _interpreter is { Available: true }) &&
                AskModel(retryPhrase, out var code, out var better) && !better.SequenceEqual(actions))
            {
                Guess(better, code, heard, duration);
                return false;
            }

            if (Practice is not null && !result.Ok && result.Message == PracticeExecutor.Refused)
            {
                Notify(NoticeKind.Warning, $"Heard “{Trim(heard.TrimEnd('.', '!', '?'))}”. That works after setup.", 3.5);
                return false;
            }

            launching = result.Message.StartsWith("Opening ", StringComparison.Ordinal);
            Record(HistoryKind.Command, heard, result.Ok ? result.Message : "Failed: " + result.Message);
            Notify(result.Ok ? NoticeKind.Success : NoticeKind.Error, result.Message, result.Ok ? 1.8 : 3.5);
            // If a step fails, later steps would land in the wrong place.
            if (!result.Ok)
            {
                _session.Recent.Forget();
                return false;
            }
        }

        _session.Recent.Did(actions, InFront(), launching);
        return true;
    }

    // True once it is safe to type: the new window is in front, or nothing new was started.
    private bool WaitForNewWindow(nint before, bool launching)
    {
        var timer = Stopwatch.StartNew();
        var limit = TimeSpan.FromSeconds(launching ? 8 : 2);
        while (timer.Elapsed < limit)
        {
            if (Exec.Foreground().Window is var now && now != 0 && now != before)
            {
                Thread.Sleep(700); // let it put the cursor somewhere
                return true;
            }

            Thread.Sleep(100);
        }

        // Switching to what was already in front is fine; a launch that never appeared is not.
        return !launching;
    }

    private string Clean(string heard, ForegroundApp app) => CleanupPipeline.Clean(heard, new CleanupOptions
    {
        Level = _data.Settings.Cleanup,
        Target = app.Kind == AppKind.Terminal ? TextTarget.Terminal : TextTarget.General,
        Dictionary = _data.Personal.Dictionary.ToList(),
        Snippets = _data.Personal.Snippets.ToList(),
    });

    private bool Dictate(string heard, TimeSpan duration)
    {
        var app = Exec.Foreground();
        var text = Clean(heard, app);
        if (text.Length == 0)
        {
            Notify(NoticeKind.Warning, "Didn't catch that", 2);
            return false;
        }

        var result = Exec.Insert(text);
        Record(HistoryKind.Dictation, heard, text);
        // In typing mode the words appearing are confirmation enough; the marker just goes away.
        // Anything else (copied instead, or failed) still needs saying.
        if (result.Ok && result.Message == "Typed" && !CommandMode) Notify(NoticeKind.Success, "", 0.01);
        else Notify(result.Ok ? NoticeKind.Success : NoticeKind.Error, result.Message, result.Message == "Typed" ? 1.2 : 4);
        return result.Ok;
    }

    private void Record(HistoryKind kind, string heard, string text)
    {
        if (!_data.Settings.SaveHistory || Practice is not null) return;
        _data.History.Add(new HistoryEntry
        {
            At = DateTimeOffset.Now,
            Kind = kind,
            Heard = heard,
            Text = text,
            App = Exec.Foreground().DisplayName,
            Words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length,
        });
    }

    private static string Trim(string text) => text.Length <= 40 ? text : text[..39] + "…";

    private void Notify(NoticeKind kind, string text, double? seconds)
    {
        // With the button up, a question can only be answered by holding it again.
        if (kind == NoticeKind.Question && !Talking) text += " (Hold the button to answer.)";
        _noticeStays = seconds is null;
        _words = text.Length > 0;
        _wordsSince = Environment.TickCount64;
        var dot = kind switch
        {
            NoticeKind.Command => ModelOn,
            NoticeKind.Working => _asking is not null || ModelOn,
            _ => false,
        };
        Notified?.Invoke(new Notice(kind, text, seconds is { } s ? TimeSpan.FromSeconds(s) : null)
        {
            InCommandMode = CommandMode,
            HandsFree = HandsFree,
            Model = dot,
            ModelColour = Dot(dot),
        });
    }

    private void Cue(Chime chime)
    {
        if (_data.Settings.SoundCues) Chimes.Play(chime);
    }

    private void OnMicFailed(Exception? e)
    {
        Log.Error("The microphone stopped", e);
        Notify(NoticeKind.Warning, "Lost the microphone. Let go and try again", 4);
        CancelTalking();
    }

    private void OnPowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend) CancelTalking();
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        // Nothing should be listening behind a locked screen.
        if (e.Reason != SessionSwitchReason.SessionLock) return;
        _session.Forget();
        CancelTalking();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SystemEvents.PowerModeChanged -= OnPowerChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        _data.SettingsChanged -= OnSettingsChanged;
        _lull.Dispose();
        _tap.Dispose();
        _mic.Dispose();
        _jobs.CompleteAdding();
        _worker.Join(TimeSpan.FromSeconds(3));
        lock (_audio)
        {
            _hold?.Dispose();
            _hold = null;
            _spare?.Segmenter.Dispose();
            _spare = null;
        }

        _recognizer?.Dispose();
        _interpreter?.Dispose();
        _delegates?.Dispose();
    }
}
