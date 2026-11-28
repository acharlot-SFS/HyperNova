using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Nova.App.Pages;

namespace Nova.App;

public partial class MainWindow : Window
{
    private readonly AppServices _services;
    private readonly Dictionary<string, UserControl> _pages = [];
    private bool _setup;

    /// <summary>Set when the app is really exiting; otherwise closing only hides the window.</summary>
    public bool Quitting { get; set; }

    public event Action? HiddenToTray;

    public MainWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();
        SourceInitialized += (_, _) => Theme.ApplyTitleBar(this);
        services.Engine.StateChanged += OnEngineChanged;
        services.Data.History.Changed += OnDataChanged;
        Theme.Changed += OnThemeChanged;
        Closed += (_, _) => Theme.Changed -= OnThemeChanged;

        if (!services.Settings.OnboardingDone || !Nova.Engine.NovaEngine.ModelsInstalled(services.Settings))
            ShowSetup();
        else
            Navigate("Home");
        UpdateStatus();
    }

    public void ShowSetup()
    {
        _setup = true;
        Navigation.Visibility = ModePanel.Visibility = Visibility.Hidden;
        foreach (var button in Navigation.Children.OfType<RadioButton>()) button.IsChecked = false;
        var setup = new SetupPage(_services) { MaxWidth = 640 };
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
                "Phrases" => new PhrasesPage(_services),
                "Words" => new WordsPage(_services),
                "Settings" => new SettingsPage(_services, ShowSetup),
                _ => new HomePage(_services, ShowSetup),
            };
            _pages[name] = page;
        }

        (page as IPage)?.Refresh();
        if (!ReferenceEquals(PageHost.Content, page))
        {
            PageHost.Content = page;
            Scroller.ScrollToTop();
        }
    }

    public void ShowCommands()
    {
        Navigate("Home");
        if (PageHost.Content is HomePage home) home.ShowAllCommands();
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

    private void OnEngineChanged() => Dispatcher.BeginInvoke(() =>
    {
        UpdateStatus();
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

    public void UpdateStatus()
    {
        var settings = _services.Settings;
        var command = _services.Engine.CommandMode;
        ModeSwitch.IsChecked = command;
        ModeHint.Text = command
            ? $"Say “{settings.TypingWord}” to turn off"
            : $"Say “{settings.CommandWord}” to turn on";
        LogoShape.Fill = Theme.Mode(command ? settings.CommandColour : settings.VoiceColour);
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
