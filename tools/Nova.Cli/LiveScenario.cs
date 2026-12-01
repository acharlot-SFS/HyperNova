using System.Collections.Concurrent;
using Nova.Core.Commands;
using Nova.Core.Data;
using Nova.Core.Input;
using Nova.Engine;
using Nova.Engine.Audio;
using Nova.Engine.Reasoning;
using Nova.Engine.Speech;

namespace Nova.Cli;

/// <summary>A microphone that plays queued recordings in real time, and silence in between.</summary>
internal sealed class FakeMic : IMicrophone
{
    private readonly ConcurrentQueue<float[]> _chunks = new();
    private Thread? _thread;
    private volatile bool _open;

    public event Action<float[]>? Samples;
    public event Action<Exception?>? Failed;

    public bool IsOpen => _open;

    public void Start(string deviceName)
    {
        if (_open) return;
        _open = true;
        _thread = new Thread(() =>
        {
            // Faint hiss rather than digital silence, like a real quiet room.
            var random = new Random(1);
            while (_open)
            {
                if (!_chunks.TryDequeue(out var chunk))
                    chunk = [.. Enumerable.Range(0, 512).Select(_ => (float)(random.NextDouble() - 0.5) * 0.002f)];
                Samples?.Invoke(chunk);
                Thread.Sleep(30);
            }
        })
        { IsBackground = true };
        _thread.Start();
    }

    public void Stop()
    {
        _open = false;
        if (_thread != Thread.CurrentThread) _thread?.Join(500);
        _chunks.Clear();
    }

    /// <summary>Queues audio and waits until it has been delivered.</summary>
    public void Play(float[] audio)
    {
        for (var at = 0; at < audio.Length; at += 512)
            _chunks.Enqueue(audio.AsSpan(at, Math.Min(512, audio.Length - at)).ToArray());
        while (_open && !_chunks.IsEmpty) Thread.Sleep(20);
        Thread.Sleep(60);
    }

    public void Unplug()
    {
        Stop();
        Failed?.Invoke(new IOException("device removed"));
    }

    public void Dispose() => Stop();
}

