using System.Text.RegularExpressions;

namespace Nova.Core.Commands;

public sealed class ParserOptions
{
    /// <summary>Also treat an unrecognised phrase as the name of something on screen to press.</summary>
    public bool RemoteEnabled { get; init; }
}

/// <summary>Maps a spoken command (said in command mode) to actions.</summary>
public static partial class CommandParser
{
    private static readonly string[] Ordinals =
        ["first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth"];

    private static readonly string[] Browsers = ["chrome", "google chrome", "edge", "microsoft edge", "firefox", "brave"];

    // "The next tab" describes a tab; it is not the title of one.
    private static readonly string[] NotTabTitles =
        ["new", "next", "previous", "last", "other", "another", "same", "this", "that", "current", "a", "an", "one more", "browser"];

    /// <summary>Lower-cases and strips punctuation, keeping dots inside addresses.</summary>
    public static string Normalize(string text)
    {
        // Some speech models run these together: "Newtab".
        text = JoinedTab().Replace(text, "$1 tab");
        var lower = text.ToLowerInvariant().Replace('’', '\'');
        lower = Punctuation().Replace(lower, " ");
        return Spaces().Replace(lower, " ").Trim().Trim('.', ':', '/').Trim();
    }

    /// <summary>
    /// Parses a command. Returns false when the phrase is not understood, in which case
    /// nothing must be done and nothing must be typed.
    /// </summary>
    public static bool TryParse(string phrase, ParserOptions options, out List<VoiceAction> actions)
    {
        actions = [];
        var text = Unwrap(Normalize(phrase));
        if (text.Length == 0) return false;

        // "please" at the end is padding in "reload please" but part of the name in a
        // "No thanks" button, so the trimmed form only counts when it is a real command.
        var trimmed = TrimPadding(text);
        if (trimmed != text && (TrySpecific(trimmed, actions) || TryCompound(trimmed, actions))) return true;

        if (TrySpecific(text, actions)) return true;
        if (TryCompound(text, actions)) return true;

        if (options.RemoteEnabled && text.Split(' ').Length <= 8)
        {
            actions = [new ClickByName(text, Guessed: true)];
            return true;
        }

        return false;
    }

    /// <summary>The phrase without politeness around it: "can you reload please" is "reload".</summary>
    public static string Bare(string phrase) => TrimPadding(Unwrap(Normalize(phrase)));

    // "kill the sound for a sec please" → "kill the sound"
    private static string TrimPadding(string text)
    {
        // In words to be typed or searched for, "for now" is part of the words.
        if (CarriesWords().IsMatch(text)) return text;
        while (true)
        {
            var stripped = Trailing().Replace(text, "");
            if (stripped == text) return text;
            text = stripped;
        }
    }

    // "can you open the second email" → "open the second email"
    private static string Unwrap(string text)
    {
        while (true)
        {
            var stripped = Politeness().Replace(text, "");
            if (stripped == text) return text;
            text = stripped;
        }
    }

    // Two things at once: "open Slack and type thanks Maya", "new tab then go to github.com".
    private static bool TryCompound(string text, List<VoiceAction> actions)
    {
        var search = BrowseAndGo().Match(text);
        if (search.Success && Browsers.Contains(search.Groups["browser"].Value) &&
            Sites.AsAddress(search.Groups["url"].Value) is { } address)
        {
            actions.Add(new OpenUrl(address, search.Groups["browser"].Value));
            return true;
        }

        var siteSearch = OpenAndSearch().Match(text);
        if (siteSearch.Success)
        {
            var target = siteSearch.Groups["site"].Value;
            var query = siteSearch.Groups["query"].Value;
            if (Sites.Find(target)?.SearchUrl is { } template)
            {
                actions.Add(new OpenUrl(string.Format(template, Uri.EscapeDataString(query))));
                return true;
            }

            if (Browsers.Contains(target))
            {
                actions.Add(new OpenUrl(Sites.WebSearch(query), target));
                return true;
            }
        }

        foreach (var separator in new[] { " and then ", " then ", " and " })
        {
            var at = text.IndexOf(separator, StringComparison.Ordinal);
            if (at <= 0) continue;
            var first = new List<VoiceAction>();
            var second = new List<VoiceAction>();
            var head = text[..at];
            var tail = Unwrap(text[(at + separator.Length)..]);
            if (!TrySpecific(head, first)) continue;
            if (!TrySpecific(tail, second) && !TryCompound(tail, second)) continue;
            actions.AddRange(first);
            actions.AddRange(second);
            return true;
        }

        return false;
    }

