using System.Globalization;
using System.Text.RegularExpressions;
using Nova.Core.Commands;

namespace Nova.Core.Intents;

/// <summary>
/// The short command language the on-device model replies in, such as "volume_down" or
/// "select_all ; copy". It can only name things Nova already does, and every reply is checked
/// against what was actually said before anything happens.
/// </summary>
public static partial class IntentCode
{
    public const string None = "none";
    private const int MaxSteps = 3;

    /// <summary>Commands without an argument, with the description shown to the model.</summary>
    public static readonly IReadOnlyList<(string Name, string Meaning)> Simple =
    [
        ("send", "press Enter to send the message"),
        ("new_line", "start a new line without sending"),
        ("press_tab", "move to the next field"),
        ("press_escape", "dismiss a pop-up"),
        ("select_all", "highlight everything, without copying"),
        ("copy", "copy the selection"),
        ("paste", "paste the clipboard"),
        ("cut", "cut the selection"),
        ("undo", "reverse the last change"),
        ("redo", "apply the change again"),
        ("save", "save the file or document to disk"),
        ("delete_word", "delete the previous word"),
        ("delete_line", "delete the current line"),
        ("delete_typed", "remove what was just dictated"),
        ("new_tab", "open a browser tab"),
        ("close_tab", "close this browser tab"),
        ("reopen_tab", "bring back a closed tab"),
        ("next_tab", "the browser tab to the right"),
        ("previous_tab", "the browser tab to the left"),
        ("reload", "refresh the page"),
        ("go_back", "previous page"),
        ("go_forward", "forward one page"),
        ("scroll_down", "move down the page"),
        ("scroll_up", "move up the page"),
        ("scroll_top", "go to the start of the page"),
        ("scroll_bottom", "go to the end of the page"),
        ("volume_up", "increase the volume because it is too quiet"),
        ("volume_down", "decrease the volume because it is too loud"),
        ("mute", "turn all sound off"),
        ("unmute", "turn sound back on after it was off"),
        ("play_music", "play or resume music or video"),
        ("pause_music", "pause music or video"),
        ("next_song", "skip this song and play the next"),
        ("previous_song", "go back to the song that played before"),
        ("screenshot", "capture the screen"),
        ("dark_mode", "dark colour theme"),
        ("light_mode", "light colour theme"),
        ("lock_screen", "lock the computer"),
        ("empty_recycle_bin", "permanently delete the trash"),
        ("show_desktop", "hide all windows"),
        ("minimize_window", "hide this window"),
        ("maximize_window", "make this window full screen"),
        ("close_window", "close this window"),
        ("quit_app", "exit this program"),
        ("switch_window", "go to the other app, program or window"),
        ("new_window", "open another window"),
        ("next_desktop", "the next virtual desktop"),
        ("previous_desktop", "previous virtual desktop"),
        ("new_terminal_tab", "open a command line"),
        ("file_explorer", "browse files and folders"),
        ("focus_text_box", "put the cursor in the text box"),
        ("start_meeting", "start a video call"),
        ("help", "show what can be said"),
    ];

    /// <summary>Commands followed by words.</summary>
    public static readonly IReadOnlyList<(string Name, string Argument, string Meaning)> WithArgument =
    [
        ("set_volume", "0-100", "set the volume to a level"),
        ("open", "app or website", "bring up or switch to a program or site, such as notepad, maps or slack"),
        ("search", "words", "search for something"),
        ("type", "exact words", "type those words for the user"),
        ("click", "button name", "press a button or link on screen"),
        ("pick", "1-10 result|email|link|video|item|button|file|one", "open the nth thing in a list"),
        ("switch_tab", "title", "go to the browser tab that has this title"),
    ];

    /// <summary>
    /// A GBNF grammar, so the model is unable to reply with anything else. Desktop and tab
    /// switching are only offered when the request mentions one, which steers "the tab on the
    /// right" away from the desktop on the right. Other mismatches are refused after the reply:
    /// taking options away makes a small model reach for something stranger.
    /// </summary>
    public static string GrammarFor(string spoken)
    {
        var simple = string.Join(" | ", Simple
            .Where(s => s.Name is not ("next_desktop" or "previous_desktop") || DesktopWords().IsMatch(spoken))
            .Select(s => $"\"{s.Name}\""));
        var switchTab = AskedFor("switch_tab", spoken) ? " | \"switch_tab \" words" : "";
        return $$"""
            root ::= "none" | step (" ; " step){0,{{MaxSteps - 1}}}
            step ::= simple | "set_volume " level | "open " words | "search " words | "type " words | "click " words | "pick " position " " kind{{switchTab}}
            simple ::= {{simple}}
            level ::= "100" | [1-9] [0-9] | [0-9]
            position ::= "10" | [1-9]
            kind ::= "result" | "email" | "link" | "video" | "item" | "button" | "file" | "one"
            words ::= [^ ;\n<] [^;\n<]{0,100}
            """.Replace("\r", "");
    }

