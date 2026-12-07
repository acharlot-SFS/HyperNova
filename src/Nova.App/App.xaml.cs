using System.Diagnostics;
using System.Windows;
using Microsoft.Win32;
using Nova.App.Overlay;
using Nova.App.Setup;
using Nova.Core.Data;
using Nova.Engine;
using Nova.Engine.Input;
using Nova.Engine.Reasoning;
using Nova.Engine.Speech;
using Nova.Engine.Windows;

namespace Nova.App;

public partial class App : Application
{
    // NOVA_INSTANCE lets a test copy run beside the real one, which would otherwise take its place.
    private static readonly string Instance = Environment.GetEnvironmentVariable("NOVA_INSTANCE") ?? "";
    private static readonly string InstanceName = @"Local\HyperNova.Instance" + Instance;
    private static readonly string ShowSignalName = @"Local\HyperNova.Show" + Instance;

    private Mutex? _instance;
    private EventWaitHandle? _showSignal;
    private RegisteredWaitHandle? _showWait;
    private AppServices? _services;
    private KeyboardHook? _hook;
    private TrayIcon? _tray;
    private PillWindow? _pill;
    private MainWindow? _window;
    private bool _toldAboutTray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("Unexpected error", args.Exception);
            args.Handled = true;
        };

        if (e.Args is ["--screenshots", var folder])
        {
            Screenshots.Render(folder);
            Shutdown();
            return;
        }

        // For checking a built copy: loads the language model and writes down whether it could.
        if (e.Args is ["--check", var report])
        {
            using var model = new LocalReasoner(() =>
                ModelPack.Reasoners.FirstOrDefault(ModelManager.IsInstalled) ?? ModelPack.Reasoner);
            model.PrepareAsync().Wait();
            File.WriteAllText(report, model.Loaded
                ? $"{model.Name} loaded on the {(model.OnGraphics ? "graphics card" : "processor")}"
                : "not loaded: " + (model.Problem ?? "no language model is downloaded"));
            Shutdown(model.Loaded ? 0 : 1);
            return;
        }

        // First of all, before Windows or anything else in this program can load its own onnxruntime.dll:
        // take Nova's. If it cannot be had at once, the speech engine tries again when it needs it.
        try
        {
            SpeechLibraries.Ensure(TimeSpan.FromSeconds(2));
        }
        catch (Exception problem) when (problem is IOException or InvalidOperationException)
        {
            Log.Info($"The speech library was not ready at once ({problem.GetType().Name}); it will be tried again when needed");
        }

        // Installing and uninstalling come before the one-Nova rule: an older copy may be running.
        if (RunSetup(e.Args)) return;

        // Setup starts a new install once, out of sight, so that its first start is not the one anyone sees.
        if (e.Args.Contains("--warmup"))
        {
            WarmUp();
            return;
        }

        // A restart is started by the copy it replaces, which is still closing.
        if (Array.IndexOf(e.Args, "--after") is >= 0 and var at && at + 1 < e.Args.Length &&
            int.TryParse(e.Args[at + 1], out var closing))
        {
            try
            {
                using var old = Process.GetProcessById(closing);
                old.WaitForExit(TimeSpan.FromSeconds(20));
            }
            catch (ArgumentException)
            {
                // Already gone.
            }
        }

        // One Nova at a time; a second launch just shows the first.
        _instance = new Mutex(true, InstanceName, out var first);
        if (!first)
        {
            if (EventWaitHandle.TryOpenExisting(ShowSignalName, out var signal)) signal.Set();
            Shutdown();
            return;
        }

        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignalName);
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showSignal,
            (_, _) => Dispatcher.BeginInvoke(ShowMain), null, Timeout.Infinite, executeOnlyOnce: false);

        var protector = new DpapiProtector();
        var data = new DataStore(AppPaths.Data, protector);
        Theme.Apply(data.Settings.Appearance);
        CudaBackend.Enabled &= data.Settings.UseCuda; // before the first model is loaded

        var catalog = new AppCatalog();
        // Listing installed apps takes a moment, so do it before the first "open" needs it.
        _ = Task.Run(catalog.All);
        var reasoner = new LocalReasoner(() =>
        {
            var chosen = ModelPack.ReasonerById(data.Settings.LanguageModel);
            return ModelManager.IsInstalled(chosen) ? chosen
                : ModelPack.Reasoners.FirstOrDefault(ModelManager.IsInstalled) ?? ModelPack.Reasoner;
        }, useGraphics: () => data.Settings.UseGraphicsCard, device: () => data.Settings.GraphicsDevice);
        var delegates = new DelegateModels(reasoner, () => data.Settings.EverydayLanguage,
            () => data.Settings.UseGraphicsCard, () => data.Settings.GraphicsDevice);
        var executor = new ActionExecutor(catalog, () => data.Settings.ConfirmDestructive,
            () => delegates.Chooser ?? (data.Settings.EverydayLanguage && reasoner.Available ? reasoner : null));
        var engine = new NovaEngine(data, executor, interpreter: reasoner, delegates: delegates);
        _services = new AppServices(data, engine, reasoner, delegates);

        _pill = new PillWindow
        {
            Resting = () => data.Settings.ShowOverlay ? engine.Resting : null,
            Colours = () => (data.Settings.VoiceColour, data.Settings.CommandColour),
        };
        _pill.CloseClicked += () =>
        {
            engine.ClickedNova(); // that click is no reason to forget what "it" is
            _ = Task.Run(engine.StopHandsFree);
        };
        _tray = new TrayIcon(ShowMain, () => engine.SetCommandMode(!engine.CommandMode), Quit);
        void ShowModeInTray() =>
            _tray?.Update(engine.CommandMode, data.Settings.VoiceColour, data.Settings.CommandColour);
        ShowModeInTray();

        engine.Notified += notice => Dispatcher.BeginInvoke(() =>
        {
            if (data.Settings.ShowOverlay) _pill.Show(notice);
        });
        engine.Level += peak => Dispatcher.BeginInvoke(() => _pill.SetLevel(peak));
        engine.StateChanged += () =>
        {
            // At once, not queued: commands may be about to press keys while the button is still down.
            if (engine is { CommandMode: true, Talking: true }) _hook?.Detach();
            Dispatcher.BeginInvoke(() =>
            {
                ShowModeInTray();
                _pill.Refresh();
            });
        };
        engine.HelpRequested += () => Dispatcher.BeginInvoke(() =>
        {
            ShowMain();
            _window!.ShowCommands();
        });
        data.SettingsChanged += () => Dispatcher.BeginInvoke(() =>
        {
            ShowModeInTray();
            _window?.UpdateStatus();
        });

        _hook = new KeyboardHook(() => data.Settings.PushToTalkKey, () => engine.CommandMode);
        _hook.Pressed += engine.HandleHotkey;
        _hook.UserInput += executor.UserTyped;
        _hook.UserInput += engine.UserActed;
        _services.Hook = _hook;

        SystemEvents.UserPreferenceChanged += OnWindowsPreferenceChanged;

        // Keep "Start with Windows" pointing at the copy actually being used.
        // A copy kept apart for trying things never takes the entry over.
        if (data.Settings.LaunchAtStartup && !AppPaths.KeptApart) StartupRegistration.Apply(true);

        var background = e.Args.Contains("--background");
        if (!background || !data.Settings.OnboardingDone || !NovaEngine.ModelsInstalled(data.Settings)) ShowMain();

        _ = LoadAsync();
    }

    // The start of Nova without anything shown: the same data, the same speech model load, then done.
    // Exits with 0, whether or not there was a model to load; a start that closes on its own does not.
    private void WarmUp()
    {
        var data = new DataStore(AppPaths.Data, new DpapiProtector());
        if (!NovaEngine.ModelsInstalled(data.Settings))
        {
            Shutdown(0);
            return;
        }

        var catalog = new AppCatalog();
        _ = Task.Run(catalog.All); // as a real start does, at the same moment
        var engine = new NovaEngine(data, new ActionExecutor(catalog, () => true));
        _ = Task.Run(async () =>
        {
            await engine.LoadAsync();
            engine.Dispose();
            Dispatcher.Invoke(() => Shutdown(0));
        });
    }

    // True when this launch was about installing or uninstalling, which has now been done with.
    private bool RunSetup(string[] args)
    {
        var uninstall = args.Contains("--uninstall");
        var install = !uninstall && (args.Contains("--install") ||
                                     Installer.IsSetup && !Installer.IsInstalledCopy(InstallPlace.Current()));
        if (!uninstall && !install) return false;

        var place = InstallPlace.Current();
        var result = 0;
        if (args.Contains("--quiet"))
        {
            try
            {
                if (uninstall) Installer.Uninstall(place, args.Contains("--remove-data"));
                else Installer.Install(place);
            }
            catch (Exception problem)
            {
                Log.Error("Setup", problem);
                result = 1;
            }
        }
        else
        {
            Theme.Apply(AppTheme.System);
            (uninstall ? SetupWindow.ForUninstall(place) : SetupWindow.ForInstall(place)).ShowDialog();
        }

        Shutdown(result);
        return true;
    }

    private async Task LoadAsync()
    {
        var services = _services!;
        if (!NovaEngine.ModelsInstalled(services.Settings)) return;
        var loaded = await services.Engine.LoadAsync();
        if (loaded && _hook is { Installed: false })
            _tray?.Tip("Nova", "The keyboard shortcut could not be set up. Restart Nova.");
    }

    private void ShowMain()
    {
        if (_services is null) return;
        if (_window is null)
        {
            _window = new MainWindow(_services);
            _window.HiddenToTray += () =>
            {
                if (_toldAboutTray) return;
                _toldAboutTray = true;
                _tray?.Tip("Nova is still running", "Your button keeps working. Quit from this icon.");
            };
        }

        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void OnWindowsPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General && _services?.Settings.Appearance == AppTheme.System)
            Dispatcher.BeginInvoke(() => Theme.Apply(AppTheme.System));
    }

    private void Quit()
    {
        if (_window is not null) _window.Quitting = true;
        Shutdown();
    }

    /// <summary>Closes Nova and opens it again, for a change that only takes hold as it starts.</summary>
    public void Restart()
    {
        if (Environment.ProcessPath is not { } program) return;
        var start = new ProcessStartInfo(program) { UseShellExecute = false };
        start.ArgumentList.Add("--after");
        start.ArgumentList.Add(Environment.ProcessId.ToString());
        using var _ = Process.Start(start);
        Quit();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        if (_window is not null) _window.Quitting = true;
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= OnWindowsPreferenceChanged;
        _hook?.Dispose();
        _services?.Engine.Dispose();
        _tray?.Dispose();
        _showWait?.Unregister(null);
        _showSignal?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
