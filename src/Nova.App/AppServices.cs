using System.Runtime.InteropServices;
using Nova.Core.Data;
using Nova.Core.Input;
using Nova.Engine;
using Nova.Engine.Input;
using Nova.Engine.Reasoning;

namespace Nova.App;

/// <summary>What the pages work with.</summary>
public sealed record AppServices(DataStore Data, NovaEngine Engine, LocalReasoner Reasoner,
    DelegateModels? Delegates = null)
{
    public Settings Settings => Data.Settings;

    /// <summary>Absent when pages are only being rendered.</summary>
    public KeyboardHook? Hook { get; set; }

    /// <summary>Stands for the Windows key in a name.</summary>
    public const string WindowsKey = "⊞";

    /// <summary>
    /// What the button is called. A key found on both sides of the keyboard means the left one
    /// unless it is marked (r).
    /// </summary>
    public static string KeyName(HotkeyKind binding) => string.Join(" + ", Hotkey.Keys(binding).Select(SingleName));

    // The space does not break, so a key and its mark stay together.
    private const string OnTheRight = " (r)";

    private static string SingleName(int code) => code switch
    {
        0x12 or 0xA4 => "Alt",
        0xA5 => "Alt" + OnTheRight,
        0x11 or 0xA2 => "Ctrl",
        0xA3 => "Ctrl" + OnTheRight,
        0x10 or 0xA0 => "Shift",
        0xA1 => "Shift" + OnTheRight,
        0x5B => WindowsKey,
        0x5C => WindowsKey + OnTheRight,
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
