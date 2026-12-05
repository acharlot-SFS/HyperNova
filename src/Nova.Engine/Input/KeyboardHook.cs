using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Nova.Core.Data;
using Nova.Core.Input;
using Nova.Engine.Windows;

namespace Nova.Engine.Input;

/// <summary>A system-wide keyboard hook that only watches for the Nova button.</summary>
public sealed class KeyboardHook : IDisposable
{
    private readonly HotkeyTracker _tracker;
    private readonly Native.HookProc _proc;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private uint _threadId;
    private nint _hook;

    /// <summary>Raised off the hook thread; handlers may take their time.</summary>
    public event Action<HotkeyEvent, long>? Pressed;

    /// <summary>
    /// A physical key other than Nova's went down, or a mouse button was clicked (which one is
    /// not reported). Raised on the hook thread, so the handler must return immediately.
    /// </summary>
    public event Action? UserInput;

    private readonly Native.HookProc _mouseProc;
    private nint _mouseHook;

    private readonly Func<HotkeyKind> _key;

    public KeyboardHook(Func<HotkeyKind> key, Func<bool> commandMode)
    {
        _key = key;
        _tracker = new HotkeyTracker(key, vk => (Native.GetAsyncKeyState(vk) & 0x8000) != 0, commandMode);
        SystemEvents.SessionSwitch += OnSessionSwitch;
        _proc = Callback; // keep the delegates alive for as long as the hooks
        _mouseProc = MouseCallback;
        new Thread(Dispatch) { IsBackground = true, Name = "Nova hotkeys" }.Start();
        _thread = new Thread(Run) { IsBackground = true, Name = "Nova keyboard hook", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(5));
        if (_hook == 0) Log.Error("Could not install the keyboard hook; hotkeys are unavailable.");
        _watcher = new Timer(Watch, null, 60, 60);
    }

    private readonly Timer _watcher;

    /// <summary>
    /// Releases a held button as far as other apps are concerned, because Nova Mode began
    /// while it was down and keys are about to be pressed on the user's behalf.
    /// </summary>
    public void Detach() => Lift(_tracker.Detach());

    private static void Lift(IReadOnlyList<int> keys)
    {
        if (keys.Count == 0) return;
        try { InputSender.Lift(keys); }
        catch (InvalidOperationException e) { Log.Error("Releasing a key combination", e); }
    }

    public bool Installed => _hook != 0;

