using System.Diagnostics;
using Nova.Engine.Reasoning;
using Nova.Engine.Speech;

namespace Nova.Cli;

/// <summary>Lists the graphics cards, and tries a model on the one named.</summary>
internal static class Gpus
{
    /// <summary>The NVIDIA add-on: where it stands, and downloading or removing it.</summary>
    public static async Task<int> Cuda(string[] args)
    {
        if (args is ["install"])
        {
            var last = "";
            await CudaBackend.InstallAsync(new Progress<DownloadProgress>(p =>
            {
                var line = Ui(p);
                if (line != last) Console.Write("\r" + line + "   ");
                last = line;
            }));
            Console.WriteLine();
        }
        else if (args is ["remove"])
        {
            CudaBackend.Remove();
        }

        Console.WriteLine($"Add-on: {(CudaBackend.IsInstalled ? "downloaded" : "not downloaded")} ({CudaBackend.Root})");
        Console.WriteLine($"NVIDIA driver supports CUDA: {(CudaBackend.DriverVersion == 0 ? "no NVIDIA driver found" : CudaBackend.DriverName)}");
        Console.WriteLine($"Would be used: {(CudaBackend.Wanted ? "yes" : "no")} (switched on: {CudaBackend.Enabled}, driver can run it: {CudaBackend.DriverCanRun})");
        return 0;

        static string Ui(DownloadProgress p) => p.Stage == "Downloading"
            ? $"Downloading {p.Received / 1_048_576} of {p.Total / 1_048_576} MB"
            : p.Stage + "...";
    }

    public static int Run(string[] args)
    {
        var timer = Stopwatch.StartNew();
        var cards = GraphicsCards.List();
        Console.WriteLine($"{cards.Count} graphics device(s), found in {timer.ElapsedMilliseconds} ms " +
                          $"({(GraphicsCards.UsingCuda ? "through NVIDIA CUDA" : "not through CUDA")}):");
        foreach (var card in cards)
            Console.WriteLine($"  {card.Id,-8} {card.Name}  ({(card.Integrated ? "integrated" : "dedicated")}, {card.Bytes / 1_048_576.0 / 1024:0.0} GB)");
        Console.WriteLine("Automatic would use: " + string.Join(", ", GraphicsCards.Automatic(cards).Select(c => c.Name)));
        if (args.Length == 0) return 0;

        var wanted = string.Join(' ', args);
        var model = ModelPack.Reasoners.FirstOrDefault(ModelManager.IsInstalled);
        if (model is null) return 1;
        using var reasoner = new LocalReasoner(() => model, useGraphics: () => !wanted.Equals("cpu", StringComparison.OrdinalIgnoreCase),
            device: () => wanted.Equals("cpu", StringComparison.OrdinalIgnoreCase) ? "" : wanted);
        timer.Restart();
        reasoner.PrepareAsync().Wait();
        Console.WriteLine($"{model.Title} loaded in {timer.Elapsed.TotalSeconds:0.0} s: " +
                          (reasoner.Loaded ? (reasoner.OnGraphics ? "on " + string.Join(" + ", reasoner.LoadedOn) : "on the processor") : "not loaded: " + reasoner.Problem));
        return reasoner.Loaded ? 0 : 1;
    }
}
