using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Nova.Core.Data;
using Nova.Engine;

namespace Nova.App.Overlay;

/// <summary>The small capsule above the taskbar that says what Nova is doing.</summary>
public partial class PillWindow : Window
{
    private const int BarCount = 9;
    private const double Dot = 2.25, TallestBar = 18;

    // How quickly a line rises to a louder voice and settles after it, and how often each one
    // is given a new height of its own, in seconds.
    private const double Rise = 0.035, Fall = 0.11, Shuffle = 0.085;

    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private double _heard;  // the latest loudness, 0 to 1
    private double _heardAt; // when it came

    // The microphone reports every few hundredths of a second while it is open. Once it stops, as when
    // the button is let go, the last loudness is old news: the lines lie flat, whatever is on screen.
    private const double StaleAfter = 0.15;
    private readonly double[] _levels = new double[BarCount]; // what is drawn, following it
    private readonly double[] _own = new double[BarCount];    // each line's share of it, for now
    private readonly Random _random = new();
    private double _sinceShuffle = Shuffle;
    private double _lastFrame;
    private bool _animating;
    private readonly DispatcherTimer _hide = new();
    private readonly Rectangle[] _bars = new Rectangle[BarCount];
    private bool _meter;
    private Notice? _shown;

    // Work that is over within this time is not mentioned: the marker goes straight to the result.
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(250);
    private readonly DispatcherTimer _slow = new() { Interval = Patience };
    private Notice? _working; // asked for, not yet shown

    // A microphone that is ready within this time never shows as not ready, so nothing flickers.
    private static readonly TimeSpan WakingPatience = TimeSpan.FromMilliseconds(120);
    private readonly DispatcherTimer _waking = new() { Interval = WakingPatience };
    private Notice? _notReady; // asked for, not yet shown
    private static readonly SolidColorBrush Asleep = Brush("#6E707A");
    private bool _workingFromResting;

    // Once shown, working stays at least this long (half a second once it has faded in), so it can be
    // seen; the work itself is not held up.
    private static readonly TimeSpan LeastSpin = TimeSpan.FromMilliseconds(720);
    private static readonly TimeSpan Change = TimeSpan.FromMilliseconds(220);
    private static readonly TimeSpan Departure = TimeSpan.FromMilliseconds(150);
    private readonly DispatcherTimer _held = new();
    private Notice? _next; // waiting for the spin to have been seen
    private double _spinSince;
    private bool _leaving;
    private (NoticeKind, string, bool, bool, bool) _look;
    private bool _resting;
    private string _screen = "";
    private readonly DispatcherTimer _pulse = new() { Interval = TimeSpan.FromMilliseconds(250) };

    /// <summary>The X was clicked, to end hands-free listening.</summary>
    public event Action? CloseClicked;

    /// <summary>What stays up when there is no newer message; null if nothing is going on.</summary>
    public Func<Notice?>? Resting { get; set; }

