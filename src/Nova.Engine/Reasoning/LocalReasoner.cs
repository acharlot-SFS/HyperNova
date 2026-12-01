using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using LLama;
using LLama.Common;
using LLama.Native;
using LLama.Sampling;
using Nova.Core.Intents;
using Nova.Engine.Speech;

namespace Nova.Engine.Reasoning;

/// <summary>Works out which command a request means.</summary>
public interface ICommandInterpreter : IDisposable
{
    /// <summary>Which model it is, for finding its keyword.</summary>
    string Id => "";

    /// <summary>What to call it on the marker.</summary>
    string Name => "the model";

    /// <summary>The model is downloaded and has not failed to load.</summary>
    bool Available { get; }

    /// <summary>Loads the model in the background. Safe to call repeatedly.</summary>
    Task PrepareAsync();

    /// <summary>A reply in the <see cref="IntentCode"/> language, or null if none could be had in time.</summary>
    string? Interpret(string request, TimeSpan timeout);

    /// <summary>Frees the memory until next needed.</summary>
    void Unload();
}

/// <summary>Picks which of several things on screen a description means.</summary>
public interface IItemChooser
{
    /// <summary>The index into <paramref name="items"/>, or null when none fits.</summary>
    int? Choose(string description, IReadOnlyList<string> items, TimeSpan timeout);
}

/// <summary>Picks, from a picture with numbers on it, the one that does what was asked.</summary>
public interface IImageChooser
{
    /// <summary>The model can be given pictures, and the extra file for that is here.</summary>
    bool CanSee { get; }

    /// <summary>
    /// What the request means given the window: "press N", a command in the <see cref="IntentCode"/>
    /// language, "none", or null if no answer could be had. <paramref name="labels"/> are what the
    /// numbered things are called, in order, empty for those with no name.
    /// </summary>
    string? Decide(byte[] png, string request, string app, IReadOnlyList<string> labels, TimeSpan timeout);
}

/// <summary>
/// A language model running inside this process, on the graphics card where there is one that
/// can be used and otherwise on the CPU. No server, no network. The model reads the instructions once; each request then only costs the
/// handful of words that were said and the few the model replies with.
/// </summary>
public sealed class LocalReasoner : ICommandInterpreter, IItemChooser, IImageChooser
{
    private const int ChoosingContextSize = 3072;
    private const string ChoosingInstructions =
        "<|im_start|>system\nThe user describes one thing on their screen. Reply with the exact name of the item they mean. " +
        "Reply none if nothing listed is what they describe.<|im_end|>\n" +
        "<|im_start|>user\nScreen: Home; Checkout; Help centre\nThey want: pay for my stuff<|im_end|>\n" +
        "<|im_start|>assistant\nCheckout<|im_end|>\n" +
        "<|im_start|>user\nScreen: Inbox; Sports news\nThey want: a photo of a horse<|im_end|>\n" +
        "<|im_start|>assistant\nnone<|im_end|>\n";

    private const string CheckingInstructions =
        "<|im_start|>system\nSay whether pressing the item does what the person wants. Reply yes or no.<|im_end|>\n" +
        "<|im_start|>user\nThey want: pay for my stuff\nItem: Checkout<|im_end|>\n<|im_start|>assistant\nyes<|im_end|>\n" +
        "<|im_start|>user\nThey want: tell me a story\nItem: Checkout<|im_end|>\n<|im_start|>assistant\nno<|im_end|>\n" +
        "<|im_start|>user\nThey want: read about football\nItem: Sports news<|im_end|>\n<|im_start|>assistant\nyes<|im_end|>\n" +
        "<|im_start|>user\nThey want: a photo of a horse\nItem: Inbox<|im_end|>\n<|im_start|>assistant\nno<|im_end|>\n";

    private LLamaContext? _choosing;
    private MtmdWeights? _eyes;
    private LLamaContext? _looking;
    private LLamaContext.State? _instructionsSeen;
    private int _lookingPrefix;
    private const int LookingContextSize = 4096;
    private const int ContextSize = 2048;
    private const int LongestReply = 48;

