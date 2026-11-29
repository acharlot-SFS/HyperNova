using System.Windows;
using System.Windows.Controls;
using Nova.Engine.Audio;
using Nova.Engine.Speech;

namespace Nova.App.Pages;

/// <summary>First run: get the speech model, check the microphone, try it. Every step can be redone.</summary>
public sealed class SetupPage : UserControl
{
    private readonly AppServices _services;
    private readonly StackPanel _panel = new();
    private CancellationTokenSource? _download;
    private int _step;

    public event Action? Finished;

    public SetupPage(AppServices services)
    {
        _services = services;
        Content = _panel;
        _step = ModelsReady() ? 1 : 0;
        Unloaded += (_, _) => _download?.Cancel();
        Render();
    }

    private bool ModelsReady() => Nova.Engine.NovaEngine.ModelsInstalled(_services.Settings);

    private void Render()
    {
        _panel.Children.Clear();
        _panel.Children.Add(Ui.Text(new[] { "Welcome to Nova", "Check your microphone", "Try it" }[_step], "PageTitle"));
        var count = Ui.Text($"Step {_step + 1} of 3", "Hint");
        count.Margin = new Thickness(0, 0, 0, 16);
        _panel.Children.Add(count);

        switch (_step)
        {
            case 0: Download(); break;
            case 1: Microphone(); break;
            default: Try(); break;
        }
    }

    private void Download()
    {
        var what = Ui.Section(_panel, "What Nova does");
        what.Children.Add(Ui.Text("Hold one button and talk: your words are typed into whatever app you are in. When you want to, switch to command mode and run your computer by voice."));
        var limits = Ui.Text(
            "It is not an assistant: it does not answer questions, write messages for you, or act on its own. " +
            "Your voice never leaves this computer.", "Hint");
        limits.Margin = new Thickness(0, 6, 0, 0);
        what.Children.Add(limits);

        var model = ModelPack.ChosenRecognizer(_services.Settings.SpeechModel);
        ModelPack[] packs = [ModelPack.Vad, model];
        var missing = packs.Where(p => !ModelManager.IsInstalled(p)).ToList();

        var body = Ui.Section(_panel, "Get the speech models");
        body.Children.Add(Ui.Text(
            $"One download of about {missing.Sum(p => p.Bytes) / 1_048_576.0:0} MB from the open-source sherpa-onnx project on GitHub. " +
            "Each file is checked against its published fingerprint.", "Hint"));
        foreach (var pack in missing) body.Children.Add(Ui.Text("•  " + pack.Title, "Hint"));

        var bar = new ProgressBar { Maximum = 100, Margin = new Thickness(0, 12, 0, 6), Visibility = Visibility.Collapsed };
        var status = Ui.Text("", "Hint");
        var button = Ui.Button(missing.Count == 0 ? "Continue" : "Download", () => { }, "Primary");
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.Margin = new Thickness(0, 10, 0, 0);
        button.Click += async (_, _) =>
        {
            button.IsEnabled = false;
            bar.Visibility = missing.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            _download = new CancellationTokenSource();
            var progress = new Progress<DownloadProgress>(p =>
            {
                bar.Value = p.Received * 100.0 / Math.Max(1, p.Total);
                status.Text = $"{p.Stage} {p.Title}" + (p.Stage == "Downloading" ? $"  ({p.Received / 1_048_576} of {p.Total / 1_048_576} MB)" : "…");
            });
            try
            {
                foreach (var pack in missing) await ModelManager.InstallAsync(pack, progress, _download.Token);
                status.Text = "Loading…";
                if (!await _services.Engine.LoadAsync() && !_services.Engine.Ready)
                    throw new System.IO.IOException(_services.Engine.Problem ?? "The model did not load.");
                _step = 1;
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
        body.Children.Add(bar);
        body.Children.Add(status);
    }

    private void Microphone()
    {
        var body = Ui.Section(_panel, "Say something");
        var microphones = new List<(string, string)> { ("", "Windows default") };
        microphones.AddRange(MicCapture.DeviceNames().Select(n => (n, n)));
        body.Children.Add(Ui.Row("Microphone", "", Ui.Choice(microphones, _services.Settings.Microphone, "Microphone", value =>
        {
            _services.Settings.Microphone = value;
            _services.Data.SaveSettings();
        })));

        var meter = new ProgressBar { Maximum = 100, Height = 12, Margin = new Thickness(0, 8, 0, 8) };
        var status = Ui.Text("Press “Test” and speak for five seconds.", "Hint");
        var test = Ui.Button("Test", () => { });
        test.HorizontalAlignment = HorizontalAlignment.Left;
        test.Click += async (_, _) =>
        {
            test.IsEnabled = false;
            var loudest = 0f;
            void OnLevel(float peak) => Dispatcher.BeginInvoke(() =>
            {
                loudest = Math.Max(loudest, peak);
                meter.Value = Math.Min(100, Math.Sqrt(peak) * 160);
            });

            status.Text = "Listening for five seconds…";
            _services.Engine.Level += OnLevel;
            try
            {
                var samples = await _services.Engine.RecordAsync(TimeSpan.FromSeconds(5));
                status.Text = samples.Length == 0
                    ? "Windows would not open that microphone. Check Settings → Privacy & security → Microphone."
                    : loudest > 0.03f
                        ? "Sounds good."
                        : "That was very quiet. Check the microphone is not muted, or pick another.";
            }
            finally
            {
                _services.Engine.Level -= OnLevel;
                meter.Value = 0;
                test.IsEnabled = true;
            }
        };
        body.Children.Add(meter);
        body.Children.Add(test);
        body.Children.Add(status);

        Navigation("Continue", () =>
        {
            _step = 2;
            Render();
        });
    }

    private void Try()
    {
        var settings = _services.Settings;
        var talk = AppServices.KeyName(settings.PushToTalkKey);

        var keys = Ui.Section(_panel, "One button to remember");
        keys.Children.Add(Ui.Sentence($"Hold {talk}, talk, let go. Your words appear at the cursor."));
        keys.Children.Add(Ui.Text($"Hold it and say just “{settings.CommandWord}” to give commands instead. Each one runs when you pause."));
        keys.Children.Add(Ui.Text($"Hold it and say “{settings.TypingWord}” to go back to typing."));

        var body = Ui.Section(_panel, "Practise here");
        var box = new TextBox
        {
            MinHeight = 90,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Tag = Keycap.Line($"Click here, hold {talk} and say: can we move the call to three pm", 14.5),
        };
        System.Windows.Automation.AutomationProperties.SetName(box, "Practice box");
        body.Children.Add(box);
        box.Loaded += (_, _) => box.Focus();

        Navigation("Finish", () =>
        {
            settings.OnboardingDone = true;
            _services.Data.SaveSettings();
            Finished?.Invoke();
        });
    }

    private void Navigation(string next, Action go)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Ui.Button(next, go, "Primary"));
        row.Children.Add(Ui.Button("Back", () =>
        {
            _step = Math.Max(0, _step - 1);
            Render();
        }, "Link"));
        _panel.Children.Add(row);
    }
}
