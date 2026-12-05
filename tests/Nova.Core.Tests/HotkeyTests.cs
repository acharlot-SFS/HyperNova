using Nova.Core.Data;
using Nova.Core.Input;

namespace Nova.Core.Tests;

public class HotkeyTests
{
    private const int RightAlt = 0xA5;
    private const int LeftCtrl = 0xA2;
    private const int RightCtrl = 0xA3;
    private const int LeftShift = 0xA0;
    private const int Space = 0x20;
    private const int C = 0x43;

    private static HotkeyKind Combo(params int[] keys) => Hotkey.Combine(keys)!.Value;

    private static HotkeyTracker Button(HotkeyKind key, Func<int, bool>? stillDown = null, Func<bool>? alwaysHide = null) =>
        new(() => key, stillDown, alwaysHide);

    [Fact]
    public void HoldingTheButtonStartsAndStops()
    {
        var keys = Button(HotkeyKind.RightAlt);
        var down = keys.Handle(RightAlt, true);
        Assert.Equal(HotkeyEvent.Started, down.Event);
        Assert.True(down.Swallow);
        Assert.Equal(HotkeyEvent.None, keys.Handle(RightAlt, true).Event); // auto-repeat
        var up = keys.Handle(RightAlt, false);
        Assert.Equal(HotkeyEvent.Stopped, up.Event);
        Assert.True(up.Swallow);
    }

    [Fact]
    public void ARelease_unseen_in_an_administrator_window_is_noticed_and_the_next_press_works()
    {
        var keys = Button(HotkeyKind.RightAlt);
        Assert.Equal(HotkeyEvent.Started, keys.Handle(RightAlt, true).Event);
        Assert.Equal(HotkeyEvent.None, keys.Sweep(blind: false).Event); // nothing to go on yet
        Assert.Equal(HotkeyEvent.Stopped, keys.Sweep(blind: true).Event);
        Assert.False(keys.Holding);
        Assert.Equal(HotkeyEvent.None, keys.Sweep(blind: true).Event); // only once
        // The release was never seen, yet the next press starts again rather than counting as a repeat.
        Assert.Equal(HotkeyEvent.Started, keys.Handle(RightAlt, true).Event);
    }

    [Fact]
    public void A_shown_key_that_is_really_up_ends_the_hold_without_being_blind()
    {
        // Ctrl alone is passed through to other apps, so Windows can be asked whether it is still down.
        var held = true;
        var keys = Button(HotkeyKind.LeftCtrl, stillDown: _ => held);
        Assert.Equal(HotkeyEvent.Started, keys.Handle(LeftCtrl, true).Event);
        Assert.Equal(HotkeyEvent.None, keys.Sweep(blind: false).Event);
        held = false;
        Assert.Equal(HotkeyEvent.Stopped, keys.Sweep(blind: false).Event);
        Assert.Equal(HotkeyEvent.Started, keys.Handle(LeftCtrl, true).Event);
    }

    [Fact]
    public void AnotherKeyWhileHoldingCancels()
    {
        var keys = Button(HotkeyKind.RightAlt);
        keys.Handle(RightAlt, true);
        Assert.Equal(HotkeyEvent.Cancelled, keys.Handle(C, true).Event);
        keys.Handle(C, false);
        Assert.Equal(HotkeyEvent.None, keys.Handle(RightAlt, false).Event);
    }

    [Fact]
    public void PartOfSomeoneElsesShortcutIsIgnored()
    {
        var keys = Button(HotkeyKind.RightAlt);
        keys.Handle(LeftCtrl, true);
        var result = keys.Handle(RightAlt, true);
        Assert.Equal(HotkeyEvent.None, result.Event);
        Assert.False(result.Swallow);
        Assert.False(keys.Handle(RightAlt, false).Swallow);
    }

    [Fact]
    public void AModifierAloneStaysUsableForShortcutsWhileTypingButNotInCommandMode()
    {
        var commands = false;
        var keys = Button(HotkeyKind.RightCtrl, alwaysHide: () => commands);
        Assert.False(keys.Handle(RightCtrl, true).Swallow);
        Assert.False(keys.Handle(RightCtrl, false).Swallow);

        commands = true;
        Assert.True(keys.Handle(RightCtrl, true).Swallow);
        Assert.True(keys.Handle(RightCtrl, false).Swallow);
    }

