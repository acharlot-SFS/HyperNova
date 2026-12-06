using System.Diagnostics;
using Nova.Cli;
using Nova.Engine;
using Nova.Engine.Speech;

return args.FirstOrDefault() switch
{
    "models" => await Models(args[1..]),
    "transcribe" => Transcribe(args[1..]),
    "doctor" => Diagnostics.Run(),
    "e2e" => EndToEnd.Run(),
    "live" => args.Length > 1 ? await LiveScenario.Run(args[1]) : Usage(),
    "think" => args.Length > 1 ? await Reasoning.Think(args[1..]) : Usage(),
    "choose" => args.Length > 1 ? await Choosing.Run(args[1]) : Usage(),
    "report" => args.Length > 2 ? await Report.Write(args[1], args[2..]) : Usage(),
    "bench" => Bench.Run(),
    "gpus" => Gpus.Run(args[1..]),
    "cuda" => await Gpus.Cuda(args[1..]),
    "mic" => Mic.Run(args[1..]),
    "libs" => Libraries.Run(args[1..]),
    "practice" => args.Length > 1 ? await Practice.Run(args[1]) : Usage(),
    "eval" => args.Length > 1
        ? await Reasoning.Evaluate(args[1], args.Length > 2 && int.TryParse(args[2], out var t) ? t : null,
            !args.Contains("--quiet"))
        : Usage(),
    _ => Usage(),
};

static int Usage()
{
    Console.WriteLine("""
        nova-cli: diagnostics for Nova Voice

          models                     show which models are installed
          models install <id|all>    download parakeet-v2, parakeet-v3, parakeet-110m, canary-180m, vad, reasoner[-qwen35-4b|-gemma4-e4b]
          transcribe <file.wav>...   transcribe recordings on this computer
          doctor                     check that Windows gives Nova what it needs (read only)
          e2e                        type and click for real, inside a test window only
          live <folder>              run the whole engine on test recordings (scripts\make-test-audio.ps1)
          think "<request>"...       what the on-device model makes of a request
          gpus [name]                list the graphics cards, and load a model on one (or "cpu")
          cuda [install|remove]      show, download or remove the NVIDIA add-on (NOVA_CUDA=0 turns it off)
          practice <folder>          check first-run practice reaches nothing outside its box (scripts\make-practice-audio.ps1)
          libs [--hijack]            check the speech runtime is Nova's own, not Windows' older copy
          mic [name] [--hot]         time how long a microphone takes to open and to deliver sound
          bench                      time each language model on the CPU and the graphics card
          eval <file.tsv> [threads]  score the model against acceptable answers
          report <out.md> <tsv>...   list every request, what Nova would do, and pass or fail
        """);
    return 1;
}

static async Task<int> Models(string[] args)
{
    ModelPack[] all = [ModelPack.Vad, ModelPack.ParakeetEnglish, ModelPack.ParakeetMultilingual, ModelPack.ParakeetSmall, ModelPack.Canary, .. ModelPack.Reasoners];

    if (args is ["install", var id])
    {
        // "all" is what a default setup needs; the multilingual model is opt-in.
        var wanted = id == "all"
            ? new[] { ModelPack.Vad, ModelPack.ParakeetEnglish }
            : all.Where(p => p.Id == id).ToArray();
        if (wanted.Length == 0) return Usage();

        foreach (var pack in wanted)
        {
            var last = "";
            var progress = new Progress<DownloadProgress>(p =>
            {
                var line = $"{p.Stage} {p.Title}: {p.Received * 100 / Math.Max(1, p.Total) / 10 * 10}%";
                if (line != last) Console.WriteLine(last = line);
            });
            await ModelManager.InstallAsync(pack, progress);
            Console.WriteLine($"Installed {pack.Id} (SHA-256 verified) in {ModelManager.FolderOf(pack)}");
        }

        return 0;
    }

    Console.WriteLine("Models folder: " + AppPaths.Models);
    foreach (var pack in all)
        Console.WriteLine($"  {pack.Id,-12} {(ModelManager.IsInstalled(pack) ? "installed" : "missing"),-10} {pack.Title}");
    return 0;
}

static int Transcribe(string[] files)
{
    if (files.Length == 0) return Usage();
    var watch = Stopwatch.StartNew();
    using var recognizer = new SpeechRecognizer(ModelPack.ParakeetEnglish);
    Console.WriteLine($"Model loaded in {watch.ElapsedMilliseconds} ms");

    foreach (var file in files)
    {
        var samples = Wav.Read(file);
        watch.Restart();
        var text = recognizer.Transcribe(samples);
        var seconds = samples.Length / (double)SpeechRecognizer.SampleRate;
        Console.WriteLine($"{Path.GetFileName(file)} ({seconds:0.0}s audio, {watch.ElapsedMilliseconds} ms): {text}");
    }

    return 0;
}
