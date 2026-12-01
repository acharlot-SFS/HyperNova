using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nova.Core.Commands;
using Nova.Core.Text;

namespace Nova.Core.Data;

/// <summary>Encrypts data at rest. Windows supplies a per-user implementation.</summary>
public interface IProtector
{
    byte[] Protect(byte[] plain);
    byte[] Unprotect(byte[] cipher);
}

public sealed class NoProtection : IProtector
{
    public byte[] Protect(byte[] plain) => plain;
    public byte[] Unprotect(byte[] cipher) => cipher;
}

/// <summary>One JSON document on disk, written atomically.</summary>
public sealed class JsonFile<T>(string path, IProtector? protector = null) where T : class, new()
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        PropertyNameCaseInsensitive = true,
    };

    private readonly Lock _gate = new();

    public string Path => path;

    public T Load()
    {
        lock (_gate)
        {
            if (!File.Exists(path)) return new T();
            try
            {
                var bytes = File.ReadAllBytes(path);
                if (protector is not null) bytes = protector.Unprotect(bytes);
                return JsonSerializer.Deserialize<T>(Encoding.UTF8.GetString(bytes), Options) ?? new T();
            }
            catch (Exception e) when (e is JsonException or IOException or System.Security.Cryptography.CryptographicException)
            {
                // Keep the unreadable file so nothing is lost silently, then start fresh.
                try { File.Copy(path, path + ".broken", overwrite: true); } catch (IOException) { }
                return new T();
            }
        }
    }

    public void Save(T value)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, Options));
            if (protector is not null) bytes = protector.Protect(bytes);
            var temp = path + ".tmp";
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, overwrite: true);
        }
    }
}

public enum HistoryKind { Dictation, Command }

public sealed class HistoryEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTimeOffset At { get; set; }
    public HistoryKind Kind { get; set; }
    public string Heard { get; set; } = "";
    public string Text { get; set; } = "";
    public string App { get; set; } = "";
    public int Words { get; set; }
}

public sealed class HistoryData
{
    public List<HistoryEntry> Entries { get; set; } = [];
}

/// <summary>Searchable history of what was typed and done, stored encrypted on this computer.</summary>
public sealed class HistoryStore
{
    private const int Limit = 2000;
    private readonly JsonFile<HistoryData> _file;
    private readonly Lock _gate = new();
    private readonly HistoryData _data;

    public event Action? Changed;

    public HistoryStore(string directory, IProtector protector)
    {
        _file = new JsonFile<HistoryData>(Path.Combine(directory, "history.bin"), protector);
        _data = _file.Load();
    }

    public IReadOnlyList<HistoryEntry> Search(string? query = null)
    {
        lock (_gate)
        {
            IEnumerable<HistoryEntry> entries = _data.Entries;
            if (!string.IsNullOrWhiteSpace(query))
            {
                entries = entries.Where(e => e.Text.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                                             e.App.Contains(query, StringComparison.OrdinalIgnoreCase));
            }

            return entries.OrderByDescending(e => e.At).ToList();
        }
    }

    public void Add(HistoryEntry entry)
    {
        lock (_gate)
        {
            _data.Entries.Add(entry);
            if (_data.Entries.Count > Limit) _data.Entries.RemoveRange(0, _data.Entries.Count - Limit);
            _file.Save(_data);
        }

        Changed?.Invoke();
    }

    public void Delete(Guid id)
    {
        lock (_gate)
        {
            _data.Entries.RemoveAll(e => e.Id == id);
            _file.Save(_data);
        }

        Changed?.Invoke();
    }

    public void Clear()
    {
        lock (_gate)
        {
            _data.Entries.Clear();
            _file.Save(_data);
            File.Delete(_file.Path + ".broken");
        }

        Changed?.Invoke();
    }
}

public sealed class PersonalData
{
    /// <summary>Spellings for what is typed in Scribe Mode.</summary>
    public List<DictionaryEntry> Dictionary { get; set; } = [];

    /// <summary>Corrections to what is heard in Nova Mode, kept apart from the typing ones.</summary>
    public List<DictionaryEntry> NovaDictionary { get; set; } = [];
    public List<Snippet> Snippets { get; set; } = [];

    /// <summary>Phrases you chose, and what each one does. Nothing is ever added here for you.</summary>
    public List<CustomCommand> Commands { get; set; } = [];
}

/// <summary>Everything Nova keeps, in one folder.</summary>
public sealed class DataStore
{
    private readonly JsonFile<Settings> _settingsFile;
    private readonly JsonFile<PersonalData> _personalFile;

    public string Directory { get; }
    public Settings Settings { get; }
    public PersonalData Personal { get; }
    public HistoryStore History { get; }

    public event Action? SettingsChanged;

    public DataStore(string directory, IProtector protector)
    {
        Directory = directory;
        System.IO.Directory.CreateDirectory(directory);
        _settingsFile = new JsonFile<Settings>(Path.Combine(directory, "settings.json"));
        _personalFile = new JsonFile<PersonalData>(Path.Combine(directory, "personal.bin"), protector);
        Settings = _settingsFile.Load().Validate();
        Personal = _personalFile.Load();
        History = new HistoryStore(directory, protector);
    }

    public void SaveSettings()
    {
        Settings.Validate();
        _settingsFile.Save(Settings);
        SettingsChanged?.Invoke();
    }

    public void SavePersonal() => _personalFile.Save(Personal);
}
