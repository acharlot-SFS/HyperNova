using System.ComponentModel;
using System.Runtime.InteropServices;
using Nova.Core.Commands;

namespace Nova.Engine.Input;

/// <summary>Synthesises key presses, typing, clicks and scrolling.</summary>
public static class InputSender
{
    private static readonly HashSet<ushort> Extended =
        [0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2C, 0x2D, 0x2E, 0x5B, 0x5C, 0xA3, 0xA5, 0xAD, 0xAE, 0xAF, 0xB0, 0xB1, 0xB2, 0xB3];

    private static readonly int[] ModifierKeys = [0x10, 0x11, 0x12, 0x5B, 0x5C];

    /// <summary>Waits for the user to let go of Ctrl, Alt, Shift and Win so typing is not turned into shortcuts.</summary>
    public static void WaitForModifiers(TimeSpan timeout)
    {
        var until = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < until && ModifierKeys.Any(k => (Native.GetAsyncKeyState(k) & 0x8000) != 0))
            Thread.Sleep(15);
    }

    /// <summary>Tells Windows these keys are up although the user is still holding them.</summary>
    public static void Lift(IReadOnlyList<int> keys)
    {
        var inputs = new List<Native.INPUT>();
        // Win or Alt released on its own opens the Start menu or an app's menu bar; an unused
        // key code in between prevents that.
        if (keys.Any(k => k is 0x5B or 0x5C or 0x12 or 0xA4 or 0xA5))
        {
            inputs.Add(Keyboard(0xE8, false));
            inputs.Add(Keyboard(0xE8, true));
        }

        foreach (var key in keys) inputs.Add(Keyboard((ushort)key, true));
        Send(inputs);
    }

    public static void Press(KeyChord chord, int times = 1)
    {
        var modifiers = new List<ushort>();
        if (chord.Modifiers.HasFlag(Modifiers.Ctrl)) modifiers.Add(0x11);
        if (chord.Modifiers.HasFlag(Modifiers.Alt)) modifiers.Add(0x12);
        if (chord.Modifiers.HasFlag(Modifiers.Shift)) modifiers.Add(0x10);
        if (chord.Modifiers.HasFlag(Modifiers.Win)) modifiers.Add(0x5B);

        var inputs = new List<Native.INPUT>();
        foreach (var m in modifiers) inputs.Add(Keyboard(m, false));
        for (var i = 0; i < Math.Max(1, times); i++)
        {
            inputs.Add(Keyboard((ushort)chord.Key, false));
            inputs.Add(Keyboard((ushort)chord.Key, true));
        }

        for (var i = modifiers.Count - 1; i >= 0; i--) inputs.Add(Keyboard(modifiers[i], true));
        Send(inputs);
    }

    public static void Tap(ushort virtualKey) => Send([Keyboard(virtualKey, false), Keyboard(virtualKey, true)]);

    /// <summary>Types text as Unicode characters. Line breaks are sent as Shift+Enter so chat apps do not send.</summary>
    public static void TypeText(string text)
    {
        var batch = new List<Native.INPUT>();
        foreach (var c in text)
        {
            if (c == '\r') continue;
            if (c == '\n')
            {
                Flush(batch);
                Press(new KeyChord(Modifiers.Shift, Key.Enter));
                continue;
            }

            batch.Add(Unicode(c, false));
            batch.Add(Unicode(c, true));
            if (batch.Count < 64) continue;
            Flush(batch);
            Thread.Sleep(4); // give slow apps time to keep up
        }

        Flush(batch);
    }

    public static void Wheel(int notches) => Send(
    [
        new Native.INPUT
        {
            type = Native.INPUT_MOUSE,
            u = new Native.InputUnion
            {
                mi = new Native.MOUSEINPUT
                {
                    dwFlags = Native.MOUSEEVENTF_WHEEL,
                    mouseData = unchecked((uint)(notches * 120)),
                    dwExtraInfo = Native.InjectedMarker,
                },
            },
        },
    ]);

    public static void Click(int x, int y)
    {
        Native.SetCursorPos(x, y);
        Send(
        [
            Mouse(Native.MOUSEEVENTF_LEFTDOWN),
            Mouse(Native.MOUSEEVENTF_LEFTUP),
        ]);
    }

    private static Native.INPUT Mouse(uint flags) => new()
    {
        type = Native.INPUT_MOUSE,
        u = new Native.InputUnion { mi = new Native.MOUSEINPUT { dwFlags = flags, dwExtraInfo = Native.InjectedMarker } },
    };

    private static Native.INPUT Keyboard(ushort vk, bool up) => new()
    {
        type = Native.INPUT_KEYBOARD,
        u = new Native.InputUnion
        {
            ki = new Native.KEYBDINPUT
            {
                wVk = vk,
                dwFlags = (up ? Native.KEYEVENTF_KEYUP : 0) | (Extended.Contains(vk) ? Native.KEYEVENTF_EXTENDEDKEY : 0),
                dwExtraInfo = Native.InjectedMarker,
            },
        },
    };

    private static Native.INPUT Unicode(char c, bool up) => new()
    {
        type = Native.INPUT_KEYBOARD,
        u = new Native.InputUnion
        {
            ki = new Native.KEYBDINPUT
            {
                wScan = c,
                dwFlags = Native.KEYEVENTF_UNICODE | (up ? Native.KEYEVENTF_KEYUP : 0),
                dwExtraInfo = Native.InjectedMarker,
            },
        },
    };

    private static void Flush(List<Native.INPUT> batch)
    {
        if (batch.Count == 0) return;
        Send(batch);
        batch.Clear();
    }

    private static void Send(List<Native.INPUT> inputs)
    {
        var array = inputs.ToArray();
        var sent = Native.SendInput((uint)array.Length, array, Marshal.SizeOf<Native.INPUT>());
        if (sent != array.Length)
        {
            // Windows blocks input into apps running as administrator.
            var error = new Win32Exception(Marshal.GetLastWin32Error());
            throw new InvalidOperationException("Windows blocked the key press (is that app running as administrator?). " + error.Message);
        }
    }
}