    private readonly Lock _gate = new();
    private readonly int _threads;
    private LLamaWeights? _weights;
    private LLamaContext? _context;
    private int _prefixLength;
    private bool _disposed;

    static LocalReasoner()
    {
        // llama.cpp prints pages of detail to the console otherwise. Must be set before it loads.
        // The one thing kept from it is the name of the graphics card it found.
        try
        {
            NativeLibraryConfig.All.WithLogCallback((level, message) =>
            {
                if (GraphicsLine.Match(message) is { Success: true } found) Graphics ??= found.Groups[1].Value.Trim();
            });
        }
        catch (InvalidOperationException) { }
    }

    // "ggml_vulkan: 0 = AMD Radeon(TM) 880M Graphics (AMD proprietary driver) | uma: 1 | ..."
    private static readonly Regex GraphicsLine = new(@"ggml_vulkan: 0 = (.+?) \(", RegexOptions.Compiled);

    // Set once the graphics card has failed, so it is not tried again until Nova restarts.
    private static volatile bool _graphicsFailed;

    /// <summary>The graphics card llama.cpp found, once a model has been loaded; null if none.</summary>
    public static string? Graphics { get; private set; }

    private readonly Func<bool> _useGraphics;

    /// <summary>Whether the loaded model is on the graphics card.</summary>
    public bool OnGraphics { get; private set; }

    private bool _loadedForGraphics; // what was asked for when it was loaded

    private readonly Func<ModelPack> _selected;
    private ModelPack? _loadedPack;
    private (ModelPack Pack, string Message)? _failure;

    public LocalReasoner(Func<ModelPack>? model = null, int? threads = null, Func<bool>? useGraphics = null)
    {
        _useGraphics = useGraphics ?? (static () => true);
        _selected = model ?? (() => ModelPack.Reasoner);
        // Half the logical processors is roughly the physical core count; more only adds contention.
        _threads = threads ?? Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
    }

    /// <summary>The model chosen to be used.</summary>
    public ModelPack Model => _selected();

    public string Id => Model.Id;

    public string Name => Model.ShortName;

    // Bigger models are given longer before Nova gives up on them.
    private double Slowness => _loadedPack is { } pack && pack.Id != ModelPack.Reasoner.Id ? 2 : 1;

    private LLamaContext.State? _instructionsRead; // for models that cannot forget just the request

    // The prompts are written in one chat format and rewritten for whichever model is loaded.
    private static string For(ModelPack pack, string prompt) => Chat.In(pack.Chat, prompt);

    /// <summary>Why the model cannot be used, or null.</summary>
    public string? Problem => _failure is { } f && f.Pack.Id == Model.Id ? f.Message : null;

    public bool Installed => ModelManager.IsInstalled(Model);

    public bool Available => Installed && Problem is null && !_disposed;

    public bool Loaded => _context is not null;

    public Task PrepareAsync() => Task.Run(() =>
    {
        lock (_gate) Load();
    });

    private bool Load()
    {
        var pack = Model;
        var graphics = _useGraphics() && !_graphicsFailed;
        if (_context is not null && _loadedPack?.Id == pack.Id && _loadedForGraphics == graphics) return true;
        Release(); // a different model, or a different processor, was chosen
        if (!Available) return false;
        if (graphics)
        {
            try
            {
                if (NativeApi.llama_supports_gpu_offload() && TryLoad(pack, graphics: true)) return true;
            }
            catch (Exception e)
            {
                Log.Error("Loading the language model on the graphics card", e);
                _graphicsFailed = true;
                Release();
            }
        }

        var loaded = TryLoad(pack, graphics: false);
        _loadedForGraphics = graphics; // so a card that cannot be used is not retried every request
        return loaded;
    }

    private ModelParams Parameters(ModelPack pack, int contextSize, bool graphics) => new(ModelManager.FileOf(pack))
    {
        ContextSize = (uint)contextSize,
        GpuLayerCount = graphics ? 999 : 0,
        Threads = _threads,
        BatchThreads = _threads,
        BatchSize = 512,
    };