    public PillWindow()
    {
        InitializeComponent();
        for (var i = 0; i < BarCount; i++)
        {
            _bars[i] = new Rectangle
            {
                Width = Dot, Height = Dot, RadiusX = Dot / 2, RadiusY = Dot / 2,
                Margin = new Thickness(0.9, 0, 0.9, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Bars.Children.Add(_bars[i]);
        }

        _hide.Tick += (_, _) => Dismiss();
        _slow.Tick += (_, _) => StillWorking();
        _waking.Tick += (_, _) =>
        {
            _waking.Stop();
            if (_notReady is { } notice) Present(notice);
            _notReady = null;
        };
        _held.Tick += (_, _) =>
        {
            _held.Stop();
            if (_next is not { } next) return;
            _next = null;
            Present(next);
        };
        _pulse.Tick += (_, _) => Refresh();
        _pulse.Start();
        Closed += (_, _) =>
        {
            _pulse.Stop();
            Animate(false);
        };
        IsVisibleChanged += (_, _) =>
        {
            Animate(_meter && IsVisible);
            if (!IsVisible) Spin(false);
        };
        SourceInitialized += (_, _) => OverlayNative.MakePassive(this);
        CloseButton.MouseLeftButtonDown += (_, e) => e.Handled = true;
        CloseButton.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            CloseClicked?.Invoke();
        };
    }

    public void Show(Notice notice)
    {
        _waking.Stop();
        _notReady = null;
        if (notice.NotReady)
        {
            // Whatever was up belongs to the last press.
            _slow.Stop();
            _working = null;
            _hide.Stop();
            _held.Stop();
            _next = null;
            _resting = false;
            _notReady = notice;
            _waking.Start();
            return;
        }

        if (notice.Kind == NoticeKind.Working && !_spinning)
        {
            Expect(notice, fromResting: false);
            return;
        }

        _slow.Stop();
        _working = null;
        _hide.Stop();
        _held.Stop();
        _next = null;

        // A result waits for the spin to have been seen. Anything without a time limit is about
        // what is happening now, such as a new press, and is shown at once.
        if (notice.Duration is not null && SpinLeft > TimeSpan.Zero)
        {
            _next = notice;
            _held.Interval = SpinLeft;
            _held.Start();
            return;
        }

        Present(notice);
    }

    // Leaves what is on screen alone for now. The time runs from the first mention of the work.
    private void Expect(Notice notice, bool fromResting)
    {
        _hide.Stop();
        _held.Stop();
        _next = null;
        _resting = false;
        _working = notice;
        _workingFromResting = fromResting;
        if (!_slow.IsEnabled) _slow.Start();
    }

    private void StillWorking()
    {
        _slow.Stop();
        if (_working is not { } notice) return;
        _working = null;
        if (!_workingFromResting)
        {
            Render(notice);
            return;
        }

        // Taken from the resting state, which may have moved on without a message to say so.
        _resting = true;
        if (Resting?.Invoke() is { Kind: NoticeKind.Working } now) Render(now);
        else Refresh();
    }

    /// <summary>Shows a state at once, for rendering a still picture.</summary>
    internal void ShowNow(Notice notice) => Present(notice);

    private TimeSpan SpinLeft => _spinning && IsVisible
        ? LeastSpin - TimeSpan.FromSeconds(_clock.Elapsed.TotalSeconds - _spinSince)
        : TimeSpan.Zero;

    private void Present(Notice notice)
    {
        _resting = false;
        // An empty "success" is how the engine says there is nothing more to show.
        if (notice is { Kind: NoticeKind.Success, Text.Length: 0 })
        {
            Dismiss();
            return;
        }

        Render(notice);
        if (notice.Duration is { } duration)
        {
            _hide.Interval = duration;
            _hide.Start();
        }
    }

    // The current message is over: show what is still going on, if anything.
    private void Dismiss()
    {
        _hide.Stop();
        _resting = Resting?.Invoke() is not null;
        if (_resting) Refresh();
        else Leave();
    }

    /// <summary>Brings the resting state up to date and follows focus between screens.</summary>
    public void Refresh()
    {
        // A message that is up stays until it times out or is replaced.
        if (_next is null && _working is null && _notReady is null && (_resting || !IsVisible || _leaving))
        {
            if (Resting?.Invoke() is { } now && now.Kind == NoticeKind.Working && !_spinning)
            {
                Expect(now, fromResting: true);
            }
            else if (Resting?.Invoke() is { } current)
            {
                now = current;
                if (!IsVisible || _leaving || _shown != now) Render(now);
                _resting = true;
            }
            else if (_resting && SpinLeft <= TimeSpan.Zero)
            {
                _resting = false;
                Leave();
            }
        }

        if (IsVisible && OverlayNative.Target().DeviceName != _screen) Reposition();
    }

    // Fades away rather than vanishing.
    private void Leave()
    {
        if (!IsVisible || _leaving) return;
        _leaving = true;
        var fade = new DoubleAnimation(0, Departure);
        fade.Completed += (_, _) =>
        {
            if (!_leaving) return; // something new arrived while fading
            _leaving = false;
            Hide();
        };
        Pill.BeginAnimation(OpacityProperty, fade);
    }

    // Grows or shrinks the capsule to fit what is in it now, fading the new contents in.
    private void Morph(bool appearing)
    {
        var (fromWidth, fromHeight) = (Pill.ActualWidth, Pill.ActualHeight);

        // The contents keep their full size throughout, so text never re-wraps while it moves.
        Row.Width = double.NaN;
        Row.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var content = Row.DesiredSize;
        Row.Width = Math.Ceiling(content.Width);
        var frame = Pill.BorderThickness.Left * 2;
        var width = Row.Width + Pill.Padding.Left + Pill.Padding.Right + frame;
        var height = Math.Ceiling(content.Height) + Pill.Padding.Top + Pill.Padding.Bottom + frame;

        // From nothing, it simply fades in at its full size, as it fades out. Only changes after
        // that grow and shrink.
        if (appearing || fromWidth <= 0)
        {
            Pill.BeginAnimation(WidthProperty, null);
            Pill.BeginAnimation(HeightProperty, null);
            Row.BeginAnimation(OpacityProperty, null);
            Pill.Width = width;
            Pill.Height = height;
            Row.Opacity = 1;
            return;
        }

        static DoubleAnimation Ease(double from, double to) =>
            new(from, to, Change) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };

        Pill.BeginAnimation(WidthProperty, Ease(fromWidth, width));
        Pill.BeginAnimation(HeightProperty, Ease(fromHeight, height));
        Row.BeginAnimation(OpacityProperty, Ease(0, 1));
    }

