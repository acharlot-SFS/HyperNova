using Nova.Engine.Speech;

namespace Nova.Engine.Reasoning;

/// <summary>
/// The language models asked for by keyword. The one in everyday use is shared; any other is
/// loaded when first asked, one at a time, and put away after a while unused.
/// </summary>
public sealed class DelegateModels : IDisposable
{
    private static readonly TimeSpan Kept = TimeSpan.FromMinutes(5);

    private readonly LocalReasoner _everyday;
    private readonly Func<bool> _everydayOn;
    private readonly Lock _gate = new();
    private readonly Timer _idle;
    private LocalReasoner? _other;

    private readonly Func<bool>? _useGraphics;
    private readonly Func<string>? _device;

    public DelegateModels(LocalReasoner everyday, Func<bool> everydayOn, Func<bool>? useGraphics = null,
        Func<string>? device = null)
    {
        _useGraphics = useGraphics;
        _device = device;
        _everyday = everyday;
        _everydayOn = everydayOn;
        _idle = new Timer(_ => Unload());
    }

    /// <summary>Where the model loaded for a nickname is running, by card name; empty if nothing is loaded or it is on the processor.</summary>
    public IReadOnlyList<string> LoadedOn
    {
        get
        {
            lock (_gate) return _other?.LoadedOn ?? [];
        }
    }

    /// <summary>A model loaded for a nickname is in memory.</summary>
    public bool LoadedAny
    {
        get
        {
            lock (_gate) return _other is { Loaded: true };
        }
    }

    /// <summary>The model whose request is being carried out, if a keyword chose it.</summary>
    public IItemChooser? Chooser { get; private set; }

    public bool Has(string id) => Pack(id) is { } pack && ModelManager.IsInstalled(pack);

    public string Name(string id) => Pack(id)?.ShortName ?? id;

    public bool Loaded(string id)
    {
        lock (_gate)
            return Shares(id) ? _everyday.Loaded : _other is { Loaded: true } other && other.Model.Id == id;
    }

    /// <summary>The model with this id, or null if it is not downloaded. It loads when first used.</summary>
    public ICommandInterpreter? For(string id)
    {
        if (!Has(id)) return null;
        lock (_gate)
        {
            if (Shares(id)) return _everyday;
            if (_other?.Model.Id != id)
            {
                _other?.Dispose();
                var pack = Pack(id)!;
                _other = new LocalReasoner(() => pack, useGraphics: _useGraphics, device: _device);
            }

            _idle.Change(Kept, Timeout.InfiniteTimeSpan);
            return _other;
        }
    }

    public void Prepare(string id) => _ = For(id)?.PrepareAsync();

    /// <summary>Until disposed, things on screen are chosen by <paramref name="model"/>.</summary>
    public IDisposable Choosing(ICommandInterpreter model)
    {
        Chooser = model as IItemChooser;
        return new Done(this);
    }

    /// <summary>Frees the memory of a model loaded for its keyword.</summary>
    public void Unload()
    {
        lock (_gate)
        {
            _other?.Dispose();
            _other = null;
        }
    }

    public void Dispose()
    {
        _idle.Dispose();
        Unload();
    }

    private static ModelPack? Pack(string id) => ModelPack.Reasoners.FirstOrDefault(p => p.Id == id);

    private bool Shares(string id) => _everydayOn() && _everyday.Model.Id == id;

    private sealed class Done(DelegateModels owner) : IDisposable
    {
        public void Dispose() => owner.Chooser = null;
    }
}