    // On the graphics card a failure is thrown, for the caller to try the CPU instead.
    private bool TryLoad(ModelPack pack, bool graphics)
    {
        try
        {
            var parameters = Parameters(pack, ContextSize, graphics);
            _weights = LLamaWeights.LoadFromFile(parameters);
            var context = _weights.CreateContext(parameters);

            var prefix = context.Tokenize(For(pack, IntentPrompt.Prefix), addBos: false, special: true);
            if (prefix.Length > ContextSize - 256) throw new InvalidOperationException("The instructions are too long.");
            var batch = new LLamaBatch();
            for (var at = 0; at < prefix.Length; at += 512)
            {
                batch.Clear();
                var count = Math.Min(512, prefix.Length - at);
                batch.AddRange(prefix.AsSpan(at, count), at, LLamaSeqId.Zero, logitsLast: at + count == prefix.Length);
                Decode(context, batch);
            }

            _prefixLength = prefix.Length;
            if (pack.KeepsCopyOfInstructions) _instructionsRead = context.GetState();
            _context = context;
            _loadedPack = pack;
            _failure = null;
            OnGraphics = _loadedForGraphics = graphics;
            return true;
        }
        catch (Exception e) when (!graphics)
        {
            // Includes Windows refusing to load the native library.
            Log.Error("Loading the language model", e);
            _failure = (pack, e.Message.Contains("Application Control", StringComparison.OrdinalIgnoreCase)
                ? "Windows Smart App Control blocked the language model library"
                : "The language model could not be loaded");
            Release();
            return false;
        }
    }

    public string? Interpret(string request, TimeSpan timeout)
    {
        lock (_gate)
        {
            if (!Load()) return null;
            timeout *= Slowness;
            var timer = Stopwatch.StartNew();
            try
            {
                var context = _context!;
                // Forget the previous request but keep the instructions already read.
                if (_instructionsRead is { } read) context.LoadState(read);
                else context.NativeHandle.MemorySequenceRemove(LLamaSeqId.Zero, _prefixLength, -1);

                var tokens = context.Tokenize(For(_loadedPack!, IntentPrompt.Suffix(request)), addBos: false, special: true);
                if (_prefixLength + tokens.Length + LongestReply >= ContextSize) return null;

                var batch = new LLamaBatch();
                batch.AddRange(tokens, _prefixLength, LLamaSeqId.Zero, logitsLast: true);
                Decode(context, batch);

                using var sampler = new GreedySamplingPipeline { Grammar = new Grammar(IntentCode.GrammarFor(request), "root") };
                var decoder = new StreamingTokenDecoder(context);
                var reply = new StringBuilder();
                var position = _prefixLength + tokens.Length;

                for (var i = 0; i < LongestReply; i++)
                {
                    var token = sampler.Sample(context.NativeHandle, batch.TokenCount - 1);
                    if (token.IsEndOfGeneration(_weights!.Vocab)) return reply.ToString().Trim();

                    decoder.Add(token);
                    reply.Append(decoder.Read());
                    if (timer.Elapsed > timeout) return null;

                    batch.Clear();
                    batch.Add(token, position++, LLamaSeqId.Zero, logits: true);
                    Decode(context, batch);
                }

                return null; // a reply that long is not a command
            }
            catch (Exception e)
            {
                // The message could quote the request, so only the kind of failure is logged.
                Log.Error("Interpreting a request failed with " + e.GetType().Name);
                return null;
            }
        }
    }