    private static bool TrySpecific(string text, List<VoiceAction> actions)
    {
        // Whole-line editing takes two key presses: go to the start, then select to the end.
        if (text is "delete the line" or "delete line" or "delete this line" or "select the line" or "select line")
        {
            actions.Add(new PressKeys(Key.Home));
            actions.Add(new PressKeys(Modifiers.Shift, Key.End));
            if (text.StartsWith("delete")) actions.Add(new PressKeys(Key.Backspace));
            return true;
        }

        var single = Single(text);
        if (single is not null)
        {
            actions.Add(single);
            return true;
        }

        Match m;
        if (AnotherTab().IsMatch(text))
        {
            actions.Add(new PressKeys(Modifiers.Ctrl, Key.T));
            return true;
        }

        if ((m = NeighbouringTab().Match(text)).Success)
        {
            var back = m.Groups["direction"].Value != "next";
            actions.Add(new PressKeys(back ? Modifiers.Ctrl | Modifiers.Shift : Modifiers.Ctrl, Key.Tab));
            return true;
        }

        if ((m = DeleteWords().Match(text)).Success)
        {
            actions.Add(new PressKeys(Modifiers.Ctrl, Key.Backspace, Count(m.Groups["n"].Value)));
            return true;
        }

        if ((m = SelectWords().Match(text)).Success)
        {
            actions.Add(new PressKeys(Modifiers.Ctrl | Modifiers.Shift, Key.Left, Count(m.Groups["n"].Value)));
            return true;
        }

        if ((m = VolumeLevel().Match(text)).Success && TryLevel(m.Groups["level"].Value, out var level))
        {
            actions.Add(new Volume(VolumeChange.Set, level));
            return true;
        }

        if ((m = Position().Match(text)).Success)
        {
            var ordinal = m.Groups["ordinal"].Value;
            var position = Array.IndexOf(Ordinals, ordinal) + 1;
            if (position == 0) position = int.Parse(ordinal[..^2]);
            var kind = m.Groups["kind"].Success ? m.Groups["kind"].Value : "one";
            actions.Add(new ClickByPosition(position, kind));
            return true;
        }

        if ((m = TabAbout().Match(text)).Success)
        {
            actions.Add(new SwitchBrowserTab(m.Groups["title"].Value));
            return true;
        }

        if ((m = TabNamed().Match(text)).Success && !NotTabTitles.Contains(m.Groups["title"].Value))
        {
            actions.Add(new SwitchBrowserTab(m.Groups["title"].Value));
            return true;
        }

        if ((m = SearchFor().Match(text)).Success)
        {
            actions.Add(new SearchSite(m.Groups["query"].Value));
            return true;
        }

        if ((m = GoTo().Match(text)).Success && (Sites.AsAddress(m.Groups["target"].Value) is not null ||
                                                  Sites.Find(m.Groups["target"].Value) is not null))
        {
            actions.Add(OpenTarget(m.Groups["target"].Value));
            return true;
        }

        if ((m = Open().Match(text)).Success && !text.Contains(" and ") && !text.Contains(" then "))
        {
            var target = m.Groups["target"].Value;
            // "Open the other tab" is about browser tabs, never a program called "other tab".
            if (target.Split(' ').Length <= 5 && target != "tab" && !target.EndsWith(" tab", StringComparison.Ordinal))
            {
                actions.Add(OpenTarget(target));
                return true;
            }
        }

        if ((m = Type().Match(text)).Success)
        {
            actions.Add(new TypeText(m.Groups["text"].Value));
            return true;
        }

        if ((m = Press().Match(text)).Success)
        {
            var rest = m.Groups["rest"].Value;
            if (KeyChord.TryParseSpoken(rest, out var chord))
            {
                actions.Add(new PressKeys(chord));
                return true;
            }

            var name = Article().Replace(rest, "");
            name = ElementSuffix().Replace(name, "");
            if (name.Length > 0 && name.Split(' ').Length <= 8 && !name.Contains(" and "))
            {
                actions.Add(new ClickByName(name));
                return true;
            }
        }

        return false;
    }

