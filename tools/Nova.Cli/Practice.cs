using System.Collections.Concurrent;
using Nova.Core.Commands;
using Nova.Core.Data;
using Nova.Core.Input;
using Nova.Engine;
using Nova.Engine.Speech;

namespace Nova.Cli;

/// <summary>
/// Speaks to the real engine while it is in first-run practice and checks that only the practice
/// area's own buttons and list react, and that nothing reaches the computer (the recording
/// stand-in for it must stay empty). Needs the recordings made by scripts\make-practice-audio.ps1.
/// </summary>
internal static class Practice
{
    public static async Task<int> Run(string audioFolder)
    {
        string[] needed = ["mode", "click_play", "click_done", "scroll", "open_firefox", "close_window", "new_tab", "type_hello", "scribe"];
        var missing = needed.Where(n => !File.Exists(Path.Combine(audioFolder, n + ".wav"))).ToList();
        if (missing.Count > 0)
        {
            Console.WriteLine("Missing recordings: " + string.Join(", ", missing) + ". Run scripts\\make-practice-audio.ps1 first.");
            return 1;
        }

        float[] Audio(string name) => Wav.Read(Path.Combine(audioFolder, name + ".wav"));

        var home = Path.Combine(Path.GetTempPath(), "nova-practice-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("NOVA_MODELS", AppPaths.Models);
        Environment.SetEnvironmentVariable("NOVA_HOME", home);
        var failures = 0;
        try
        {
            var data = new DataStore(AppPaths.Data, new DpapiProtector());
            data.Settings.SoundCues = false;
            var mic = new FakeMic();
            var computer = new RecordingExecutor();
            var notices = new ConcurrentQueue<string>();
            using var engine = new NovaEngine(data, computer, mic, null, null);
            var kinds = new ConcurrentQueue<NoticeKind>();
            engine.Notified += n => notices.Enqueue(n.Text);
            engine.Notified += n => kinds.Enqueue(n.Kind);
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

            bool Eventually(Func<bool> condition, int seconds = 10)
            {
                var until = DateTime.UtcNow.AddSeconds(seconds);
                while (DateTime.UtcNow < until)
                {
                    if (condition()) return true;
                    Thread.Sleep(50);
                }

                return condition();
            }

            // Before practice: saying the command word must switch nothing on, and type nothing.
            engine.CommandModeAllowed = false;
            Hold("mode");
            Check("before step 4 the command word does not switch Nova Mode on", !engine.CommandMode, Said());
            Check("and says why", Said().Contains("continue with the setup"), Said());
            engine.SetCommandMode(true);
            Check("nor does the tray or window", !engine.CommandMode);
            Check("and nothing was typed or pressed", computer.Log.Count == 0, string.Join(" / ", computer.Log));
            engine.CommandModeAllowed = true;

            var pressed = new ConcurrentQueue<string>();
            var scrolled = new ConcurrentQueue<ScrollDirection>();
            var practice = engine.StartPractice(["Play", "Pause", "Done"]);
            practice.Pressed = label => pressed.Enqueue(label);
            practice.Scrolled = direction => scrolled.Enqueue(direction);
            var historyBefore = data.History.Search().Count;

            // One press: say these things, pausing after each, then let go; then wait for it all to be handled.
            void Hold(params string[] names)
            {
                notices.Clear();
                engine.HandleHotkey(HotkeyEvent.Started);
                foreach (var name in names)
                {
                    mic.Play(Audio(name));
                    mic.Play(new float[24000]);
                }

                engine.HandleHotkey(HotkeyEvent.Stopped);
                Eventually(() => !engine.Talking, 15);
                Thread.Sleep(1500);
            }

            string Said() => string.Join(" / ", notices.Where(n => n.Length > 0));

            Check("practice starts in typing mode", !engine.CommandMode);

            // Switching on and letting go: confirmed, not reported as a missed command.
            Hold("mode");
            Check("saying only the command word leaves the Nova marker showing, with no complaint", engine.CommandMode && kinds.LastOrDefault() == NoticeKind.Command && Said().Length == 0, $"{kinds.LastOrDefault()} {Said()}");
            notices.Clear();
            engine.HandleHotkey(HotkeyEvent.Started);
            mic.Play(Audio("mode"));
            engine.HandleHotkey(HotkeyEvent.Stopped); // let go at once, with no pause after the word
            engine.SetCommandMode(false);
            engine.HandleHotkey(HotkeyEvent.Started);
            mic.Play(Audio("mode"));
            engine.HandleHotkey(HotkeyEvent.Stopped);
            Thread.Sleep(3000);
            Check("also when let go the moment the word is said", engine.CommandMode && kinds.LastOrDefault() == NoticeKind.Command && Said().Length == 0, $"{kinds.LastOrDefault()} {Said()}");
            engine.SetCommandMode(false);

            Hold("mode", "click_play");
            Check("“Click Play” presses the practice Play button", pressed.ToArray() is ["Play"], string.Join(",", pressed) + " | " + Said());
            Check("and nothing reaches the computer", computer.Log.Count == 0, string.Join(" / ", computer.Log));

            Hold("mode", "scroll");
            Check("“Scroll down” scrolls the practice list", scrolled.ToArray() is [ScrollDirection.Down], Said());
            Check("and still nothing reaches the computer", computer.Log.Count == 0, string.Join(" / ", computer.Log));

            Hold("mode", "click_done");
            Check("“Click Done” presses the practice Done button", pressed.ToArray() is ["Play", "Done"], string.Join(",", pressed) + " | " + Said());

            var sawOn = false;
            var sawBack = false;
            engine.StateChanged += () =>
            {
                if (engine.CommandMode) sawOn = true;
                else if (sawOn) sawBack = true;
            };
            Hold("mode", "scribe");
            Check("saying the typing word switches back, and the page can see it", !engine.CommandMode && sawOn && sawBack, $"{engine.CommandMode} {sawOn} {sawBack}");

            foreach (var phrase in new[] { "open_firefox", "close_window", "new_tab", "type_hello" })
            {
                var before = pressed.Count + scrolled.Count;
                Hold("mode", phrase);
                Check($"“{phrase.Replace('_', ' ')}” is refused with a message", Said().Contains("works after setup"), Said());
                Check($"“{phrase.Replace('_', ' ')}” reaches nothing: the computer is untouched and the area did not react",
                    computer.Log.Count == 0 && pressed.Count + scrolled.Count == before, string.Join(" / ", computer.Log));
            }

            Check("nothing practised was saved to the history", data.History.Search().Count == historyBefore);

            engine.EndPractice();
            Check("ending practice returns to typing mode", !engine.CommandMode);
            Hold("mode", "scroll");
            Check("afterwards the same command reaches the computer again",
                computer.Log.Any(l => l.Contains("scroll", StringComparison.OrdinalIgnoreCase)), string.Join(" / ", computer.Log) + " | " + Said());
        }
        finally
        {
            if (Directory.Exists(home)) Directory.Delete(home, recursive: true);
        }

        Console.WriteLine(failures == 0 ? "All practice checks passed." : $"{failures} practice check(s) FAILED.");
        return failures == 0 ? 0 : 1;
    }
}