    public int? Choose(string description, IReadOnlyList<string> items, TimeSpan timeout)
    {
        if (items.Count == 0) return null;
        lock (_gate)
        {
            if (!Load()) return null;
            timeout *= Slowness;
            var timer = Stopwatch.StartNew();
            try
            {
                var parameters = Parameters(_loadedPack!, ChoosingContextSize, OnGraphics);
                // Its own context, so the command instructions stay read and ready.
                var context = _choosing ??= _weights!.CreateContext(parameters);
                context.NativeHandle.MemoryClear(true);

                var clean = Plain(description);
                var names = items.Select(Plain).ToList();
                // Long labels can overflow, so drop items from the end until the list fits.
                var count = names.Count;
                string prompt;
                while (true)
                {
                    prompt = $"{ChoosingInstructions}<|im_start|>user\nScreen: {string.Join("; ", names.Take(count))}\nThey want: {clean}<|im_end|>\n<|im_start|>assistant\n";
                    if (count <= 5 || context.Tokenize(For(_loadedPack!, prompt), addBos: false, special: true).Length < ChoosingContextSize - 64) break;
                    count = count * 3 / 4;
                }

                var choices = string.Join(" | ", names.Take(count).Append("none").Distinct().Select(Literal));
                var reply = Complete(context, prompt, "root ::= " + choices, timer, timeout);
                var index = reply is null or "none" ? -1 : names.IndexOf(reply);
                if (index < 0) return null;

                // A small model prefers picking something over admitting nothing fits, so ask again.
                var verdict = Complete(context,
                    $"{CheckingInstructions}<|im_start|>user\nThey want: {clean}\nItem: {names[index]}<|im_end|>\n<|im_start|>assistant\n",
                    "root ::= \"yes\" | \"no\"", timer, timeout);
                return verdict == "yes" ? index : null;
            }
            catch (Exception e)
            {
                Log.Error("Choosing from the screen failed with " + e.GetType().Name);
                return null;
            }
        }
    }

    public bool CanSee => Model.ImagePart is { } part && ModelManager.IsInstalled(part) && Available;

    public string? Decide(byte[] png, string request, string app, IReadOnlyList<string> labels, TimeSpan timeout)
    {
        lock (_gate)
        {
            if (!CanSee || !Load()) return null;
            try
            {
                var pack = _loadedPack!;
                if (_eyes is null)
                {
                    var settings = MtmdContextParams.Default();
                    settings.UseGpu = OnGraphics;
                    settings.NThreads = _threads;
                    if (int.TryParse(Environment.GetEnvironmentVariable("NOVA_TOKENS"), out var tk)) { settings.ImageMinTokens = tk; settings.ImageMaxTokens = tk; }
                    _eyes = MtmdWeights.LoadFromFile(ModelManager.FileOf(pack.ImagePart!), _weights!, settings);
                }

                if (_looking is null)
                {
                    var parameters = Parameters(pack, LookingContextSize, OnGraphics);
                    // A picture has to be read in one piece.
                    parameters.BatchSize = parameters.UBatchSize = 2048;
                    var context = _weights!.CreateContext(parameters);

                    // The instructions are read once and a copy kept, to be put back each time.
                    var instructions = context.Tokenize(For(pack, SeeingPrompt.Prefix), addBos: false, special: true);
                    var read = new LLamaBatch();
                    for (var at = 0; at < instructions.Length; at += 512)
                    {
                        read.Clear();
                        var count = Math.Min(512, instructions.Length - at);
                        read.AddRange(instructions.AsSpan(at, count), at, LLamaSeqId.Zero, logitsLast: false);
                        Decode(context, read);
                    }

                    _lookingPrefix = instructions.Length;
                    _instructionsSeen = context.GetState();
                    _looking = context;
                }

                // Loading is not counted against the time allowed.
                var timer = Stopwatch.StartNew();
                _looking.NativeHandle.MemoryClear(true);
                var whole = Environment.GetEnvironmentVariable("NOVA_WHOLE") == "1";
                if (!whole) _looking.LoadState(_instructionsSeen!);
                _eyes.ClearMedia();
                using var picture = _eyes.LoadMedia(png);

                var prompt = SeeingPrompt.Suffix(request, app, labels, NativeApi.MtmdDefaultMarker()!);
                var status = _eyes.Tokenize(For(pack, whole ? SeeingPrompt.Prefix + prompt : prompt), addSpecial: false, parseSpecial: true, out var chunks);
                if (status != 0) throw new InvalidOperationException("The picture could not be prepared: " + status);
                var position = whole ? 0 : _lookingPrefix;
                status = _eyes.EvaluateChunks(chunks, _looking.NativeHandle, ref position, 0, 2048, logitsLast: true);
                chunks.Dispose();
                if (status != 0) throw new InvalidOperationException("The picture could not be read: " + status);

                using var sampler = new GreedySamplingPipeline
                {
                    Grammar = new Grammar(SeeingPrompt.Grammar(request, labels.Count), "root"),
                };
                var decoder = new StreamingTokenDecoder(_looking);
                var reply = new StringBuilder();
                var batch = new LLamaBatch();
                var last = -1;
                for (var i = 0; i < LongestReply; i++)
                {
                    var token = sampler.Sample(_looking.NativeHandle, last);
                    if (token.IsEndOfGeneration(_weights!.Vocab)) return reply.ToString().Trim();
                    decoder.Add(token);
                    reply.Append(decoder.Read());
                    if (timer.Elapsed > timeout) return null;
                    batch.Clear();
                    batch.Add(token, position++, LLamaSeqId.Zero, logits: true);
                    Decode(_looking, batch);
                    last = batch.TokenCount - 1;
                }

                return null;
            }
            catch (Exception e)
            {
                Log.Error("Looking at a picture failed with " + e.GetType().Name);
                return null;
            }
        }
    }

