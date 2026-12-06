using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Nova.App.Overlay;
using Nova.Core.Commands;
using Nova.Core.Data;
using Nova.Core.Text;
using Nova.Engine;
using Nova.Engine.Windows;

namespace Nova.App;

/// <summary>
/// Developer aid: renders every page to PNG files with made-up data, without showing a window,
/// using a throwaway data folder. Run with <c>Nova.exe --screenshots &lt;folder&gt;</c>.
/// </summary>
internal static class Screenshots
{
    public static void Render(string folder)
    {
        Directory.CreateDirectory(folder);
        var home = Path.Combine(Path.GetTempPath(), "nova-shots-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("NOVA_MODELS", AppPaths.Models);
        Environment.SetEnvironmentVariable("NOVA_HOME", home);
        Pages.PlanetFigures.MicrophoneForPictures = "Laptop Microphone Array";
        Nova.Engine.Reasoning.GraphicsCards.Pretend(
        [
            new("Vulkan0", "NVIDIA GeForce RTX 4070", Integrated: false, Bytes: 12L << 30),
            new("Vulkan1", "AMD Radeon(TM) Graphics", Integrated: true, Bytes: 16L << 30),
        ]);
        try
        {
            var data = new DataStore(AppPaths.Data, new DpapiProtector());
            data.Settings.OnboardingDone = true;
            Sample(data);

            var reasoner = new Nova.Engine.Reasoning.LocalReasoner();
            using var engine = new NovaEngine(data, new ActionExecutor(new AppCatalog(), () => true), interpreter: reasoner);
            // Loading on a worker thread: waiting for it here would otherwise deadlock the UI thread.
            if (NovaEngine.ModelsInstalled(data.Settings)) Task.Run(engine.LoadAsync).GetAwaiter().GetResult();
            data.Settings.ModelKeywords["reasoner-gemma4-e4b"] = "gemma";
            var services = new AppServices(data, engine, reasoner);

            foreach (var theme in new[] { AppTheme.Light, AppTheme.Dark })
            {
                data.Settings.Appearance = theme;
                Theme.Apply(theme);
                var window = new MainWindow(services) { Quitting = true };
                // The size of the window's contents when it opens.
                const double width = 1124, height = 741;
                foreach (var page in new[] { "Home", "Commands", "Words" })
                {
                    window.Navigate(page);
                    Save(window, width, height, Path.Combine(folder, $"{theme}-{page}.png".ToLowerInvariant()));
                }

                window.ShowCommands(yours: true);
                Save(window, width, height, Path.Combine(folder, $"{theme}-commands-yours.png".ToLowerInvariant()));
                window.ShowCommands(yours: false);

                foreach (var group in new[] { "Talking", "Models", "Look", "General" })
                {
                    window.ShowSettings(group);
                    Save(window, width, height, Path.Combine(folder, $"{theme}-settings-{group}.png".ToLowerInvariant()));
                }

                foreach (var page in new[] { "Home", "Settings" })
                {
                    window.Navigate(page);
                    // Twice: the first pass learns the size, the second draws what that leads to.
                    for (var pass = 0; pass < 2; pass++)
                        Save(window, 1904, 975, Path.Combine(folder, $"{theme}-large-{page}.png".ToLowerInvariant()));
                }

                // A middling window (a maximised laptop screen) and the smallest allowed.
                window.Navigate("Home");
                foreach (var (name, w, h) in new[] { ("medium", 1536.0, 881.0), ("small", 964.0, 581.0) })
                    for (var pass = 0; pass < 2; pass++)
                        Save(window, w, h, Path.Combine(folder, $"{theme}-{name}-home.png".ToLowerInvariant()));

                window.Navigate("Home");
                engine.SetCommandMode(true);
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                for (var pass = 0; pass < 2; pass++)
                    Save(window, 1536, 881, Path.Combine(folder, $"{theme}-command.png".ToLowerInvariant()));
                engine.SetCommandMode(false);

                // Tall enough to show every row.
                window.ShowGuide();
                for (var pass = 0; pass < 2; pass++)
                    Save(window, 1124, 1010, Path.Combine(folder, $"{theme}-guide.png".ToLowerInvariant()));

                foreach (var step in new[] { 0, 1, 2, 3 })
                {
                    window.ShowSetup(step);
                    Save(window, 1124, 741, Path.Combine(folder, $"{theme}-setup{(step == 0 ? "" : "-" + (step + 1))}.png".ToLowerInvariant()));
                }

                // Practising Nova Mode: the first task ticks when it is switched on, the last when it is switched off.
                window.ShowSetup(3);
                foreach (var (on, name) in new[] { (true, "on"), (false, "off") })
                {
                    engine.SetCommandMode(on);
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    Save(window, 1124, 741, Path.Combine(folder, $"{theme}-setup-4-{name}.png".ToLowerInvariant()));
                }

                window.ShowSetup(0);
                window.Close();
            }

            foreach (var theme in new[] { AppTheme.Light, AppTheme.Dark })
            {
                Theme.Apply(theme);
                var choices = Pages.ColourPicker.Choices("Sample", "#9D8AFF", "#9D8AFF", _ => { });
                Save((FrameworkElement)choices, 214, 220, Path.Combine(folder, $"{theme}-colours.png".ToLowerInvariant()));
            }

            foreach (var theme in new[] { AppTheme.Light, AppTheme.Dark })
            {
                Theme.Apply(theme);
                // Nothing installed there, so these are pictures of a fresh install.
                Environment.SetEnvironmentVariable("NOVA_SETUP_SANDBOX", Path.Combine(home, "setup-sandbox"));
                var place = Setup.InstallPlace.Current();
                foreach (var (name, stage, dialog) in new[]
                         {
                             ("install", "ready", Setup.SetupWindow.ForInstall(place)),
                             ("install-working", "working", Setup.SetupWindow.ForInstall(place)),
                             ("install-done", "done", Setup.SetupWindow.ForInstall(place)),
                             ("install-failed", "failed", Setup.SetupWindow.ForInstall(place)),
                             ("uninstall", "ready", Setup.SetupWindow.ForUninstall(place)),
                             ("uninstall-working", "working", Setup.SetupWindow.ForUninstall(place)),
                             ("uninstall-done", "done", Setup.SetupWindow.ForUninstall(place)),
                             ("uninstall-failed", "failed", Setup.SetupWindow.ForUninstall(place)),
                         })
                {
                    dialog.Preview(stage);
                    Save(dialog, 520, ((FrameworkElement)dialog.Content).Height, Path.Combine(folder, $"{theme}-setup-{name}.png".ToLowerInvariant()));
                    dialog.Close();
                }
            }

            var pill = new PillWindow();
            var index = 0;
            foreach (var notice in new[]
                     {
                         new Notice(NoticeKind.Listening, ""),
                         new Notice(NoticeKind.Command, ""),
                         new Notice(NoticeKind.Working, ""),
                         new Notice(NoticeKind.Working, "") { InCommandMode = true },
                         new Notice(NoticeKind.Question, "Press “Send” in Outlook? Say “yes” or “no”."),
                         new Notice(NoticeKind.Success, "Typed"),
                         new Notice(NoticeKind.Error, "Can't open the microphone"),
                         new Notice(NoticeKind.Command, "") { Model = true, ModelColour = "#9D8AFF" },
                         new Notice(NoticeKind.Working, "Asking Quinn") { InCommandMode = true, Model = true, ModelColour = "#43C78A" },
                     })
            {
                pill.ShowNow(notice);
                pill.SetLevel(0.08f);
                pill.Step(1);
                pill.Settle();
                var content = (FrameworkElement)pill.Content;
                // The window is a fixed size with the capsule at the bottom of it.
                content.UpdateLayout();
                Save(content, pill.Width, pill.Height, Path.Combine(folder, $"pill-{++index}.png"));
                pill.Hide();
            }

            pill.Close();
        }
        finally
        {
            if (Directory.Exists(home)) Directory.Delete(home, recursive: true);
        }
    }

    private static void Sample(DataStore data)
    {
        // A fixed time today, so that "words today" is the same whenever the pictures are made.
        var now = new DateTimeOffset(DateTime.Today.AddHours(15));
        data.History.Add(new HistoryEntry { At = now.AddMinutes(-42), Text = "Hey Sam, the demo is Friday at 5 PM.", App = "Slack", Words = 8 });
        string[] earlier =
        [
            "Can we move the call to 3 PM?",
            "The build is green, so I am merging it now.",
            "Thanks for the notes. I will reply properly tomorrow.",
            "Book the flight for Tuesday morning.",
        ];
        for (var i = 0; i < 40; i++)
            data.History.Add(new HistoryEntry { At = now.AddMinutes(-43 - i), Text = earlier[i % earlier.Length], App = "Slack", Words = 30 });
        data.History.Add(new HistoryEntry { At = now.AddMinutes(-8), Text = "Three things I need:\n1. The logo files\n2. The brand colors\n3. The homepage copy", App = "Outlook", Words = 14 });
        data.History.Add(new HistoryEntry { At = now.AddMinutes(-2), Text = "Here is the plan: finish the design first, then start coding, and review it together on Friday afternoon.", App = "Terminal", Words = 20 });

        data.Personal.Dictionary.Add(new DictionaryEntry { Word = "Kubernetes", SoundsLike = ["cooper netties", "cuber nettys"] });
        data.Personal.Dictionary.Add(new DictionaryEntry { Word = "Priya", SoundsLike = ["pria"] });
        data.Personal.NovaDictionary.Add(new DictionaryEntry { Word = "Slack", SoundsLike = ["slak"] });
        data.Personal.Snippets.Add(new Snippet { Trigger = "my sign off", Text = "Thanks,\nJordan" });
        data.Personal.Commands.Add(new CustomCommand { Phrase = "start my day", Kind = CustomKind.Open, Value = "https://mail.google.com" });
        data.Personal.Commands.Add(new CustomCommand { Phrase = "fresh tab", Kind = CustomKind.Command, Value = "new tab and then reload" });
        data.Personal.Commands.Add(new CustomCommand
        {
            Phrase = "morning setup", Kind = CustomKind.Open, Value = "slack",
            Then = [new CustomStep { Kind = CustomKind.Open, Value = "https://mail.google.com" }],
        });
    }

    private static void Save(Window window, double width, double height, string path)
    {
        var root = (FrameworkElement)window.Content;
        // A window that is never shown does not paint its own background.
        var host = (System.Windows.Controls.Panel)root;
        host.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "Bg");
        System.Windows.Documents.TextElement.SetForeground(host, window.Foreground);
        System.Windows.Documents.TextElement.SetFontFamily(host, window.FontFamily);
        Save(root, width, height, path);
    }

    private static void Save(FrameworkElement element, double width, double height, string path)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
        // Let deferred layout and data templates run before painting.
        element.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

        var bitmap = new RenderTargetBitmap((int)(width * 1.5), (int)(height * 1.5), 144, 144, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
