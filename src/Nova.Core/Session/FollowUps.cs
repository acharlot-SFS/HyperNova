using System.Text.RegularExpressions;
using Nova.Core.Commands;

namespace Nova.Core.Session;

/// <summary>The window in front.</summary>
public sealed record Front(nint Window, string Name, bool Browser = false);

/// <summary>What a follow-up turned out to mean. No actions: there is nothing it could mean.</summary>
public sealed record FollowUp(IReadOnlyList<VoiceAction> Actions, string? Question = null);

/// <summary>
/// A short note of what the last command acted on, so that "close it" and "do that again" mean
/// something. It lasts a minute, ends as soon as the user does anything by hand or another window
/// comes forward, and is only ever held in memory.
/// </summary>
public sealed partial class FollowUps(TimeProvider clock)
{
    private static readonly TimeSpan Lasts = TimeSpan.FromSeconds(60);
    private static readonly string[] Browsers =
        ["chrome", "google chrome", "edge", "microsoft edge", "firefox", "brave", "opera", "vivaldi", "arc", "browser"];

    private enum Thing { Nothing, Tab, ClosedTab, Window }

    private sealed record Note(Thing It, IReadOnlyList<VoiceAction>? Again, nint Window, DateTimeOffset At);

    private readonly Lock _gate = new();
    private Note? _note;
    private (Note? Note, DateTimeOffset At) _dropped;

    /// <summary>Takes note of commands that were carried out.</summary>
    /// <param name="after">The window in front once they had run.</param>
    /// <param name="opening">An app is still starting, so the window in front is not yet its.</param>
    public void Did(IReadOnlyList<VoiceAction> actions, Front after, bool opening = false)
    {
        lock (_gate)
        {
            var it = Current(after.Window, anyWindow: true)?.It ?? Thing.Nothing;
            var window = after.Window;
            foreach (var action in actions)
            {
                it = action switch
                {
                    SwitchBrowserTab or OpenUrl => Thing.Tab,
                    OpenApp app => !opening && !Browsers.Contains(app.Name.Trim().ToLowerInvariant()) &&
                                   (after.Browser || Sites.Known.Any(s => s.Name.Equals(app.Name, StringComparison.OrdinalIgnoreCase)))
                        ? Thing.Tab
                        : Thing.Window,
                    PressKeys keys => OfKeys(keys.Chord, it),
                    // These leave things as they were.
                    Scroll or Volume or Media or SearchSite or FocusTextBox or RunSystem => it,
                    // After these, "it" could be anything.
                    _ => Thing.Nothing,
                };
                // A window that is still appearing cannot be checked for.
                if (action is OpenApp or OpenUrl) window = 0;
            }

            _note = new Note(it, actions.All(Repeatable) ? [.. actions] : null, window, clock.GetUtcNow());
        }
    }

    private static Thing OfKeys(KeyChord chord, Thing before)
    {
        var ctrl = chord.Modifiers == Modifiers.Ctrl;
        var ctrlShift = chord.Modifiers == (Modifiers.Ctrl | Modifiers.Shift);
        if (ctrl && chord.Key == Key.W) return Thing.ClosedTab;
        if ((ctrl && chord.Key is Key.T or Key.Tab) || (ctrlShift && chord.Key is Key.T or Key.Tab)) return Thing.Tab;
        if (chord.Modifiers == Modifiers.Alt && chord.Key == Key.Tab) return Thing.Window;
        return before;
    }

    // Nothing that writes, sends or cannot be taken back is done a second time unasked for by name.
    private static bool Repeatable(VoiceAction action) => action switch
    {
        TypeText or InsertText or Send or ScratchLast or RunApp => false,
        ControlWindow { Command: WindowCommand.Close or WindowCommand.Quit } => false,
        RunSystem { Command: SystemCommand.EmptyTrash or SystemCommand.Lock } => false,
        ClickByName click => !SensitiveNames.NeedsConfirmation(click.Name),
        _ => true,
    };

    /// <summary>The user did something themselves, so "it" may no longer be what Nova thinks.</summary>
    public void Forget()
    {
        lock (_gate)
        {
            if (_note is not null) _dropped = (_note, clock.GetUtcNow());
            _note = null;
        }
    }

    /// <summary>Undoes a <see cref="Forget"/> a moment ago: that click was on Nova's own talk button.</summary>
    public void KeepAfterAll()
    {
        lock (_gate)
        {
            if (_note is null && clock.GetUtcNow() - _dropped.At < TimeSpan.FromSeconds(1)) _note = _dropped.Note;
        }
    }

    private Note? Current(nint front, bool anyWindow = false) =>
        _note is { } note && clock.GetUtcNow() - note.At <= Lasts && (anyWindow || note.Window == 0 || note.Window == front)
            ? note
            : null;

    /// <summary>What a normalised phrase means here, or null if it is not a follow-up at all.</summary>
    public FollowUp? Read(string phrase, Func<Front> front)
    {
        var closing = Close().IsMatch(phrase);
        var reopening = Reopen().IsMatch(phrase);
        var again = Again().IsMatch(phrase);
        if (!closing && !reopening && !again && !Pointing().IsMatch(phrase)) return null;

        var now = front();
        lock (_gate)
        {
            var note = Current(now.Window);
            if (again) return new FollowUp(note?.Again ?? []);
            if (reopening && note?.It == Thing.ClosedTab)
                return new FollowUp([new PressKeys(Modifiers.Ctrl | Modifiers.Shift, Key.T)]);
            if (!closing) return new FollowUp([]);

            return note?.It switch
            {
                Thing.Tab => new FollowUp([new PressKeys(Modifiers.Ctrl, Key.W)]),
                // A whole window is asked about, by the name of what would actually close.
                Thing.Window => new FollowUp([new ControlWindow(WindowCommand.Close)], $"Close {now.Name}?"),
                _ => new FollowUp([]),
            };
        }
    }

    [GeneratedRegex(@"^(?:close|shut) (?:it|that|that one|it down)$")]
    private static partial Regex Close();

    [GeneratedRegex(@"^(?:reopen (?:it|that)|bring (?:it|that) back|open (?:it|that)(?: back up| again)?)$")]
    private static partial Regex Reopen();

    [GeneratedRegex(@"^(?:again|do (?:it|that) again|repeat (?:it|that)|same again|one more time)$")]
    private static partial Regex Again();

    // Pointing words with nothing to point at, which would otherwise be taken for a name.
    [GeneratedRegex(@"^(?:click|press|select) (?:it|that|that one)$")]
    private static partial Regex Pointing();
}
