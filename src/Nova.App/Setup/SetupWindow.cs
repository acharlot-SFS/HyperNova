using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Nova.App.Pages;
using Nova.Engine.Speech;
using Path = System.Windows.Shapes.Path;

namespace Nova.App.Setup;

/// <summary>
/// The window for installing, updating and uninstalling: Nova's mark with rings spreading from it,
/// what is being done as it happens, and, at the end, a button that opens Nova.
/// </summary>
internal sealed class SetupWindow : Window
{
    private enum Stage { Ready, Working, Done, Failed }

    private Grid? _root; // the whole window, whose height can grow a little
    private const double Width0 = 520, Height0 = 356, HeaderHeight = 138, MarkSize = 72;

    private readonly Func<Action<string>, IProgress<DownloadProgress>, Task<string?>> _work;
    private readonly string _title;
    private readonly string _explanation;
    private readonly string _doneTitle;
    private readonly string _doneText;
    private readonly InstallPlace? _open;
    private readonly string _go;
    private string? _note; // what the work says instead of the usual last words

    private readonly TextBox _heading = Ui.Text("", "PageTitle");
    private readonly TextBox _words = Ui.Text("");
    private readonly TextBox _said = Ui.Text("", "Hint");
    // Each row is centred on its own, so a longer one arriving never moves the ones above it.
    private readonly StackPanel _steps = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button _cancel;
    private readonly Button _primary;

    private readonly List<Ellipse> _waves = [];
    private readonly Path _mark = new() { Data = Logo.Shape };
    private readonly Path _spinner = new() { Data = Logo.BrokenRing, StrokeThickness = 3.8, Visibility = Visibility.Collapsed };
    private readonly RotateTransform _turn = new() { CenterX = 24, CenterY = 24 };
    private readonly ScaleTransform _pop = new(1, 1);
    private Grid? _glyph;
    private FrameworkElement? _option; // asked before it begins, and not again
    private ProgressBar? _bar;
    private TextBox? _barText;
    private Stage _stage;

