using Nova.Core.Commands;
using Nova.Core.Input;
using Nova.Core.Session;
using Nova.Core.Text;

namespace Nova.Core.Data;

/// <summary>
/// A key or combination, packed as <see cref="Hotkey"/> describes. The named single keys are
/// offered in lists; any other value is one the user bound. Named values are saved by name, the
/// rest by number.
/// </summary>
public enum HotkeyKind
{
    RightAlt = 0xA5,
    RightCtrl = 0xA3,
    LeftCtrl = 0xA2,
    LeftAlt = 0xA4,
    RightShift = 0xA1,
    CapsLock = 0x14,
    F8 = 0x77,
    F9 = 0x78,
}

public enum AppTheme { System, Light, Dark }

public sealed class Settings
{
    /// <summary>The one button held to talk. (Named as it was when there were several.)</summary>
    public HotkeyKind PushToTalkKey { get; set; } = DefaultKey;

    /// <summary>The Windows key and Alt, held together.</summary>
    public static readonly HotkeyKind DefaultKey = Hotkey.Combine([0x5B, 0xA4])!.Value;

    /// <summary>Said while holding the button to switch from typing to commands.</summary>
    public string CommandWord { get; set; } = DefaultCommandWord;

    /// <summary>Said on its own in Nova Mode to switch back to typing.</summary>
    public string TypingWord { get; set; } = DefaultTypingWord;

    public const string DefaultCommandWord = "Nova";
    public const string DefaultTypingWord = "scribe";

    // The status marker
    public string VoiceColour { get; set; } = DefaultVoiceColour;
    public string CommandColour { get; set; } = DefaultCommandColour;

    public const string DefaultVoiceColour = "#35C9D6";
    public const string DefaultCommandColour = "#FF6B61";

    // Listening
    public string Microphone { get; set; } = "";
    public bool ThinkingPauses { get; set; }
    public bool SoundCues { get; set; } = true;
    public bool ShowOverlay { get; set; } = true;

    // Commands
    public bool RemoteEnabled { get; set; } = true;
    public bool ConfirmDestructive { get; set; } = true;

    /// <summary>Let an on-device model work out requests that are not exact commands.</summary>
    public bool EverydayLanguage { get; set; } = true;

    /// <summary>Which language model works out everyday phrasing.</summary>
    public string LanguageModel { get; set; } = "reasoner";

    /// <summary>
    /// For each language model, by id, the word that hands one request to it in Nova Mode.
    /// </summary>
    public Dictionary<string, string> ModelKeywords { get; set; } = [];

    /// <summary>For each language model, by id, the colour of its dot on the marker, as "#RRGGBB".</summary>
    public Dictionary<string, string> ModelColours { get; set; } = [];

    /// <summary>The colour a model's dot has: the chosen one, or its own default.</summary>
    public string ModelColour(string model) =>
        ModelColours.TryGetValue(model, out var chosen) && IsColour(chosen) ? chosen : DefaultModelColour(model);

    // Chosen to sit well beside the red of Nova Mode and to be told from one another at the dot's size.
    public static string DefaultModelColour(string model) => model switch
    {
        "reasoner" => "#35C9D6",           // aqua
        "reasoner-qwen35-4b" => "#FFD166", // gold
        _ => "#9D8AFF",                    // lavender
    };

    // What every colour picker offers, round the colour wheel.
    private static readonly string[] Offered =
    [
        "#FF6B61", "#FF5C7A", "#F0434F", "#FF8A3D", "#F2B94B", "#FFD166",
        "#A3E635", "#43C78A", "#5EEAD4", "#35C9D6", "#6CB8FF", "#4C8DFF",
        "#7C6CF0", "#9D8AFF", "#C084FC", "#FF7AC6", "#F4F4F6", "#A9A9B6",
    ];

    /// <summary>The grid of a colour picker: <paramref name="standard"/>, its default, first.</summary>
    public static IReadOnlyList<string> Palette(string standard) =>
        [standard, .. Offered.Where(c => !c.Equals(standard, StringComparison.OrdinalIgnoreCase))];

    /// <summary>Run language models on the graphics card, if there is one that can be used.</summary>
    public bool UseGraphicsCard { get; set; } = true;

