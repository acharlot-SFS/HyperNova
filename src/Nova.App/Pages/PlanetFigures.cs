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
    private readonly StackPanel _advice;

    // Words in the names of the microphones built into a computer, which pick up the room as well.
    private static readonly string[] BuiltIn = ["array", "laptop", "built-in", "builtin", "internal", "integrated"];

    /// <summary>True when this looks like the computer's own microphone, not a headset or a separate one.</summary>
    internal static bool LooksBuiltIn(string name) =>
        BuiltIn.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase));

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
        // Built below, once the hint exists.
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

        var headphones = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M4,15 V12 A8,8 0 0 1 20,12 V15 M4,13 H7 V19 H4 Z M20,13 H17 V19 H20 Z"),
            StrokeThickness = 1.8,
            Width = 14,
            Height = 14,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
        };
        headphones.SetResourceReference(Shape.StrokeProperty, "Muted");
        var advice = Ui.Text("A headset works best.", "Hint");
        advice.FontSize = 12;
        _advice = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
            Children = { headphones, advice },
        };

        heading.Children.Add(_advice);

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

        // Only for the microphone that will be used, and only if it is the computer's own.
        var inUse = chosen.Length > 0 && !missing ? chosen : MicrophoneForPictures ?? DefaultMicrophone.Name() ?? "";
        _advice.Visibility = !broken && LooksBuiltIn(inUse) ? Visibility.Visible : Visibility.Collapsed;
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
