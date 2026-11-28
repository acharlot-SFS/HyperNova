using System.Diagnostics;
using System.Security.Cryptography;

namespace Nova.Engine.Speech;

/// <summary>A further file of a model published in several pieces.</summary>
public sealed record ModelPart(string Url, long Bytes, string Sha256, string File);

/// <summary>A downloadable open model, pinned by SHA-256.</summary>
public sealed record ModelPack(
    string Id, string Title, string Url, long Bytes, string Sha256, bool Archive, string Folder, string[] Files)
{
    private const string Releases = "https://github.com/k2-fsa/sherpa-onnx/releases/download/";

    private static readonly string[] TransducerFiles = ["encoder.int8.onnx", "decoder.int8.onnx", "joiner.int8.onnx", "tokens.txt"];

    public static readonly ModelPack ParakeetEnglish = new(
        "parakeet-v2", "English (Parakeet TDT 0.6B v2)",
        Releases + "asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-v2-int8.tar.bz2", 482_468_385,
        "6fc4426b54aa549a0019b8a75b8dea59164e71790a37ac56a045ad57f915f714",
        true, "sherpa-onnx-nemo-parakeet-tdt-0.6b-v2-int8", TransducerFiles);

    public static readonly ModelPack ParakeetMultilingual = new(
        "parakeet-v3", "25 languages (Parakeet TDT 0.6B v3)",
        Releases + "asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2", 487_170_055,
        "1495e91b59d7fc53ddca91f3431758ec99f8fa253fdb0e1e851be0f72b14b0f9",
        true, "sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8", TransducerFiles);

    /// <summary>About a fifth the size, for computers short of memory. English only.</summary>
    public static readonly ModelPack ParakeetSmall = new(
        "parakeet-110m", "English, light (Parakeet TDT 110M)",
        Releases + "asr-models/sherpa-onnx-nemo-parakeet_tdt_transducer_110m-en-36000-int8.tar.bz2", 108_035_095,
        "f628312e9fdf8686374cb01a69425c41732529d540860311f16f37cbc32cfe9b",
        true, "sherpa-onnx-nemo-parakeet_tdt_transducer_110m-en-36000-int8", TransducerFiles);

    /// <summary>
    /// Between the light and standard models in size. Used here for English only. It writes words
    /// that were never said when given noise, so it is only ever given what sounds like speech.
    /// </summary>
    public static readonly ModelPack Canary = new(
        "canary-180m", "English, middle (Canary 180M Flash)",
        Releases + "asr-models/sherpa-onnx-nemo-canary-180m-flash-en-es-de-fr-int8.tar.bz2", 153_692_328,
        "7a38ed8b13f014ad632b09ff8d22e0c6f1359dd046af9235d281dfae841b9ab9",
        true, "sherpa-onnx-nemo-canary-180m-flash-en-es-de-fr-int8", ["encoder.int8.onnx", "decoder.int8.onnx", "tokens.txt"]);

    public static readonly ModelPack Vad = new(
        "vad", "Speech detector (Silero VAD)",
        Releases + "asr-models/silero_vad.onnx", 643_854,
        "9e2449e1087496d8d4caba907f23e0bd3f78d91fa552479bb9c23ac09cbb1fd6",
        false, "vad", ["silero_vad.onnx"]);

    public static readonly ModelPack Reasoner = new(
        "reasoner", "Qwen2.5 1.5B",
        "https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF/resolve/91cad51170dc346986eccefdc2dd33a9da36ead9/qwen2.5-1.5b-instruct-q4_k_m.gguf",
        1_117_320_736, "6a1a2eb6d15622bf3c96857206351ba97e1af16c30d7a74ee38970e434e9407e",
        false, "qwen2.5-1.5b-instruct", ["qwen2.5-1.5b-instruct-q4_k_m.gguf"]);

    public static readonly ModelPack Reasoner3B = new(
        "reasoner-3b", "Qwen2.5 3B",
        "https://huggingface.co/Qwen/Qwen2.5-3B-Instruct-GGUF/resolve/7dabda4d13d513e3e842b20f0d435c732f172cbe/qwen2.5-3b-instruct-q4_k_m.gguf",
        2_104_932_768, "626b4a6678b86442240e33df819e00132d3ba7dddfe1cdc4fbb18e0a9615c62d",
        false, "qwen2.5-3b-instruct", ["qwen2.5-3b-instruct-q4_k_m.gguf"]);

    // llama.cpp is given the first piece and finds the second beside it.
    public static readonly ModelPack Reasoner7B = new(
        "reasoner-7b", "Qwen2.5 7B",
        Qwen7B + "qwen2.5-7b-instruct-q4_k_m-00001-of-00002.gguf",
        3_993_201_344, "dfce12e3862a5283ccfb88221b48480e58745165de856439950d0f22590580db",
        false, "qwen2.5-7b-instruct",
        ["qwen2.5-7b-instruct-q4_k_m-00001-of-00002.gguf", "qwen2.5-7b-instruct-q4_k_m-00002-of-00002.gguf"])
    {
        More =
        [
            new(Qwen7B + "qwen2.5-7b-instruct-q4_k_m-00002-of-00002.gguf", 689_872_288,
                "539cf93f78e887edea1c04e2d7d8cdaca9d01dae9c9025bcb8accbe29df3d72a",
                "qwen2.5-7b-instruct-q4_k_m-00002-of-00002.gguf"),
        ],
    };

    private const string Qwen7B =
        "https://huggingface.co/Qwen/Qwen2.5-7B-Instruct-GGUF/resolve/bb5d59e06d9551d752d08b292a50eb208b07ab1f/";

    /// <summary>The language models on offer, smallest first.</summary>
    public static IReadOnlyList<ModelPack> Reasoners => [Reasoner, Reasoner3B, Reasoner7B];

    public static ModelPack ReasonerById(string? id) => Reasoners.FirstOrDefault(p => p.Id == id) ?? Reasoner;

    public IReadOnlyList<ModelPart> More { get; init; } = [];

    public long TotalBytes => Bytes + More.Sum(p => p.Bytes);

    /// <summary>The site the file comes from, for telling the user.</summary>
    public string Source => new Uri(Url).Host;

    /// <summary>
    /// The speech models on offer, lightest first, the many-language one last. Only the standard one,
    /// <see cref="ParakeetEnglish"/>, is ever downloaded without being asked for.
    /// </summary>
    public static IReadOnlyList<ModelPack> Recognizers => [ParakeetSmall, Canary, ParakeetEnglish, ParakeetMultilingual];

    /// <summary>
    /// The chosen speech model if it has been downloaded, otherwise the standard one: a choice
    /// never causes a download by itself.
    /// </summary>
    public static ModelPack ChosenRecognizer(string id) =>
        ModelManager.IsInstalled(Recognizer(id)) ? Recognizer(id) : ParakeetEnglish;

    public static ModelPack Recognizer(string id) => id == ParakeetMultilingual.Id ? ParakeetMultilingual
        : id == ParakeetSmall.Id ? ParakeetSmall
        : id == Canary.Id ? Canary
        : ParakeetEnglish;
}

