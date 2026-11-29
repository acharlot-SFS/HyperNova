using System.Diagnostics;
using Nova.Core.Data;
using Nova.Engine;
using Nova.Engine.Audio;
using Nova.Engine.Input;
using Nova.Engine.Windows;

namespace Nova.Cli;

/// <summary>Read-only checks that Windows gives Nova what it needs.</summary>
internal static class Diagnostics
{
    // Stands in for a busy UI thread: work posted to it is never run.
    private sealed class Stalled : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) { }
    }

    public static int Run()
    {
        var failures = 0;

        Check("Microphones", () => string.Join(", ", MicCapture.DeviceNames()));
        Check("Default microphone", () => DefaultMicrophone.Name() ?? "Windows will not say");

        Check("Microphone opens", () =>
        {
            using var mic = new MicCapture();
            var samples = 0;
            mic.Samples += s => Interlocked.Add(ref samples, s.Length);

            // Open it the way a button click does, from a thread whose context never runs
            // anything: audio must still arrive.
            var before = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new Stalled());
            try { mic.Start(""); }
            finally { SynchronizationContext.SetSynchronizationContext(before); }

            Thread.Sleep(600);
            mic.Stop();
            return samples > 0 ? $"{samples} samples in 0.6 s (audio is discarded)" : throw new InvalidOperationException("no audio arrived");
        });

        Check("Installed apps", () =>
        {
            var timer = Stopwatch.StartNew();
            var catalog = new AppCatalog();
            var apps = catalog.All();
            var finds = new[] { "notepad", "calculator", "chrome", "edge", "file explorer", "settings", "vs code", "terminal" }
                .Select(name => $"{name} → {catalog.Find(name)?.Name ?? "(none)"}");
            return $"{apps.Count} apps in {timer.ElapsedMilliseconds} ms; {string.Join("; ", finds)}";
        });

        Check("Volume control", () => $"{SystemControl.GetVolume()}%");
        Check("Theme", () => SystemControl.IsDarkMode() ? "dark" : "light");

        Check("Window in front", () =>
        {
            var app = ForegroundApp.Current();
            return $"{app.Process} ({app.Kind}); {WindowTools.TaskbarWindows().Count} taskbar windows";
        });

        Check("Reading buttons (UI Automation)", () =>
        {
            var window = Native();
            var timer = Stopwatch.StartNew();
            var elements = ScreenElements.Find(window);
            return $"{elements.Count} clickable elements in the front window, {timer.ElapsedMilliseconds} ms";
        });

        Check("Keyboard hook", () =>
        {
            using var hook = new KeyboardHook(() => Settings.DefaultKey, () => false);
            return hook.Installed ? "installs" : throw new InvalidOperationException("could not install");
        });

        Check("Encryption (DPAPI)", () =>
        {
            var protector = new DpapiProtector();
            var cipher = protector.Protect("round trip"u8.ToArray());
            return System.Text.Encoding.UTF8.GetString(protector.Unprotect(cipher)) == "round trip"
                ? "round trip works"
                : throw new InvalidOperationException("mismatch");
        });

        return failures == 0 ? 0 : 1;

        nint Native() => ForegroundApp.Current().Window;

        void Check(string name, Func<string> check)
        {
            try
            {
                Console.WriteLine($"ok    {name}: {check()}");
            }
            catch (Exception e)
            {
                failures++;
                Console.WriteLine($"FAIL  {name}: {e.GetType().Name}: {e.Message}");
            }
        }
    }
}
