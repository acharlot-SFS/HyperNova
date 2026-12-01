using Nova.Core.Commands;
using Nova.Engine;
using Nova.Engine.Windows;

namespace Nova.Cli;

/// <summary>Stands in for the computer: writes down what would have happened.</summary>
internal sealed class RecordingExecutor : IActionExecutor
{
    public List<string> Log { get; } = [];

    /// <summary>What a request is taken to be about, when there is something on the pretend screen.</summary>
    public string? Showing { get; set; }

    public string? OnScreen(string request) => Showing;

    /// <summary>What a picture of the pretend window would be found to hold.</summary>
    public string? Pictured { get; set; }

    public Sight? InPicture(string request, Nova.Engine.Reasoning.IImageChooser eyes) =>
        Pictured is { } label ? new Sight(new ClickSeen(label), "press 1") : null;

    public ForegroundApp Foreground() => new(1, 1, "notepad", "Untitled - Notepad", AppKind.Other);

    public ActionResult Execute(VoiceAction action, bool confirmed)
    {
        // Mirrors the real executor, which asks before pressing risky buttons.
        if (action is ClickByName click && !confirmed && SensitiveNames.NeedsConfirmation(click.Name))
        {
            Log.Add($"ASK   before pressing “{click.Name}”");
            return new ActionResult(true, "", $"Press “{click.Name}”? Say “yes” or “no”.");
        }

        var detail = action switch
        {
            PressKeys keys => "keys " + keys.Describe(),
            OpenApp open => "open app “" + open.Name + "”",
            OpenUrl url => "open " + url.Url,
            _ => action.Describe(),
        };
        Log.Add("DO    " + detail);
        return ActionResult.Done(action.Describe());
    }

    public ActionResult Insert(string text)
    {
        Log.Add("TYPE  " + text.Replace("\n", "⏎"));
        return ActionResult.Done("Typed");
    }

    public void Copy(string text) => Log.Add("COPY  " + text);

    public bool CanSee(string name) => false;

    public void UserTyped() { }
}