    public static VoiceAction OpenTarget(string target)
    {
        target = Article().Replace(target.Trim(), "");
        target = AppSuffix().Replace(target, "");
        if (Sites.AsAddress(target) is { } address) return new OpenUrl(address);
        // Sites are resolved after installed apps, so "open Slack" prefers the app.
        return new OpenApp(target);
    }

    private static VoiceAction? Single(string text) => text switch
    {
        "send" or "submit" or "send it" or "press enter" or "hit enter" or "enter" => new Send(),

        "new line" or "next line" => new PressKeys(Modifiers.Shift, Key.Enter),
        "new paragraph" => new PressKeys(Modifiers.Shift, Key.Enter, 2),
        "escape" or "press escape" => new PressKeys(Key.Escape),
        "press tab" or "next field" => new PressKeys(Key.Tab),
        "previous field" => new PressKeys(Modifiers.Shift, Key.Tab),

        "select all" or "select everything" => new PressKeys(Modifiers.Ctrl, Key.A),
        "select the last word" or "select last word" => new PressKeys(Modifiers.Ctrl | Modifiers.Shift, Key.Left),
        "delete the last word" or "delete last word" or "delete word" => new PressKeys(Modifiers.Ctrl, Key.Backspace),
        "start over" or "scratch that" or "delete that" => new ScratchLast(),
        "undo" or "undo that" => new PressKeys(Modifiers.Ctrl, Key.Z),
        "redo" or "redo that" => new PressKeys(Modifiers.Ctrl, Key.Y),
        "copy" or "copy that" or "copy this" => new PressKeys(Modifiers.Ctrl, Key.C),
        "paste" or "paste that" or "paste it" => new PressKeys(Modifiers.Ctrl, Key.V),
        "cut" or "cut that" or "cut this" => new PressKeys(Modifiers.Ctrl, Key.X),
        "save" or "save this" or "save it" or "save the file" => new PressKeys(Modifiers.Ctrl, Key.S),

        "start a meeting" or "new meeting" or "start a new meeting" => new OpenUrl("https://meet.google.com/new"),

        "new tab" or "open a new tab" => new PressKeys(Modifiers.Ctrl, Key.T),
        // "closed tab" is how the recogniser sometimes hears a slowly spoken "close tab".
        "close tab" or "closed tab" or "close the tab" or "close this tab" or "close that tab" => new PressKeys(Modifiers.Ctrl, Key.W),
        "next tab" => new PressKeys(Modifiers.Ctrl, Key.Tab),
        "previous tab" or "last tab" => new PressKeys(Modifiers.Ctrl | Modifiers.Shift, Key.Tab),
        "reopen tab" or "reopen closed tab" or "reopen the last tab" => new PressKeys(Modifiers.Ctrl | Modifiers.Shift, Key.T),
        "reload" or "refresh" or "reload the page" or "refresh the page" or "reload it" or "refresh it" => new PressKeys(Key.F5),

        "minimize" or "minimize this" or "minimize it" or "minimize that" or "minimize window" or "minimize this window" => new ControlWindow(WindowCommand.Minimize),
        "close this" or "close window" or "close this window" or "close that window" => new ControlWindow(WindowCommand.Close),
        "quit this" or "quit this app" or "quit" => new ControlWindow(WindowCommand.Quit),
        "maximize" or "maximize this" or "maximize it" or "maximize that" or "maximize window" => new PressKeys(Modifiers.Win, Key.Up),
        "show desktop" or "show the desktop" => new RunSystem(SystemCommand.ShowDesktop),

        "volume up" or "turn it up" or "louder" or "turn up the volume" => new Volume(VolumeChange.Up),
        "volume down" or "turn it down" or "quieter" or "turn down the volume" => new Volume(VolumeChange.Down),
        "mute" or "mute the sound" or "mute the audio" or "kill the sound" or "kill the audio" or
            "turn off the sound" or "turn the sound off" or "turn off the audio" or "turn the audio off" =>
            new Volume(VolumeChange.Mute),
        "unmute" or "unmute the sound" => new Volume(VolumeChange.Unmute),

        "lock screen" or "lock the screen" or "lock the computer" or "lock my computer" => new RunSystem(SystemCommand.Lock),
        "dark mode" or "turn on dark mode" => new RunSystem(SystemCommand.DarkMode),
        "light mode" or "turn on light mode" => new RunSystem(SystemCommand.LightMode),
        "take a screenshot" or "screenshot" or "take screenshot" => new RunSystem(SystemCommand.Screenshot),
        "empty trash" or "empty the trash" or "empty recycle bin" or "empty the recycle bin" => new RunSystem(SystemCommand.EmptyTrash),

        // Bare "skip" is left alone: it is usually the name of a button.
        "next song" or "next track" or "skip song" or "skip this song" or "skip this one" or "skip track" or
            "skip this track" => new Media(MediaCommand.NextTrack),
        "previous song" or "previous track" or "last song" => new Media(MediaCommand.PreviousTrack),
        "pause the music" or "pause music" or "pause the video" or "stop the music" => new Media(MediaCommand.Pause),
        "play music" or "play the music" or "resume music" or "resume the music" or "play the video" => new Media(MediaCommand.Play),

        "switch windows" or "next window" or "switch window" => new PressKeys(Modifiers.Alt, Key.Tab),
        "next desktop" => new PressKeys(Modifiers.Ctrl | Modifiers.Win, Key.Right),
        "previous desktop" => new PressKeys(Modifiers.Ctrl | Modifiers.Win, Key.Left),

        "scroll down" or "page down" => new Scroll(ScrollDirection.Down),
        "scroll up" or "page up" => new Scroll(ScrollDirection.Up),
        "scroll to the top" or "scroll to top" or "go to the top" => new Scroll(ScrollDirection.Top),
        "scroll to the bottom" or "scroll to bottom" or "go to the bottom" => new Scroll(ScrollDirection.Bottom),

        "go back" => new PressKeys(Modifiers.Alt, Key.Left),
        "go forward" => new PressKeys(Modifiers.Alt, Key.Right),

        "new window" => new PressKeys(Modifiers.Ctrl, Key.N),
        "new terminal tab" or "new terminal" => new RunApp(AppCommand.NewTerminalTab),
        "new explorer window" or "new file explorer window" or "new finder window" => new RunApp(AppCommand.NewExplorerWindow),

        "new chat" => new ClickByName("new chat"),
        "next chat" => new PressKeys(Modifiers.Alt, Key.Down),
        "previous chat" => new PressKeys(Modifiers.Alt, Key.Up),

        "click in the text box" or "click the text box" or "focus the text box" => new FocusTextBox(),

        "help" or "what can i say" or "show commands" => new RunApp(AppCommand.ShowHelp),
        _ => null,
    };

