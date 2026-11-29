using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Nova.Core.Data;

namespace Nova.App.Pages;

/// <summary>What Nova is doing, in the middle of its orbit, with how to use it beside it.</summary>
public sealed class HomePage : UserControl, IPage
{
    private readonly AppServices _services;
    private readonly Action _runSetup;
    private readonly Action _showCommands;

    private readonly Border _status = Ui.Card(new StackPanel());
    private readonly Border _how = Ui.Card(new StackPanel());
    private readonly Border _recent = Ui.Card(new StackPanel());
    private readonly Border _try;

    // The height the page may fill. The recent list scrolls within what is left of it.
    private const int Kept = 100;
    private const double ShortestList = 3 * 49, RecentFrame = 66;
    private double _room;

    private readonly RecentList _list;
    private string? _listed; // what the list holds, so it is only rebuilt when that changes

    // The logo and its rings swell with the voice.
    private readonly ScaleTransform _logoSize = new(1, 1), _innerSize = new(1, 1), _outerSize = new(1, 1);
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private double _heard, _swell, _lastFrame;
    private bool _animating;
    private readonly TextBox _practice = new()
    {
        MinHeight = 62,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
    };

    // The logo doubles as a talk button: held down, it does what the talk key does.
    private UIElement? _button; // rebuilt with the orb, so not something to hold on to
    private readonly System.Windows.Threading.DispatcherTimer _held = new() { Interval = TimeSpan.FromMilliseconds(30) };

    // Recent entries the user has opened out to read in full.
    private readonly HashSet<Guid> _open = [];

    public HomePage(AppServices services, Action runSetup, Action showCommands)
    {
        _services = services;
        _runSetup = runSetup;
        _showCommands = showCommands;

        _list = new RecentList(Recent) { MaxHeight = ShortestList };

        // The practice box is made once, so refreshing the page never wipes what is in it.
        System.Windows.Automation.AutomationProperties.SetName(_practice, "Practice box");
        var (tryCard, tryBody) = Ui.Titled("Try it here");
        tryBody.Children.Add(_practice);

        // The orb's card stretches to the height of the column beside it.
        _status.MinHeight = 560;
        _try = tryCard;
        _how.SizeChanged += (_, _) => Fit(_room);
        _try.SizeChanged += (_, _) => Fit(_room);
        var beside = new StackPanel { Children = { _how, _recent, tryCard } };
        _list.PreviewMouseWheel += PassWheelOn;
        Unloaded += (_, _) => Animate(false);
        _held.Tick += (_, _) =>
        {
            if (!Nova.Engine.Windows.Pointer.MainButtonDown) LetGo();
        };
        Content = Ui.Columns((_status, 340), (beside, 0));
    }

    /// <summary>Stretches "Recently typed" down to fill <paramref name="room"/>.</summary>
    public void Fit(double room)
    {
        _room = room;
        if (room <= 0 || _how.ActualHeight <= 0 || _try.ActualHeight <= 0) return;

        // Each card has a margin below it.
        var spare = room - (_how.ActualHeight + Ui.Gap) - (_try.ActualHeight + Ui.Gap) - Ui.Gap;
        var height = Math.Max(0, spare);
        if (Math.Abs(_recent.MinHeight - height) > 0.5) _recent.MinHeight = height;
        var list = Math.Max(ShortestList, spare - RecentFrame);
        if (Math.Abs(_list.MaxHeight - list) > 0.5) _list.MaxHeight = list;
    }

    /// <summary>The microphone level while the button is held, or 0 once it is let go.</summary>
    public void Hear(float peak)
    {
        _heard = peak <= 0 ? 0 : Overlay.PillWindow.Loudness(peak);
        if (_heard > 0) Animate(true);
    }

    private void Animate(bool on)
    {
        if (on == _animating) return;
        _animating = on;
        if (on)
        {
            _lastFrame = _clock.Elapsed.TotalSeconds;
            CompositionTarget.Rendering += OnFrame;
        }
        else
        {
            CompositionTarget.Rendering -= OnFrame;
            _swell = _heard = 0;
            Size(0);
        }
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed.TotalSeconds;
        var seconds = Math.Min(0.1, now - _lastFrame);
        _lastFrame = now;

        // Quick to swell and slower to settle, like the lines in the marker.
        var time = _heard > _swell ? 0.045 : 0.16;
        _swell += (_heard - _swell) * (1 - Math.Exp(-seconds / time));
        Size(_swell);
        if (_heard <= 0 && _swell < 0.005) Animate(false);
    }