    private SetupWindow(string title, string explanation, string go, UIElement? option,
        Func<Action<string>, IProgress<DownloadProgress>, Task<string?>> work, string doneTitle, string doneText, InstallPlace? open)
    {
        (_title, _explanation, _go, _work, _doneTitle, _doneText, _open) = (title, explanation, go, work, doneTitle, doneText, open);
        Title = "Nova";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        SetResourceReference(BackgroundProperty, "Bg");
        SetResourceReference(ForegroundProperty, "Text");
        SourceInitialized += (_, _) => Theme.ApplyTitleBar(this);

        foreach (var box in new[] { _heading, _words, _said })
        {
            box.TextAlignment = TextAlignment.Center;
            box.TextWrapping = TextWrapping.Wrap;
        }

        _cancel = Ui.Button("Cancel", Close);
        _cancel.Margin = new Thickness(0, 0, 8, 0);
        _primary = Ui.Button(go, OnPrimary, "Primary");
        _primary.IsDefault = true;

        _words.Margin = new Thickness(0, 6, 0, 0);
        _steps.Margin = new Thickness(0, 10, 0, 0);
        _said.Margin = new Thickness(0, 10, 0, 0);
        var text = new StackPanel { Margin = new Thickness(40, 2, 40, 0), VerticalAlignment = VerticalAlignment.Top };
        text.Children.Add(_heading);
        text.Children.Add(_words);
        text.Children.Add(_steps);
        if (option is FrameworkElement choice)
        {
            choice.HorizontalAlignment = HorizontalAlignment.Center;
            text.Children.Add(choice);
            _option = choice;
        }

        text.Children.Add(_said);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 28, 22),
            Children = { _cancel, _primary },
        };

        var root = _root = new Grid { Width = Width0, Height = Height0 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var header = Header();
        Grid.SetRow(text, 1);
        Grid.SetRow(buttons, 2);
        root.Children.Add(header);
        root.Children.Add(text);
        root.Children.Add(buttons);
        Content = root;

        Closing += OnClosingWindow;
        Show(Stage.Ready);
    }

    // The mark, with rings behind it that are always a little faint.
    private Canvas Header()
    {
        var canvas = new Canvas { Width = Width0, Height = HeaderHeight, ClipToBounds = true, IsHitTestVisible = false };
        var (centre, middle) = (Width0 / 2, HeaderHeight / 2);
        foreach (var (size, strength) in new[] { (120.0, 0.18), (200.0, 0.11), (290.0, 0.07), (400.0, 0.04) })
        {
            var ring = new Ellipse { Width = size, Height = size, StrokeThickness = 1.4, Opacity = strength };
            ring.SetResourceReference(Shape.StrokeProperty, "Accent");
            Canvas.SetLeft(ring, centre - size / 2);
            Canvas.SetTop(ring, middle - size / 2);
            canvas.Children.Add(ring);
        }

        // Rings that spread outwards from the mark and fade; how fast depends on what is going on.
        for (var i = 0; i < 3; i++)
        {
            var wave = new Ellipse
            {
                Width = 420, Height = 420, StrokeThickness = 1.8, Opacity = 0,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(0.2, 0.2),
            };
            wave.SetResourceReference(Shape.StrokeProperty, "Accent");
            Canvas.SetLeft(wave, centre - 210);
            Canvas.SetTop(wave, middle - 210);
            canvas.Children.Add(wave);
            _waves.Add(wave);
        }

        _mark.SetResourceReference(Shape.FillProperty, "Accent");
        _spinner.SetResourceReference(Shape.StrokeProperty, "Accent");
        _spinner.StrokeStartLineCap = _spinner.StrokeEndLineCap = PenLineCap.Round;
        _spinner.RenderTransform = _turn;
        var picture = new Viewbox
        {
            Width = MarkSize, Height = MarkSize,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _pop,
            Child = new Canvas { Width = 48, Height = 48, Children = { _mark, _spinner } },
        };
        Canvas.SetLeft(picture, centre - MarkSize / 2);
        Canvas.SetTop(picture, middle - MarkSize / 2);
        canvas.Children.Add(picture);
        return canvas;
    }

    private void Spread(double seconds, bool forever, string colour)
    {
        for (var i = 0; i < _waves.Count; i++)
        {
            var wave = _waves[i];
            wave.SetResourceReference(Shape.StrokeProperty, colour);
            var scale = (ScaleTransform)wave.RenderTransform;
            var length = TimeSpan.FromSeconds(seconds);
            var begin = TimeSpan.FromSeconds(seconds * i / _waves.Count);
            var repeat = forever ? RepeatBehavior.Forever : new RepeatBehavior(1);
            var grow = new DoubleAnimation(0.2, 1, length)
            {
                BeginTime = begin, RepeatBehavior = repeat, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow.Clone());
            wave.BeginAnimation(OpacityProperty, new DoubleAnimation(0.5, 0, length) { BeginTime = begin, RepeatBehavior = repeat });
        }
    }

    private void Show(Stage stage)
    {
        _stage = stage;
        // A failure says more, and the removal screen also has its switch: a little more room.
        if (_root is not null) _root.Height = Height0 + (stage == Stage.Failed && _option is not null ? 32 : 0);
        var working = stage == Stage.Working;
        _spinner.Visibility = working ? Visibility.Visible : Visibility.Collapsed;
        _mark.Data = working ? Logo.Middle : Logo.Shape;
        _turn.BeginAnimation(RotateTransform.AngleProperty, working
            ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever }
            : null);

        switch (stage)
        {
            case Stage.Ready:
                _heading.Text = _title;
                _words.Text = _explanation;
                _words.Visibility = Visibility.Visible;
                _said.Text = "";
                Spread(4.5, forever: true, "Accent");
                break;
            case Stage.Working:
                _words.Text = "";
                _words.Visibility = Visibility.Collapsed;
                _said.Text = "";
                Spread(1.8, forever: true, "Accent");
                break;
            case Stage.Done:
                _heading.Text = _doneTitle;
                _words.Text = _note ?? _doneText;
                _words.Visibility = Visibility.Visible;
                Spread(1.1, forever: false, "Good");
                _pop.BeginAnimation(ScaleTransform.ScaleXProperty, Pop());
                _pop.BeginAnimation(ScaleTransform.ScaleYProperty, Pop());
                break;
            case Stage.Failed:
                _words.Visibility = Visibility.Visible;
                Spread(4.5, forever: true, "Accent");
                break;
        }

        // Once it is done, the steps have said their piece.
        _steps.Visibility = stage == Stage.Working ? Visibility.Visible : Visibility.Collapsed;
        if (_option is not null) _option.Visibility = stage is Stage.Ready or Stage.Failed ? Visibility.Visible : Visibility.Collapsed;
        _cancel.Visibility = working ? Visibility.Collapsed : Visibility.Visible;
        _cancel.Content = stage == Stage.Ready ? "Cancel" : "Close";
        _primary.Visibility = working || stage == Stage.Done && _open is null ? Visibility.Collapsed : Visibility.Visible;
        _primary.Content = stage switch { Stage.Done => "Open Nova now", Stage.Failed => "Try again", _ => _go };
        _primary.IsDefault = true;
        _cancel.IsCancel = !working;
        if (stage == Stage.Done && _open is null) (_cancel.IsDefault, _primary.IsDefault) = (true, false);
        if (!working) (_open is null && stage == Stage.Done ? _cancel : _primary).Focus();
    }

    private static DoubleAnimation Pop() =>
        new(0.78, 1, TimeSpan.FromMilliseconds(520)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.7 } };

    private void OnClosingWindow(object? sender, CancelEventArgs e)
    {
        // Half-way through copying is the one moment when closing would leave a mess.
        if (_stage == Stage.Working) e.Cancel = true;
    }

    // The least time a step is shown being worked on before it is ticked off.
    private const int MinimumStep = 1000;
    private long _stepStarted;

    private async void OnPrimary()
    {
        if (_stage == Stage.Done)
        {
            OpenNow();
            return;
        }

        _steps.Children.Clear();
        _glyph = null;
        _bar = null;
        _barText = null;
        _note = null;
        Show(Stage.Working);
        try
        {
            var progress = new Progress<DownloadProgress>(Download);
            _stepStarted = 0;
            // Called from the thread doing the work: each step is held on screen long enough to be
            // seen being worked on, and then ticked, even when it takes no time at all.
            _note = await _work(label =>
            {
                var left = MinimumStep - (Environment.TickCount64 - Interlocked.Read(ref _stepStarted));
                if (_stepStarted != 0 && left > 0) Thread.Sleep((int)left);
                Dispatcher.Invoke(() =>
                {
                    Step(label);
                    Interlocked.Exchange(ref _stepStarted, Environment.TickCount64);
                });
            }, progress);
            var rest = MinimumStep - (Environment.TickCount64 - Interlocked.Read(ref _stepStarted));
            if (_stepStarted != 0 && rest > 0) await Task.Delay((int)rest);
            FinishStep();
            Show(Stage.Done);
        }
        catch (Exception e)
        {
            Nova.Engine.Log.Error("Setup", e);
            Show(Stage.Failed);
            var removing = _open is null;
            _heading.Text = SetupProblem.Headline(removing);
            _words.Text = SetupProblem.Words(e, removing);
            _said.Text = SetupProblem.Detail(e);
        }
    }

    private void OpenNow()
    {
        try
        {
            Installer.Open(_open!);
            Close();
        }
        catch (Exception e)
        {
            Nova.Engine.Log.Error("Opening Nova", e);
            _said.Text = "Nova could not be opened from here. Search for Nova in the Start menu.";
        }
    }

    // Each step is shown as it starts, and ticked when the next one begins.
    private StackPanel? _step; // the step being worked on, and the words in it
    private TextBox? _stepWords;

    private void Step(string label)
    {
        FinishStep();
        var dot = new Ellipse { Width = 8, Height = 8, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        dot.SetResourceReference(Shape.FillProperty, "Accent");
        dot.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.25, TimeSpan.FromMilliseconds(500)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        _glyph = new Grid { Width = 20, Height = 20, Margin = new Thickness(0, 0, 8, 0), Children = { dot } };
        var words = Ui.Text(label);
        words.VerticalAlignment = VerticalAlignment.Center;
        _stepWords = words;
        _step = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 5),
            Children = { new StackPanel { Orientation = Orientation.Horizontal, Children = { _glyph, words } } },
        };
        _steps.Children.Add(_step);
    }

    private void FinishStep()
    {
        if (_glyph is null) return;
        var tick = new Path
        {
            Data = Geometry.Parse("M0,4.5 L3.5,8 L10,1"), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        tick.SetResourceReference(Shape.StrokeProperty, "Good");
        _glyph.Children.Clear();
        _glyph.Children.Add(tick);
        _glyph = null;
        // A bar belongs to the step it was under.
        if (_bar is not null) _bar.Visibility = _barText!.Visibility = Visibility.Collapsed;
        _bar = null;
        _barText = null;
    }

    // Where a download has got to, under the step that is fetching it.
    private void Download(DownloadProgress progress)
    {
        if (_bar is null)
        {
            // Under the words of the step, and as long as they are, whatever they say.
            _bar = new ProgressBar { Maximum = 100, Height = 6, Margin = new Thickness(28, 9, 0, 2), HorizontalAlignment = HorizontalAlignment.Left };
            if (_stepWords is not null) _bar.SetBinding(WidthProperty, new System.Windows.Data.Binding("ActualWidth") { Source = _stepWords });
            _barText = Ui.Text("", "Hint");
            _barText.Margin = new Thickness(28, 0, 0, 0);
            _barText.HorizontalAlignment = HorizontalAlignment.Left;
            // Centred under the bar: as wide as it is, with the numbers in the middle.
            _barText.TextAlignment = TextAlignment.Center;
            if (_stepWords is not null) _barText.SetBinding(WidthProperty, new System.Windows.Data.Binding("ActualWidth") { Source = _stepWords });
            (_step ?? _steps).Children.Add(_bar);
            (_step ?? _steps).Children.Add(_barText);
        }

        _bar.Value = progress.Total > 0 ? progress.Received * 100.0 / progress.Total : 0;
        _barText!.Text = Ui.Downloading(progress);
    }

    /// <summary>Shows a later part of the window at once, for rendering a still picture.</summary>
    internal void Preview(string stage)
    {
        _steps.Children.Clear();
        _glyph = null;
        _bar = null;
        _barText = null;
        _note = null;
        if (stage == "working" && _open is null)
        {
            Step("Closing Nova");
            Step("Removing Nova");
        }
        else if (stage == "working")
        {
            Step("Getting ready");
            Step("Putting Nova in place");
            Step("Adding Nova to Start and to Apps");
            Step("Downloading the local speech model");
            Download(new DownloadProgress("Speech", 214L * 1_048_576, 461L * 1_048_576, "Downloading"));
        }

        Show(stage == "working" ? Stage.Working : stage == "done" ? Stage.Done : stage == "failed" ? Stage.Failed : Stage.Ready);
        if (stage == "failed")
        {
            var sample = new IOException("The process cannot access the file because it is being used by another process.", unchecked((int)0x80070020));
            _heading.Text = SetupProblem.Headline(removing: _open is null);
            _words.Text = SetupProblem.Words(sample, removing: _open is null);
            _said.Text = SetupProblem.Detail(sample);
        }

        _pop.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _pop.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        _pop.ScaleX = _pop.ScaleY = 1;
        foreach (var wave in _waves)
        {
            wave.BeginAnimation(OpacityProperty, null);
            wave.Opacity = 0;
        }
    }

    public static SetupWindow ForInstall(InstallPlace place)
    {
        var (now, had) = (Installer.ThisVersion, Installer.InstalledVersion(place));
        var models = Installer.ModelsToFetch();
        var recognizer = models.FirstOrDefault(m => m.Id == ModelPack.ParakeetEnglish.Id);

        var (title, explanation, go) = had is null
            ? ($"Install Nova {now}", "Voice typing and voice commands, on your own computer.", "Install")
            : had < now
                ? ("Update Nova", $"You have Nova {had}. This updates it to {now}. Your settings, history and models are kept.", "Update")
                : had > now
                    ? ("A newer Nova is installed", $"You have Nova {had}, and this is {now}. Replace it with the older one?", "Replace")
                    : ($"Reinstall Nova {now}", "This version is already installed. Your settings, history and models are kept.", "Reinstall");
        if (had is not null) explanation += " Nova is closed while this happens.";
        if (recognizer is not null)
            explanation += $" Nova also downloads its local speech model, about {Ui.FileSize(models.Sum(m => m.Bytes))}, once, so your voice never leaves this computer.";

        var doneTitle = had is null ? "Nova is installed and ready" : $"Nova {now} is ready";
        var where = "Open Nova now, or later from the Start menu, or in Settings, Apps.";
        var doneText = recognizer is not null ? "Your local speech model is in place, so everything runs on this computer. " + where : where;

        return new SetupWindow(title, explanation, go, null, async (step, progress) =>
        {
            await Task.Run(() => Installer.Install(place, step));

            // Installed either way; a download that fails is offered again when Nova opens.
            if (models.Count > 0)
            {
                try
                {
                    await Task.Run(() => step("Downloading the local speech model")); // off this thread, so it may wait its turn
                    foreach (var pack in models)
                        await ModelManager.InstallAsync(pack, pack.Id == ModelPack.Vad.Id ? null : progress);
                }
                catch (Exception e)
                {
                    Nova.Engine.Log.Error("Fetching the speech model during setup", e);
                    return "Nova is installed, but its local speech model could not be downloaded. Open Nova and it will offer to try again.";
                }
            }

            // Nova's first start happens here, unseen, so that opening it is never the first.
            await Task.Run(() =>
            {
                step("Starting Nova for the first time");
                Installer.WarmUp(place);
            });
            return null;
        }, doneTitle, doneText, place);
    }

    public static SetupWindow ForUninstall(InstallPlace place)
    {
        var data = false;
        var label = Ui.Text("Also delete my settings, history and downloaded models", "Hint");
        label.VerticalAlignment = VerticalAlignment.Center;
        label.Margin = new Thickness(10, 0, 0, 0);
        var option = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 14, 0, 0),
            Children = { Ui.Switch(false, "Delete my data too", v => data = v), label },
        };

        return new SetupWindow("Uninstall Nova", "Nova is closed and removed from this computer.", "Uninstall", option,
            async (step, _) =>
            {
                await Task.Run(() => Installer.Uninstall(place, data, step));
                return null;
            },
            "Nova has been removed", "Thank you for trying it. You can install it again whenever you like.", null);
    }
}
