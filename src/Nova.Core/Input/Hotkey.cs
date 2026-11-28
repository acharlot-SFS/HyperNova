using Nova.Core.Data;

namespace Nova.Core.Input;

/// <summary>
/// A binding is one key or up to four held together. The virtual-key codes are packed one per
/// byte into a <see cref="HotkeyKind"/>, so a single key is simply its own code.
/// </summary>
public static class Hotkey
{
    public const int MostKeys = 4;

    public static int[] Keys(HotkeyKind binding)
    {
        var packed = unchecked((uint)(int)binding);
        var keys = new List<int>(MostKeys);
        for (; packed != 0; packed >>= 8) keys.Add((int)(packed & 0xFF));
        return [.. keys];
    }

    public static bool IsCombination(HotkeyKind binding) => Keys(binding).Length > 1;

    /// <summary>
    /// The same keys always give the same value, in the order they are usually read:
    /// Win, Ctrl, Shift, Alt, then the rest. Null if there are none or too many.
    /// </summary>
    public static HotkeyKind? Combine(IEnumerable<int> keys)
    {
        var ordered = keys.Distinct().OrderBy(Rank).ThenBy(k => k).ToList();
        if (ordered.Count is 0 or > MostKeys || ordered.Any(k => k is <= 0 or > 0xFF)) return null;

        uint packed = 0;
        for (var i = 0; i < ordered.Count; i++) packed |= (uint)ordered[i] << (8 * i);
        return (HotkeyKind)unchecked((int)packed);
    }

    private static int Rank(int vk) => vk switch
    {
        0x5B or 0x5C => 0,
        0x11 or 0xA2 or 0xA3 => 1,
        0x10 or 0xA0 or 0xA1 => 2,
        0x12 or 0xA4 or 0xA5 => 3,
        _ => 4,
    };

    /// <summary>Not the two main mouse buttons, and not Esc, which cancels choosing a key.</summary>
    public static bool CanBind(HotkeyKind binding)
    {
        var keys = Keys(binding);
        return keys.Length > 0 && keys.Distinct().Count() == keys.Length && keys.All(k => k is > 2 and < 255 and not 0x1B);
    }
}
