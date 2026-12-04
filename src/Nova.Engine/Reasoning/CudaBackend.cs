using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using LLama.Abstractions;
using LLama.Native;
using Nova.Engine.Speech;

namespace Nova.Engine.Reasoning;

/// <summary>
/// NVIDIA's own way of running the models, which is usually quicker on their cards than the Vulkan
/// route that suits every make of card. It is an optional, large download kept beside the models. The
/// library that runs the models is chosen once, as Nova starts, so a change only shows after a restart.
///
/// The order tried is CUDA, then Vulkan, then the processor, so an add-on that cannot run here
/// (an old driver, say) costs nothing.
/// </summary>
public static class CudaBackend
{
    /// <summary>One archive, checked against a hash its publisher gives, with the files to take from it.</summary>
    private sealed record Part(string Url, long Bytes, string Hash, bool Base64Sha512, string[] Entries);

    private const string Nvidia = "https://developer.download.nvidia.com/compute/cuda/redist/";

    // Everything is pinned. LLamaSharp's CUDA 12 build is of the same release as its other libraries and
    // is the one nuget.org publishes. It was built with CUDA 12.4 but is run with NVIDIA's 12.8 libraries,
    // which an older build can use, and which are the ones that know the newest cards. The hashes
    // for the NVIDIA files are the ones in its published manifest, redistrib_12.8.1.json.
    private static readonly Part[] Parts =
    [
        new("https://api.nuget.org/v3-flatcontainer/llamasharp.backend.cuda12.windows/0.30.0/llamasharp.backend.cuda12.windows.0.30.0.nupkg",
            238_752_959, "DrpCYTf7g2JG+/M5XaHKK3ZfRzrFeaJp2oW6piIlI7QdMmfjkx5C+AFGKEyQQFfy1jK8MlR0K1iVwCHFogdx6g==", true,
            [.. new[] { "ggml-base.dll", "ggml-cuda.dll", "ggml.dll", "llama.dll", "mtmd.dll" }
                .Select(f => "LLamaSharpRuntimes/win-x64/native/cuda12/" + f)]),
        new(Nvidia + "cuda_cudart/windows-x86_64/cuda_cudart-windows-x86_64-12.8.90-archive.zip",
            3_037_735, "4a39058fd8519444a81cfc7ae055d136f48d1a31ffa41ae255b35b2edd61e13b", false,
            ["cuda_cudart-windows-x86_64-12.8.90-archive/bin/cudart64_12.dll"]),
        new(Nvidia + "libcublas/windows-x86_64/libcublas-windows-x86_64-12.8.4.1-archive.zip",
            563_660_944, "57a470112cec7e112c95253dde8b3c7184d795dbd92b0bde77a4cb7f8c94c8aa", false,
            [.. new[] { "cublas64_12.dll", "cublasLt64_12.dll" }.Select(f => "libcublas-windows-x86_64-12.8.4.1-archive/bin/" + f)]),
    ];

    /// <summary>Changes when what is pinned does, so that an older download is seen as out of date.</summary>
    private const string Version = "llamasharp-0.30.0+cuda-12.8.1";

    /// <summary>The size of the download.</summary>
    public static readonly long Bytes = Parts.Sum(p => p.Bytes);

    /// <summary>About what it takes on disk once unpacked.</summary>
    public const long UnpackedBytes = 1_340_000_000;

    private const string Title = "NVIDIA speed-up";
    private const string Marker = "complete.txt";

    // CUDA 12 reports as 12000 and up.
    private const int FirstCuda12 = 12000;

    private static readonly string[] Files = [.. Parts.SelectMany(p => p.Entries).Select(e => Path.GetFileName(e))];

    /// <summary>The folder holding what LLamaSharp looks for: runtimes\win-x64\native\cuda12.</summary>
    public static string Root => Path.Combine(AppPaths.Models, "add-ons", "cuda12");

    private static string Staging => Root + ".unpack";

    private static string DownloadOf(int part) => Path.Combine(AppPaths.Models, $"cuda12-{part}.download");