    /// <summary>Jumps to the finished look, for rendering a still picture.</summary>
    internal void Settle()
    {
        Pill.BeginAnimation(WidthProperty, null);
        Pill.BeginAnimation(HeightProperty, null);
        Pill.BeginAnimation(OpacityProperty, null);
        Row.BeginAnimation(OpacityProperty, null);
        Pill.Width = Pill.Height = Row.Width = double.NaN;
    }

    private void Reposition() =>
        _screen = OverlayNative.Place(this, OverlayNative.Target());

    private void Render(Notice notice)
    {
        var (voice, command) = Colours();
        var colour = notice.Kind switch
        {
            NoticeKind.Listening => voice,
            NoticeKind.Command => command,
            NoticeKind.Success => "#43C78A",
            NoticeKind.Question => "#F2B94B",
            NoticeKind.Warning => "#F2B94B",
            NoticeKind.Error => "#FF6B6B",
            // Working keeps the colour of the mode; the turning ring is what says it is busy.
            _ => notice.InCommandMode ? command : voice,
        };
        var brush = Brush(colour);
        // Something going wrong looks different in shape too, whatever colours are chosen.
        var working = notice.Kind == NoticeKind.Working;
        Mark.Data = notice.Kind == NoticeKind.Error ? Logo.Warning : working ? Logo.Middle : Logo.Shape;
        var appearing = !IsVisible || _leaving;
        var look = (notice.Kind, notice.Text, working && notice.InCommandMode, notice.HandsFree, notice.Model);
        // Becoming ready is not a change of size, so it is shown at once, without a fade.
        var changed = appearing || look != _look;
        _look = look;
        Spinner.Stroke = brush;
        Spin(working);
        // Not ready: the same pill, with its insides grey and its outline in pieces.
        var asleep = notice.NotReady;
        var inside = asleep ? Asleep : brush;
        Mark.Fill = inside;
        Pill.BorderBrush = asleep ? Brushes.Transparent : brush;
        Dashes.Stroke = brush;
        Dashes.Visibility = asleep ? Visibility.Visible : Visibility.Collapsed;
        _shown = notice;

        var quiet = notice.Text.Length == 0;
        Message.Text = notice.Text;
        Message.Visibility = quiet ? Visibility.Collapsed : Visibility.Visible;

        ModelDot.Visibility = notice.Model ? Visibility.Visible : Visibility.Collapsed;
        ModelDot.Fill = Brush(notice.ModelColour ?? Settings.DefaultModelColour(""));
        // "Asking Gemma" is set off from the turning ring.
        ModelRule.Visibility = notice.Model && working && !quiet ? Visibility.Visible : Visibility.Collapsed;

        // The lines follow the voice in both modes; the colour says which one this is.
        var listening = quiet && notice.Kind is NoticeKind.Listening or NoticeKind.Command;
        _meter = listening && !asleep;
        Bars.Visibility = listening ? Visibility.Visible : Visibility.Collapsed;
        foreach (var bar in _bars)
        {
            bar.Fill = inside;
            if (!_meter) bar.Height = Dot;
        }

        HandsFreeEnd.Visibility = notice.HandsFree ? Visibility.Visible : Visibility.Collapsed;

        // Every state is the same height; words only get a little more room at the sides. The X has
        // room of its own around it, so less is needed to its right.
        Pill.Padding = new Thickness(quiet ? 10 : 11, 4.5, notice.HandsFree ? 6 : quiet ? 10 : 13, 4.5);
        MarkBox.Width = MarkBox.Height = 15;
        Animate(_meter && IsVisible);

        if (appearing)
        {
            _leaving = false;
            // Nothing on screen yet, so go straight to wherever focus is.
            if (!IsVisible) OverlayNative.Target(immediately: true);
            Pill.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Departure));
        }

        if (changed) Morph(appearing);
        if (!IsVisible)
        {
            base.Show();
            Reposition();
        }

        // Clicks pass through the pill except while it has a button to be clicked.
        OverlayNative.Clickable(this, notice.HandsFree);
    }

    /// <summary>The colours chosen for typing and for commands.</summary>
    public Func<(string Voice, string Command)> Colours { get; set; } =
        () => (Settings.DefaultVoiceColour, Settings.DefaultCommandColour);

    /// <summary>Takes the microphone level; the lines are moved towards it frame by frame.</summary>
    public void SetLevel(float peak)
    {
        _heard = Loudness(peak);
        _heardAt = _clock.Elapsed.TotalSeconds;
    }

    /// <summary>
    /// From 0 to 1, by loudness as the ear hears it (decibels): room noise is flat, and ordinary
    /// speech close to the microphone is full.
    /// </summary>
    internal static double Loudness(float peak)
    {
        const double Quiet = -46, Loud = -18;
        return Math.Clamp((20 * Math.Log10(Math.Max(peak, 1e-6f)) - Quiet) / (Loud - Quiet), 0, 1);
    }

    private bool _spinning;

    // Turns the ring for as long as something is being worked out.
    private void Spin(bool on)
    {
        Spinner.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on == _spinning) return;
        _spinning = on;
        if (on) _spinSince = _clock.Elapsed.TotalSeconds;
        Turn.BeginAnimation(RotateTransform.AngleProperty, on
            ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever }
            : null);
    }

    private void Animate(bool on)
    {
        if (on == _animating) return;
        _animating = on;
        if (on)
        {
            _heard = 0;
            Array.Clear(_levels);
            _sinceShuffle = Shuffle;
            _lastFrame = _clock.Elapsed.TotalSeconds;
            CompositionTarget.Rendering += OnFrame;
        }
        else CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed.TotalSeconds;
        Step(Math.Min(0.1, now - _lastFrame));
        _lastFrame = now;
    }

    /// <summary>Moves the lines on by <paramref name="seconds"/>.</summary>
    internal void Step(double seconds)
    {
        if (!_meter) return;
        _sinceShuffle += seconds;
        if (_sinceShuffle >= Shuffle)
        {
            _sinceShuffle = 0;
            for (var i = 0; i < BarCount; i++) _own[i] = 0.62 + 0.55 * _random.NextDouble();
        }

        var heard = _clock.Elapsed.TotalSeconds - _heardAt > StaleAfter ? 0 : _heard;
        for (var i = 0; i < BarCount; i++)
        {
            // Tallest in the middle; each line jumps a little differently from its neighbours.
            var fromCentre = (i - (BarCount - 1) / 2.0) / ((BarCount - 1) / 2.0);
            var shape = 0.35 + 0.65 * Math.Cos(fromCentre * Math.PI / 2);
            var target = Math.Min(1, heard * shape * _own[i]);
            var time = target > _levels[i] ? Rise : Fall;
            _levels[i] += (target - _levels[i]) * (1 - Math.Exp(-seconds / time));
            _bars[i].Height = Dot + (TallestBar - Dot) * _levels[i];
        }
    }

    internal static SolidColorBrush Brush(string hex) => new((Color)ColorConverter.ConvertFromString(hex));
}