    private static int Count(string word) =>
        int.TryParse(word, out var n) ? Math.Clamp(n, 1, 50)
        : Text.NumberWords.TryParse([word], 0, out var v, out _) ? (int)Math.Clamp(v, 1, 50)
        : 1;

    private static bool TryLevel(string spoken, out int level)
    {
        spoken = spoken.Replace("%", "").Replace(" percent", "").Trim();
        if (!int.TryParse(spoken, out level))
        {
            var words = spoken.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (!Text.NumberWords.TryParse(words, 0, out var value, out var used) || used != words.Length) return false;
            level = (int)value;
        }

        return level is >= 0 and <= 100;
    }

    [GeneratedRegex(@"[^\p{L}\p{N}\s'.:/@+%-]|(?<![\p{L}\p{N}])[.:]|[.:](?![\p{L}\p{N}/])")]
    private static partial Regex Punctuation();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\b(new|close|next|previous|reopen)tab\b", RegexOptions.IgnoreCase)]
    private static partial Regex JoinedTab();

    [GeneratedRegex(@"^(can you|could you|would you|will you|please|i want to|i want you to|i'd like to|i would like to|go ahead and|let's|lets|just|um|uh)\s+")]
    private static partial Regex Politeness();

    [GeneratedRegex(@"\s+(please|for me|right now|for now|now|thanks|thank you|for (?:a )?(?:moment|second|sec|minute|bit))$")]
    private static partial Regex Trailing();