public sealed record DownloadProgress(string Title, long Received, long Total, string Stage);

public static class ModelManager
{
    public static string FolderOf(ModelPack pack) => Path.Combine(AppPaths.Models, pack.Folder);

    public static string FileOf(ModelPack pack, int index = 0) => Path.Combine(FolderOf(pack), pack.Files[index]);

    public static bool IsInstalled(ModelPack pack) => pack.Files.All(f => File.Exists(Path.Combine(FolderOf(pack), f)));

    /// <summary>Downloads, verifies and unpacks a model. Safe to call again after a failure.</summary>
    public static async Task InstallAsync(ModelPack pack, IProgress<DownloadProgress>? progress = null, CancellationToken ct = default)
    {
        if (IsInstalled(pack)) return;

        if (pack.More.Count > 0)
        {
            // Each piece is downloaded and checked on its own, so a finished one is never fetched twice.
            var first = pack with { More = [], Files = [pack.Files[0]] };
            var rest = pack.More.Select((part, i) => pack with
            {
                Id = $"{pack.Id}-part{i + 2}", Url = part.Url, Bytes = part.Bytes, Sha256 = part.Sha256,
                Files = [part.File], More = [],
            });
            foreach (var piece in rest.Prepend(first)) await InstallAsync(piece, progress, ct);
            return;
        }

        Directory.CreateDirectory(AppPaths.Models);
        var download = Path.Combine(AppPaths.Models, pack.Id + ".download");

        await DownloadAsync(pack, download, progress, ct);

        progress?.Report(new DownloadProgress(pack.Title, pack.Bytes, pack.Bytes, "Checking"));
        await using (var stream = File.OpenRead(download))
        {
            var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
            if (hash != pack.Sha256)
            {
                stream.Close();
                File.Delete(download);
                throw new InvalidDataException($"The download of {pack.Title} did not match the published file, so it was removed. Try again.");
            }
        }

        if (pack.Archive)
        {
            progress?.Report(new DownloadProgress(pack.Title, pack.Bytes, pack.Bytes, "Unpacking"));
            await UnpackAsync(pack, download, ct);
            File.Delete(download);
        }
        else
        {
            Directory.CreateDirectory(FolderOf(pack));
            File.Move(download, FileOf(pack), overwrite: true);
        }

        if (!IsInstalled(pack)) throw new InvalidDataException($"{pack.Title} did not unpack completely.");
    }