/// <summary>
/// Drives the real engine the way the app does (button, microphone, worker thread) with
/// recordings instead of a microphone, and a stand-in instead of the keyboard.
/// </summary>
internal static class LiveScenario
{
    public static async Task<int> Run(string audioFolder)
    {
        string[] needed = ["messy", "mode", "tab", "scroll", "type", "type_move", "scribe", "mode_tab", "mention", "start_day",
            "loud", "done_window", "no", "yes", "joke", "keyword", "keyword_alone", "screen", "like"];
        var missing = needed.Where(n => !File.Exists(Path.Combine(audioFolder, n + ".wav"))).ToList();
        if (missing.Count > 0)
        {
            Console.WriteLine("Missing recordings: " + string.Join(", ", missing) + ". Run scripts\\make-test-audio.ps1 first.");
            return 1;
        }

        float[] Audio(string name) => Wav.Read(Path.Combine(audioFolder, name + ".wav"));

        var home = Path.Combine(Path.GetTempPath(), "nova-live-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("NOVA_MODELS", AppPaths.Models);
        Environment.SetEnvironmentVariable("NOVA_HOME", home);
        var failures = 0;
        try
        {
            var data = new DataStore(AppPaths.Data, new DpapiProtector());
            data.Settings.SoundCues = false;
            data.Personal.Commands.Add(new CustomCommand { Phrase = "start my day", Kind = CustomKind.Keys, Value = "ctrl+shift+m" });

            var mic = new FakeMic();
            var executor = new RecordingExecutor();
            var notices = new ConcurrentQueue<string>();
            using var reasoner = new LocalReasoner(Reasoning.Selected);
            using var delegates = new DelegateModels(reasoner, () => data.Settings.EverydayLanguage);
            using var engine = new NovaEngine(data, executor, mic, reasoner.Installed ? reasoner : null, delegates);
            engine.Notified += n => notices.Enqueue(n.Text);
            var notReady = new ConcurrentQueue<bool>();
            engine.Notified += n => notReady.Enqueue(n.NotReady);
            if (!await engine.LoadAsync())
            {
                Console.WriteLine(engine.Problem);
                return 1;
            }

            void Check(string name, bool ok, string detail = "")
            {
                if (!ok) failures++;
                Console.WriteLine(ok ? $"ok    {name}" : $"FAIL  {name}: {detail}");
            }

            // Waits for the worker thread to act, rather than guessing how long it takes.
            bool Eventually(Func<bool> condition, int seconds = 8)
            {
                var until = DateTime.UtcNow.AddSeconds(seconds);
                while (DateTime.UtcNow < until)
                {
                    if (condition()) return true;
                    Thread.Sleep(50);
                }

                return condition();
            }

            string Log() => string.Join(" / ", executor.Log.ToList().Concat(notices.Where(n => n.Length > 0)));
            bool Logged(string line) => executor.Log.ToList().Contains(line);
            bool Typed() => executor.Log.ToList().Any(l => l.StartsWith("TYPE"));
            bool Noticed(string text) => notices.Any(n => n.Contains(text));
            void Press() => engine.HandleHotkey(HotkeyEvent.Started);
            void LetGo() => engine.HandleHotkey(HotkeyEvent.Stopped);

            // Everything handled, so the next check starts clean.
            void Fresh()
            {
                Eventually(() => engine.Talking || engine.Resting is null, 20);
                Thread.Sleep(150);
                executor.Log.Clear();
                notices.Clear();
            }

            // One press: say these things, pausing after each, then let go.
            void Hold(params string[] names)
            {
                Press();
                foreach (var name in names)
                {
                    mic.Play(Audio(name));
                    mic.Play(new float[24000]);
                }

                LetGo();
            }

            Check("starts in typing mode with the microphone closed", !engine.CommandMode && !mic.IsOpen);

            // The switch in the window or tray changes the mode and shows nothing
            Fresh();
            engine.SetCommandMode(true);
            engine.SetCommandMode(false);
            engine.SetCommandMode(true);
            Thread.Sleep(300);
            Check("switching from the window shows no marker and opens no microphone",
                notices.IsEmpty && engine.Resting is null && !mic.IsOpen && engine.CommandMode, Log());
            engine.SetCommandMode(false);

            // Typing
            notReady.Clear();
            Press();
            Check("holding the button opens the microphone", mic.IsOpen);
            Check("first saying it is not ready, then ready once sound arrives",
                Eventually(() => notReady.ToArray() is [true, .., false]) && engine.Resting is { NotReady: false },
                string.Join(' ', notReady));
            Check("and shows the voice marker", engine.Resting is { Kind: NoticeKind.Listening }, engine.Resting?.ToString() ?? "nothing");
            mic.Play(Audio("messy"));
            LetGo();
            Check("letting go closes it at once", !mic.IsOpen);
            Check("the words are cleaned and typed", Eventually(() => Logged("TYPE  Hey Sam, the demo is Friday at 5 PM.")), Log());
            Thread.Sleep(300);
            Check("with no “Typed” message after them", !Noticed("Typed") && engine.Resting is null, Log());

            Fresh();
            Press();
            mic.Play(Audio("messy"));
            engine.HandleHotkey(HotkeyEvent.Cancelled);
            Thread.Sleep(1200);
            Check("a cancelled press types nothing", executor.Log.Count == 0 && !mic.IsOpen, Log());

            Fresh();
            Press();
            LetGo();
            Check("a tap says to hold the button", Eventually(() => Noticed("Hold the key")) && !mic.IsOpen, Log());

            // Hands-free: two taps, talk with nothing held, one more tap
            void Tap()
            {
                Press();
                LetGo();
            }

            void SayOnly(string name)
            {
                mic.Play(Audio(name));
                mic.Play(new float[24000]);
            }

            Fresh();
            Tap();
            Thread.Sleep(120);
            Tap();
            Check("two taps go hands-free, with the microphone left open",
                engine.HandsFree && mic.IsOpen && engine.Resting is { HandsFree: true } && !Noticed("Hold the key"), Log());
            SayOnly("messy");
            Check("words are typed at the pause, still hands-free",
                Eventually(() => Logged("TYPE  Hey Sam, the demo is Friday at 5 PM.")) && engine.HandsFree, Log());
            engine.HandleHotkey(HotkeyEvent.Cancelled);
            Check("pressing other keys does not end it", engine.HandsFree && mic.IsOpen);
            executor.Log.Clear();
            SayOnly("mention");
            Check("and the next sentence is typed too", Eventually(() => Typed()) && engine.HandsFree, Log());
            executor.Log.Clear();
            SayOnly("mode");
            Check("“Nova” switches to commands hands-free", Eventually(() => engine.CommandMode) && engine.HandsFree, Log());
            SayOnly("tab");
            Check("a command runs at its pause", Eventually(() => Logged("DO    keys Ctrl+T")), Log());
            SayOnly("joke");
            Check("a request it cannot do says so", Eventually(() => Noticed("Didn't understand")), Log());
            Thread.Sleep(200);
            var shown = new ConcurrentQueue<Notice>();
            void Watch(Notice n) => shown.Enqueue(n);
            engine.Notified += Watch;
            mic.Play(Audio("tab"));
            Check("talking again clears the message and shows listening",
                shown.ToArray() is [{ Kind: NoticeKind.Command, Text: "" }, ..], string.Join(" / ", shown.Select(n => $"{n.Kind} {n.Text}")));
            engine.Notified -= Watch;
            mic.Play(new float[24000]);
            Eventually(() => Logged("DO    keys Ctrl+T"));
            SayOnly("scribe");
            Check("“scribe” goes back to typing, still hands-free", Eventually(() => !engine.CommandMode) && engine.HandsFree, Log());
            executor.Log.Clear();
            SayOnly("messy");
            Check("and words are typed at their pause again",
                Eventually(() => Logged("TYPE  Hey Sam, the demo is Friday at 5 PM.")) && engine.HandsFree, Log());
            executor.Log.Clear();
            Tap();
            Thread.Sleep(900);
            Check("one more tap ends it, typing nothing more",
                !engine.HandsFree && !mic.IsOpen && engine.Resting is null && executor.Log.Count == 0 && !Noticed("Hold the key"), Log());

            Fresh();
            Tap();
            Thread.Sleep(120);
            Tap();
            engine.StopHandsFree(); // what the X does
            Check("the X ends it", !engine.HandsFree && !mic.IsOpen);

            Fresh();
            // A sleeping microphone holds up the events behind it: only their own times count.
            engine.HandleHotkey(HotkeyEvent.Started, 100_000);
            engine.HandleHotkey(HotkeyEvent.Stopped, 100_120);
            engine.HandleHotkey(HotkeyEvent.Started, 100_300);
            engine.HandleHotkey(HotkeyEvent.Stopped, 100_400);
            Check("quick taps still count when they are handled late", engine.HandsFree);
            var usual = engine.HandsFreeQuiet;
            engine.HandsFreeQuiet = TimeSpan.FromSeconds(2);
            mic.Play(new float[16000 * 3]);
            Check("it switches itself off when nothing is said",
                Eventually(() => !engine.HandsFree && !mic.IsOpen) && Eventually(() => Noticed("Hands-free off")), Log());
            engine.HandsFreeQuiet = usual;

            Fresh();
            Tap();
            Thread.Sleep(700);
            Tap();
            Thread.Sleep(700);
            Check("two taps far apart are not hands-free", !engine.HandsFree && !mic.IsOpen, Log());

            Fresh();
            Hold("tab");
            Check("in typing mode “new tab” is typed, not obeyed",
                Eventually(() => Typed()) && !Logged("DO    keys Ctrl+T"), Log());

            Fresh();
            Hold("mention");
            Check("mentioning the phrase mid-sentence is typed",
                Eventually(() => Typed()) && !engine.CommandMode, Log());

            // Into Nova Mode, in one long press
            Fresh();
            Press();
            mic.Play(Audio("mode"));
            mic.Play(new float[24000]);
            Check("“Nova” switches while the button is still held", Eventually(() => engine.CommandMode) && mic.IsOpen, Log());
            Check("the marker then shows Nova Mode",
                engine.Resting is { Kind: NoticeKind.Command }, engine.Resting?.ToString() ?? "nothing");
            mic.Play(Audio("tab"));
            mic.Play(new float[24000]);
            Check("a pause runs the command", Eventually(() => Logged("DO    keys Ctrl+T")) && mic.IsOpen, Log());
            mic.Play(Audio("scroll"));
            mic.Play(new float[24000]);
            Check("and the next one runs too", Eventually(() => Logged("DO    Scroll down")), Log());
            LetGo();
            Check("nothing was typed", !Eventually(() => Typed(), 1), Log());

            Fresh();
            Hold("tab");
            Check("the next press is still in Nova Mode", Eventually(() => Logged("DO    keys Ctrl+T")) && !Typed(), Log());

            // Corrections made for Nova Mode change commands, and only commands
            data.Personal.NovaDictionary.Add(new Nova.Core.Text.DictionaryEntry { Word = "new tab", SoundsLike = ["scroll down"] });
            Fresh();
            Hold("scroll");
            Check("a Nova Mode correction changes what a command does", Eventually(() => Logged("DO    keys Ctrl+T")), Log());
            engine.SetCommandMode(false);
            Fresh();
            Hold("scroll");
            Check("and leaves Scribe Mode typing alone",
                Eventually(() => Typed()) && executor.Log.ToList().Any(l => l.Contains("Scroll down")), Log());
            data.Personal.NovaDictionary.Clear();
            engine.SetCommandMode(true);

            Fresh();
            Hold("start_day");
            Check("a phrase of your own runs", Eventually(() => Logged("DO    keys Ctrl+Shift+M")), Log());

            // Typing without leaving
            Fresh();
            Hold("type_move");
            Check("“type …” types and stays in Nova Mode",
                Eventually(() => Logged("TYPE  Can we move the call to 3 PM?")) && engine.CommandMode, Log());
            Check("without pressing Enter", !Logged("DO    Sent"), Log());

            Fresh();
            Press();
            mic.Play(Audio("type"));
            mic.Play(new float[24000]);
            Check("a bare “type” shows the voice marker",
                Eventually(() => engine.Resting is { Kind: NoticeKind.Listening }) && engine.CommandMode, Log());
            mic.Play(Audio("messy"));
            mic.Play(new float[24000]);
            Check("the next sentence is typed at the pause, button still held",
                Eventually(() => Logged("TYPE  Hey Sam, the demo is Friday at 5 PM.")) && engine.CommandMode, Log());
            mic.Play(Audio("tab"));
            mic.Play(new float[24000]);
            Check("and commands carry on", Eventually(() => Logged("DO    keys Ctrl+T")), Log());
            LetGo();

            // And back
            Fresh();
            Press();
            mic.Play(Audio("scribe"));
            mic.Play(new float[24000]);
            Check("“scribe” switches back while the button is held", Eventually(() => !engine.CommandMode), Log());
            mic.Play(Audio("messy"));
            mic.Play(new float[24000]);
            Thread.Sleep(800);
            Check("what follows waits for the button to come up", !Typed(), Log());
            LetGo();
            Check("and is then typed", Eventually(() => Logged("TYPE  Hey Sam, the demo is Friday at 5 PM.")), Log());

            Fresh();
            Hold("mode_tab");
            Check("“Nova, new tab” in one breath is only typed: the word was not said by itself",
                Eventually(() => Typed()) && !engine.CommandMode && !Logged("DO    keys Ctrl+T"), Log());

            Fresh();
            engine.SetCommandMode(true);
            Press();
            mic.Unplug();
            Check("a lost microphone ends the press", Eventually(() => !engine.Talking), Log());

            // Everyday wording, through the real model
            if (!reasoner.Installed)
            {
                Console.WriteLine("skip  everyday language (the model is not downloaded)");
            }
            else
            {
                await reasoner.PrepareAsync();
                Check("the language model loads", reasoner.Loaded, reasoner.Problem ?? "");

                void Say(string name)
                {
                    Fresh();
                    Hold(name);
                    Eventually(() => executor.Log.Count > 0 || notices.Any(n => n.Length > 0), 20);
                    Thread.Sleep(600);
                }

                Say("loud");
                Check("“it is way too loud in here” turns it down", Logged("DO    Volume down"), Log());
                Say("done_window");
                Check("closing a window on a guess asks first",
                    executor.Log.Count == 0 && Noticed("Close this window?"), Log());
                Say("no");
                Check("and “no” leaves it open", executor.Log.Count == 0, Log());
                Say("done_window");
                Check("it asks again: nothing was remembered", executor.Log.Count == 0 && Noticed("Close this window?"), Log());
                Say("yes");
                Check("while “yes” closes it", Logged("DO    Close window"), Log());
                executor.Showing = "Plugins";
                Say("screen");
                Check("“on the screen …” presses what is there", Logged("DO    Press “Plugins”"), Log());
                executor.Showing = "Delete everything";
                Say("screen");
                Check("a risky thing on screen is still asked about", !executor.Log.Any(l => l.StartsWith("DO")), Log());
                Say("no");
                executor.Showing = null;
                Say("screen");
                Check("and nothing fitting presses nothing", executor.Log.Count == 0 && Noticed("Nothing on screen fits"), Log());

                Say("joke");
                Check("a request it cannot do does nothing", executor.Log.Count == 0 && Noticed("Didn't understand"), Log());
            }

            // A keyword hands a request to its own model, even with everyday phrasing off.
            var asked = ModelPack.Reasoners.LastOrDefault(ModelManager.IsInstalled);
            if (asked is null)
            {
                Console.WriteLine("skip  keywords (no language model is downloaded)");
            }
            else
            {
                data.Settings.EverydayLanguage = false;
                data.Settings.ModelKeywords[asked.Id] = "gemma"; // the marker should say this, not the model's name
                engine.SetCommandMode(true);

                var marks = new ConcurrentQueue<Notice>();
                engine.Notified += marks.Enqueue;
                Check("with everyday phrasing off, the marker has no dot", engine.Resting is null && !marks.Any(n => n.Model));

                Fresh();
                var waited = System.Diagnostics.Stopwatch.StartNew();
                Hold("keyword");
                Check($"a keyword asks {asked.Title}", Eventually(() => Logged("DO    Volume down"), 120), Log());
                Console.WriteLine($"      first request, starting the model: {waited.Elapsed.TotalSeconds:0.0} s");
                Check("the marker says the keyword being asked, with its dot",
                    marks.Any(n => n is { Kind: NoticeKind.Working, Model: true } && n.Text.EndsWith("gemma") | n.Text.EndsWith("gemma…")),
                    string.Join(" / ", marks.Select(n => $"{n.Kind} {n.Model} {n.Text}")));

                Fresh();
                waited.Restart();
                Hold("keyword");
                Check("and again once it is running", Eventually(() => Logged("DO    Volume down"), 60), Log());
                Console.WriteLine($"      second request: {waited.Elapsed.TotalSeconds:0.0} s");

                if (asked.ImagePart is { } part && ModelManager.IsInstalled(part))
                {
                    data.Settings.RemoteEnabled = true;
                    executor.Pictured = "Like";
                    Fresh();
                    Hold("like");
                    Check("a general request is looked for in a picture",
                        Eventually(() => Logged("DO    Press “Like”"), 90), Log());
                    executor.Pictured = null;
                    data.Settings.RemoteEnabled = false;
                }

                Fresh();
                Hold("keyword_alone", "loud");
                Check("a keyword said alone keeps its model on for what follows",
                    Eventually(() => Logged("DO    Volume down"), 60), Log());

                Fresh();
                Press();
                foreach (var name in new[] { "keyword_alone", "loud", "loud" })
                {
                    mic.Play(Audio(name));
                    mic.Play(new float[24000]);
                }

                Check("for every request while the button is held",
                    Eventually(() => executor.Log.ToList().Count(l => l == "DO    Volume down") == 2, 90) &&
                    engine.Resting is { Model: true }, Log());
                mic.Play(Audio("mode"));
                mic.Play(new float[24000]);
                Check("until “Nova” is said on its own", Eventually(() => engine.Resting is { Model: false }) && engine.CommandMode, Log());
                LetGo();

                Fresh();
                Hold("keyword_alone");
                Fresh();
                Hold("loud");
                Check("and is let go with the button", Eventually(() => Noticed("Didn't understand"), 30) && executor.Log.Count == 0, Log());
            }

            Check("nothing leaves the mic open at the end", !mic.IsOpen);
        }
        finally
        {
            if (Directory.Exists(home)) Directory.Delete(home, recursive: true);
        }

        Console.WriteLine(failures == 0 ? "All live-engine checks passed." : $"{failures} check(s) failed.");
        return failures == 0 ? 0 : 1;
    }
}
