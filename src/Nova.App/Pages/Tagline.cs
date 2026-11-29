using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Path = System.Windows.Shapes.Path;

namespace Nova.App.Pages;

/// <summary>Nova's tagline: small capitals set apart, over the flare from the logo.</summary>
internal static class Tagline
{
    private const string Words = "YOUR VOICE STAYS HERE";

    // WPF has no letter spacing, so a thin space goes between the letters. Being ordinary text,
    // it can still be highlighted.
    private const char Gap = ' ';

    public static StackPanel Build(Brush colour)
    {
        var text = Ui.Text(string.Join(Gap, Words.ToCharArray()));
        text.FontSize = 12.5;
        text.FontWeight = FontWeights.SemiBold;
        text.TextWrapping = TextWrapping.NoWrap;
        text.HorizontalAlignment = HorizontalAlignment.Center;
        System.Windows.Automation.AutomationProperties.SetName(text, "Your voice stays here");
        // What is copied should read normally.
        DataObject.AddCopyingHandler(text, (_, e) =>
        {
            if (e.IsDragDrop) return;
            e.CancelCommand();
            Nova.Engine.Input.TextInjector.CopyToClipboard(text.SelectedText.Replace(Gap.ToString(), ""));
        });

        // The line through the logo, thinning to nothing at both ends.
        var flare = new Path
        {
            Data = Geometry.Parse("M0,3 C30,2.6 42,1 50,0 C58,1 70,2.6 100,3 C70,3.4 58,5 50,6 C42,5 30,3.4 0,3 Z"),
            Fill = colour,
            Width = 150,
            Height = 5,
            Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0),
        };

        return new StackPanel { Children = { text, flare } };
    }
}
