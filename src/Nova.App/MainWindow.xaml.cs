using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Shapes;
using Nova.App.Overlay;
using Nova.App.Pages;

namespace Nova.App;

public partial class MainWindow : Window
{
    private readonly AppServices _services;
    private readonly Dictionary<string, UserControl> _pages = [];
    private bool _setup;

    // The rings behind the page: how wide each is against the window, and how strong.
    private static readonly (double Size, double Strength)[] Rings = [(0.56, 0.2), (0.78, 0.13), (1.04, 0.08)];

    /// <summary>Set when the app is really exiting; otherwise closing only hides the window.</summary>
    public bool Quitting { get; set; }

    public event Action? HiddenToTray;

    public MainWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();
        foreach (var (_, strength) in Rings)
            Backdrop.Children.Add(new Ellipse { StrokeThickness = 1.5, Opacity = strength });
        Stage.SizeChanged += (_, _) => Compose();
        PageHost.SizeChanged += (_, _) => Compose();
        SourceInitialized += (_, _) =>
        {
            Theme.ApplyTitleBar(this);
            ((HwndSource)PresentationSource.FromVisual(this)).AddHook(OnWindowMessage);
        };
        services.Engine.StateChanged += OnEngineChanged;
        services.Engine.Level += OnLevel;
        services.Data.History.Changed += OnDataChanged;
        Theme.Changed += OnThemeChanged;
        Closed += (_, _) => Theme.Changed -= OnThemeChanged;