    private static string Libraries(string root) => Path.Combine(root, "runtimes", "win-x64", "native", "cuda12");

    /// <summary>
    /// Whether to use the add-on, if it is here and the driver can run it. Set before the first model
    /// is loaded. NOVA_CUDA=0 turns it off; NOVA_CUDA=force tries it even without a driver that says it can.
    /// </summary>
    public static bool Enabled { get; set; } = Environment.GetEnvironmentVariable("NOVA_CUDA") != "0";

    private static bool Forced => Environment.GetEnvironmentVariable("NOVA_CUDA") == "force";

    /// <summary>It was offered to the library as the first choice this time Nova started.</summary>
    public static bool Tried { get; private set; }

    /// <summary>The add-on has been downloaded and unpacked, and is the version this Nova expects.</summary>
    public static bool IsInstalled
    {
        get
        {
            try
            {
                return File.ReadAllText(Path.Combine(Root, Marker)) == Version &&
                       Files.All(f => File.Exists(Path.Combine(Libraries(Root), f)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    private static int? _driver;

    /// <summary>
    /// The newest CUDA the NVIDIA driver supports, as a number such as 12040 for 12.4; 0 when there is
    /// no NVIDIA driver. Asked of the driver itself, which needs no CUDA toolkit to be installed.
    /// </summary>
    public static int DriverVersion => _driver ??= Ask();

    private static unsafe int Ask()
    {
        try
        {
            if (!NativeLibrary.TryLoad("nvcuda.dll", out var library)) return 0;
            try
            {
                if (!NativeLibrary.TryGetExport(library, "cuDriverGetVersion", out var export)) return 0;
                var version = 0;
                return ((delegate* unmanaged<int*, int>)export)(&version) == 0 ? version : 0;
            }
            finally
            {
                NativeLibrary.Free(library);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return 0;
        }
    }

    /// <summary>The NVIDIA driver on this computer can run CUDA 12 software.</summary>
    public static bool DriverCanRun => DriverVersion >= FirstCuda12 || Forced;

    /// <summary>The driver's CUDA version as people write it, such as "12.4"; empty if there is none.</summary>
    public static string DriverName => DriverVersion == 0 ? "" : $"{DriverVersion / 1000}.{DriverVersion % 1000 / 10}";

    /// <summary>The add-on is here, switched on, and the driver can run it: so it goes first.</summary>
    public static bool Wanted => Enabled && IsInstalled && DriverCanRun;

    /// <summary>Hands the library the choice of what to try, and where to look. Must come before it loads.</summary>
    internal static void Prepare() =>
        NativeLibraryConfig.All.WithSelectingPolicy(new Order()).WithSearchDirectory(Root);

    // The library's own order, with CUDA put first when it is wanted.
    private sealed class Order : INativeLibrarySelectingPolicy
    {
        private static readonly DefaultNativeLibrarySelectingPolicy Usual = new();
        private static int _reported;

        public IEnumerable<INativeLibrary> Apply(NativeLibraryConfig.Description description, SystemInfo systemInfo,
            NativeLogConfig.LLamaLogCallback? logCallback)
        {
            if (Interlocked.Exchange(ref _reported, 1) == 0)
                Log.Info($"NVIDIA add-on: {(Enabled ? "on" : "off")}, {(IsInstalled ? "downloaded" : "not downloaded")}, " +
                         $"driver CUDA {(DriverVersion == 0 ? "none" : DriverName)}" + (Forced ? ", forced" : ""));

            if (Wanted)
            {
                Tried = true;
                yield return new NativeLibraryWithCuda(12, description.Library, description.AvxLevel, skipCheck: true);
            }

            // Not the library's own CUDA attempt as well: it only looks where the add-on is not.
            foreach (var library in Usual.Apply(description with { UseCuda = false }, systemInfo, logCallback))
                yield return library;
        }
    }

    /// <summary>
    /// Downloads, checks and unpacks the add-on. Safe to call again after a failure: what was finished is
    /// kept, and a part-finished download carries on.
    /// </summary>
    public static async Task InstallAsync(IProgress<DownloadProgress>? progress = null, CancellationToken ct = default)
    {
        if (IsInstalled) return;

        Directory.CreateDirectory(AppPaths.Models);
        RequireRoomFor(Bytes + UnpackedBytes);

        var target = Libraries(Staging);
        Directory.CreateDirectory(target);

        long before = 0;
        for (var index = 0; index < Parts.Length; index++)
        {
            var part = Parts[index];
            var done = Path.Combine(Staging, $"part{index}.ok");
            if (!File.Exists(done))
            {
                var download = DownloadOf(index);
                await FetchAsync(part, download, before, progress, ct);

                progress?.Report(new DownloadProgress(Title, before + part.Bytes, Bytes, "Checking"));
                await CheckAsync(part, download, ct);

                progress?.Report(new DownloadProgress(Title, before + part.Bytes, Bytes, "Unpacking"));
                await Task.Run(() => Extract(part, download, target), ct);
                File.WriteAllText(done, "");
                File.Delete(download);
            }

            before += part.Bytes;
        }

        File.WriteAllText(Path.Combine(Staging, Marker), Version);
        if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
        Directory.Move(Staging, Root);

        if (!IsInstalled) throw new InvalidDataException("The add-on did not unpack completely.");
    }

    // The hash is of the whole file, so a download that was cut short or changed is not used.
    private static async Task CheckAsync(Part part, string download, CancellationToken ct)
    {
        await using var stream = File.OpenRead(download);
        var hash = part.Base64Sha512
            ? Convert.ToBase64String(await SHA512.HashDataAsync(stream, ct))
            : Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
        if (hash == part.Hash) return;

        stream.Close();
        File.Delete(download);
        throw new InvalidDataException("A download did not match the published file, so it was removed. Try again.");
    }

    /// <summary>
    /// Takes the library files out of an archive and puts them side by side in <paramref name="target"/>.
    /// Only the files named in the part are taken, whatever else the archive holds.
    /// </summary>
    private static void Extract(Part part, string archive, string target)
    {
        using var zip = ZipFile.OpenRead(archive);
        foreach (var name in part.Entries)
        {
            var entry = zip.GetEntry(name) ?? throw new InvalidDataException($"{Path.GetFileName(name)} is missing from the download.");
            entry.ExtractToFile(Path.Combine(target, Path.GetFileName(name)), overwrite: true);
        }
    }

    /// <summary>Deletes the add-on, and anything part-finished. It cannot be while this copy of Nova is using it.</summary>
    public static void Remove()
    {
        if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
        if (Directory.Exists(Staging)) Directory.Delete(Staging, recursive: true);
        for (var index = 0; index < Parts.Length; index++) File.Delete(DownloadOf(index));
    }

    private static void RequireRoomFor(long bytes)
    {
        try
        {
            var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(AppPaths.Models))!).AvailableFreeSpace;
            if (free < bytes)
                throw new IOException($"There is not enough free disk space: about {Math.Ceiling(bytes / 1e9):0.#} GB is needed.");
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException)
        {
            // A place whose space cannot be asked: carry on and let a full disk say so.
        }
    }

    // Carries on from a part-finished download, as the models do. Progress is over all the parts.
    private static async Task FetchAsync(Part part, string path, long before, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("NovaVoice/1.0");

        var existing = File.Exists(path) ? new FileInfo(path).Length : 0;
        if (existing > part.Bytes) existing = 0; // not what it should be: start over
        using var request = new HttpRequestMessage(HttpMethod.Get, part.Url);
        if (existing > 0) request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(existing, null);

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.RequestedRangeNotSatisfiable) return; // already complete
        response.EnsureSuccessStatusCode();

        var resumed = response.StatusCode == System.Net.HttpStatusCode.PartialContent;
        if (!resumed) existing = 0;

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
            progress?.Report(new DownloadProgress(Title, before + received, Bytes, "Downloading"));
            lastReport.Restart();
        }
    }
}