    /// <summary>
    /// Turns a reply into actions. Returns false for "none", for anything malformed, and for
    /// replies the words spoken do not support.
    /// </summary>
    public static bool TryParse(string? reply, string spoken, out List<VoiceAction> actions)
    {
        actions = [];
        if (string.IsNullOrWhiteSpace(reply)) return false;
        reply = reply.Trim();
        if (reply.Equals(None, StringComparison.OrdinalIgnoreCase)) return false;

        var steps = reply.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (steps.Length is 0 or > MaxSteps) return false;
        // One thing asked for must not become a string of different actions.
        if (steps.Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1 && !SeveralThings().IsMatch(spoken)) return false;

        var said = Words(spoken);
        string? previous = null;
        foreach (var step in steps)
        {
            // Small models sometimes stutter the same step twice.
            if (step.Equals(previous, StringComparison.OrdinalIgnoreCase)) continue;
            previous = step;

            var space = step.IndexOf(' ');
            var name = (space < 0 ? step : step[..space]).ToLowerInvariant();
            var argument = space < 0 ? "" : step[(space + 1)..].Trim().Trim('"', '“', '”', '.');
            if (!AskedFor(name, spoken))
            {
                actions.Clear();
                return false;
            }

            var parsed = argument.Length == 0 ? FromSimple(name) : FromArgument(name, argument, spoken, said);
            if (parsed is null)
            {
                actions.Clear();
                return false;
            }

            actions.AddRange(parsed);
        }

        // "please don't close anything" must never close something.
        if (actions.Count == 0 || NegatedRequest().IsMatch(spoken.Replace('’', '\'')))
        {
            actions.Clear();
            return false;
        }

        return true;
    }

    /// <summary>True when the words tell Nova not to do something.</summary>
    public static bool Refuses(string spoken) => NegatedRequest().IsMatch(spoken.Replace('’', '\''));

    // Some commands only make sense if the request says so. Without this a small model will
    // "helpfully" type or search when somebody merely mentions something, or pick the opposite
    // of what was meant ("skip this one" is not a request for the previous song).
    private static bool AskedFor(string name, string spoken)
    {
        // Nova cannot change these, so the only sensible thing is to open their settings.
        if (OtherSettings().IsMatch(spoken)) return name == "open";

        return name switch
        {
            "type" => WritingWords().IsMatch(spoken),
            // "Quit listening" is about Nova, which only listens while the button is held.
            "quit_app" or "close_window" => !spoken.Contains("listening", StringComparison.OrdinalIgnoreCase),
            "search" => FindingWords().IsMatch(spoken),
            "switch_tab" or "new_tab" or "reopen_tab" => spoken.Contains("tab", StringComparison.OrdinalIgnoreCase),
            // "A new document" or "a new message" is something on screen, not a browser window.
            "new_window" => spoken.Contains("window", StringComparison.OrdinalIgnoreCase),
            "next_desktop" or "previous_desktop" => DesktopWords().IsMatch(spoken),
            "previous_song" => BackwardWords().IsMatch(spoken),
            "file_explorer" => FileWords().IsMatch(spoken),
            "unmute" => RestoreWords().IsMatch(spoken),
            _ => true,
        };
    }

