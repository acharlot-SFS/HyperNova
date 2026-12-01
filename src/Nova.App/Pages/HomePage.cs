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
    private readonly Action _showGuide;

    private readonly Border _status = Ui.Card(new StackPanel());
    private readonly Border _how = Ui.Card(new StackPanel());
    private readonly Border _recent = Ui.Card(new StackPanel());
    private readonly Border _try;
    // The right side scrolls by itself, so that the orb's card is always there to be seen.
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };

    // The height the page may fill. The recent list scrolls within what is left of it.
    private const int Kept = 100;
    private const double ShortestList = 3 * 49;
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
    private Task _starting = Task.CompletedTask;

    // Microphones come and go without telling the page, and a new day starts without it too.
    private readonly System.Windows.Threading.DispatcherTimer _look = new() { Interval = TimeSpan.FromSeconds(3) };
    private PlanetFigures? _planet;

    // Recent entries the user has opened out to read in full.
    private readonly HashSet<Guid> _open = [];

    public HomePage(AppServices services, Action runSetup, Action showGuide)
    {
        _showGuide = showGuide;
        _services = services;
        _runSetup = runSetup;

        _list = new RecentList(Recent) { MaxHeight = ShortestList };

        // The practice box is made once, so refreshing the page never wipes what is in it.
        System.Windows.Automation.AutomationProperties.SetName(_practice, "Practice box");
        var (tryCard, tryBody) = Ui.Titled("Try it here");
        tryBody.Children.Add(_practice);

        _try = tryCard;
        _how.SizeChanged += (_, _) => Fit(_room);
        _recent.SizeChanged += (_, _) => Fit(_room);
        _try.SizeChanged += (_, _) => Fit(_room);
        var beside = new StackPanel { Children = { _how, _recent, tryCard } };
        _list.PreviewMouseWheel += PassWheelOn;
        _look.Tick += (_, _) =>
        {
            if (IsVisible) _planet?.Update();
        };
        Loaded += (_, _) => _look.Start();
        Unloaded += (_, _) =>
        {
            _look.Stop();
            Animate(false);
        };
        _held.Tick += (_, _) =>
        {
            if (!Nova.Engine.Windows.Pointer.MainButtonDown) LetGo();
        };
        _scroll.Content = beside;
        // The wheel works wherever the pointer is, though only the right side has anywhere to go.
        _status.PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset - e.Delta * 0.4);
        };
        Content = Ui.Columns((_status, 340), (_scroll, 0));
    }

    /// <summary>
    /// Makes the page exactly <paramref name="room"/> tall, with "Recently typed" stretched to fill
    /// what is left of the right side.
    /// </summary>
    public void Fit(double room)
    {
        _room = room;
        if (room > 0 && Math.Abs((double.IsNaN(Height) ? 0 : Height) - room) > 0.5) Height = room;
        if (room <= 0 || _how.ActualHeight <= 0 || _try.ActualHeight <= 0) return;

        // Each card has a margin below it.
        var spare = room - (_how.ActualHeight + Ui.Gap) - (_try.ActualHeight + Ui.Gap) - Ui.Gap;
        var height = Math.Max(0, spare);
        if (Math.Abs(_recent.MinHeight - height) > 0.5) _recent.MinHeight = height;
        // What the card takes around its list is measured: guessing it short left the column a few
        // points too tall, with a scroll bar although nothing was out of sight.
        var frame = _recent.Padding.Top + _recent.Padding.Bottom +
                    _recent.BorderThickness.Top + _recent.BorderThickness.Bottom +
                    ((_recent.Child as Panel)?.Children.OfType<FrameworkElement>().Where(c => c != _list)
                        .Sum(c => c.ActualHeight + c.Margin.Top + c.Margin.Bottom) ?? 0);
        var list = Math.Max(ShortestList, Math.Floor(spare - frame));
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
        _practice.Tag = Keycap.Line($"Click here, hold {AppServices.KeyName(_services.Settings.PushToTalkKey)}, and talk.", 14.5);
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
        if (_held.IsEnabled) return;
        if (engine.HandsFree)
        {
            engine.ClickedNova();
            _ = Task.Run(engine.StopHandsFree);
            return;
        }

        if (engine.Talking) return; // the talk key has it

        // If Nova itself has the keyboard and nowhere to put words, they go in the practice box.
        if (!engine.CommandMode && Window.GetWindow(this) is { IsActive: true } &&
            System.Windows.Input.Keyboard.FocusedElement is not TextBox { IsReadOnly: false })
            _practice.Focus();

        engine.ClickedNova(); // this click is no reason to forget what "it" is

        // Off this thread: opening a sleeping microphone takes most of a second, and the window has to
        // keep drawing meanwhile, not least to say it is not ready.
        _starting = Task.Run(engine.StartTalking);
        _held.Start();
    }

    private void LetGo()
    {
        _held.Stop();
        // After the start has finished, however briefly the button was held.
        var engine = _services.Engine;
        _starting = _starting.ContinueWith(_ => engine.StopTalking(), TaskScheduler.Default);
    }

    private void UpdateStatus()
    {
        var engine = _services.Engine;
        var settings = _services.Settings;
        var command = engine.CommandMode;
        var mine = Theme.Mode(command ? settings.CommandColour : settings.VoiceColour);
        var broken = !engine.Loading && (!engine.Ready || engine.Problem is not null);

        var panel = new StackPanel();
        var orbit = Orbit(broken ? (Brush)FindResource("Bad") : mine);
        _button = null;
        if (!engine.Loading && !broken) orbit.Children.Add(_button = TalkButton());
        panel.Children.Add(orbit);

        var title = engine.Loading ? "Getting ready…"
            : !engine.Ready ? engine.Problem ?? "Speech model not loaded"
            : engine.Problem is not null ? "Something needs attention"
            : command ? "Nova Mode"
            : "Ready to type";
        // With the catchphrase's margin, this leaves the same blank above the rings as below them.
        panel.Children.Add(Centred(title, "PageTitle", new Thickness(0, 15.5, 0, 6)));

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
            how.Children.Add(Keycap.Of(AppServices.KeyName(settings.PushToTalkKey)));
            how.Children.Add(Word(command ? "and say what to do" : "and talk"));
            panel.Children.Add(how);
            panel.Children.Add(Centred("or click and hold the logo", "Hint", new Thickness(0, 8, 0, 0)));
        }

        // Sky, with the logo in it, over a planet that runs to the card's edges.
        var colour = Theme.Mode(command ? settings.CommandColour : settings.VoiceColour);
        panel.Children.Insert(0, Catchphrase.Build(colour));
        panel.Margin = new Thickness(20, 0, 20, 0);
        panel.VerticalAlignment = VerticalAlignment.Center;

        var planet = _planet = new PlanetFigures(_services, colour);
        // In a short window only the logo and its rings get smaller; the words stay as they are.
        var sky = new ShrinkToFit { Child = panel, Gives = orbit };
        var stars = new Stars();
        var card = new Grid { RowDefinitions = { new RowDefinition(), new RowDefinition { Height = GridLength.Auto } } };
        Grid.SetRowSpan(stars, 2);
        Grid.SetRow(planet, 1);
        card.Children.Add(stars);
        card.Children.Add(sky);
        card.Children.Add(planet);

        _status.Padding = default;
        _status.Child = card;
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

    private static TextBox Word(string text)
    {
        var word = Centred(text, "Body", new Thickness(4, 0, 4, 0));
        word.VerticalAlignment = VerticalAlignment.Center;
        return word;
    }

    private const string Microphone = "M9,2 H15 V12 A3,3 0 0 1 9,12 Z M5,11 A7,7 0 0 0 19,11 M12,18 V22 M8,22 H16";
    private const string Arrow = "M5,3 L5,19 L9.3,15 L12.2,21.2 L15.2,19.8 L12.3,13.8 L18.2,13.6 Z";

    // The two modes side by side. The tiles are built alike, a line and then two, so they sit level.
    private void UpdateHow()
    {
        var settings = _services.Settings;
        var key = AppServices.KeyName(settings.PushToTalkKey);
        var scribe = Theme.Mode(settings.VoiceColour);
        var nova = Theme.Mode(settings.CommandColour);

        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var more = Ui.Button("More details \u2192", _showGuide);
        DockPanel.SetDock(more, Dock.Right);
        var title = Ui.Text("How to use Nova", "Heading");
        title.VerticalAlignment = VerticalAlignment.Center;
        heading.Children.Add(more);
        heading.Children.Add(title);

        System.Windows.Documents.Run Word(string said) =>
            new("\u201C" + said + "\u201D") { Foreground = nova, FontWeight = FontWeights.SemiBold };

        var typing = Tile(Microphone, scribe, "Scribe Mode", Ui.Said(settings.TypingWord),
            "Speech to text: your words are typed at the cursor.",
            new System.Windows.Documents.Run("Hold "),
            new System.Windows.Documents.InlineUIContainer(Keycap.InLine(key)) { BaselineAlignment = BaselineAlignment.Baseline },
            new System.Windows.Documents.Run(" and talk. Release to see the text."),
            new System.Windows.Documents.LineBreak(),
            new System.Windows.Documents.Run("Double-tap for hands-free."));
        var commanding = Tile(Arrow, nova, "Nova Mode", Ui.Said(settings.CommandWord),
            "Open apps, switch tabs, scroll and click by voice.",
            new System.Windows.Documents.Run("Say what to do, then pause."),
            new System.Windows.Documents.LineBreak(),
            new System.Windows.Documents.Run("Try "),
            Word("Open Chrome"), new System.Windows.Documents.Run(", "),
            Word("Scroll Down"), new System.Windows.Documents.Run(" or "),
            Word("Close It"), new System.Windows.Documents.Run("."));

        _how.Child = new StackPanel { Children = { heading, SideBySide(typing, commanding) } };
    }

    // Side by side where there is room for both; in a narrow window, one above the other, as lines
    // that wrap would leave them uneven.
    private static Grid SideBySide(FrameworkElement first, FrameworkElement second)
    {
        const double Gap = 10, Narrowest = 600;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(first);
        grid.Children.Add(second);

        void Arrange(bool stacked)
        {
            Grid.SetColumnSpan(first, stacked ? 2 : 1);
            Grid.SetColumnSpan(second, stacked ? 2 : 1);
            Grid.SetRow(second, stacked ? 1 : 0);
            Grid.SetColumn(second, stacked ? 0 : 1);
            first.Margin = stacked ? new Thickness(0, 0, 0, Gap) : new Thickness(0, 0, Gap / 2, 0);
            second.Margin = stacked ? default : new Thickness(Gap / 2, 0, 0, 0);
        }

        Arrange(false);
        grid.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged) Arrange(e.NewSize.Width < Narrowest);
        };
        return grid;
    }

    // One mode: its picture and name, what to say to get into it, and how it is used.
    private static Border Tile(string picture, SolidColorBrush colour, string name, string word, string about,
        params System.Windows.Documents.Inline[] how)
    {
        var tag = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var say = Ui.Text("say", "Hint");
        say.VerticalAlignment = VerticalAlignment.Center;
        say.Margin = new Thickness(6, 0, 6, 0);
        tag.Children.Add(say);
        tag.Children.Add(new Border
        {
            Child = new TextBlock { Text = "\u201C" + word + "\u201D", FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = colour },
            Background = Tint(colour, 0x24),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(8, 2, 8, 3),
        });

        var icon = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(picture),
            Stroke = colour,
            StrokeThickness = 1.8,
            Width = 24,
            Height = 24,
            Stretch = Stretch.Uniform,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Margin = new Thickness(0, 0, 10, 0),
        };
        var called = Ui.Text(name, "Heading");
        called.VerticalAlignment = VerticalAlignment.Center;

        var head = new DockPanel();
        DockPanel.SetDock(tag, Dock.Right);
        DockPanel.SetDock(icon, Dock.Left);
        head.Children.Add(tag);
        head.Children.Add(icon);
        head.Children.Add(called);

        var description = Ui.Text(about, "Hint");
        description.Margin = new Thickness(0, 8, 0, 7);

        var paragraph = new System.Windows.Documents.Paragraph
        {
            Margin = default,
            LineHeight = 26,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        };
        paragraph.Inlines.AddRange(how);
        var used = new RichTextBox
        {
            Document = new System.Windows.Documents.FlowDocument(paragraph) { PagePadding = default, TextAlignment = TextAlignment.Left },
        };
        used.SetResourceReference(StyleProperty, "HintSentence");

        return new Border
        {
            Child = new StackPanel { Children = { head, description, used } },
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            BorderBrush = Tint(colour, 0x66),
            Background = Tint(colour, 0x12),
            Padding = new Thickness(14, 12, 14, 12),
        };
    }

    private static SolidColorBrush Tint(SolidColorBrush colour, byte strength)
    {
        var tint = colour.Color;
        tint.A = strength;
        return new SolidColorBrush(tint);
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
