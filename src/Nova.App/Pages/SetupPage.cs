using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Nova.Engine.Audio;
using Nova.Engine.Speech;

namespace Nova.App.Pages;

/// <summary>
/// First run: choose the button, check the microphone, try it. Every step can be redone. The speech model
/// comes with the install, so a page to fetch it appears first only if it is missing.
/// </summary>
public sealed class SetupPage : UserControl
{
    private readonly AppServices _services;
    private readonly StackPanel _panel = new();
    private CancellationTokenSource? _download;
    private int _step;
    private string _keyNote = "";

    public event Action? Finished;

    public SetupPage(AppServices services)
    {
        _services = services;
        Content = _panel;
        Unloaded += (_, _) => _download?.Cancel();
        Render();
    }

    /// <summary>Shows one of the three steps; used for pictures of them.</summary>
    internal void GoTo(int step)
    {
        _step = Math.Clamp(step, 0, 2);
        Render();
    }

    private bool ModelsReady() => Nova.Engine.NovaEngine.ModelsInstalled(_services.Settings);

    private void Render()
    {
        _panel.Children.Clear();
        if (!ModelsReady())
        {
            var fetch = Frame("Get the local speech model", "Nova needs it before it can hear you. It runs on this computer.", step: -1);
            Download(fetch);
            return;
        }

        switch (_step)
        {
            case 0: Button(); break;
            case 1: Microphone(); break;
            default: Try(); break;
        }
    }

    // The card every step sits in: the Nova mark, how far along, a title and a line under it.
    // Returns the stack the rest of the step goes in.
    private StackPanel Frame(string title, string sentence, int step)
    {
        var body = new StackPanel { Margin = new Thickness(26, 22, 26, 22) };

        var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var mark = new System.Windows.Shapes.Path { Data = Logo.Shape, Width = 22, Height = 22, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 8, 0) };
        mark.SetResourceReference(Shape.FillProperty, "Accent");
        brand.Children.Add(mark);
        brand.Children.Add(Ui.Text("Nova", "Heading"));

        var top = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(brand, Dock.Left);
        top.Children.Add(brand);
        if (step >= 0)
        {
            var progress = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            for (var i = 0; i < 3; i++)
            {
                var segment = new Border { Width = 26, Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 6, 0) };
                segment.SetResourceReference(Border.BackgroundProperty, i <= step ? "Accent" : "Line");
                progress.Children.Add(segment);
            }

