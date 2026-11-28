using System.Runtime.InteropServices;
using Nova.Core.Data;
using Nova.Core.Input;
using Nova.Engine;
using Nova.Engine.Input;
using Nova.Engine.Reasoning;

namespace Nova.App;

/// <summary>What the pages work with.</summary>
public sealed record AppServices(DataStore Data, NovaEngine Engine, LocalReasoner Reasoner)
{
    public Settings Settings => Data.Settings;

    /// <summary>Absent when pages are only being rendered.</summary>
    public KeyboardHook? Hook { get; set; }

    public static string KeyName(HotkeyKind binding) => string.Join(" + ", Hotkey.Keys(binding).Select(SingleName));

    private static string SingleName(int code) => code switch
    {
        0xA5 => "Right Alt",
        0xA4 => "Left Alt",
        0xA3 => "Right Ctrl",
        0xA2 => "Left Ctrl",
        0xA1 => "Right Shift",
        0xA0 => "Left Shift",
        0x5B => "Left Windows",
        0x5C => "Right Windows",
        0x5D => "Menu key",
        0x14 => "Caps Lock",
        0x90 => "Num Lock",
        0x91 => "Scroll Lock",
        0x0D => "Enter",
        0x08 => "Backspace",
        0x20 => "Space",
        0x21 => "Page Up",
        0x22 => "Page Down",
        0x2C => "Print Screen",
        0x04 => "Middle mouse button",
        0x05 => "Mouse back button",
        0x06 => "Mouse forward button",
        _ => Printed(code),
    };

    /// <summary>True if the binding is something that would normally type or edit.</summary>
    public static bool UsedForTyping(HotkeyKind binding)
    {
        var keys = Hotkey.Keys(binding);
        // With Ctrl, Alt or Win in it, nothing is typed.
        if (keys.Any(k => k is 0x11 or 0x12 or 0x5B or 0x5C or (>= 0xA2 and <= 0xA5))) return false;
        return keys.Any(k => k is 0x08 or 0x09 or 0x0D or 0x20 || (k is < 0x60 or > 0x6F && Character(k) is not null));
    }

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyW(uint code, uint mapType);

    // The character a key types on this keyboard layout, if any.
    private static char? Character(int vk)
    {
        var c = (char)(MapVirtualKeyW((uint)vk, 2) & 0xFFFF);
        return c > ' ' && !char.IsControl(c) ? char.ToUpperInvariant(c) : null;
    }

    private static string Printed(int vk)
    {
        if (vk is >= 0x60 and <= 0x69) return "Numpad " + (vk - 0x60);
        if (Character(vk) is { } c) return c.ToString();
        var named = System.Windows.Input.KeyInterop.KeyFromVirtualKey(vk);
        return named == System.Windows.Input.Key.None ? $"Key {vk}" : named.ToString();
    }
}

/// <summary>A page that re-reads its data when shown or when something changed.</summary>
public interface IPage
{
    void Refresh();
}