    [Fact]
    public void SwitchingToCommandsWhileHeldReleasesTheButtonFromOtherApps()
    {
        var keys = Button(HotkeyKind.RightCtrl);
        Assert.Empty(keys.Detach()); // nothing held
        keys.Handle(RightCtrl, true);
        Assert.Equal([RightCtrl], keys.Detach());
        Assert.Empty(keys.Detach()); // only once
        Assert.True(keys.Handle(RightCtrl, true).Swallow); // repeats stay hidden
        var up = keys.Handle(RightCtrl, false);
        Assert.Equal(HotkeyEvent.Stopped, up.Event);
        Assert.True(up.Swallow);
    }

    [Fact]
    public void KeysWhoseReleaseWasNeverSeenDoNotBlockTheButton()
    {
        // Win+L locks the screen, so neither release reaches the hook.
        var keys = Button(HotkeyKind.RightAlt, stillDown: _ => false);
        keys.Handle(0x5B, true);
        keys.Handle(0x4C, true);
        Assert.Equal(HotkeyEvent.Started, keys.Handle(RightAlt, true).Event);
        Assert.Equal(HotkeyEvent.Stopped, keys.Handle(RightAlt, false).Event);
    }

    [Fact]
    public void ResetForgetsAHalfFinishedHold()
    {
        var keys = Button(HotkeyKind.RightAlt);
        keys.Handle(RightAlt, true);
        keys.Reset();
        Assert.Equal(HotkeyEvent.Started, keys.Handle(RightAlt, true).Event);
    }

    [Fact]
    public void AnyKeyCanBeBound()
    {
        const int J = 0x4A;
        var keys = Button((HotkeyKind)J);
        var down = keys.Handle(J, true);
        Assert.Equal(HotkeyEvent.Started, down.Event);
        Assert.True(down.Swallow);
        Assert.True(keys.Handle(J, false).Swallow);
    }

    [Fact]
    public void ACombinationStartsWhenItsLastKeyGoesDownAndLiftsTheOthers()
    {
        var keys = Button(Combo(LeftCtrl, Space));
        var first = keys.Handle(LeftCtrl, true);
        Assert.Equal(HotkeyEvent.None, first.Event);
        Assert.False(first.Swallow);

        var last = keys.Handle(Space, true);
        Assert.Equal(HotkeyEvent.Started, last.Event);
        Assert.True(last.Swallow);
        Assert.Equal([LeftCtrl], last.Lift!);
        Assert.True(keys.Handle(Space, true).Swallow); // auto-repeat

        var up = keys.Handle(Space, false);
        Assert.Equal(HotkeyEvent.Stopped, up.Event);
        Assert.True(up.Swallow);

        // Ctrl is still held, so the other key starts it again, with nothing left to lift.
        var again = keys.Handle(Space, true);
        Assert.Equal(HotkeyEvent.Started, again.Event);
        Assert.Null(again.Lift);
        Assert.Equal(HotkeyEvent.Stopped, keys.Handle(LeftCtrl, false).Event);
        Assert.True(keys.Handle(Space, false).Swallow);
    }

    [Fact]
    public void ALiftedKeyIsStillCountedAsHeld()
    {
        // The system says a lifted or hidden key is up, though the user has not let go.
        var live = new HashSet<int> { LeftCtrl };
        var keys = Button(Combo(LeftCtrl, Space), live.Contains);
        keys.Handle(LeftCtrl, true);
        keys.Handle(Space, true);
        live.Clear();
        keys.Handle(Space, false);
        Assert.Equal(HotkeyEvent.Started, keys.Handle(Space, true).Event);
    }

    [Fact]
    public void AnExtraKeyMeansItIsNotTheCombination()
    {
        var keys = Button(Combo(LeftCtrl, Space));
        keys.Handle(LeftCtrl, true);
        keys.Handle(LeftShift, true);
        var result = keys.Handle(Space, true);
        Assert.Equal(HotkeyEvent.None, result.Event);
        Assert.False(result.Swallow);
    }

    [Fact]
    public void ACombinationHasOneValueWhateverOrderItWasPressed()
    {
        Assert.Equal(Combo(LeftCtrl, Space), Combo(Space, LeftCtrl));
        Assert.Equal([LeftCtrl, Space], Hotkey.Keys(Combo(Space, LeftCtrl)));
        Assert.Equal(HotkeyKind.F8, Combo(0x77));
        // Right Alt is above 0x7F, so this value is negative; it must still unpack.
        Assert.Equal(4, Hotkey.Keys(Combo(0x5B, 0xA2, 0xA0, 0xA5)).Length);
        Assert.Null(Hotkey.Combine([1, 2, 3, 4, 5]));
        Assert.False(Hotkey.CanBind((HotkeyKind)(-1)));
    }
}