    private static VoiceAction[]? FromSimple(string name)
    {
        static VoiceAction[] One(VoiceAction action) => [action];
        static VoiceAction[] Keys(Modifiers modifiers, Key key) => [new PressKeys(modifiers, key)];

        return name switch
        {
            "send" => One(new Send()),
            "new_line" => Keys(Modifiers.Shift, Key.Enter),
            "press_tab" => Keys(Modifiers.None, Key.Tab),
            "press_escape" => Keys(Modifiers.None, Key.Escape),
            "select_all" => Keys(Modifiers.Ctrl, Key.A),
            "copy" => Keys(Modifiers.Ctrl, Key.C),
            "paste" => Keys(Modifiers.Ctrl, Key.V),
            "cut" => Keys(Modifiers.Ctrl, Key.X),
            "undo" => Keys(Modifiers.Ctrl, Key.Z),
            "redo" => Keys(Modifiers.Ctrl, Key.Y),
            "save" => Keys(Modifiers.Ctrl, Key.S),
            "delete_word" => Keys(Modifiers.Ctrl, Key.Backspace),
            "delete_line" => [new PressKeys(Key.Home), new PressKeys(Modifiers.Shift, Key.End), new PressKeys(Key.Backspace)],
            "delete_typed" => One(new ScratchLast()),
            "new_tab" => Keys(Modifiers.Ctrl, Key.T),
            "close_tab" => Keys(Modifiers.Ctrl, Key.W),
            "reopen_tab" => Keys(Modifiers.Ctrl | Modifiers.Shift, Key.T),
            "next_tab" => Keys(Modifiers.Ctrl, Key.Tab),
            "previous_tab" => Keys(Modifiers.Ctrl | Modifiers.Shift, Key.Tab),
            "reload" => Keys(Modifiers.None, Key.F5),
            "go_back" => Keys(Modifiers.Alt, Key.Left),
            "go_forward" => Keys(Modifiers.Alt, Key.Right),
            "scroll_down" => One(new Scroll(ScrollDirection.Down)),
            "scroll_up" => One(new Scroll(ScrollDirection.Up)),
            "scroll_top" => One(new Scroll(ScrollDirection.Top)),
            "scroll_bottom" => One(new Scroll(ScrollDirection.Bottom)),
            "volume_up" => One(new Volume(VolumeChange.Up)),
            "volume_down" => One(new Volume(VolumeChange.Down)),
            "mute" => One(new Volume(VolumeChange.Mute)),
            "unmute" => One(new Volume(VolumeChange.Unmute)),
            "play_music" => One(new Media(MediaCommand.Play)),
            "pause_music" => One(new Media(MediaCommand.Pause)),
            "next_song" => One(new Media(MediaCommand.NextTrack)),
            "previous_song" => One(new Media(MediaCommand.PreviousTrack)),
            "screenshot" => One(new RunSystem(SystemCommand.Screenshot)),
            "dark_mode" => One(new RunSystem(SystemCommand.DarkMode)),
            "light_mode" => One(new RunSystem(SystemCommand.LightMode)),
            "lock_screen" => One(new RunSystem(SystemCommand.Lock)),
            "empty_recycle_bin" => One(new RunSystem(SystemCommand.EmptyTrash)),
            "show_desktop" => One(new RunSystem(SystemCommand.ShowDesktop)),
            "minimize_window" => One(new ControlWindow(WindowCommand.Minimize)),
            "maximize_window" => Keys(Modifiers.Win, Key.Up),
            "close_window" => One(new ControlWindow(WindowCommand.Close)),
            "quit_app" => One(new ControlWindow(WindowCommand.Quit)),
            "switch_window" => Keys(Modifiers.Alt, Key.Tab),
            "new_window" => Keys(Modifiers.Ctrl, Key.N),
            "next_desktop" => Keys(Modifiers.Ctrl | Modifiers.Win, Key.Right),
            "previous_desktop" => Keys(Modifiers.Ctrl | Modifiers.Win, Key.Left),
            "new_terminal_tab" => One(new RunApp(AppCommand.NewTerminalTab)),
            "file_explorer" => One(new RunApp(AppCommand.NewExplorerWindow)),
            "focus_text_box" => One(new FocusTextBox()),
            "start_meeting" => One(new OpenUrl("https://meet.google.com/new")),
            "help" => One(new RunApp(AppCommand.ShowHelp)),
            _ => null,
        };
    }

