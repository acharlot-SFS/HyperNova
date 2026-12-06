using Nova.Core.Commands;
using Nova.Core.Data;

namespace Nova.Core.Tests;

public sealed class DataTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nova-tests-" + Guid.NewGuid().ToString("N"));

    private sealed class Xor : IProtector
    {
        public byte[] Protect(byte[] plain) => [.. plain.Select(b => (byte)(b ^ 0x5A))];
        public byte[] Unprotect(byte[] cipher) => Protect(cipher);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void SettingsRoundTrip()
    {
        var store = new DataStore(_dir, new Xor());
        store.Settings.CommandWord = "computer";
        store.Settings.RemoteEnabled = true;
        store.SaveSettings();

        var again = new DataStore(_dir, new Xor());
        Assert.Equal("computer", again.Settings.CommandWord);
        Assert.True(again.Settings.RemoteEnabled);
        Assert.Equal("computer", again.Settings.ToSessionOptions().CommandWord);
    }

    [Fact]
    public void ANewInstallPressesByNameAndStartsWithWindows()
    {
        var fresh = new DataStore(_dir, new Xor());
        Assert.True(fresh.Settings.RemoteEnabled);
        Assert.True(fresh.Settings.LaunchAtStartup);
    }

    [Fact]
    public void ChoicesAlreadyMadeAreKeptWhenTheDefaultsChange()
    {
        var store = new DataStore(_dir, new Xor());
        store.Settings.RemoteEnabled = false;
        store.Settings.LaunchAtStartup = false;
        store.SaveSettings();

        var again = new DataStore(_dir, new Xor());
        Assert.False(again.Settings.RemoteEnabled);
        Assert.False(again.Settings.LaunchAtStartup);
    }

    [Fact]
    public void ACustomButtonIsRememberedAndOldSettingsStillLoad()
    {
        var store = new DataStore(_dir, new Xor());
        store.Settings.PushToTalkKey = Nova.Core.Input.Hotkey.Combine([0xA2, 0xA0, 0xA5])!.Value;
        store.SaveSettings();
        Assert.Equal(store.Settings.PushToTalkKey, new DataStore(_dir, new Xor()).Settings.PushToTalkKey);

        // Settings from the version with three keys and a wake word.
        File.WriteAllText(Path.Combine(_dir, "settings.json"),
            """{ "PushToTalkKey": "F8", "HandsFreeKey": "LeftCtrl", "CommandKey": 42075, "WakeWord": "Nova", "CommandPhrase": "Nova Mode" }""");
        var old = new DataStore(_dir, new Xor()).Settings;
        Assert.Equal(HotkeyKind.F8, old.PushToTalkKey);
        Assert.Equal("Nova", old.CommandWord);
        Assert.Equal("scribe", old.TypingWord);
        Assert.Equal("#FF6B61", old.CommandColour);
    }

    [Fact]
    public void HistoryIsNotReadableOnDisk()
    {
        var history = new HistoryStore(_dir, new Xor());
        history.Add(new HistoryEntry { At = DateTimeOffset.Now, Text = "a very secret sentence" });

        var raw = File.ReadAllText(Path.Combine(_dir, "history.bin"));
        Assert.DoesNotContain("secret", raw);
        Assert.Single(new HistoryStore(_dir, new Xor()).Search("SECRET"));
    }

    [Fact]
    public void HistoryCanBeDeletedOneByOneOrAll()
    {
        var history = new HistoryStore(_dir, new NoProtection());
        var first = new HistoryEntry { At = DateTimeOffset.Now, Text = "one" };
        history.Add(first);
        history.Add(new HistoryEntry { At = DateTimeOffset.Now, Text = "two" });
        history.Delete(first.Id);
        Assert.Equal("two", Assert.Single(history.Search()).Text);
        history.Clear();
        Assert.Empty(new HistoryStore(_dir, new NoProtection()).Search());
    }

    [Fact]
    public void CorruptFileDoesNotCrashAndIsKept()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "{ not json");
        var store = new DataStore(_dir, new NoProtection());
        Assert.Equal(Settings.DefaultKey, store.Settings.PushToTalkKey);
        Assert.True(File.Exists(Path.Combine(_dir, "settings.json.broken")));
    }

    [Fact]
    public void YourPhrasesSurviveARestartAndOldLearnedOnesAreDropped()
    {
        Directory.CreateDirectory(_dir);
        // What an earlier version left behind: guesses it had remembered on its own.
        File.WriteAllText(Path.Combine(_dir, "personal.bin"),
            """{ "Learned": [ { "Phrase": "too loud", "Code": "mute" } ], "Commands": [] }""");

        var store = new DataStore(_dir, new NoProtection());
        store.Personal.Commands.Add(new CustomCommand { Phrase = "start my day", Kind = CustomKind.Open, Value = "slack" });
        store.SavePersonal();

        var again = new DataStore(_dir, new NoProtection());
        Assert.Equal("slack", Assert.Single(again.Personal.Commands).Value);
        Assert.DoesNotContain("too loud", File.ReadAllText(Path.Combine(_dir, "personal.bin")));
    }

    [Theory]
    [InlineData("Nova", true)]
    [InlineData("computer take over", true)]
    [InlineData("go", false)]
    [InlineData("", false)]
    [InlineData("Type.", false)]
    [InlineData("scribe", false)]
    public void ASwitchingWordMustBeUsable(string word, bool usable) =>
        Assert.Equal(usable, Settings.WordProblem(word, "scribe") is null);

    [Fact]
    public void BrokenWordsAndColoursAreRepaired()
    {
        var settings = new Settings { CommandWord = "go", TypingWord = "Nova", VoiceColour = "blue", CommandColour = "#abc123" }.Validate();
        Assert.Equal("Nova", settings.CommandWord);
        Assert.Equal("scribe", settings.TypingWord);
        Assert.Equal(Settings.DefaultVoiceColour, settings.VoiceColour);
        Assert.Equal("#ABC123", settings.CommandColour);

        var same = new Settings { CommandWord = "scribe", TypingWord = "scribe" }.Validate();
        Assert.NotEqual(same.CommandWord, same.TypingWord);
    }
}
