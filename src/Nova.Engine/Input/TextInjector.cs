using System.Runtime.InteropServices;
using System.Windows;
using Nova.Engine.Windows;

namespace Nova.Engine.Input;

/// <summary>Puts dictated text where the cursor is.</summary>
public static class TextInjector
{
    private const int PasteThreshold = 160;

    /// <summary>
    /// Short text is typed; long or multi-line text is pasted, which is faster and never
    /// presses Enter. The user's clipboard text is put back afterwards.
    /// </summary>
    public static void Insert(string text, ForegroundApp app)
    {
        if (text.Length == 0) return;
        InputSender.WaitForModifiers(TimeSpan.FromSeconds(1.5));

        // A line break in a terminal runs the command, so never send one there.
        if (app.Kind == AppKind.Terminal) text = text.Replace("\r", "").Replace("\n", " ");

        var wantsPaste = text.Contains('\n') || text.Length > PasteThreshold;
        if (wantsPaste && TryPaste(text)) return;
        InputSender.TypeText(text);
    }

    public static bool CopyToClipboard(string text) => StaThread.Run(() => Retry(() => Clipboard.SetText(text)));

    public static string ReadClipboard() => StaThread.Run(() =>
    {
        var result = "";
        Retry(() => result = Clipboard.ContainsText() ? Clipboard.GetText() : "");
        return result;
    });

    private static bool TryPaste(string text) => StaThread.Run(() =>
    {
        string? previous = null;
        var restorable = true;
        if (!Retry(() =>
            {
                if (Clipboard.ContainsText()) previous = Clipboard.GetText();
                // Images and files cannot be restored faithfully, so leave them alone and type instead.
                else restorable = !Clipboard.ContainsImage() && !Clipboard.ContainsFileDropList() && !Clipboard.ContainsAudio();
            }) || !restorable)
            return false;

        if (!Retry(() => Clipboard.SetText(text.Replace("\r\n", "\n").Replace("\n", "\r\n")))) return false;
        InputSender.Press(new Nova.Core.Commands.KeyChord(Nova.Core.Commands.Modifiers.Ctrl, Nova.Core.Commands.Key.V));
        Thread.Sleep(350); // let the app read the clipboard before it is restored
        Retry(() =>
        {
            if (previous is null) Clipboard.Clear();
            else Clipboard.SetText(previous);
        });
        return true;
    });

    // Another program may briefly hold the clipboard open.
    private static bool Retry(Action action)
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            try
            {
                action();
                return true;
            }
            catch (ExternalException)
            {
                Thread.Sleep(25);
            }
        }

        return false;
    }
}
