using System.Runtime.InteropServices;
using Nova.Engine.Speech;

namespace Nova.Cli;

/// <summary>
/// Checks that the speech runtime is Nova's own and never Windows' older copy in System32.
/// With --hijack the Windows copy is let in first, as it was in the crashes, and Nova must refuse
/// to go on instead of crashing.
/// </summary>
internal static class Libraries
{
    public static int Run(string[] args)
    {
        if (args.Contains("--hijack"))
        {
            var windows = Path.Combine(Environment.SystemDirectory, "onnxruntime.dll");
            Console.WriteLine(File.Exists(windows) ? "Letting Windows' own onnxruntime.dll in first…" : "This Windows has no onnxruntime.dll of its own; nothing to let in.");
            if (File.Exists(windows)) NativeLibrary.Load(windows);
        }

        try
        {
            SpeechLibraries.Ensure(TimeSpan.FromSeconds(3));
            Console.WriteLine("ok    Nova's own onnxruntime.dll is the one in use");
            return args.Contains("--hijack") ? 1 : 0;
        }
        catch (Exception e) when (e is InvalidOperationException or IOException)
        {
            Console.WriteLine((args.Contains("--hijack") ? "ok    refused instead of crashing: " : "FAIL  ") + e.Message);
            return args.Contains("--hijack") ? 0 : 1;
        }
    }
}
