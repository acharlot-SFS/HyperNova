using System.Windows;
using System.Windows.Controls;
using Nova.Engine.Speech;

namespace Nova.App.Pages;

/// <summary>
/// What the chosen models cost in memory. The figures are what Task Manager showed for Nova on
/// the computer it was built on, window open, after an ordinary sentence.
/// </summary>
internal static class MemoryUse
{
    /// <summary>Nova with only its speech model, in megabytes.</summary>
    private static int Speech(ModelPack pack) =>
        pack == ModelPack.ParakeetSmall ? 350
        : pack == ModelPack.Canary ? 450
        : 870; // the multilingual model has not been measured; it is the same size as the standard one

    /// <summary>What a language model adds once loaded, in megabytes.</summary>
    private static int Language(ModelPack pack) =>
        pack == ModelPack.ReasonerLarge ? 5440
        : pack == ModelPack.ReasonerMedium ? 2960
        : 1230;

    private static string Size(int megabytes) =>
        megabytes < 1000 ? $"{megabytes} MB" : $"{megabytes / 1024.0:0.0} GB";

    /// <param name="language">The language model in use, or null when everyday phrasing is off.</param>
    public static Border Card(ModelPack speech, string speechName, ModelPack? language, string? languageName)
    {
        var total = Speech(speech) + (language is null ? 0 : Language(language));
        var (card, body) = Ui.Titled("Estimated RAM use");

        var installed = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1_073_741_824.0;
        // On one line, so the card fits under the speech models.
        var amount = Ui.Text($"About {Size(total)}", "PageTitle");
        var share = Ui.Text($"of this computer’s {installed:0} GB", "Hint");
        share.VerticalAlignment = VerticalAlignment.Bottom;
        share.Margin = new Thickness(10, 0, 0, 4);
        body.Children.Add(new WrapPanel { Margin = new Thickness(0, 0, 0, 6), Children = { amount, share } });

        body.Children.Add(Part("Nova and its speech model", speechName, Size(Speech(speech))));
        body.Children.Add(language is null
            ? Part("Everyday language", "Off", "0 MB")
            : Part("Everyday language", languageName!, "+ " + Size(Language(language))));

        var notes = language is null
            ? "Very long dictation takes more for a while."
            : $"About {Size(Speech(speech))} until you first use Nova Mode.";
        var note = Ui.Text(notes, "Hint");
        note.Margin = new Thickness(0, 6, 0, 0);
        body.Children.Add(note);
        return card;
    }

    private static Border Part(string title, string which, string size)
    {
        var amount = Ui.Text(size);
        amount.FontWeight = FontWeights.SemiBold;
        amount.VerticalAlignment = VerticalAlignment.Center;
        return Ui.Row(title, which, amount);
    }
}
