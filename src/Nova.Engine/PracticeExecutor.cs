using Nova.Core.Commands;
using Nova.Engine.Windows;

namespace Nova.Engine;

/// <summary>
/// Stands in for the real <see cref="ActionExecutor"/> while someone practises Nova Mode. It can
/// only press the few buttons it is given and scroll; every other action is refused and nothing
/// reaches the computer: no app is opened, no key pressed, no window touched, nothing typed.
/// </summary>
public sealed class PracticeExecutor(IActionExecutor real, IReadOnlyList<string> buttons) : IActionExecutor
{
    /// <summary>The refusal for anything outside the practice area.</summary>
    public const string Refused = "That works after setup";

    private readonly IReadOnlyList<ScreenItem> _items = [.. buttons.Select(b => new ScreenItem(b, "button"))];

    /// <summary>A button was pressed by voice; given its label. Called on a background thread.</summary>
    public Action<string>? Pressed { get; set; }

    /// <summary>The list was scrolled by voice. Called on a background thread.</summary>
    public Action<ScrollDirection>? Scrolled { get; set; }

    // Only used to know what is in front, for tidying typed words and for the log.
    public ForegroundApp Foreground() => real.Foreground();

    public string? OnScreen(string request) => Find(request);

    public bool CanSee(string name) => Find(name) is not null;

    public ActionResult Execute(VoiceAction action, bool confirmed)
    {
        switch (action)
        {
            case ClickByName click:
                if (Find(click.Name) is not { } label) return ActionResult.Failed($"No “{click.Name}” in the practice area");
                Pressed?.Invoke(label);
                return ActionResult.Done($"Pressed {label}");

            case Scroll scroll:
                Scrolled?.Invoke(scroll.Direction);
                return ActionResult.Done("Scrolled " + scroll.Direction.ToString().ToLowerInvariant());

            default:
                return ActionResult.Failed(Refused);
        }
    }

    // No dictation here either.
    public ActionResult Insert(string text) => ActionResult.Failed(Refused);

    public void Copy(string text)
    {
    }

    public void UserTyped()
    {
    }

    private string? Find(string description) =>
        ScreenMatcher.Match(description, _items).Sure is { } found ? _items[found].Name : null;
}
