using System.Runtime.InteropServices;
using LLama.Native;

namespace Nova.Engine.Reasoning;

/// <summary>A graphics device a language model can run on.</summary>
/// <param name="Id">What llama.cpp calls it, such as "Vulkan0". It can change when cards are added or removed.</param>
/// <param name="Name">What the driver calls it: stable, so this is what a choice is remembered by.</param>
/// <param name="Integrated">It shares the computer's own memory instead of having some of its own.</param>
/// <param name="Bytes">Its memory, or what it can use of the computer's if it shares.</param>
public sealed record GraphicsCard(string Id, string Name, bool Integrated, long Bytes)
{
    /// <summary>An NVIDIA card, which can run the models its own way: see <see cref="CudaBackend"/>.</summary>
    public bool Nvidia => Name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase);

    /// <summary>It is being run through NVIDIA's CUDA rather than Vulkan.</summary>
    public bool OnCuda => Id.StartsWith("CUDA", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Which graphics devices there are, as the library that runs the models sees them.</summary>
public static partial class GraphicsCards
{
    // llama.cpp's device kinds.
    private const int Gpu = 1, IntegratedGpu = 2;

    private static readonly Lock Gate = new();
    private static IReadOnlyList<GraphicsCard>? _found;

    /// <summary>What <see cref="List"/> found, or null if it has not been asked yet.</summary>
    public static IReadOnlyList<GraphicsCard>? Cached
    {
        get
        {
            lock (Gate) return _found;
        }
    }

    /// <summary>
    /// The cards found, empty if none or if the library cannot be loaded. The first call loads the
    /// library, which takes a moment, so it belongs off the window's thread. The answer is kept.
    /// </summary>
    public static IReadOnlyList<GraphicsCard> List()
    {
        lock (Gate)
        {
            if (_found is not null) return _found;
            // So that the library's own chatter is silenced before it starts.
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(LocalReasoner).TypeHandle);

            var cards = new List<GraphicsCard>();
            try
            {
                var count = (int)NativeApi.ggml_backend_dev_count();
                for (var i = 0; i < count; i++)
                {
                    var device = NativeApi.ggml_backend_dev_get((UIntPtr)i);
                    var kind = Kind(device);
                    if (kind is not (Gpu or IntegratedGpu)) continue;

                    Memory(device, out _, out var total);
                    cards.Add(new GraphicsCard(
                        Marshal.PtrToStringUTF8(NativeApi.ggml_backend_dev_name(device)) ?? $"Device{i}",
                        Marshal.PtrToStringUTF8(Description(device)) ?? $"Graphics device {i + 1}",
                        kind == IntegratedGpu,
                        (long)total));
                }
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or TypeInitializationException
                                          or BadImageFormatException or SEHException)
            {
                Log.Error("Listing the graphics cards failed with " + e.GetType().Name);
                cards.Clear();
            }

            Log.Info("Graphics devices: " + (cards.Count == 0 ? "none" : string.Join("; ", cards.Select(c => $"{c.Id} {c.Name}"))));
            return _found = cards;
        }
    }

    /// <summary>Says which cards there are without asking the library. For the screenshot tool, so its pictures do not depend on the computer.</summary>
    public static void Pretend(IReadOnlyList<GraphicsCard> cards)
    {
        lock (Gate) _found = cards;
    }

    /// <summary>The models run through NVIDIA's CUDA this time, not Vulkan. Known once the cards have been listed.</summary>
    public static bool UsingCuda => Cached?.Any(c => c.OnCuda) == true;

    /// <summary>
    /// The cards llama.cpp uses when none is chosen: every dedicated one, or else the first
    /// integrated one.
    /// </summary>
    public static IReadOnlyList<GraphicsCard> Automatic(IReadOnlyList<GraphicsCard> cards)
    {
        var dedicated = cards.Where(c => !c.Integrated).ToList();
        return dedicated.Count > 0 ? dedicated : [.. cards.Take(1)];
    }

    /// <summary>The card called <paramref name="name"/>, or null for none or for an empty name.</summary>
    public static GraphicsCard? Named(IReadOnlyList<GraphicsCard> cards, string? name) =>
        string.IsNullOrEmpty(name) ? null : cards.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

    // The part of llama.cpp that LLamaSharp does not wrap. Its library is already loaded by the time
    // a device exists, so asking for it by name finds that one.
    [LibraryImport("ggml-base", EntryPoint = "ggml_backend_dev_description")]
    private static partial nint Description(nint device);

    [LibraryImport("ggml-base", EntryPoint = "ggml_backend_dev_type")]
    private static partial int Kind(nint device);

    [LibraryImport("ggml-base", EntryPoint = "ggml_backend_dev_memory")]
    private static partial void Memory(nint device, out nuint free, out nuint total);
}
