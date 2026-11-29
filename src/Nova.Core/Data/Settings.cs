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
    public bool RemoteEnabled { get; set; }
    public bool ConfirmDestructive { get; set; } = true;

    /// <summary>Let an on-device model work out requests that are not exact commands.</summary>
    public bool EverydayLanguage { get; set; } = true;

    /// <summary>Which language model works out everyday phrasing.</summary>
    public string LanguageModel { get; set; } = "reasoner";

    // Text
    public CleanupLevel Cleanup { get; set; } = CleanupLevel.Full;

    public string SpeechModel { get; set; } = "parakeet-v2";

    // Data
    public bool SaveHistory { get; set; } = true;

    // App
    public AppTheme Appearance { get; set; } = AppTheme.System;
    public bool LaunchAtStartup { get; set; }
    public bool OnboardingDone { get; set; }

    public SessionOptions ToSessionOptions(bool canInterpret = false, IReadOnlyList<CustomCommand>? custom = null) => new()
    {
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
        VoiceColour = IsColour(VoiceColour) ? VoiceColour.ToUpperInvariant() : DefaultVoiceColour;
        CommandColour = IsColour(CommandColour) ? CommandColour.ToUpperInvariant() : DefaultCommandColour;
        return this;
    }
}
