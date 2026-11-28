using Nova.Core.Commands;

namespace Nova.Core.Intents;

/// <summary>
/// A guess is never allowed to send, delete, close or quit on its own. Exact commands keep
/// their own rules; this applies only to what the model worked out.
/// </summary>
public static class IntentRisk
{
    /// <summary>The question to ask before running, or null if the actions are harmless.</summary>
    public static string? Question(IReadOnlyList<VoiceAction> actions)
    {
        var risks = actions.Select(Describe).OfType<string>().Distinct().ToList();
        return risks.Count == 0 ? null : char.ToUpperInvariant(risks[0][0]) + string.Join(" and ", risks)[1..] + "?";
    }

    private static string? Describe(VoiceAction action) => action switch
    {
        Send => "send it",
        ScratchLast => "remove what was just typed",
        ControlWindow { Command: WindowCommand.Close } => "close this window",
        ControlWindow { Command: WindowCommand.Quit } => "quit this app",
        RunSystem { Command: SystemCommand.EmptyTrash } => "empty the Recycle Bin for good",
        PressKeys { Chord: var c } when c == new KeyChord(Modifiers.Ctrl, Key.W) => "close this tab",
        PressKeys { Chord: var c } when c == new KeyChord(Modifiers.Alt, Key.F4) => "close this window",
        PressKeys { Chord: var c } when c == new KeyChord(Modifiers.Ctrl, Key.X) => "cut the selection",
        PressKeys { Chord.Key: Key.Backspace or Key.Delete } => "delete text",
        PressKeys { Chord: var c } when c == new KeyChord(Modifiers.None, Key.Enter) => "press Enter",
        _ => null,
    };
}