    private static VoiceAction[]? FromArgument(string name, string argument, string spoken, List<string> said)
    {
        var words = Words(argument);
        if (words.Count == 0) return null;

        switch (name)
        {
            case "set_volume":
                if (!int.TryParse(argument.TrimEnd('%'), NumberStyles.None, CultureInfo.InvariantCulture, out var level) ||
                    level > 100)
                    return null;
                if (Quantity().IsMatch(spoken)) return [new Volume(VolumeChange.Set, level)];
                // Never jump to a level nobody asked for. Take one step, in the direction the
                // words (not the model's number) point.
                if (QuieterWords().IsMatch(spoken)) return [new Volume(VolumeChange.Down)];
                return LouderWords().IsMatch(spoken) ? [new Volume(VolumeChange.Up)] : null;

            case "open":
                return [CommandParser.OpenTarget(argument.ToLowerInvariant())];

            case "search":
                return Grounded(words, said) ? [new SearchSite(argument)] : null;

            case "type":
                // Only words the user really said may be typed, in the order they said them.
                return Quote(spoken, words) is { } quoted ? [new TypeText(quoted)] : null;

            case "click":
                // An underscore means the model put a command name where a label belongs.
                return !argument.Contains('_') && Grounded(words, said) ? [new ClickByName(argument.ToLowerInvariant())] : null;

            case "switch_tab":
                return Grounded(words, said) ? [new SwitchBrowserTab(argument.ToLowerInvariant())] : null;

            case "pick":
                if (words.Count != 2 || !int.TryParse(words[0], out var position) || position is < 1 or > 10) return null;
                return [new ClickByPosition(position, words[1])];

            default:
                return null;
        }
    }

    private static List<string> Words(string text) =>
        [.. WordPattern().Matches(text.Replace('’', '\'')).Select(m => m.Value.ToLowerInvariant())];

    // At least half of the argument's meaningful words must have been spoken.
    private static bool Grounded(List<string> argument, List<string> said)
    {
        var meaningful = argument.Where(w => w.Length > 2).DefaultIfEmpty(argument[0]).ToList();
        return meaningful.Count(said.Contains) * 2 >= meaningful.Count;
    }

    // The original wording (with its capitals) of a run of words the user said, or null.
    private static string? Quote(string spoken, List<string> wanted)
    {
        var matches = WordPattern().Matches(spoken.Replace('’', '\''));
        for (var start = 0; start + wanted.Count <= matches.Count; start++)
        {
            var k = 0;
            while (k < wanted.Count && matches[start + k].Value.Equals(wanted[k], StringComparison.OrdinalIgnoreCase)) k++;
            if (k < wanted.Count) continue;

            var from = matches[start].Index;
            var last = matches[start + wanted.Count - 1];
            return spoken[from..(last.Index + last.Length)];
        }

        return null;
    }

    [GeneratedRegex(@"\b(type|write|jot|put|say|enter|note|add|scribble|dictate|insert|spell|fill in)\b", RegexOptions.IgnoreCase)]
    private static partial Regex WritingWords();

    [GeneratedRegex(@"\b(search|find|look|looking|google|show me|where|check|browse)\b", RegexOptions.IgnoreCase)]
    private static partial Regex FindingWords();

    [GeneratedRegex(@"\b(desktops?|workspaces?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DesktopWords();

    [GeneratedRegex(@"\b(back|previous|last|before|again|earlier|rewind|replay)\b", RegexOptions.IgnoreCase)]
    private static partial Regex BackwardWords();

    [GeneratedRegex(@"\b(files?|folders?|explorer|documents|downloads)\b", RegexOptions.IgnoreCase)]
    private static partial Regex FileWords();

    [GeneratedRegex(@"\b(unmute|back|again|restore|on|resume)\b", RegexOptions.IgnoreCase)]
    private static partial Regex RestoreWords();

    [GeneratedRegex(@"\b(brightness|brighter|dimmer|wi-?fi|bluetooth)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OtherSettings();

    [GeneratedRegex(@"\b(and|then|also|plus|after that)\b|,", RegexOptions.IgnoreCase)]
    private static partial Regex SeveralThings();

    [GeneratedRegex(@"\b(quieter|softer|lower|down|too loud|deafening|noisy)\b", RegexOptions.IgnoreCase)]
    private static partial Regex QuieterWords();

    [GeneratedRegex(@"\b(louder|up|raise|increase|too quiet|hear)\b", RegexOptions.IgnoreCase)]
    private static partial Regex LouderWords();

    [GeneratedRegex(@"[\p{L}\p{N}]+(?:'\p{L}+)?")]
    private static partial Regex WordPattern();

    [GeneratedRegex(@"\d|\b(zero|one|two|three|four|five|ten|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|hundred|half|halfway|quarter|third|max|maximum|full|percent|all the way)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Quantity();

    [GeneratedRegex(@"\b(don't|dont|do not|never|stop short of|without)\s+(\w+\s+)?(mute|unmute|close|quit|exit|delete|remove|erase|empty|send|lock|open|play|pause|stop|turn|press|click|scroll|save|copy|paste|cut|type|change|touch|do)\w*", RegexOptions.IgnoreCase)]
    private static partial Regex NegatedRequest();
}
