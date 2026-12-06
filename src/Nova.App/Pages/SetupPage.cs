using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Nova.Core.Text;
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
        Unloaded += (_, _) =>
        {
            _download?.Cancel();
            _services.Engine.HotkeyObserver = null;
            StopWatchingMode();
            _services.Engine.EndPractice();
            _services.Engine.CommandModeAllowed = true;
        };
        Render();
    }

    /// <summary>Shows one of the three steps; used for pictures of them.</summary>
    internal void GoTo(int step)
    {
        _step = Math.Clamp(step, 0, 3);
        Render();
    }

    private Action? _modeWatch;

    private void StopWatchingMode()
    {
        if (_modeWatch is null) return;
        _services.Engine.StateChanged -= _modeWatch;
        _modeWatch = null;
    }

    private bool ModelsReady() => Nova.Engine.NovaEngine.ModelsInstalled(_services.Settings);

    private void Render()
    {
        _panel.Children.Clear();
        // Until the third step the button does not start Nova: the first only lights it up.
        _services.Engine.HotkeyObserver = ModelsReady() && _step >= 2 ? null : _ => { };
        StopWatchingMode();
        _services.Engine.EndPractice(); // only the last step practises, and never touches the computer
        // Nova Mode is switched on by saying its word, which must wait until it has been taught.
        _services.Engine.CommandModeAllowed = ModelsReady() && _step == 3;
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
            case 2: Try(); break;
            default: NovaMode(); break;
        }
    }

    // The card every step sits in: the Nova mark, how far along, a title and a line under it.
    // Returns the stack the rest of the step goes in.
    private StackPanel Frame(string title, string sentence, int step) => Frame(title, Ui.Sentence(sentence, "Body"), step);

    private StackPanel Frame(string title, FrameworkElement line, int step)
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
            for (var i = 0; i < 4; i++)
            {
                var segment = new Border { Width = 26, Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 6, 0) };
                segment.SetResourceReference(Border.BackgroundProperty, i <= step ? "Accent" : "Line");
                progress.Children.Add(segment);
            }

            progress.Children.Add(Ui.Text($"Step {step + 1} of 4", "Hint"));
            DockPanel.SetDock(progress, Dock.Right);
            top.Children.Add(progress);
        }

        body.Children.Add(top);
        var heading = Ui.Text(title, "PageTitle");
        heading.Margin = new Thickness(0, 18, 0, 4);
        body.Children.Add(heading);

        line.Margin = new Thickness(0, 0, 0, 16);
        line.HorizontalAlignment = HorizontalAlignment.Left;
        if (line is TextBox oneLine) oneLine.TextWrapping = TextWrapping.NoWrap;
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
            "Talk to your computer, not the cloud. Let's get you set up.", 0);

        var key = Keycap.Of(AppServices.KeyName(_services.Settings.PushToTalkKey), 24);
        key.VerticalAlignment = VerticalAlignment.Center;
        var words = Ui.Text("Your talk button.\nPress it to see it light up.", "Hint");
        words.VerticalAlignment = VerticalAlignment.Center;
        words.Margin = new Thickness(18, 0, 0, 0);

        // Pressing the button lights it up, so it is clear it was heard. Nothing else happens yet.
        var (background, border, thickness) = (key.Background, key.BorderBrush, key.BorderThickness);
        var lit = new SolidColorBrush(Color.FromArgb(0x55, 0x35, 0xC9, 0xD6));
        _services.Engine.HotkeyObserver = e => Dispatcher.BeginInvoke(() =>
        {
            var down = e == Nova.Core.Input.HotkeyEvent.Started;
            key.Background = down ? lit : background;
            key.BorderBrush = down ? (Brush)FindResource("Accent") : border;
            key.BorderThickness = down ? new Thickness(2) : thickness;
        });

        var change = Ui.Button("Change", () => { });
        change.VerticalAlignment = VerticalAlignment.Center;
        change.Click += (_, _) =>
        {
            if (!ButtonCapture.Begin(this, _services, chosen =>
                {
                    _services.Settings.PushToTalkKey = chosen;
                    _services.Data.SaveSettings();
                }, note => _keyNote = note, Render))
                Render();
        };

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(change, 1);
        row.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { key, words } });
        row.Children.Add(change);
        body.Children.Add(Hero(row));
        if (_keyNote.Length > 0)
        {
            var note = Ui.Text(_keyNote, "Hint");
            note.Margin = new Thickness(0, 8, 0, 0);
            body.Children.Add(note);
        }

        Navigation(body, "Continue", () =>
        {
            _step = 1;
            Render();
        });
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

    // Said to check the microphone: ordinary words that a speech model should get right.
    private const string TestSentence = "The weather today is clear and sunny.";

    private static readonly double[] BarShape = [0.35, 0.55, 0.8, 1, 0.85, 0.9, 0.6, 0.35];

    private void Microphone()
    {
        var body = Frame("Check your microphone",
            "Press Test or hold your button, and say this. A headset works best.", 1);

        // The words to say, set apart in a box of their own so they are not mistaken for the sentence above.
        var accentColour = ((SolidColorBrush)Application.Current.Resources["Accent"]).Color;
        var prompt = new TextBlock { Text = $"“{TestSentence}”", FontSize = 19, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.NoWrap };
        prompt.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        var promptLabel = Ui.Text("Say this", "Hint");
        promptLabel.Margin = new Thickness(0, 0, 0, 2);
        var promptBox = new Border
        {
            Child = new StackPanel { Children = { promptLabel, prompt } },
            Background = new SolidColorBrush(Color.FromArgb(0x1E, accentColour.R, accentColour.G, accentColour.B)),
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 10, 16, 12),
            Margin = new Thickness(0, 0, 0, 12),
        };
        promptBox.SetResourceReference(Border.BorderBrushProperty, "Accent");
        body.Children.Add(promptBox);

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

        // What to do about a poor result, under the card, so the short result stays beside the buttons.
        TextBlock OneLine() => new()
        {
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            FontSize = 13.5,
        };
        var heardLine = OneLine();
        var adviceLine = OneLine();
        var advice = new StackPanel { Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed, Children = { heardLine, adviceLine } };
        heardLine.SetResourceReference(TextBlock.ForegroundProperty, "Warn");
        void Advise(string text, string colour, string? heard = null)
        {
            adviceLine.Text = text;
            adviceLine.SetResourceReference(TextBlock.ForegroundProperty, colour);
            heardLine.Text = heard is null ? "" : $"Nova heard: “{heard.Trim()}”";
            heardLine.Visibility = heard is null ? Visibility.Collapsed : Visibility.Visible;
            advice.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        var test = Ui.Button("Test", () => { });
        test.VerticalAlignment = VerticalAlignment.Center;
        CancellationTokenSource? running = null;

        // The same test, started and stopped by the button on the keyboard as well as by this one.
        // Holding it listens, letting go checks; nothing else happens, and it never switches Nova Mode on.
        void Begin()
        {
            if (running is null && test.IsEnabled) _ = Listen();
        }

        void End() => running?.Cancel();

        test.Click += (_, _) =>
        {
            // While it is listening this is the Stop button: it ends the recording and goes on to check it.
            if (running is not null) End();
            else Begin();
        };
        _services.Engine.HotkeyObserver = e => Dispatcher.BeginInvoke(() =>
        {
            if (e == Nova.Core.Input.HotkeyEvent.Started) Begin();
            else End();
        });

        async Task Listen()
        {
            running = new CancellationTokenSource();
            test.Content = "Stop";
            var loudest = 0f;
            void OnLevel(float peak) => Dispatcher.BeginInvoke(() =>
            {
                loudest = Math.Max(loudest, peak);
                Show(Math.Min(1, Math.Sqrt(peak) * 1.6));
            });

            Advise("", "Muted");
            Say("Listening…", "Muted");
            _services.Engine.Level += OnLevel;
            try
            {
                float[] samples;
                var stopped = false;
                try
                {
                    // Long enough to start talking and to finish the sentence.
                    samples = await _services.Engine.RecordAsync(TimeSpan.FromSeconds(4), running.Token);
                }
                finally
                {
                    _services.Engine.Level -= OnLevel;
                    Show(0);
                    stopped = running.IsCancellationRequested;
                    running.Dispose();
                    running = null;
                    test.Content = "Test";
                    test.IsEnabled = false; // until the result is in
                }

                if (samples.Length == 0 && !stopped)
                {
                    Say("No microphone", "Bad");
                    Advise("Windows would not open it. Check Windows privacy settings for the microphone.", "Bad");
                    return;
                }

                const string Silent = "Check the microphone is not muted, or pick another one.";
                if (samples.Length < 4800 || loudest <= 0.03f)
                {
                    Say("Nothing heard", "Warn");
                    Advise(Silent, "Warn");
                    return;
                }

                Say("Checking…", "Muted");
                var heard = await _services.Engine.HearAsync(samples);
                if (heard is null)
                {
                    Say("Not ready yet", "Muted");
                    Advise("Nova is still getting ready. Try again in a moment.", "Muted");
                    return;
                }

                var score = SpeechCheck.Score(TestSentence, heard);
                if (heard.Trim().Length == 0)
                {
                    Say("Nothing heard", "Warn");
                    Advise(Silent, "Warn");
                }
                else if (score >= 0.8)
                    Say("Sounds good ✓", "Good");
                else if (score >= 0.5)
                {
                    Say("Almost", "Warn");
                    Advise("A headset and a clear, normal speaking voice help.", "Warn", heard);
                }
                else
                {
                    Say("Not clear", "Warn");
                    Advise("Try a headset, and speak clearly in a normal, conversational voice.", "Warn", heard);
                }
            }
            finally
            {
                test.IsEnabled = true;
            }
        }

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
        body.Children.Add(advice);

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

        // The button drawn as a key, as it is elsewhere, so it is plain even when it is only words,
        // such as a middle mouse button.
        TextBox Words(string text)
        {
            var words = Ui.Text(text);
            words.VerticalAlignment = VerticalAlignment.Center;
            words.TextWrapping = TextWrapping.NoWrap;
            return words;
        }

        var key = Keycap.Of(talk, 13);
        var instruction = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { Words("Click the box, hold"), key, Words(", and talk.") },
        };
        var body = Frame("Try it", instruction, 2);

        var box = new TextBox
        {
            MinHeight = 76,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
        };
        System.Windows.Automation.AutomationProperties.SetName(box, "Practice box");
        body.Children.Add(box);
        box.Loaded += (_, _) => box.Focus();

        Navigation(body, "Continue", () =>
        {
            _step = 3;
            Render();
        });
    }

    // Nova Mode in a box that cannot reach the computer: the engine is told to send commands to
    // a stand-in that presses these three buttons and scrolls this list, and refuses everything else.
    private void NovaMode()
    {
        var settings = _services.Settings;
        var body = Frame("Try Nova Mode", "Hold your button and say each one in turn. They tick off as you go.", 3);

        string[] labels = ["Play", "Pause", "Done"];
        var accent = Theme.Mode(settings.CommandColour);
        var good = (SolidColorBrush)Application.Current.Resources["Good"];
        var goodTint = new SolidColorBrush(Color.FromArgb(0x30, good.Color.R, good.Color.G, good.Color.B));

        // The practice area: three buttons and a list to scroll.
        var buttons = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        var pads = new Dictionary<string, (Border Pad, TextBlock Name)>();
        foreach (var label in labels)
        {
            var name = new TextBlock { Text = label, FontSize = 13.5, HorizontalAlignment = HorizontalAlignment.Center };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            var pad = new Border
            {
                Child = name, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16, 6, 16, 6), Margin = new Thickness(0, 0, 8, 0),
            };
            pad.SetResourceReference(Border.BorderBrushProperty, "Line");
            buttons.Children.Add(pad);
            pads[label] = (pad, name);
        }

        var rows = new StackPanel();
        for (var i = 1; i <= 12; i++)
        {
            var row = new TextBlock { Text = $"Track {i}", FontSize = 13, Padding = new Thickness(10, 6, 10, 6) };
            row.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            rows.Children.Add(row);
        }

        var list = new ScrollViewer { Content = rows, Height = 84, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
        var listBorder = new Border { Child = list, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), ClipToBounds = true };
        listBorder.SetResourceReference(Border.BorderBrushProperty, "Line");

        var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 8, 12, 8) };
        for (var i = 0; i < 3; i++)
        {
            var dot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 6, 0) };
            dot.SetResourceReference(Shape.FillProperty, "Line");
            title.Children.Add(dot);
        }

        title.Children.Add(Ui.Text("Practice area", "Hint"));
        var titleBar = new Border { Child = title, BorderThickness = new Thickness(0, 0, 0, 1) };
        titleBar.SetResourceReference(Border.BorderBrushProperty, "Line");

        var area = new Border
        {
            CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), ClipToBounds = true,
            Child = new StackPanel
            {
                Children = { titleBar, new StackPanel { Margin = new Thickness(14), Children = { buttons, listBorder } } },
            },
        };
        area.SetResourceReference(Border.BackgroundProperty, "SurfaceAlt");
        area.SetResourceReference(Border.BorderBrushProperty, "Line");

        // The three things to say, in order. Each is ticked when it has been done.
        // Switching on, three commands, then switching back.
        string[] asked = [Ui.Said(settings.CommandWord), "Click Play", "Scroll down", "Click Done", Ui.Said(settings.TypingWord)];
        string[] after = [" to switch on", "", "", "", " to switch back"];
        var done = new bool[5];
        var numbers = new List<(Border Row, Border Circle, TextBlock Mark)>();
        var tasks = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
        for (var i = 0; i < asked.Length; i++)
        {
            var mark = new TextBlock { Text = (i + 1).ToString(), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var circle = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Child = mark, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            var words = new TextBlock { FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center };
            words.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            words.Inlines.Add("Say ");
            words.Inlines.Add(new System.Windows.Documents.Run($"“{asked[i]}”") { FontWeight = FontWeights.SemiBold });
            if (after[i].Length > 0) words.Inlines.Add(after[i]);
            var holder = new Border
            {
                Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { circle, words } },
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 8),
            };
            tasks.Children.Add(holder);
            numbers.Add((holder, circle, mark));
        }

        void Show()
        {
            var next = Array.IndexOf(done, false);
            for (var i = 0; i < numbers.Count; i++)
            {
                var (row, circle, mark) = numbers[i];
                var ticked = done[i];
                var current = i == next;
                mark.Text = ticked ? "\u2713" : (i + 1).ToString();
                if (ticked)
                {
                    row.SetResourceReference(Border.BorderBrushProperty, "Line");
                    row.SetResourceReference(Border.BackgroundProperty, "SurfaceAlt");
                    circle.SetResourceReference(Border.BorderBrushProperty, "Good");
                    mark.SetResourceReference(TextBlock.ForegroundProperty, "Good");
                }
                else if (current)
                {
                    row.BorderBrush = accent;
                    row.Background = new SolidColorBrush(Color.FromArgb(0x24, accent.Color.R, accent.Color.G, accent.Color.B));
                    circle.BorderBrush = accent;
                    mark.Foreground = accent;
                }
                else
                {
                    row.SetResourceReference(Border.BorderBrushProperty, "Line");
                    row.SetResourceReference(Border.BackgroundProperty, "SurfaceAlt");
                    circle.SetResourceReference(Border.BorderBrushProperty, "Line");
                    mark.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
                }
            }
        }

        Show();

        // Hearing the commands: the stand-in tells us on its own thread, so hop onto this one.
        var practice = _services.Engine.StartPractice(labels);
        practice.Pressed = label => Dispatcher.BeginInvoke(() =>
        {
            if (!pads.TryGetValue(label, out var pad)) return;
            pad.Pad.BorderBrush = good;
            pad.Pad.Background = goodTint;
            pad.Name.Foreground = good;
            if (label == "Play") done[1] = true;
            if (label == "Done") done[3] = true;
            Show();
        });
        practice.Scrolled = direction => Dispatcher.BeginInvoke(() =>
        {
            var target = direction switch
            {
                Nova.Core.Commands.ScrollDirection.Down => list.VerticalOffset + 66,
                Nova.Core.Commands.ScrollDirection.Up => list.VerticalOffset - 66,
                Nova.Core.Commands.ScrollDirection.Top => 0,
                _ => list.ScrollableHeight,
            };
            // Glides there, from wherever it has got to, rather than jumping.
            var glide = new System.Windows.Media.Animation.DoubleAnimation(list.VerticalOffset, Math.Clamp(target, 0, list.ScrollableHeight), TimeSpan.FromMilliseconds(450))
            {
                EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut },
            };
            list.BeginAnimation(SmoothScroll.OffsetProperty, glide);
            if (direction == Nova.Core.Commands.ScrollDirection.Down) done[2] = true;
            Show();
        });

        // Saying the command word switches Nova Mode on, the first thing asked; saying the typing
        // word afterwards switches it off again, the last.
        var wasCommands = false;
        _modeWatch = () => Dispatcher.BeginInvoke(() =>
        {
            if (_services.Engine.CommandMode)
            {
                wasCommands = true;
                done[0] = true;
                Show();
            }
            else if (wasCommands && !done[4])
            {
                done[4] = true;
                Show();
            }
        });
        _services.Engine.StateChanged += _modeWatch;

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(tasks, 1);
        grid.Children.Add(area);
        grid.Children.Add(tasks);
        body.Children.Add(grid);

        var lockNote = Ui.Text("Commands only work in the practice area for now", "Hint");
        lockNote.VerticalAlignment = VerticalAlignment.Center;
        lockNote.TextWrapping = TextWrapping.NoWrap;
        Navigation(body, "Finish", () =>
        {
            StopWatchingMode();
            _services.Engine.EndPractice();
            _services.Engine.CommandModeAllowed = true;
            settings.OnboardingDone = true;
            _services.Data.SaveSettings();
            Finished?.Invoke();
        }, null, lockNote);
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

/// <summary>Lets a scroll viewer's position be animated, so scrolling by voice glides.</summary>
internal static class SmoothScroll
{
    public static readonly DependencyProperty OffsetProperty = DependencyProperty.RegisterAttached(
        "Offset", typeof(double), typeof(SmoothScroll),
        new PropertyMetadata(0.0, (d, e) => ((ScrollViewer)d).ScrollToVerticalOffset((double)e.NewValue)));
}
