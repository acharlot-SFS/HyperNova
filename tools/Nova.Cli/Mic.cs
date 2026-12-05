using System.Diagnostics;
using Nova.Engine.Audio;

namespace Nova.Cli;

/// <summary>Times how long a microphone takes to open and to deliver its first sound: the wait after the button goes down.</summary>
public static class Mic
{
    public static int Run(string[] args)
    {
        var names = MicCapture.DeviceNames();
        Console.WriteLine("Microphones:");
        for (var i = 0; i < names.Count; i++) Console.WriteLine($"  {i}: {names[i]}");

        // No name: the Windows default. A name or part of one picks that device.
        var wanted = args.FirstOrDefault(a => !a.StartsWith("--"));
        var name = wanted is null ? "" : names.FirstOrDefault(n => n.Contains(wanted, StringComparison.OrdinalIgnoreCase)) ?? wanted;
        var pause = args.Contains("--hot") ? 300 : 3000;
        Console.WriteLine($"\nTiming: {(name == "" ? "Windows default" : name)}, closed for {pause} ms between tries");

        var opens = new List<long>();
        var firsts = new List<long>();
        for (var run = 1; run <= 6; run++)
        {
            using var mic = new MicCapture();
            var first = new ManualResetEventSlim();
            var watch = Stopwatch.StartNew();
            long firstAt = -1;
            long soundAt = -1;
            mic.Samples += s =>
            {
                // What Nova waits for before showing that it is listening: more than silence.
                if (soundAt < 0 && s.Any(v => Math.Abs(v) > 2.5f / 32768)) soundAt = watch.ElapsedMilliseconds;
                if (firstAt >= 0) return;
                firstAt = watch.ElapsedMilliseconds;
                first.Set();
            };
            try { mic.Start(name); }
            catch (Exception e) { Console.WriteLine("  could not open: " + e.Message); return 1; }
            var opened = watch.ElapsedMilliseconds;
            first.Wait(5000);
            Thread.Sleep(1300); // as long as Nova gives a microphone to wake
            var heard = soundAt >= 0 ? $"{soundAt} ms" : "never (only silence in 1.3 s)";
            Console.WriteLine($"  try {run}: opened in {opened} ms, audio began after {firstAt} ms, more than silence after {heard}");
            if (run > 1) { opens.Add(opened); firsts.Add(soundAt >= 0 ? soundAt : 1300); }
            mic.Stop();
            Thread.Sleep(pause);
        }

        Console.WriteLine($"\nAfter the first try: open {opens.Average():0} ms, more than silence {firsts.Average():0} ms on average");
        return 0;
    }
}
