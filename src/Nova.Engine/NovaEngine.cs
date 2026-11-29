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

        // Used by the speech thread.
        public Phase Phase { get; set; }
        public int Commands { get; set; }
        public List<float> Rest { get; } = [];

        public void Dispose() => segmenter.Dispose();
    }

    /// <param name="Last">The button was let go, and <paramref name="Samples"/> is everything said.</param>
    private sealed record Job(Hold Hold, float[] Samples, bool Last, DateTimeOffset StartedAt);

    private readonly DataStore _data;
    private readonly IActionExecutor _executor;
    private readonly ICommandInterpreter? _interpreter;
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
    private bool _disposed;
    private volatile bool _loadAgain;

    public event Action<Notice>? Notified;
    public event Action? StateChanged;
    public event Action<float>? Level;
    public event Action? HelpRequested;

    public NovaEngine(DataStore data, IActionExecutor executor, IMicrophone? microphone = null,
        ICommandInterpreter? interpreter = null)
    {
        _data = data;
        _executor = executor;
        _interpreter = interpreter;
        _mic = microphone ?? new MicCapture();
        _session = new VoiceSession(() => _data.Settings.ToSessionOptions(_interpreter?.Available == true,
            [.. _data.Personal.Commands]));
        _mic.Samples += OnSamples;
        _mic.Failed += OnMicFailed;
        _data.SettingsChanged += OnSettingsChanged;
        SystemEvents.PowerModeChanged += OnPowerChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        _lull = new Timer(_ => FreeMemory());
        _worker = new Thread(Process) { IsBackground = true, Name = "Nova speech" };
        _worker.Start();
    }

    public bool Ready => _recognizer is not null;
    public bool Loading { get; private set; }
    public bool Talking => _hold is not null;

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
            if (_hold is { } hold) return new Notice(Hearing, "") { NotReady = !hold.Hearing };

            return Volatile.Read(ref _waiting) > 0
                ? new Notice(NoticeKind.Working, "") { InCommandMode = CommandMode }
                : null;
        }
    }

    // What becomes of what is being said right now.
    private NoticeKind Hearing => CommandMode && !_session.AwaitingText ? NoticeKind.Command : NoticeKind.Listening;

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

    public void HandleHotkey(HotkeyEvent e)
    {
        switch (e)
        {
            case HotkeyEvent.Started: StartTalking(); break;
            case HotkeyEvent.Stopped: StopTalking(); break;
            case HotkeyEvent.Cancelled: CancelTalking(); break;
        }
    }

    /// <summary>
    /// Switches mode from the window or the tray. Nothing is shown or sounded: the marker belongs
    /// to the button, and appears the next time it is held.
    /// </summary>
    public void SetCommandMode(bool on)
    {
        if (on == CommandMode) return;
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

    public void StartTalking()
    {
        if (Talking) return;
        if (!Ready)
        {
            Notify(NoticeKind.Warning, Loading ? "Getting ready…" : "Download the speech models first", 3);
            return;
        }

        var hold = new Hold(TakeSegmenter(), DateTimeOffset.UtcNow);
        lock (_audio) _hold = hold;

        // Said before the microphone is opened, which can itself take a moment.
        _noticeStays = true;
        Notified?.Invoke(new Notice(Hearing, "") { NotReady = true, InCommandMode = CommandMode });

        if (!TryOpenMic())
        {
            _hold = null;
            hold.Dispose();
            return;
        }

        // Loading while the command is still being said saves waiting for it afterwards.
        if (CommandMode) PrepareInterpreter();
        StateChanged?.Invoke();
    }

    public void StopTalking()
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

        var duration = Duration(samples.Length);
        string? complaint = duration < TimeSpan.FromMilliseconds(250) ? "Hold the key while you talk"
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
    public async Task<float[]> RecordAsync(TimeSpan duration, CancellationToken ct = default)
    {
        var buffer = new List<float>();
        lock (_audio) _recording = buffer;
        try
        {
            if (!TryOpenMic()) return [];
            await Task.Delay(duration, ct);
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
        lock (_audio)
        {
            _recording?.AddRange(samples);
            if (_hold is not { } hold) return;
            if (Duration(hold.Audio.Count) >= LongestHold) return;

            if (!hold.Hearing)
            {
                // A microphone that is still waking sends zeros, or as good as. An awake one in a quiet
                // room is several times louder than that; one that gates the room out altogether is
                // taken to be awake after a second.
                hold.Silent += samples.Length;
                if (peak > Asleep || Duration(hold.Silent) >= LongestWake) woke = hold.Hearing = true;
            }

            hold.Audio.AddRange(samples);
            hold.Peak = Math.Max(hold.Peak, peak);
            var silence = Pause(_data.Settings.ThinkingPauses);
            // Queued under the lock, so things are carried out in the order they were said.
            foreach (var segment in hold.Segmenter.Accept(samples)) Queue(hold, segment, silence);
        }

        if (woke) Notify(Hearing, "", null);
    }

    private void Process()
    {
        foreach (var job in _jobs.GetConsumingEnumerable())
        {
            try
            {
                if (job.Last) Finish(job);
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
                if (said.Length > 0) Obey(hold, said, job);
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
        hold.Phase = Phase.Commands;
        _session.SetCommandMode(true);
        AnnounceMode();
    }

    private void Obey(Hold hold, string heard, Job job)
    {
        hold.Commands++;
        Handle(_session.Command(heard, job.StartedAt), heard, Duration(job.Samples.Length));
        if (!CommandMode) hold.Phase = Phase.TypingTheRest;
    }

    // The button was let go.
    private void Finish(Job job)
    {
        var hold = job.Hold;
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
                if (hold.Commands == 0) Notify(NoticeKind.Warning, "Didn't catch a command", 2.5);
                else if (_noticeStays) Notify(NoticeKind.Success, "", 0.01);
                return;
        }
    }

    private string Transcribe(float[] samples) => _recognizer?.Transcribe(samples) ?? "";

    private void Handle(Outcome outcome, string heard, TimeSpan duration)
    {
        switch (outcome.Kind)
        {
            case OutcomeKind.BackToTyping:
                AnnounceMode();
                if (outcome.Actions.Count > 0) Run(outcome.Actions, heard, duration, confirmed: false);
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
            case OutcomeKind.Run:
                Run(outcome.Actions, heard, duration, confirmed: outcome.Message == "Confirmed", retryPhrase: outcome.Phrase);
                return;
        }
    }

    private void NotUnderstood(string phrase) =>
        Notify(NoticeKind.Warning, $"Didn't understand “{Trim(phrase.TrimEnd('.', '!', '?'))}”", 3.5);

    // Everyday wording: something on screen with that name, then the model. Nothing is
    // remembered: a guess that was right once is not assumed to be right again.
    private void Interpret(Outcome outcome, string heard, TimeSpan duration)
    {
        var phrase = outcome.Phrase!;

        // With press-by-name on, a button of exactly that name beats the model's opinion.
        if (outcome.Actions is [ClickByName click] && _executor.CanSee(click.Name))
            Run(outcome.Actions, heard, duration, confirmed: false);
        else if (AskModel(phrase, out var code, out var actions))
            Guess(actions, code, heard, duration);
        else if (outcome.Actions.Count > 0)
            Run(outcome.Actions, heard, duration, confirmed: false);
        else
            NotUnderstood(phrase);
    }

    private bool AskModel(string phrase, out string code, out List<VoiceAction> actions)
    {
        Notify(NoticeKind.Working, "", null); // thinking
        var reply = _interpreter?.Interpret(phrase, Patience);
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
                if (action is TypeText pending) _executor.Copy(Clean(pending.Heard, _executor.Foreground()));
                Notify(NoticeKind.Warning, "Still opening. Your words are copied, press Ctrl+V", 5);
                return false;
            }

            if (action is OpenApp or OpenUrl) before = _executor.Foreground().Window;

            ActionResult result;
            switch (action)
            {
                case TypeText text:
                    if (!Dictate(text.Heard, duration)) return false;
                    continue;

                case InsertText own:
                    result = _executor.Insert(own.Text);
                    break;

                case RunApp { Command: AppCommand.ShowHelp }:
                    HelpRequested?.Invoke();
                    Notify(NoticeKind.Success, "Here are the commands", 1.5);
                    continue;

                default:
                    result = _executor.Execute(action, confirmed);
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
                _data.Settings.EverydayLanguage && _interpreter is { Available: true } &&
                AskModel(retryPhrase, out var code, out var better) && !better.SequenceEqual(actions))
            {
                Guess(better, code, heard, duration);
                return false;
            }

            launching = result.Message.StartsWith("Opening ", StringComparison.Ordinal);
            Record(HistoryKind.Command, heard, result.Ok ? result.Message : "Failed: " + result.Message);
            Notify(result.Ok ? NoticeKind.Success : NoticeKind.Error, result.Message, result.Ok ? 1.8 : 3.5);
            // If a step fails, later steps would land in the wrong place.
            if (!result.Ok) return false;
        }

        return true;
    }

    // True once it is safe to type: the new window is in front, or nothing new was started.
    private bool WaitForNewWindow(nint before, bool launching)
    {
        var timer = Stopwatch.StartNew();
        var limit = TimeSpan.FromSeconds(launching ? 8 : 2);
        while (timer.Elapsed < limit)
        {
            if (_executor.Foreground().Window is var now && now != 0 && now != before)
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
        var app = _executor.Foreground();
        var text = Clean(heard, app);
        if (text.Length == 0)
        {
            Notify(NoticeKind.Warning, "Didn't catch that", 2);
            return false;
        }

        var result = _executor.Insert(text);
        Record(HistoryKind.Dictation, heard, text);
        // In typing mode the words appearing are confirmation enough; the marker just goes away.
        // Anything else (copied instead, or failed) still needs saying.
        if (result.Ok && result.Message == "Typed" && !CommandMode) Notify(NoticeKind.Success, "", 0.01);
        else Notify(result.Ok ? NoticeKind.Success : NoticeKind.Error, result.Message, result.Message == "Typed" ? 1.2 : 4);
        return result.Ok;
    }

    private void Record(HistoryKind kind, string heard, string text)
    {
        if (!_data.Settings.SaveHistory) return;
        _data.History.Add(new HistoryEntry
        {
            At = DateTimeOffset.Now,
            Kind = kind,
            Heard = heard,
            Text = text,
            App = _executor.Foreground().DisplayName,
            Words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length,
        });
    }

    private static string Trim(string text) => text.Length <= 40 ? text : text[..39] + "…";

    private void Notify(NoticeKind kind, string text, double? seconds)
    {
        // With the button up, a question can only be answered by holding it again.
        if (kind == NoticeKind.Question && !Talking) text += " (Hold the button to answer.)";
        _noticeStays = seconds is null;
        Notified?.Invoke(new Notice(kind, text, seconds is { } s ? TimeSpan.FromSeconds(s) : null) { InCommandMode = CommandMode });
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
    }
}
