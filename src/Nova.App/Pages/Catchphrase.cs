using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nova.App.Pages;

/// <summary>Nova's catchphrase, above the logo: the second half between two short rules.</summary>
internal static class Catchphrase
{
    public static StackPanel Build(SolidColorBrush colour)
    {
        var first = Ui.Text("Talk to your computer,");
        first.FontSize = 15;
        first.TextAlignment = TextAlignment.Center;

        var second = Ui.Text("not the cloud.");
        second.FontSize = 17;
        second.FontWeight = FontWeights.SemiBold;
        second.Foreground = colour;
        second.Margin = new Thickness(10, 0, 10, 0);

        var tint = colour.Color;
        tint.A = 0x99;
        var faint = new SolidColorBrush(tint);
        Border Rule() => new() { Width = 34, Height = 1, Background = faint, VerticalAlignment = VerticalAlignment.Center };

        var ruled = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 3, 0, 0),
            Children = { Rule(), second, Rule() },
        };

        return new StackPanel { Margin = new Thickness(0, 0, 0, 20.5), Children = { first, ruled } };
    }
}