        if (!services.Settings.OnboardingDone || !Nova.Engine.NovaEngine.ModelsInstalled(services.Settings))
            ShowSetup();
        else
            Navigate("Home");
        UpdateStatus();
    }

    // Clicking a window normally gives it the keyboard. A press on the logo must not, or the
    // words would have nowhere to go. Refusing at the moment of the click is too late when another
    // program has the keyboard, so the window is marked while the pointer is over the logo.
    private nint OnWindowMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        const int WM_NCHITTEST = 0x0084, WM_MOUSEACTIVATE = 0x0021, MA_NOACTIVATE = 3;
        if (message is not (WM_NCHITTEST or WM_MOUSEACTIVATE)) return 0;

        // Windows asks where the pointer is before every move and click, so this keeps up.
        var onLogo = PageHost.Content is HomePage home && home.PointerOnLogo();
        OverlayNative.TakesKeyboard(window, !onLogo);
        if (message != WM_MOUSEACTIVATE || !onLogo) return 0;
        handled = true;
        return MA_NOACTIVATE;
    }

    public void ShowSetup() => ShowSetup(0);

    internal void ShowSetup(int step)
    {
        _setup = true;
        Navigation.Visibility = ModePanel.Visibility = Visibility.Hidden;
        foreach (var button in Navigation.Children.OfType<RadioButton>()) button.IsChecked = false;
        var setup = new SetupPage(_services) { MaxWidth = 640 };
        setup.GoTo(step);
        setup.Finished += () =>
        {
            _setup = false;
            Navigation.Visibility = ModePanel.Visibility = Visibility.Visible;
            _pages.Clear();
            Navigate("Home");
        };
        PageHost.Content = setup;
        Scroller.ScrollToTop();
    }

    public void Navigate(string name)
    {
        if (_setup) return;
        var button = Navigation.Children.OfType<RadioButton>().First(b => (string)b.Tag == name);
        if (button.IsChecked != true)
        {
            button.IsChecked = true; // raises Checked, which shows the page
            return;
        }

        Show(name);
    }

    private void OnNavigate(object sender, RoutedEventArgs e) => Show((string)((RadioButton)sender).Tag);

    private void Show(string name)
    {
        if (!_pages.TryGetValue(name, out var page))
        {
            page = name switch
            {
                "Commands" => new CommandsPage(_services),
                "Words" => new WordsPage(_services),
                "Settings" => new SettingsPage(_services, ShowSetup),
                "Guide" => new GuidePage(_services, () => Navigate("Home"), ShowCommands),
                _ => new HomePage(_services, ShowSetup, ShowGuide),
            };
            _pages[name] = page;
        }

        (page as IPage)?.Refresh();
        if (!ReferenceEquals(PageHost.Content, page))
        {
            PageHost.Content = page;
            Scroller.ScrollToTop();
        }

        // The window may have changed size since this page was last shown.
        Compose();
    }

    /// <summary>Puts something over the whole window, or takes it away again with null.</summary>
    internal void CoverWith(UIElement? cover) => Cover.Content = cover;

    public void ShowCommands() => ShowCommands(yours: false);

    internal void ShowCommands(bool yours)
    {
        Navigate("Commands");
        if (PageHost.Content is CommandsPage commands) commands.Open(yours);
    }

    // Not one of the tabs, so none of them is left looking chosen.
    internal void ShowGuide()
    {
        foreach (var button in Navigation.Children.OfType<RadioButton>()) button.IsChecked = false;
        Show("Guide");
    }

    /// <summary>Opens one of the groups on the Settings page.</summary>
    internal void ShowSettings(string group)
    {
        Navigate("Settings");
        if (PageHost.Content is SettingsPage settings) settings.Open(group);
    }

    private void OnModeClick(object sender, RoutedEventArgs e)
    {
        _services.Engine.SetCommandMode(ModeSwitch.IsChecked == true);
        UpdateStatus();
    }

    private void OnLevel(float peak) => Dispatcher.BeginInvoke(() =>
    {
        // Only a held button: the microphone test in setup has its own meter.
        if (IsVisible && _services.Engine.Talking && PageHost.Content is HomePage home) home.Hear(peak);
    });

    private void OnEngineChanged() => Dispatcher.BeginInvoke(() =>
    {
        UpdateStatus();
        if (!_services.Engine.Talking && PageHost.Content is HomePage resting) resting.Hear(0);
        if (PageHost.Content is HomePage home) home.Refresh();
    });

    private void OnDataChanged() => Dispatcher.BeginInvoke(() =>
    {
        if (IsVisible && PageHost.Content is HomePage home) home.Refresh();
    });

    // Anything drawn in code from the mode colours has to be redrawn.
    private void OnThemeChanged()
    {
        UpdateStatus();
        if (PageHost.Content is HomePage home) home.Refresh();
    }

    // Text and controls stay the size they are; a bigger window makes the panels wider and
    // longer. The rings are always behind the page.
    private void Compose()
    {
        var (width, height) = (Stage.ActualWidth, Stage.ActualHeight);
        if (width <= 0 || height <= 0) return;

        // Home takes the height there is, below its top margin.
        if (PageHost.Content is HomePage home) home.Fit(height - PageHost.Margin.Top);

        for (var i = 0; i < Rings.Length; i++)
        {
            var ring = (Ellipse)Backdrop.Children[i];
            ring.Width = ring.Height = width * Rings[i].Size;
            Canvas.SetLeft(ring, (width - ring.Width) / 2);
            Canvas.SetTop(ring, (height - ring.Height) / 2);
        }
    }

    public void UpdateStatus()
    {
        var settings = _services.Settings;
        var command = _services.Engine.CommandMode;
        ModeSwitch.IsChecked = command;
        ModeHint.Text = command
            ? $"Say “{Ui.Said(settings.TypingWord)}” to turn off"
            : $"Say “{Ui.Said(settings.CommandWord)}” to turn on";
        var colour = Theme.Mode(command ? settings.CommandColour : settings.VoiceColour);
        LogoShape.Fill = colour;
        // The lines are faint in Scribe Mode, and plainly the other colour in Nova Mode.
        for (var i = 0; i < Rings.Length; i++)
        {
            var ring = (Ellipse)Backdrop.Children[i];
            ring.Stroke = colour;
            ring.Opacity = Rings[i].Strength * (command ? 2.8 : 1);
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!Quitting)
        {
            e.Cancel = true;
            Hide();
            HiddenToTray?.Invoke();
        }

        base.OnClosing(e);
    }
}
