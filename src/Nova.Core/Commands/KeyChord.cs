namespace Nova.Core.Commands;

[Flags]
public enum Modifiers
{
    None = 0,
    Ctrl = 1,
    Alt = 2,
    Shift = 4,
    Win = 8,
}

/// <summary>Windows virtual-key codes used by the commands.</summary>
public enum Key : ushort
{
    Backspace = 0x08,
    Tab = 0x09,
    Enter = 0x0D,
    Escape = 0x1B,
    Space = 0x20,
    PageUp = 0x21,
    PageDown = 0x22,
    End = 0x23,
    Home = 0x24,
    Left = 0x25,
    Up = 0x26,
    Right = 0x27,
    Down = 0x28,
    PrintScreen = 0x2C,
    Delete = 0x2E,
    D0 = 0x30, D1, D2, D3, D4, D5, D6, D7, D8, D9,
    A = 0x41, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
    F1 = 0x70, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
}

public sealed record KeyChord(Modifiers Modifiers, Key Key)
{
    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(Modifiers.Ctrl)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(Modifiers.Win)) parts.Add("Win");
        if (Modifiers.HasFlag(Modifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(Modifiers.Shift)) parts.Add("Shift");
        var key = Key.ToString();
        if (Key is >= Key.D0 and <= Key.D9) key = key[1..];
        parts.Add(key);
        return string.Join("+", parts);
    }

    /// <summary>Parses "command c", "control shift t" or "alt f4" as spoken.</summary>
    public static bool TryParseSpoken(string phrase, out KeyChord chord)
    {
        chord = new KeyChord(Modifiers.None, Key.Enter);
        var words = phrase.ToLowerInvariant()
            .Replace("+", " ").Replace("-", " ")
            .Replace("page up", "pageup").Replace("page down", "pagedown")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w is not ("and" or "plus" or "the" or "key" or "arrow"))
            .ToList();

        var modifiers = Modifiers.None;
        while (words.Count > 1)
        {
            var modifier = words[0] switch
            {
                // Mac habits carry over: "command" is Ctrl on Windows.
                "command" or "control" or "ctrl" or "cmd" => Modifiers.Ctrl,
                "alt" or "option" => Modifiers.Alt,
                "shift" => Modifiers.Shift,
                "windows" or "win" => Modifiers.Win,
                _ => Modifiers.None,
            };
            if (modifier == Modifiers.None) break;
            modifiers |= modifier;
            words.RemoveAt(0);
        }

        var name = string.Join("", words);
        // A letter spoken aloud is often transcribed as the word it sounds like.
        if (modifiers != Modifiers.None) name = SpokenLetter(name);

        if (!TryKey(name, out var key)) return false;
        chord = new KeyChord(modifiers, key);
        return true;
    }

    private static string SpokenLetter(string name) => name switch
    {
        "see" or "sea" => "c",
        "bee" or "be" => "b",
        "pea" => "p",
        "tea" or "tee" => "t",
        "you" => "u",
        "are" => "r",
        "why" => "y",
        "jay" => "j",
        "kay" => "k",
        "ex" => "x",
        "zed" or "zee" => "z",
        "vee" => "v",
        "queue" or "cue" => "q",
        "eye" => "i",
        "oh" => "o",
        _ => name,
    };

    private static bool TryKey(string name, out Key key)
    {
        key = name switch
        {
            "enter" or "return" => Key.Enter,
            "escape" or "esc" => Key.Escape,
            "tab" => Key.Tab,
            "space" or "spacebar" => Key.Space,
            "backspace" => Key.Backspace,
            "delete" or "del" => Key.Delete,
            "home" => Key.Home,
            "end" => Key.End,
            "pageup" => Key.PageUp,
            "pagedown" => Key.PageDown,
            "up" => Key.Up,
            "down" => Key.Down,
            "left" => Key.Left,
            "right" => Key.Right,
            "zero" => Key.D0,
            "one" => Key.D1,
            "two" => Key.D2,
            "three" => Key.D3,
            "four" => Key.D4,
            "five" => Key.D5,
            "six" => Key.D6,
            "seven" => Key.D7,
            "eight" => Key.D8,
            "nine" => Key.D9,
            _ => 0,
        };
        if (key != 0) return true;

        if (name.Length == 1 && name[0] is >= 'a' and <= 'z')
        {
            key = Key.A + (ushort)(name[0] - 'a');
            return true;
        }

        if (name.Length == 1 && name[0] is >= '0' and <= '9')
        {
            key = Key.D0 + (ushort)(name[0] - '0');
            return true;
        }

        if (name.Length is 2 or 3 && name[0] == 'f' && int.TryParse(name[1..], out var f) && f is >= 1 and <= 12)
        {
            key = Key.F1 + (ushort)(f - 1);
            return true;
        }

        return false;
    }
}
