namespace Nova.Core.Commands;

/// <summary>Something Nova does. Platform code carries these out.</summary>
public abstract record VoiceAction
{
    /// <summary>Short text shown on screen after the action runs.</summary>
    public abstract string Describe();

    /// <summary>A question to ask first, for actions that cannot be taken back.</summary>
    public virtual string? ConfirmationPrompt => null;
}

/// <summary>Dictation. <paramref name="Heard"/> is raw; it is cleaned up just before typing.</summary>
public sealed record TypeText(string Heard) : VoiceAction
{
    public override string Describe() => "Typed";
}

/// <summary>Text you wrote yourself for a phrase of your own. It is typed exactly as written.</summary>
public sealed record InsertText(string Text) : VoiceAction
{
    public override string Describe() => "Typed";
}

public sealed record PressKeys(KeyChord Chord, int Times = 1) : VoiceAction
{
    public PressKeys(Key key) : this(new KeyChord(Modifiers.None, key)) { }
    public PressKeys(Modifiers modifiers, Key key, int times = 1) : this(new KeyChord(modifiers, key), times) { }

    public override string Describe() => Times > 1 ? $"{Chord} ×{Times}" : Chord.ToString();
}

/// <summary>Presses Enter. Kept apart from <see cref="PressKeys"/> so it can be shown as "Sent".</summary>
public sealed record Send : VoiceAction
{
    public override string Describe() => "Sent";
}

public sealed record OpenApp(string Name) : VoiceAction
{
    public override string Describe() => "Open " + Name;
}

public sealed record OpenUrl(string Url, string? Browser = null) : VoiceAction
{
    public override string Describe() => "Open " + Url.Replace("https://", "").TrimEnd('/');
}

public enum VolumeChange { Up, Down, Set, Mute, Unmute }

public sealed record Volume(VolumeChange Change, int Level = 0) : VoiceAction
{
    public override string Describe() => Change == VolumeChange.Set ? $"Volume {Level}%" : "Volume " + Change.ToString().ToLowerInvariant();
}

public enum MediaCommand { NextTrack, PreviousTrack, Play, Pause }

public sealed record Media(MediaCommand Command) : VoiceAction
{
    public override string Describe() => Command switch
    {
        MediaCommand.NextTrack => "Next song",
        MediaCommand.PreviousTrack => "Previous song",
        MediaCommand.Play => "Play",
        _ => "Pause",
    };
}

public enum SystemCommand { Lock, DarkMode, LightMode, Screenshot, EmptyTrash, ShowDesktop }

public sealed record RunSystem(SystemCommand Command) : VoiceAction
{
    public override string Describe() => Command switch
    {
        SystemCommand.Lock => "Lock screen",
        SystemCommand.DarkMode => "Dark mode",
        SystemCommand.LightMode => "Light mode",
        SystemCommand.Screenshot => "Screenshot",
        SystemCommand.EmptyTrash => "Empty Recycle Bin",
        _ => "Show desktop",
    };

    public override string? ConfirmationPrompt =>
        Command == SystemCommand.EmptyTrash ? "Empty the Recycle Bin for good?" : null;
}

public enum WindowCommand { Minimize, Close, Quit }

public sealed record ControlWindow(WindowCommand Command) : VoiceAction
{
    public override string Describe() => Command + " window";

    public override string? ConfirmationPrompt =>
        Command == WindowCommand.Quit ? "Quit this app and all its windows?" : null;
}

public enum ScrollDirection { Down, Up, Top, Bottom }

public sealed record Scroll(ScrollDirection Direction) : VoiceAction
{
    public override string Describe() => "Scroll " + Direction.ToString().ToLowerInvariant();
}

/// <summary>Deletes the text Nova typed last.</summary>
public sealed record ScratchLast : VoiceAction
{
    public override string Describe() => "Removed last dictation";
}

/// <param name="Guessed">
/// True when the phrase matched no command and is only assumed to name something on screen.
/// </param>
/// <param name="ByMeaning">
/// The name is a whole request, such as what the speaker is trying to do: the model decides what it
/// means, and only a label said word for word is taken without asking it.
/// </param>
public sealed record ClickByName(string Name, bool Guessed = false, bool ByMeaning = false) : VoiceAction
{
    public override string Describe() => "Press “" + Name + "”";
}

/// <summary>What a model made of a request after seeing the window: something to press, or a reply.</summary>
public sealed record Sight(ClickSeen? Press, string? Reply);

/// <summary>Press the very thing a model picked out of a picture; its label may be shared or empty.</summary>
public sealed record ClickSeen(string Label) : VoiceAction
{
    public override string Describe() => Label.Length > 0 ? "Press “" + Label + "”" : "Press what was picked";
}

public sealed record ClickByPosition(int Position, string Kind) : VoiceAction
{
    public override string Describe() => $"Open {Kind} {Position}";
}

public sealed record SwitchBrowserTab(string Title) : VoiceAction
{
    public override string Describe() => "Switch to " + Title + " tab";
}

public sealed record SearchSite(string Query) : VoiceAction
{
    public override string Describe() => "Search " + Query;
}

public sealed record FocusTextBox : VoiceAction
{
    public override string Describe() => "Focus text box";
}

public enum AppCommand { ShowHelp, NewTerminalTab, NewExplorerWindow }

public sealed record RunApp(AppCommand Command) : VoiceAction
{
    public override string Describe() => Command switch
    {
        AppCommand.ShowHelp => "Voice commands",
        AppCommand.NewTerminalTab => "New terminal tab",
        _ => "New Explorer window",
    };
}