    private static async Task DownloadAsync(ModelPack pack, string path, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("NovaVoice/1.0");

        var existing = File.Exists(path) ? new FileInfo(path).Length : 0;
        using var request = new HttpRequestMessage(HttpMethod.Get, pack.Url);
        if (existing > 0) request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(existing, null);

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.RequestedRangeNotSatisfiable) return; // already complete
        response.EnsureSuccessStatusCode();

        var resumed = response.StatusCode == System.Net.HttpStatusCode.PartialContent;
        if (!resumed) existing = 0;
        var total = existing + (response.Content.Headers.ContentLength ?? pack.Bytes - existing);

        await using var source = await response.Content.ReadAsStreamAsync(ct);
        await using var target = new FileStream(path, resumed ? FileMode.Append : FileMode.Create, FileAccess.Write);
        var buffer = new byte[1 << 17];
        var received = existing;
        var lastReport = Stopwatch.StartNew();
        int read;
        while ((read = await source.ReadAsync(buffer, ct)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), ct);
            received += read;
            if (lastReport.ElapsedMilliseconds < 200) continue;
            progress?.Report(new DownloadProgress(pack.Title, received, total, "Downloading"));
            lastReport.Restart();
        }
    }

    private static async Task UnpackAsync(ModelPack pack, string archive, CancellationToken ct)
    {
        var staging = Path.Combine(AppPaths.Models, pack.Id + ".unpack");
        if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        Directory.CreateDirectory(staging);

        // Windows ships bsdtar, which reads .tar.bz2.
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe"))
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardError = true,
            WorkingDirectory = staging,
        };
        start.ArgumentList.Add("-xf");
        start.ArgumentList.Add(archive);

        using var process = Process.Start(start) ?? throw new IOException("Could not start tar.exe.");
        var errors = await process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        if (process.ExitCode != 0) throw new IOException("Unpacking failed: " + errors.Trim());

        var unpacked = Path.Combine(staging, pack.Folder);
        if (Directory.Exists(FolderOf(pack))) Directory.Delete(FolderOf(pack), recursive: true);
        Directory.Move(unpacked, FolderOf(pack));
        Directory.Delete(staging, recursive: true);
    }
}