    private void Size(double swell)
    {
        _logoSize.ScaleX = _logoSize.ScaleY = 1 + 0.24 * swell;
        _innerSize.ScaleX = _innerSize.ScaleY = 1 + 0.12 * swell;
        _outerSize.ScaleX = _outerSize.ScaleY = 1 + 0.07 * swell;
    }

    // The list scrolls by itself; at its top or bottom the wheel carries on to the page.
    private void PassWheelOn(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (!_list.AtEnd(e)) return;
        e.Handled = true;
        _recent.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = MouseWheelEvent,
        });
    }

    public void Refresh()
    {
        _practice.Tag = $"Click here, hold {AppServices.KeyName(_services.Settings.PushToTalkKey)}, and talk.";
        UpdateStatus();
        UpdateHow();
        UpdateRecent();
    }

    /// <summary>
    /// True when the pointer is on the logo. The window asks this before it takes a click, so
    /// that pressing the logo leaves the keyboard in the app the words are meant for.
    /// </summary>
    public bool PointerOnLogo()
    {
        if (_button is null || Window.GetWindow(this) is not { } window || PresentationSource.FromVisual(window) is null)
            return false;
        var (x, y) = Nova.Engine.Windows.Pointer.Position;
        // A hit test, so a logo scrolled out of sight does not count.
        return ReferenceEquals(window.InputHitTest(window.PointFromScreen(new Point(x, y))), _button);
    }

    private void Press(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        var engine = _services.Engine;
        if (engine.Talking) return; // the talk key has it

        // If Nova itself has the keyboard and nowhere to put words, they go in the practice box.
        if (!engine.CommandMode && Window.GetWindow(this) is { IsActive: true } &&
            System.Windows.Input.Keyboard.FocusedElement is not TextBox { IsReadOnly: false })
            _practice.Focus();

        engine.StartTalking();
        if (engine.Talking) _held.Start();
    }

    private void LetGo()
    {
        _held.Stop();
        _services.Engine.StopTalking();
    }

    private void UpdateStatus()
    {
        var engine = _services.Engine;
        var settings = _services.Settings;
        var command = engine.CommandMode;
        var mine = Theme.Mode(command ? settings.CommandColour : settings.VoiceColour);
        var broken = !engine.Loading && (!engine.Ready || engine.Problem is not null);

        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var orbit = Orbit(broken ? (Brush)FindResource("Bad") : mine);
        _button = null;
        if (!engine.Loading && !broken) orbit.Children.Add(_button = TalkButton());
        panel.Children.Add(orbit);

        var title = engine.Loading ? "Getting ready…"
            : !engine.Ready ? engine.Problem ?? "Speech model not loaded"
            : engine.Problem is not null ? "Something needs attention"
            : command ? "Command mode"
            : "Ready to type";
        panel.Children.Add(Centred(title, "PageTitle", new Thickness(0, 22, 0, 6)));

        if (engine.Loading)
        {
            panel.Children.Add(Centred("This takes a few seconds.", "Hint", default));
        }
        else if (broken)
        {
            panel.Children.Add(Centred(engine.Ready ? engine.Problem! : "Nova needs its speech model before it can listen.",
                "Hint", default));
            if (!engine.Ready)
            {
                var setup = Ui.Button("Set up", _runSetup, "Primary");
                setup.HorizontalAlignment = HorizontalAlignment.Center;
                setup.Margin = new Thickness(0, 16, 0, 0);
                panel.Children.Add(setup);
            }
        }
        else
        {
            // One line if it fits, and otherwise three, so it never breaks in an odd place.
            var how = new OneLineOrStacked { HorizontalAlignment = HorizontalAlignment.Center };
            how.Children.Add(Word("Hold"));
            how.Children.Add(Keycap(AppServices.KeyName(settings.PushToTalkKey)));
            how.Children.Add(Word(command ? "and say what to do" : "and talk"));
            panel.Children.Add(how);
            panel.Children.Add(Centred("or click and hold the logo", "Hint", new Thickness(0, 8, 0, 0)));
        }

        _status.Child = panel;
    }

    // An unseen disc over the logo, inside the inner ring, that takes the press.
    private Ellipse TalkButton()
    {
        var disc = new Ellipse
        {
            Width = 180,
            Height = 180,
            Fill = Brushes.Transparent,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "Click and hold to talk",
        };
        System.Windows.Automation.AutomationProperties.SetName(disc, "Hold to talk");
        // The tip would only be in the way once talking has started.
        System.Windows.Controls.ToolTipService.SetInitialShowDelay(disc, 800);
        disc.MouseLeftButtonDown += Press;
        return disc;
    }

    // The logo as the status light, with two rings around it.
    private Grid Orbit(Brush colour)
    {
        static Ellipse Ring(double size, Brush colour, double opacity, ScaleTransform swell) => new()
        {
            Width = size,
            Height = size,
            Stroke = colour,
            StrokeThickness = 1.5,
            Opacity = opacity,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = swell,
        };

        var logo = new System.Windows.Shapes.Path { Data = Logo.Shape, Fill = colour };
        var drawing = new Canvas { Width = 48, Height = 48, Children = { logo } };
        return new Grid
        {
            Width = 252,
            Height = 252,
            Children =
            {
                Ring(234, colour, 0.2, _outerSize),
                Ring(180, colour, 0.42, _innerSize),
                new Viewbox
                {
                    Width = 116,
                    Height = 116,
                    Child = drawing,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = _logoSize,
                },
            },
        };
    }

    private static TextBox Centred(string text, string style, Thickness margin)
    {
        var block = Ui.Text(text, style);
        block.TextAlignment = TextAlignment.Center;
        block.TextWrapping = TextWrapping.Wrap;
        block.Margin = margin;
        return block;
    }

    private static FrameworkElement Plain(string key)
    {
        var name = Ui.Text(key);
        name.FontWeight = FontWeights.SemiBold;
        name.TextAlignment = TextAlignment.Center;
        name.TextWrapping = TextWrapping.Wrap; // a four-key combination can be wider than the card
        return name;
    }

    // A text box cannot hold a drawing, so a name with the Windows key in it is a text block.
    private static FrameworkElement WithWindowsIcon(string key)
    {
        var name = new TextBlock
        {
            FontSize = 15, // as on the other keys
            FontWeight = FontWeights.SemiBold,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };
        name.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        System.Windows.Automation.AutomationProperties.SetName(name, key.Replace(AppServices.WindowsKey, "Windows"));

        var parts = key.Split(AppServices.WindowsKey);
        for (var i = 0; i < parts.Length; i++)
        {
            if (i > 0)
            {
                // Four panes, the shape on the key itself.
                var icon = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M0,0H6V6H0Z M7,0H13V6H7Z M0,7H6V13H0Z M7,7H13V13H7Z"),
                    Width = 13,
                    Height = 13,
                };
                icon.SetResourceReference(Shape.FillProperty, "Text");
                name.Inlines.Add(new System.Windows.Documents.InlineUIContainer(icon)
                {
                    BaselineAlignment = BaselineAlignment.Center,
                });
            }

            name.Inlines.Add(new System.Windows.Documents.Run(parts[i]));
        }

        return name;
    }

    private static TextBox Word(string text)
    {
        var word = Centred(text, "Body", new Thickness(4, 0, 4, 0));
        word.VerticalAlignment = VerticalAlignment.Center;
        return word;
    }

    private static Border Keycap(string key)
    {
        var name = key.Contains(AppServices.WindowsKey) ? WithWindowsIcon(key) : Plain(key);
        var cap = new Border
        {
            Child = name,
            BorderThickness = new Thickness(1.5, 1.5, 1.5, 3),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(9, 2, 9, 3),
            Margin = new Thickness(2, 4, 2, 4),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        cap.SetResourceReference(Border.BorderBrushProperty, "Line");
        return cap;
    }

    private void UpdateHow()
    {
        var settings = _services.Settings;
        var key = AppServices.KeyName(settings.PushToTalkKey).Replace(' ', ' ');

        var body = new StackPanel();
        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var all = Ui.Button("See all commands", _showCommands);
        DockPanel.SetDock(all, Dock.Right);
        heading.Children.Add(all);
        var title = Ui.Text("How to use Nova", "Heading");
        title.VerticalAlignment = VerticalAlignment.Center;
        heading.Children.Add(title);
        body.Children.Add(heading);

        var steps = new UniformGrid { Columns = 2 };
        (string Title, string Detail)[] told =
        [
            ("Type with your voice", $"Click where the words should go, hold {key}, talk, then let go."),
            ("Give commands", $"Hold {key}, say just “{settings.CommandWord}” and pause. Then each command runs when you pause."),
            ("Type without leaving", "In command mode, say “type” and your words. Say “send it” to send."),
            ("Go back to typing", $"Say “{settings.TypingWord}” on its own."),
        ];
        for (var i = 0; i < told.Length; i++)
        {
            var words = new StackPanel();
            words.Children.Add(Ui.Text($"{i + 1}. {told[i].Title}"));
            words.Children.Add(Ui.Text(told[i].Detail, "Hint"));
            var step = Ui.Line(words);
            step.Padding = new Thickness(0, 10, 0, 6);
            step.Margin = i % 2 == 0 ? new Thickness(0, 0, 14, 0) : new Thickness(14, 0, 0, 0);
            steps.Children.Add(step);
        }

        body.Children.Add(steps);
        _how.Child = body;
    }

    // One line, cut to fit however wide the window is, with the rest a click away.
    private Border Recent(HistoryEntry entry)
    {
        var text = Ui.Text("");
        text.VerticalAlignment = VerticalAlignment.Center;
        var more = Ui.Button("Show more", () => { }, "Link");
        var copy = Ui.Button("Copy", () => Nova.Engine.Input.TextInjector.CopyToClipboard(entry.Text));
        copy.Margin = new Thickness(6, 0, 0, 0);

        void Show()
        {
            var open = _open.Contains(entry.Id);
            var line = entry.Text.Replace("\r", "").Replace("\n", " ");
            var shown = open ? entry.Text : Fit(line, text);
            text.TextWrapping = open ? TextWrapping.Wrap : TextWrapping.NoWrap;
            if (text.Text != shown) text.Text = shown;
            more.Content = open ? "Show less" : "Show more";
            // Hidden rather than gone, so the room for the words does not change under them.
            more.Visibility = open || shown != entry.Text ? Visibility.Visible : Visibility.Hidden;
        }

        more.Click += (_, _) =>
        {
            if (!_open.Remove(entry.Id)) _open.Add(entry.Id);
            Show();
        };
        text.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged) Show();
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Top,
            Children = { more, copy },
        };
        var row = Ui.Line(text, buttons);
        row.Padding = new Thickness(0, 7, 0, 7);
        return row;
    }

    // The words as they are if they fit on one line, otherwise as many as do, followed by dots.
    private static string Fit(string line, TextBox box)
    {
        var room = box.ActualWidth - 4;
        if (room <= 0) return line;

        var face = new Typeface(box.FontFamily, box.FontStyle, box.FontWeight, box.FontStretch);
        double Width(string words) => new FormattedText(words, System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, face, box.FontSize, Brushes.Black,
            VisualTreeHelper.GetDpi(box).PixelsPerDip).WidthIncludingTrailingWhitespace;

        if (Width(line) <= room) return line;
        var (low, high) = (0, line.Length);
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (Width(line[..middle].TrimEnd() + "…") <= room) low = middle;
            else high = middle - 1;
        }

        return line[..low].TrimEnd() + "…";
    }

    private void UpdateRecent()
    {
        var entries = _services.Data.History.Search().Where(e => e.Kind == HistoryKind.Dictation).Take(Kept).ToList();
        var holds = $"{_services.Settings.SaveHistory}|{string.Join(',', entries.Select(e => e.Id))}";
        if (holds == _listed) return;
        _listed = holds;

        var body = new StackPanel();
        var heading = Ui.Text("Recently typed", "Heading");
        heading.Margin = new Thickness(0, 0, 0, 8);
        body.Children.Add(heading);

        if (entries.Count == 0)
        {
            body.Children.Add(Ui.Text(_services.Settings.SaveHistory
                ? "What you dictate shows up here. It stays on this computer, encrypted."
                : "History is switched off.", "Hint"));
        }

        // The list is reused, so it has to leave the panel it was last in.
        (_list.Parent as Panel)?.Children.Remove(_list);
        _list.Show(entries);
        body.Children.Add(_list);

        _recent.Child = body;
    }
}