    private void Run()
    {
        _threadId = Native.GetCurrentThreadId();
        _hook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _proc, Native.GetModuleHandle(null), 0);
        _ready.Set();
        if (_hook == 0) return;
        // Clicks matter too: after one, "scratch that" can no longer tell where the cursor is.
        _mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _mouseProc, Native.GetModuleHandle(null), 0);

        // A low-level hook is called through this thread's message loop.
        while (Native.GetMessage(out _, 0, 0, 0) > 0) { }

        if (_mouseHook != 0) Native.UnhookWindowsHookEx(_mouseHook);
        Native.UnhookWindowsHookEx(_hook);
        _hook = 0;
    }

    private Action<int[]>? _capture;
    private Action<int[]>? _holding;
    private readonly Lock _captureGate = new();
    private readonly List<int> _chord = [];
    // Keys pressed while capturing: their repeats and releases must not reach other apps either.
    private readonly HashSet<int> _captured = [];

    /// <summary>
    /// Reports the virtual-key codes of the next key or combination, including middle and side
    /// mouse buttons, once one of them is let go. No app sees them. Reports none if cancelled by
    /// Esc, an ordinary click or <see cref="CancelCapture"/>.
    /// </summary>
    /// <param name="holding">Told which keys are down so far, each time another joins them.</param>
    public void CaptureNextKeys(Action<int[]> done, Action<int[]>? holding = null)
    {
        lock (_captureGate)
        {
            _chord.Clear();
            _capture = done;
            _holding = holding;
        }
    }

    public void CancelCapture() => FinishCapture(cancelled: true);

    private void FinishCapture(bool cancelled)
    {
        Action<int[]>? done;
        int[] keys;
        lock (_captureGate)
        {
            done = _capture;
            _capture = null;
            keys = cancelled ? [] : [.. _chord];
            _chord.Clear();
        }

        if (done is null) return;
        _tracker.Reset();
        if (!_events.IsAddingCompleted) _events.Add(() => done(keys));
    }

    // True if the event belongs to choosing a key and must go no further.
    private bool Capturing(int vk, bool down)
    {
        bool finished;
        lock (_captureGate)
        {
            if (!down)
            {
                if (!_captured.Remove(vk)) return false;
                finished = _chord.Contains(vk);
            }
            else
            {
                if (_captured.Contains(vk)) return true;
                if (_capture is null) return false;
                _captured.Add(vk);
                if (vk != 0x1B)
                {
                    _chord.Add(vk);
                    if (_holding is { } holding && !_events.IsAddingCompleted)
                    {
                        int[] soFar = [.. _chord];
                        _events.Add(() => holding(soFar));
                    }

                    return true;
                }

                _chord.Clear(); // Esc: report nothing
                finished = true;
            }
        }

        if (finished) FinishCapture(cancelled: false);
        return true;
    }

    private bool Binds(int vk) => Hotkey.Keys(_key()).Contains(vk);

    // True if the key is hidden from other apps.
    private bool Track(int vk, bool down)
    {
        var result = _tracker.Handle(vk, down);
        // Sending input from inside the hook would call the hook again, so do it elsewhere, at once.
        if (result.Lift is { } lift) ThreadPool.QueueUserWorkItem(_ => Lift(lift));

        // Windows drops hooks that are slow, so hand off immediately (and in order).
        if (result.Event != HotkeyEvent.None && !_events.IsAddingCompleted)
        {
            var at = Environment.TickCount64;
            _events.Add(() => Pressed?.Invoke(result.Event, at));
        }
        return result.Swallow;
    }

    private nint MouseCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            var message = (int)wParam;
            var middle = message is Native.WM_MBUTTONDOWN or Native.WM_MBUTTONUP;
            if (middle || message is Native.WM_XBUTTONDOWN or Native.WM_XBUTTONUP)
            {
                var data = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
                if (data.dwExtraInfo != Native.InjectedMarker)
                {
                    var vk = middle ? 0x04 : (data.mouseData >> 16) == 1 ? 0x05 : 0x06;
                    var down = message is Native.WM_MBUTTONDOWN or Native.WM_XBUTTONDOWN;
                    if (Capturing(vk, down)) return 1;
                    // Other buttons are left out, so a click never cancels what is being said.
                    if (Binds(vk))
                    {
                        if (Track(vk, down)) return 1;
                    }
                    else if (down) UserInput?.Invoke();
                }
            }
            else if (message is Native.WM_LBUTTONDOWN or Native.WM_RBUTTONDOWN)
            {
                CancelCapture();
                UserInput?.Invoke();
            }
        }

        return Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private nint Callback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            var data = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
            // Ignore our own typing, and the phantom Left Ctrl that AltGr layouts send.
            if (data.dwExtraInfo != Native.InjectedMarker && data.scanCode != 0x21D)
            {
                var down = wParam == Native.WM_KEYDOWN || wParam == Native.WM_SYSKEYDOWN;
                var up = wParam == Native.WM_KEYUP || wParam == Native.WM_SYSKEYUP;
                if (down || up)
                {
                    var vk = (int)data.vkCode;
                    if (Capturing(vk, down)) return 1;
                    var hidden = Track(vk, down);
                    // Nova's own button, alone or as part of a combination, is not the user typing.
                    if (down && !hidden && !Binds(vk)) UserInput?.Invoke();
                    if (hidden) return 1;
                }
            }
        }

        return Native.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private readonly BlockingCollection<Action> _events = [];

    private void Dispatch()
    {
        foreach (var work in _events.GetConsumingEnumerable())
        {
            try { work(); }
            catch (Exception ex) { Log.Error("Handling a hotkey", ex); }
        }
    }

    // Releases that happen on the lock screen never reach the hook.
    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e) => _tracker.Reset();

    // Windows hides keys from the hook while a program running as administrator is in front, so
    // a release there is never seen. While the button is held, look at the real state.
    private void Watch(object? _)
    {
        try
        {
            if (!_tracker.Holding) return;
            var result = _tracker.Sweep(blind: ForegroundApp.Current().OutOfReach);
            if (result.Event != HotkeyEvent.None && !_events.IsAddingCompleted)
            {
                var at = Environment.TickCount64;
                _events.Add(() => Pressed?.Invoke(result.Event, at));
            }
        }
        catch (Exception ex)
        {
            Log.Error("Checking the held button", ex);
        }
    }

    public void Dispose()
    {
        _watcher.Dispose();
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        _events.CompleteAdding();
        if (_threadId != 0) Native.PostThreadMessage(_threadId, Native.WM_QUIT, 0, 0);
        _thread.Join(TimeSpan.FromSeconds(2));
        _ready.Dispose();
    }
}
