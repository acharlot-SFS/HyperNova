using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Nova.Core.Data;
using Nova.Engine.Audio;

namespace Nova.App.Pages;

/// <summary>What stands on the planet at the foot of Home: today's figures and the microphone.</summary>
internal sealed class PlanetFigures : Grid
{
    // Stands in for this computer's microphone in pictures of the app.
    internal static string? MicrophoneForPictures;

    private const int ShortName = 31; // Windows cuts the names in its recording list to this

    private readonly AppServices _services;
    private readonly TextBox _words, _saved, _which, _off;
    private readonly FrameworkElement _both;
    private readonly Ellipse _light = new() { Width = 9, Height = 9, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
    private readonly Border _rule;
    private readonly StackPanel _figures;
    private bool _tight;

    public PlanetFigures(AppServices services, SolidColorBrush colour)
    {
        _services = services;

        (FrameworkElement Column, TextBox Number) Figure(string what)
        {
            var number = Centred("", "PageTitle");
            number.Foreground = colour;
            return (new StackPanel { Children = { number, Centred(what, "Hint") } }, number);
        }

        var (words, wordsNumber) = Figure("words today");
        var (saved, savedNumber) = Figure("saved, about");
        _words = wordsNumber;
        _saved = savedNumber;
        saved.ToolTip = "An estimate: typing at 40 words a minute, speaking at 150.";
        var both = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Children = { words, saved } };
        _both = both;
        _off = Centred("History is off, so nothing is counted.", "Hint");
        _off.TextWrapping = TextWrapping.Wrap;
        _figures = new StackPanel { Margin = new Thickness(0, 0, 0, 14), Children = { both, _off } };

        var label = Ui.Text("Microphone", "Hint");
        var heading = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children = { _light, label },
        };
        _which = Centred("", "Body");
        _which.FontSize = 13;
        _which.TextWrapping = TextWrapping.Wrap;
        _which.Margin = new Thickness(0, 3, 0, 0);

        var tint = colour.Color;
        tint.A = 0x44;
        _rule = new Border
        {
            BorderBrush = new SolidColorBrush(tint),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 12, 0, 0),
            Child = new StackPanel { Children = { heading, _which } },
        };

        Children.Add(new PlanetGround(colour));
        Children.Add(new StackPanel
        {
            Margin = new Thickness(22, PlanetGround.Rise + 6, 22, 18),
            Children = { _figures, _rule },
        });
        Update();
    }

    /// <summary>In a short window the figures give up their room, and the microphone stays.</summary>
    public void Compact(bool tight)
    {
        _tight = tight;
        _figures.Visibility = tight ? Visibility.Collapsed : Visibility.Visible;
        _rule.BorderThickness = new Thickness(0, tight ? 0 : 1, 0, 0);
    }

    /// <summary>Counts today again and looks at which microphone there is.</summary>
    public void Update()
    {
        var settings = _services.Settings;

        _both.Visibility = settings.SaveHistory ? Visibility.Visible : Visibility.Collapsed;
        _off.Visibility = settings.SaveHistory ? Visibility.Collapsed : Visibility.Visible;
        if (settings.SaveHistory)
        {
            var today = Today.Of(_services.Data.History.Search(), DateTime.Now);
            Set(_words, today.Words.ToString("N0"));
            Set(_saved, $"{today.MinutesSaved:N0} min");
        }

        // Amber if the chosen one is missing, so the default stands in; red if there is none.
        var names = MicCapture.DeviceNames();
        var chosen = settings.Microphone;
        var missing = chosen.Length > 0 && !names.Contains(chosen);
        var broken = names.Count == 0 || _services.Engine.Problem?.Contains("microphone", StringComparison.OrdinalIgnoreCase) == true;
        var name = broken ? "Not found"
            : chosen.Length > 0 && !missing ? chosen.Length >= ShortName ? chosen + "\u2026" : chosen
            : MicrophoneForPictures ?? DefaultMicrophone.Name() ?? "Windows default";
        if (missing && !broken) name += " (your chosen one is not connected)";

        _light.SetResourceReference(Shape.FillProperty, broken ? "Bad" : missing ? "Warn" : "Good");
        Set(_which, name);
    }

    // Only when it differs, so that text being highlighted is left alone.
    private static void Set(TextBox box, string text)
    {
        if (box.Text != text) box.Text = text;
    }

    private static TextBox Centred(string text, string style)
    {
        var box = Ui.Text(text, style);
        box.TextAlignment = TextAlignment.Center;
        return box;
    }
}