    /// <summary>
    /// Which graphics card the language models use, by the name its driver gives it. Empty is
    /// automatic: every dedicated card, or else the integrated one.
    /// </summary>
    public string GraphicsDevice { get; set; } = "";

    /// <summary>
    /// Use NVIDIA's own way of running the models, if its add-on has been downloaded and there is an
    /// NVIDIA card. It takes effect when Nova starts.
    /// </summary>
    public bool UseCuda { get; set; } = true;

    // Text
    public CleanupLevel Cleanup { get; set; } = CleanupLevel.Full;

    public string SpeechModel { get; set; } = "parakeet-v2";

    // Data
    public bool SaveHistory { get; set; } = true;

    // App
    public AppTheme Appearance { get; set; } = AppTheme.System;
    public bool LaunchAtStartup { get; set; } = true;
    public bool OnboardingDone { get; set; }

    /// <param name="usable">Which models are here to be asked; keywords for the others are ignored.</param>
    public SessionOptions ToSessionOptions(bool canInterpret = false, IReadOnlyList<CustomCommand>? custom = null,
        Func<string, bool>? usable = null) => new()
    {
        Keywords = [.. ModelKeywords.Where(k => k.Value.Length > 0 && usable?.Invoke(k.Key) == true)
            .Select(k => new ModelKeyword(k.Value, k.Key))],
        Interpret = EverydayLanguage && canInterpret,
        CommandWord = CommandWord,
        TypingWord = TypingWord,
        Custom = custom ?? [],
        RemoteEnabled = RemoteEnabled,
        ConfirmDestructive = ConfirmDestructive,
    };

    /// <summary>
    /// Null if the word or phrase can be used to switch modes. It cannot be "type", the same as
    /// <paramref name="other"/>, or something too short to say reliably.
    /// </summary>
    public static string? WordProblem(string? word, string? other = null)
    {
        var words = CommandParser.Normalize(word ?? "");
        if (words.Count(char.IsLetter) < 4) return "Use at least four letters.";
        if (words == "type" || words.StartsWith("type ", StringComparison.Ordinal))
            return "“Type” already types what follows it, so pick something else.";
        return words == CommandParser.Normalize(other ?? "") ? "The two switching words must differ." : null;
    }

    // Words that begin everyday requests, which a keyword would take over.
    private static readonly HashSet<string> Taken =
        ["open", "close", "switch", "press", "click", "scroll", "type", "send", "search", "yes", "cancel", "never mind"];

    /// <summary>Null if <paramref name="word"/> can be the keyword of the model <paramref name="model"/>.</summary>
    public string? KeywordProblem(string? word, string model)
    {
        var words = CommandParser.Normalize(word ?? "");
        if (WordProblem(word) is { } problem) return problem;
        if (words == CommandParser.Normalize(CommandWord) || words == CommandParser.Normalize(TypingWord))
            return "That word already switches modes.";
        if (Taken.Contains(words.Split(' ')[0]) || CommandParser.TryParse(words, new ParserOptions(), out _))
            return "That is already part of a command, so pick something else.";
        return ModelKeywords.Any(k => k.Key != model && CommandParser.Normalize(k.Value) == words)
            ? "Each model needs its own nickname."
            : null;
    }

    /// <summary>True for "#RRGGBB".</summary>
    public static bool IsColour(string? text) =>
        text is { Length: 7 } && text[0] == '#' && text.Skip(1).All(char.IsAsciiHexDigit);

    /// <summary>Repairs values a hand-edited file may have broken.</summary>
    public Settings Validate()
    {
        if (!Hotkey.CanBind(PushToTalkKey)) PushToTalkKey = DefaultKey;
        CommandWord = WordProblem(CommandWord) is null ? CommandWord.Trim() : DefaultCommandWord;
        TypingWord = WordProblem(TypingWord, CommandWord) is null ? TypingWord.Trim() : DefaultTypingWord;
        if (WordProblem(TypingWord, CommandWord) is not null) CommandWord = DefaultCommandWord;
        ModelKeywords ??= [];
        ModelColours ??= [];
        VoiceColour = IsColour(VoiceColour) ? VoiceColour.ToUpperInvariant() : DefaultVoiceColour;
        CommandColour = IsColour(CommandColour) ? CommandColour.ToUpperInvariant() : DefaultCommandColour;
        return this;
    }
}