    [GeneratedRegex(@"\b(type|search)\b")]
    private static partial Regex CarriesWords();

    [GeneratedRegex(@"^(?:(?:(?:open up|open|make|create) )?(?:a )?(?:new|another|one more|another new) tab|(?:open up|open) (?:a )?tab)$")]
    private static partial Regex AnotherTab();

    [GeneratedRegex(@"^(?:(?:go|switch|move|jump)(?: over)? to |open up |open )(?:the |my )?(?<direction>next|previous|last) tab$")]
    private static partial Regex NeighbouringTab();

    [GeneratedRegex(@"^(?:delete|remove) (?:the )?last (?<n>\w+) words$")]
    private static partial Regex DeleteWords();

    [GeneratedRegex(@"^select (?:the )?last (?<n>\w+) words$")]
    private static partial Regex SelectWords();

    [GeneratedRegex(@"^(?:set (?:the )?)?volume (?:to )?(?<level>[\w ]+?%?)(?: percent)?$")]
    private static partial Regex VolumeLevel();

    [GeneratedRegex(@"^(?:(?:open|click|press|select|play|pick|go to|switch to) )?(?:the )?(?<ordinal>first|second|third|fourth|fifth|sixth|seventh|eighth|ninth|tenth|1st|2nd|3rd|[4-9]th|10th)(?: (?<kind>one|result|email|link|video|item|option|message|tab|button|file))?$")]
    private static partial Regex Position();

    [GeneratedRegex(@"^(?:go to|switch to|switch over to|go back to|open up|open|show me|pull up|bring up|find) (?:the |my )?(?<title>.+?) tab$")]
    private static partial Regex TabNamed();

    [GeneratedRegex(@"^(?:go to|switch to|switch over to|go back to|open up|open|show me|pull up|bring up|find) (?:the |my )?tab (?:about|with|for|called|named|that says) (?:the |my |a )?(?<title>.+)$")]
    private static partial Regex TabAbout();

    [GeneratedRegex(@"^search (?:for |up )?(?<query>.+)$")]
    private static partial Regex SearchFor();

    [GeneratedRegex(@"^(?:go to|visit|navigate to|switch to) (?<target>.+)$")]
    private static partial Regex GoTo();

    // The two-word verbs come first, or "open up my inbox" asks for an app called "up my inbox".
    [GeneratedRegex(@"^(?:open up|open|launch|start up|start|switch to) (?<target>.+)$")]
    private static partial Regex Open();

    [GeneratedRegex(@"^type (?<text>.+)$")]
    private static partial Regex Type();

    [GeneratedRegex(@"^(?:click|press|hit|tap|select|choose)(?: on)? (?<rest>.+)$")]
    private static partial Regex Press();

    [GeneratedRegex(@"^(the|a|an|my) ")]
    private static partial Regex Article();

    [GeneratedRegex(@" (button|link|option|menu item)$")]
    private static partial Regex ElementSuffix();

    [GeneratedRegex(@" (app|application|website|site)$")]
    private static partial Regex AppSuffix();

    [GeneratedRegex(@"^open (?:up )?(?<browser>[\w ]+?) and (?:go to|visit|open) (?<url>.+)$")]
    private static partial Regex BrowseAndGo();

    [GeneratedRegex(@"^(?:open|go to) (?:up )?(?<site>[\w ]+?) and (?:then )?search (?:for )?(?<query>.+)$")]
    private static partial Regex OpenAndSearch();
}
