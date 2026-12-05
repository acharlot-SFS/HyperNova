using Nova.Core.Data;

namespace Nova.Core.Input;

public enum HotkeyEvent { None, Started, Stopped, Cancelled }

/// <param name="Swallow">Hide this key event from other apps.</param>
/// <param name="Lift">
/// Keys of a combination that other apps already saw go down. Tell Windows they are up, or
/// whatever Nova types next would become a shortcut.
/// </param>
public readonly record struct KeyResult(HotkeyEvent Event, bool Swallow, IReadOnlyList<int>? Lift = null);

/// <summary>
/// Turns raw key events into "the Nova button is held", without getting in the way of ordinary
/// shortcuts.
/// </summary>
/// <param name="stillDown">
/// Asks the system whether a key is really held. Releases can go unseen (Win+L, a security
/// prompt), and without this a "stuck" key would disable the button.
/// </param>
/// <param name="alwaysHide">
/// True in Nova Mode, where keys are pressed for you while the button is held, so the button
/// itself must not reach other apps.
/// </param>
public sealed class HotkeyTracker(Func<HotkeyKind> binding, Func<int, bool>? stillDown = null, Func<bool>? alwaysHide = null)
{
    private readonly Lock _gate = new();
    private int[]? _holding;
    private readonly HashSet<int> _down = [];

    // Keys whose press was hidden; exactly those releases are hidden too, so nothing sticks down.
    private readonly HashSet<int> _swallowed = [];
    // Keys still physically held that Windows has been told are up.
    private readonly HashSet<int> _lifted = [];

    /// <summary>
    /// Shift, Ctrl, Left Alt and Win are passed through while typing when one of them alone is
    /// the button, so that shortcuts keep working. Anything else is hidden while held.
    /// </summary>
    private static bool PassesThrough(int vk) => vk is 0x10 or 0x11 or 0x12 or (>= 0xA0 and <= 0xA4) or 0x5B or 0x5C;

    /// <summary>Forgets everything, e.g. after the screen was locked.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _holding = null;
            _down.Clear();
            _swallowed.Clear();
            _lifted.Clear();
        }
    }

    public KeyResult Handle(int vk, bool isDown)
    {
        lock (_gate) return isDown ? Press(vk) : Release(vk);
    }

    /// <summary>True while the button is believed to be held.</summary>
    public bool Holding
    {
        get { lock (_gate) return _holding is not null; }
    }

    /// <summary>
    /// Checks a held button against the real world, because Windows does not tell Nova about keys
    /// pressed or released while a program running as administrator is in front (Task Manager,
    /// say). Without this, the release goes unseen and the button stays "held" for good.
    /// </summary>
    /// <param name="blind">
    /// True when the window in front is one the hook cannot hear. Keys Nova hides from Windows
    /// look released to it, so nothing else can say whether they are still down.
    /// </param>
    public KeyResult Sweep(bool blind)
    {
        lock (_gate)
        {
            if (_holding is not { } held) return default;
            var gone = blind || (stillDown is not null
                && held.Any(k => !_swallowed.Contains(k) && !_lifted.Contains(k) && !stillDown(k)));
            if (!gone) return default;

            // Hidden keys stay listed so their real release, when seen, is hidden too.
            foreach (var key in held)
            {
                _down.Remove(key);
                _lifted.Remove(key);
            }

            _holding = null;
            return new KeyResult(HotkeyEvent.Stopped, false);
        }
    }

    /// <summary>
    /// Nova Mode began while the button was held. Returns the keys other apps still think are
    /// down, which must now be released; their repeats stay hidden.
    /// </summary>
    public IReadOnlyList<int> Detach()
    {
        lock (_gate)
        {
            if (_holding is null) return [];
            var seen = _holding.Where(k => k > 6 && !_swallowed.Contains(k) && !_lifted.Contains(k)).ToList();
            foreach (var key in seen)
            {
                _swallowed.Add(key);
                _lifted.Add(key);
            }

            return seen;
        }
    }

    private KeyResult Release(int vk)
    {
        _down.Remove(vk);
        _lifted.Remove(vk);
        var swallow = _swallowed.Remove(vk);
        if (_holding?.Contains(vk) != true) return new KeyResult(HotkeyEvent.None, swallow);
        _holding = null;
        return new KeyResult(HotkeyEvent.Stopped, swallow);
    }

    private KeyResult Press(int vk)
    {
        // Hidden keys look released to the system, so it cannot be asked about those.
        if (stillDown is not null)
            _down.RemoveWhere(k => k != vk && !_swallowed.Contains(k) && !_lifted.Contains(k) && !stillDown(k));
        if (!_down.Add(vk)) return new KeyResult(HotkeyEvent.None, _swallowed.Contains(vk)); // auto-repeat
        _swallowed.Remove(vk);

        if (_holding is not null && !_holding.Contains(vk))
        {
            // Another key while holding means it is a shortcut, not speech.
            _holding = null;
            return new KeyResult(HotkeyEvent.Cancelled, false);
        }

        // Exactly the binding's keys are down; anything extra means somebody's own shortcut.
        var keys = Hotkey.Keys(binding());
        if (!keys.Contains(vk) || keys.Length != _down.Count || !keys.All(_down.Contains)) return default;

        _holding = keys;
        var hide = keys.Length > 1 || !PassesThrough(vk) || alwaysHide?.Invoke() == true;
        if (hide) _swallowed.Add(vk);

        // The earlier keys of a combination went through before it was known to be one.
        // Mouse buttons cannot be lifted by sending a key.
        var lift = keys.Where(k => k != vk && k > 6 && !_swallowed.Contains(k) && _lifted.Add(k)).ToList();
        return new KeyResult(HotkeyEvent.Started, hide, lift.Count > 0 ? lift : null);
    }
}