    private static string Plain(string text) =>
        text.Replace('<', ' ').Replace('>', ' ').Replace(';', ',').Replace('\n', ' ').Replace('\r', ' ').Trim();

    // A grammar string literal.
    private static string Literal(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private string? Complete(LLamaContext context, string prompt, string grammar, Stopwatch timer, TimeSpan timeout)
    {
        context.NativeHandle.MemoryClear(true);
        var tokens = context.Tokenize(For(_loadedPack!, prompt), addBos: false, special: true);
        if (tokens.Length >= ChoosingContextSize - 48) return null;
        var batch = new LLamaBatch();
        for (var at = 0; at < tokens.Length; at += 512)
        {
            if (timer.Elapsed > timeout) return null;
            batch.Clear();
            var size = Math.Min(512, tokens.Length - at);
            batch.AddRange(tokens.AsSpan(at, size), at, LLamaSeqId.Zero, logitsLast: at + size == tokens.Length);
            Decode(context, batch);
        }

        using var sampler = new GreedySamplingPipeline { Grammar = new Grammar(grammar, "root") };
        var decoder = new StreamingTokenDecoder(context);
        var reply = new StringBuilder();
        var position = tokens.Length;
        for (var i = 0; i < 48; i++)
        {
            var token = sampler.Sample(context.NativeHandle, batch.TokenCount - 1);
            if (token.IsEndOfGeneration(_weights!.Vocab)) return reply.ToString().Trim();
            decoder.Add(token);
            reply.Append(decoder.Read());
            if (timer.Elapsed > timeout) return null;
            batch.Clear();
            batch.Add(token, position++, LLamaSeqId.Zero, logits: true);
            Decode(context, batch);
        }

        return null;
    }

    private static void Decode(LLamaContext context, LLamaBatch batch)
    {
        var result = context.Decode(batch);
        if (result != DecodeResult.Ok) throw new InvalidOperationException("The model could not process the input: " + result);
    }

    public void Unload()
    {
        lock (_gate) Release();
    }

    private void Release()
    {
        _choosing?.Dispose();
        _choosing = null;
        _instructionsSeen?.Dispose();
        _instructionsSeen = null;
        _looking?.Dispose();
        _looking = null;
        _eyes?.Dispose();
        _eyes = null;
        _instructionsRead?.Dispose();
        _instructionsRead = null;
        _context?.Dispose();
        _context = null;
        _weights?.Dispose();
        _weights = null;
        _loadedPack = null;
        OnGraphics = false;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            Release();
        }
    }
}