            progress.Children.Add(Ui.Text($"Step {step + 1} of 3", "Hint"));
            DockPanel.SetDock(progress, Dock.Right);
            top.Children.Add(progress);
        }

        body.Children.Add(top);
        var heading = Ui.Text(title, "PageTitle");
        heading.Margin = new Thickness(0, 18, 0, 4);
        body.Children.Add(heading);

        var line = Ui.Sentence(sentence, "Body");
        line.Margin = new Thickness(0, 0, 0, 16);
        line.MaxWidth = 460;
        line.HorizontalAlignment = HorizontalAlignment.Left;
        body.Children.Add(line);

        var card = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1) };
        card.SetResourceReference(Border.BackgroundProperty, "Surface");
        card.SetResourceReference(Border.BorderBrushProperty, "Line");

        // Rings in the corner, the way the Home card has them.
        var rings = new Grid { IsHitTestVisible = false };
        foreach (var (size, inset) in new[] { (260.0, 0.0), (192.0, 34.0) })
        {
            var ring = new Ellipse
            {
                Width = size,
                Height = size,
                StrokeThickness = 1,
                Opacity = 0.28,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -70 + inset, -70 + inset, 0),
            };
            ring.SetResourceReference(Shape.StrokeProperty, "Accent");
            rings.Children.Add(ring);
        }

        card.Child = new Grid { Children = { rings, body } };
        card.SizeChanged += (_, e) => card.Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), 16, 16);
        _panel.Children.Add(card);
        return body;
    }

    // The raised panel the main thing of a step sits in.
    private static Border Hero(UIElement child, double padding = 18)
    {
        var hero = new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Padding = new Thickness(padding), Child = child };
        hero.SetResourceReference(Border.BackgroundProperty, "SurfaceAlt");
        hero.SetResourceReference(Border.BorderBrushProperty, "Line");
        return hero;
    }

    private void Button()
    {
        var body = Frame("Welcome to Nova",
            "Talk to your computer, not the cloud. Hold one button, talk, and your words are typed wherever you are.", 0);

        var key = Keycap.Of(AppServices.KeyName(_services.Settings.PushToTalkKey), 24);
        key.VerticalAlignment = VerticalAlignment.Center;
        var words = Ui.Text("Your talk button.\nHold it, speak, let go.", "Hint");
        words.VerticalAlignment = VerticalAlignment.Center;
        words.Margin = new Thickness(18, 0, 0, 0);
        body.Children.Add(Hero(new StackPanel { Orientation = Orientation.Horizontal, Children = { key, words } }));
        if (_keyNote.Length > 0)
        {
            var note = Ui.Text(_keyNote, "Hint");
            note.Margin = new Thickness(0, 8, 0, 0);
            body.Children.Add(note);
        }

        var change = Ui.Button("Change button", () => { }, "Link");
        change.Click += (_, _) =>
        {
            if (!ButtonCapture.Begin(this, _services, chosen =>
                {
                    _services.Settings.PushToTalkKey = chosen;
                    _services.Data.SaveSettings();
                }, note => _keyNote = note, Render))
                Render();
        };
        Navigation(body, "Continue", () =>
        {
            _step = 1;
            Render();
        }, change);
    }

    private void Download(StackPanel body)
    {
        var model = ModelPack.ChosenRecognizer(_services.Settings.SpeechModel);
        ModelPack[] packs = [ModelPack.Vad, model];
        var missing = packs.Where(p => !ModelManager.IsInstalled(p)).ToList();

        var details = new StackPanel();
        details.Children.Add(Ui.Text(
            $"One download of about {missing.Sum(p => p.Bytes) / 1_048_576.0:0} MB, once, from the open-source sherpa-onnx project on GitHub. " +
            "Each file is checked against its published fingerprint.", "Hint"));
        foreach (var pack in missing) details.Children.Add(Ui.Text("•  " + pack.Title, "Hint"));

        var bar = new ProgressBar { Maximum = 100, Margin = new Thickness(0, 12, 0, 6), Visibility = Visibility.Collapsed };
        var status = Ui.Text("", "Hint");
        details.Children.Add(bar);
        details.Children.Add(status);
        body.Children.Add(Hero(details));

        var button = Ui.Button(missing.Count == 0 ? "Continue" : "Download", () => { }, "Primary");
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.Margin = new Thickness(0, 16, 0, 0);
        button.Click += async (_, _) =>
        {
            button.IsEnabled = false;
            bar.Visibility = missing.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            _download = new CancellationTokenSource();
            var progress = new Progress<DownloadProgress>(p =>
            {
                bar.Value = p.Received * 100.0 / Math.Max(1, p.Total);
                status.Text = $"{p.Title}: {Ui.Downloading(p)}";
            });
            try
            {
                foreach (var pack in missing) await ModelManager.InstallAsync(pack, progress, _download.Token);
                status.Text = "Loading…";
                if (!await _services.Engine.LoadAsync() && !_services.Engine.Ready)
                    throw new System.IO.IOException(_services.Engine.Problem ?? "The model did not load.");
                Render();
            }
            catch (OperationCanceledException)
            {
                // The page was closed; the partial file is kept and resumed next time.
            }
            catch (Exception e) when (e is System.IO.IOException or System.Net.Http.HttpRequestException or System.IO.InvalidDataException)
            {
                status.Text = "That did not work: " + e.Message + " You can try again; the download resumes.";
                button.Content = "Try again";
                button.IsEnabled = true;
            }
        };
        body.Children.Add(button);
    }

    private static readonly double[] BarShape = [0.35, 0.55, 0.8, 1, 0.85, 0.9, 0.6, 0.35];

    private void Microphone()
    {
        var body = Frame("Check your microphone",
            "Press Test and say a sentence. The bars should move. A headset works best.", 1);

        var microphones = new List<(string, string)> { ("", "Windows default") };
        microphones.AddRange(MicCapture.DeviceNames().Select(n => (n, n)));
        var label = Ui.Text("Microphone", "Hint");
        var choice = Ui.Choice(microphones, _services.Settings.Microphone, "Microphone", value =>
        {
            _services.Settings.Microphone = value;
            _services.Data.SaveSettings();
        });
        choice.MinWidth = 210;
        var which = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { label, choice } };

        // Level bars: still while nothing is happening, rising and falling while the test listens.
        var bars = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Height = 44 };
        var columns = new List<Border>();
        foreach (var _ in BarShape)
        {
            var column = new Border { Width = 8, Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(2, 0, 2, 0), VerticalAlignment = VerticalAlignment.Bottom };
            column.SetResourceReference(Border.BackgroundProperty, "Accent");
            columns.Add(column);
            bars.Children.Add(column);
        }

        void Show(double level)
        {
            for (var i = 0; i < columns.Count; i++) columns[i].Height = Math.Max(4, 44 * level * BarShape[i]);
        }

        var result = new TextBlock { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right, MaxWidth = 300, VerticalAlignment = VerticalAlignment.Center, FontSize = 13.5 };
        result.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        void Say(string text, string colour)
        {
            result.Text = text;
            result.SetResourceReference(TextBlock.ForegroundProperty, colour);
        }

        var test = Ui.Button("Test", () => { });
        test.VerticalAlignment = VerticalAlignment.Center;
        test.Click += async (_, _) =>
        {
            test.IsEnabled = false;
            var loudest = 0f;
            void OnLevel(float peak) => Dispatcher.BeginInvoke(() =>
            {
                loudest = Math.Max(loudest, peak);
                Show(Math.Min(1, Math.Sqrt(peak) * 1.6));
            });

            Say("Listening…", "Muted");
            _services.Engine.Level += OnLevel;
            try
            {
                var samples = await _services.Engine.RecordAsync(TimeSpan.FromSeconds(5));
                if (samples.Length == 0)
                    Say("Windows would not open that microphone. Check Settings → Privacy & security → Microphone.", "Bad");
                else if (loudest > 0.03f)
                    Say("Sounds good ✓", "Good");
                else
                    Say("That was very quiet. Check the microphone is not muted, or pick another.", "Warn");
            }
            finally
            {
                _services.Engine.Level -= OnLevel;
                Show(0);
                test.IsEnabled = true;
            }
        };

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(bars, 1);
        Grid.SetColumn(test, 2);
        row.Children.Add(which);
        row.Children.Add(bars);
        row.Children.Add(test);
        Show(0);
        body.Children.Add(Hero(row));

        Navigation(body, "Continue", () =>
        {
            _step = 2;
            Render();
        }, null, result);
    }

    private void Try()
    {
        var settings = _services.Settings;
        var talk = AppServices.KeyName(settings.PushToTalkKey);
        var body = Frame("Try it", $"Click the box, hold {talk} and talk.", 2);

        var box = new TextBox
        {
            MinHeight = 76,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Tag = Keycap.Line("Click here and talk", 14.5),
        };
        System.Windows.Automation.AutomationProperties.SetName(box, "Practice box");
        body.Children.Add(box);
        box.Loaded += (_, _) => box.Focus();

        var tip = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13.5, Margin = new Thickness(0, 12, 0, 0) };
        tip.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        tip.Inlines.Add("Hold it and say ");
        tip.Inlines.Add(new System.Windows.Documents.Run($"“{Ui.Said(settings.CommandWord)}”") { Foreground = Theme.Mode(settings.CommandColour) });
        tip.Inlines.Add(" to give commands, then ");
        tip.Inlines.Add(new System.Windows.Documents.Run($"“{Ui.Said(settings.TypingWord)}”") { Foreground = Theme.Mode(settings.VoiceColour) });
        tip.Inlines.Add(" to go back to typing.");
        body.Children.Add(tip);

        Navigation(body, "Finish", () =>
        {
            settings.OnboardingDone = true;
            _services.Data.SaveSettings();
            Finished?.Invoke();
        });
    }

    // The confirm button, Back when there is a step before this one, and whatever else belongs
    // beside them: an extra button after them, or a result at the far right.
    private void Navigation(StackPanel body, string next, Action go, Button? extra = null, FrameworkElement? right = null)
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(Ui.Button(next, go, "Primary"));
        if (_step > 0)
            buttons.Children.Add(Ui.Button("Back", () =>
            {
                _step--;
                Render();
            }, "Link"));
        if (extra is not null) buttons.Children.Add(extra);

        var row = new DockPanel { Margin = new Thickness(0, 16, 0, 0), LastChildFill = false };
        DockPanel.SetDock(buttons, Dock.Left);
        row.Children.Add(buttons);
        if (right is not null)
        {
            DockPanel.SetDock(right, Dock.Right);
            row.Children.Add(right);
        }

        body.Children.Add(row);
    }
}
