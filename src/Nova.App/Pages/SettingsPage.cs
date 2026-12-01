using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Nova.Core.Data;
using Nova.Core.Input;
using Nova.Core.Text;
using Nova.Engine.Audio;
using Nova.Engine.Speech;

namespace Nova.App.Pages;

public sealed class SettingsPage : UserControl, IPage
{
    private readonly AppServices _services;
    private readonly Action _runSetup;
    private readonly StackPanel _left = new();
    private readonly StackPanel _right = new();
    private readonly StackPanel _groups = new();
    private string _group = "Talking";

    public SettingsPage(AppServices services, Action runSetup)
    {
        _services = services;
        _runSetup = runSetup;

        var title = Ui.Text("Settings", "PageTitle");
        title.Margin = new Thickness(14, 0, 0, 16);
        var side = new StackPanel { Children = { title, _groups } };
        foreach (var name in new[] { "Talking", "Models", "Look", "General" })
        {
            var button = new RadioButton { Content = name, GroupName = "settings", IsChecked = name == _group };
            button.SetResourceReference(StyleProperty, "Side");
            button.Checked += (_, _) => Open(name);
            _groups.Children.Add(button);
        }

        Content = Ui.Columns((side, 168), (_left, 0), (_right, 0));
    }

    private Settings S => _services.Settings;

    private void Save() => _services.Data.SaveSettings();

    // Rows with a download under way, kept so the progress stays put whatever else is looked at.
    private readonly Dictionary<string, FrameworkElement> _downloads = [];

    public void Open(string group)
    {
        _group = group;
        foreach (var button in _groups.Children.OfType<RadioButton>())
            button.IsChecked = (string)button.Content == group;
        Refresh();
    }

    public void Refresh()
    {
        _left.Children.Clear();
        _right.Children.Clear();
        switch (_group)
        {
            case "Models":
                SpeechModels();
                LanguageModels();
                break;
            case "Look":
                Marker();
                Window_();
                break;
            case "General":
                Commands();
                Data();
                break;
            default:
                Button();
                Typing();
                break;
        }
    }

    private bool _binding; // waiting for the new button
    private string _keyNote = "";
    private string _phraseNote = "";
    private string _removeNote = "";

    private void Button()
    {
        var body = Ui.Section(_left, "Your button and words");

        // The button as it is, and the way to change it.
        var words = Ui.Text("Hold to talk:");
        words.VerticalAlignment = VerticalAlignment.Center;
        words.Margin = new Thickness(0, 0, 8, 0);
        var current = Keycap.Of(AppServices.KeyName(S.PushToTalkKey));
        var now = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Children = { words, current } };
        body.Children.Add(Ui.Line(now, Ui.Button("Change", Capture, "Primary")));
        if (_keyNote.Length > 0) body.Children.Add(Ui.Text(_keyNote, "Hint"));

        Word(body, "Say for Nova Mode", "On its own, holding the button", "Command word",
            () => S.CommandWord, () => S.TypingWord, value => S.CommandWord = value);
        Word(body, "Say for Scribe Mode", "Say it on its own", "Typing word",
            () => S.TypingWord, () => S.CommandWord, value => S.TypingWord = value);
        if (_phraseNote.Length > 0) body.Children.Add(Ui.Text(_phraseNote, "Hint"));
    }

    private void Word(Panel body, string title, string hint, string name, Func<string> current, Func<string> other,
        Action<string> set)
    {
        var box = new TextBox { Text = current(), Width = 190, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        box.LostFocus += (_, _) =>
        {
            var value = box.Text.Trim();
            if (value == current()) return;
            if (Settings.WordProblem(value, other()) is { } problem) _phraseNote = problem;
            else
            {
                set(value);
                _phraseNote = "";
                Save();
            }

            Refresh();
        };
        body.Children.Add(Ui.Row(title, hint, box));
    }

    private void Marker()
    {
        var body = Ui.Section(_left, "Mode colours");
        Colour(body, "Scribe Mode", ["#35C9D6", "#4C8DFF", "#43C78A", "#9D8AFF"], S.VoiceColour, c => S.VoiceColour = c);
        Colour(body, "Nova Mode", ["#FF6B61", "#FF5C7A", "#F0434F", "#FF8A3D"], S.CommandColour, c => S.CommandColour = c);
        body.Children.Add(Ui.Text("The first swatch is the default. Or type any colour as #RRGGBB.", "Hint"));
    }

    private void Colour(Panel body, string title, string[] offered, string current, Action<string> set)
    {
        void Choose(string colour)
        {
            set(colour);
            Save();
            Refresh();
        }

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        foreach (var colour in offered)
        {
            var dot = new System.Windows.Shapes.Ellipse
            {
                Width = 22,
                Height = 22,
                Fill = Overlay.PillWindow.Brush(colour),
                StrokeThickness = 3,
            };
            if (colour == current) dot.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Text");
            var swatch = Ui.Button("", () => Choose(colour), "Link");
            swatch.Content = dot;
            swatch.Padding = new Thickness(5);
            System.Windows.Automation.AutomationProperties.SetName(swatch, $"{title} {colour}");
            row.Children.Add(swatch);
        }

        var box = new TextBox { Text = current, Width = 100, Margin = new Thickness(12, 0, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(box, title + " colour code");
        box.LostFocus += (_, _) =>
        {
            var value = box.Text.Trim();
            if (!value.StartsWith('#')) value = "#" + value;
            if (Settings.IsColour(value) && !value.Equals(current, StringComparison.OrdinalIgnoreCase)) Choose(value.ToUpperInvariant());
            else box.Text = current;
        };
        row.Children.Add(box);
        body.Children.Add(Ui.Line(new StackPanel { Children = { Ui.Text(title), row } }));
    }

    private void Assign(HotkeyKind key)
    {
        S.PushToTalkKey = key;
        _keyNote = "";
        Save();
        Refresh();
    }

    private void Capture()
    {
        if (_binding) return;
        if (_services.Hook is not { Installed: true } hook)
        {
            _keyNote = "Keys cannot be read: the keyboard shortcut is not set up. Restart Nova.";
            Refresh();
            return;
        }

        var window = Window.GetWindow(this) as MainWindow;
        // Switching away must not leave the next key pressed anywhere to be taken.
        void Left(object? sender, EventArgs e) => hook.CancelCapture();

        hook.CancelCapture();
        if (window is not null) window.Deactivated += Left;
        _binding = true;
        _keyNote = "";
        var cover = new CaptureCover(hook.CancelCapture);
        window?.CoverWith(cover);

        // Leaves the cover up long enough to be read, or for the click that cancelled to land on it.
        void Close(double seconds)
        {
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                window?.CoverWith(null);
                _binding = false;
                Refresh();
            };
            timer.Start();
        }

        var done = false;
        hook.CaptureNextKeys(
            keys => Dispatcher.BeginInvoke(() =>
            {
                if (window is not null) window.Deactivated -= Left;
                done = true;

                if (keys.Length > Hotkey.MostKeys)
                {
                    _keyNote = $"Use at most {Hotkey.MostKeys} keys together.";
                    cover.Finished("Too many keys", null, _keyNote);
                    Close(1.8);
                }
                else if (Hotkey.Combine(keys) is { } key && Hotkey.CanBind(key))
                {
                    Assign(key);
                    if (AppServices.UsedForTyping(key))
                        _keyNote = $"{AppServices.KeyName(key)} is normally used for typing. Check it is not one you need.";
                    cover.Finished("Button set", AppServices.KeyName(key), "Hold it to talk.");
                    Close(1.2);
                }
                else Close(0.2); // cancelled
            }),
            keys => Dispatcher.BeginInvoke(() =>
            {
                if (!done && Hotkey.Combine(keys) is { } held) cover.Holding(AppServices.KeyName(held));
            }));
    }

    private void Typing()
    {
        var body = Ui.Section(_right, "Listening and typing");
        var microphones = new List<(string, string)> { ("", "Windows default") };
        microphones.AddRange(MicCapture.DeviceNames().Select(n => (n, n)));
        if (S.Microphone.Length > 0 && microphones.All(m => m.Item1 != S.Microphone))
            microphones.Add((S.Microphone, S.Microphone + " (not connected)"));
        var mic = Ui.Choice(microphones, S.Microphone, "Microphone", value =>
        {
            S.Microphone = value;
            Save();
        });
        mic.MaxWidth = 230;
        body.Children.Add(Ui.Row("Microphone", "", mic));
        body.Children.Add(Ui.Row("Tidy up my words", "Removes “um”, follows changes of mind",
            Ui.Choice([(CleanupLevel.Full, "Full"), (CleanupLevel.Basic, "Lightly"), (CleanupLevel.Off, "Not at all")],
                S.Cleanup, "Cleanup level", v =>
                {
                    S.Cleanup = v;
                    Save();
                })));
        body.Children.Add(Ui.Row("Longer pauses", "Wait longer before acting on a command",
            Ui.Switch(S.ThinkingPauses, "Thinking pauses", v =>
            {
                S.ThinkingPauses = v;
                Save();
            })));
    }

    private void SpeechModels()
    {
        var body = Ui.Section(_left, "Speech model");
        var current = ModelPack.ChosenRecognizer(S.SpeechModel);
        foreach (var pack in ModelPack.Recognizers)
        {
            body.Children.Add(ModelRow(pack, SpeechName(pack), About(pack), pack == current, () =>
            {
                S.SpeechModel = pack.Id;
                Save();
                Refresh();
            }));
        }
    }

    // The model's own name, with what it is for in brackets.
    private static string SpeechName(ModelPack pack) =>
        pack == ModelPack.Canary ? "Canary 180M Flash (English only, medium)"
        : pack == ModelPack.ParakeetSmall ? "Parakeet 110M (English only, light)"
        : pack == ModelPack.ParakeetMultilingual ? "Parakeet 0.6B v3 (25 European languages)"
        : "Parakeet 0.6B v2 (English only, standard)";

    // In everyday words: the sizes are added up in the card on memory use.
    private static string About(ModelPack pack) =>
        pack == ModelPack.Canary
            ? "A middle ground. May invent words in noise."
        : pack == ModelPack.ParakeetSmall
            ? "Quickest and lightest, with more mistakes."
        : pack == ModelPack.ParakeetMultilingual
            ? "English and other languages."
            : "The most accurate. Works your computer harder.";

    private void LanguageModels()
    {
        var body = Ui.Section(_right, "Everyday language");
        var installed = ModelPack.Reasoners.Where(ModelManager.IsInstalled).ToList();
        var toggle = Ui.Switch(S.EverydayLanguage && installed.Count > 0, "Understand everyday phrasing", v =>
        {
            S.EverydayLanguage = v;
            Save();
            Refresh();
        });
        toggle.IsEnabled = installed.Count > 0;
        body.Children.Add(Ui.Row("Say commands your own way",
            installed.Count > 0
                ? "Say “it’s too loud”, or “on the screen” and what to click. Risky guesses ask first."
                : "Download a model below first.",
            toggle));
        if (installed.Count > 0)
            body.Children.Add(Ui.Row("Use the graphics card", "Faster answers. Turn off if they misbehave.",
                Ui.Switch(S.UseGraphicsCard, "Use the graphics card", v =>
                {
                    S.UseGraphicsCard = v;
                    Save();
                })));

        // With the switch off no model is in use; choosing one turns it on.
        var current = S.EverydayLanguage
            ? installed.FirstOrDefault(p => p.Id == S.LanguageModel) ?? installed.FirstOrDefault()
            : null;
        foreach (var pack in ModelPack.Reasoners)
        {
            var row = ModelRow(pack, LanguageName(pack), Cost(pack), pack == current, () =>
            {
                S.LanguageModel = pack.Id;
                S.EverydayLanguage = true;
                Save();
                Refresh();
            });
            if (ModelManager.IsInstalled(pack)) AddKeyword((Border)row, pack);
            body.Children.Add(row);
        }

        if (_keywordNote.Length > 0) body.Children.Add(Ui.Text(_keywordNote, "Hint"));

        if (_services.Reasoner.Problem is { } problem)
        {
            var warning = Ui.Text(problem + ". Exact commands still work.", "Hint");
            warning.SetResourceReference(TextBlock.ForegroundProperty, "Bad");
            body.Children.Add(warning);
        }

        if (_removeNote.Length > 0) body.Children.Add(Ui.Text(_removeNote, "Hint"));

        var speech = ModelPack.ChosenRecognizer(S.SpeechModel);
        _left.Children.Add(MemoryUse.Card(speech, SpeechName(speech), current,
            current is null ? null : LanguageName(current)));
    }

    // Under a model that is here: the word that hands it one request.
    private void AddKeyword(Border row, ModelPack pack)
    {
        var current = S.ModelKeywords.GetValueOrDefault(pack.Id, "");
        var box = new TextBox { Text = current, Width = 130, Margin = new Thickness(8, 0, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(box, "Keyword for " + pack.Title);
        box.ToolTip = "In Nova Mode, say this word and then your request to give it to this model.";
        box.LostFocus += (_, _) =>
        {
            var value = box.Text.Trim().ToLowerInvariant();
            if (value == current) return;
            _keywordNote = value.Length > 0 && S.KeywordProblem(value, pack.Id) is { } problem ? problem : "";
            if (_keywordNote.Length == 0)
            {
                if (value.Length == 0) S.ModelKeywords.Remove(pack.Id);
                else S.ModelKeywords[pack.Id] = value;
                Save();
            }

            Refresh();
        };

        var label = Ui.Text("Keyword", "Hint");
        label.VerticalAlignment = VerticalAlignment.Center;
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0), Children = { label, box } };
        if (pack.ImagePart is { } part) line.Children.Add(Pictures(part));
        var content = row.Child;
        row.Child = null;
        row.Padding = new Thickness(0, 8, 0, 8);
        row.Child = new StackPanel { Children = { content, line } };
    }

    private string _keywordNote = "";

    // Whether a model here can also look at the screen, with the way to change that.
    private FrameworkElement Pictures(ModelPack part)
    {
        if (_downloads.TryGetValue(part.Id, out var running))
        {
            (running.Parent as Panel)?.Children.Remove(running);
            return running;
        }

        var margin = new Thickness(14, 0, 0, 0);
        if (ModelManager.IsInstalled(part))
        {
            var remove = Ui.Button("Remove pictures", () => { }, "Link");
            remove.Margin = margin;
            remove.ToolTip = $"It can look at the screen. Removing that frees {Ui.FileSize(part.Bytes)}.";
            remove.Click += async (_, _) =>
            {
                remove.IsEnabled = false;
                try
                {
                    await Task.Run(() =>
                    {
                        // A loaded model holds the file.
                        _services.Reasoner.Unload();
                        _services.Delegates?.Unload();
                        ModelManager.Uninstall(part);
                    });
                    _removeNote = "";
                }
                catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
                {
                    _removeNote = $"{part.Title} could not be removed: {e.Message}";
                }

                Refresh();
            };
            return remove;
        }

        var add = Ui.Button("Add pictures", () => { }, "Link");
        add.Margin = margin;
        add.ToolTip = $"Lets it look at the screen. {Ui.FileSize(part.Bytes)} download from {part.Source}.";
        add.Click += async (_, _) =>
        {
            add.IsEnabled = false;
            _downloads[part.Id] = add;
            var progress = new Progress<DownloadProgress>(p =>
                add.Content = $"{p.Stage} {p.Received * 100 / Math.Max(1, p.Total)}%");
            try
            {
                await ModelManager.InstallAsync(part, progress);
                _removeNote = "";
            }
            catch (Exception e) when (e is System.IO.IOException or System.Net.Http.HttpRequestException or System.IO.InvalidDataException)
            {
                _removeNote = "Download failed: " + e.Message;
            }
            finally
            {
                _downloads.Remove(part.Id);
            }

            Refresh();
        };
        return add;
    }

    private static string LanguageName(ModelPack pack) =>
        pack == ModelPack.ReasonerLarge ? "Gemma 4 E4B (largest)"
        : pack == ModelPack.ReasonerMedium ? "Qwen3.5 4B (medium)"
        : "Qwen2.5 1.5B (light)";

    // What choosing a language model costs.
    private static string Cost(ModelPack pack) =>
        pack == ModelPack.ReasonerLarge ? "The most accurate, and the heaviest."
        : pack == ModelPack.ReasonerMedium ? "More accurate, especially on screen. Slower."
        : "Quickest. Weaker at finding things on screen.";

    // One model: in use, ready to use, or to be downloaded.
    private UIElement ModelRow(ModelPack pack, string name, string about, bool inUse, Action use)
    {
        if (!ModelManager.IsInstalled(pack))
            return DownloadRow(pack, name, about);

        if (!inUse) return Ui.Row(name, about, UseOrRemove(pack, use));
        var mark = Ui.Text("In use");
        mark.FontWeight = FontWeights.SemiBold;
        mark.VerticalAlignment = VerticalAlignment.Center;
        mark.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        return Ui.Row(name, about, mark);
    }

    // A model that is here but not in use can be used, or removed. Removing asks first.
    private FrameworkElement UseOrRemove(ModelPack pack, Action use)
    {
        var place = new ContentControl { Focusable = false, VerticalAlignment = VerticalAlignment.Center };

        static StackPanel Across(params UIElement[] items)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var item in items) row.Children.Add(item);
            return row;
        }

        void Offer()
        {
            // A bin rather than the word, so the description beside it keeps its room.
            var bin = new System.Windows.Shapes.Path
            {
                Data = System.Windows.Media.Geometry.Parse("M1,3.5 H13 M5,3.5 V1.5 H9 V3.5 M2.8,3.5 L3.7,14.5 H10.3 L11.2,3.5 M5.7,6.2 V11.8 M8.3,6.2 V11.8"),
                Width = 14,
                Height = 16,
                StrokeThickness = 1.3,
                StrokeStartLineCap = System.Windows.Media.PenLineCap.Round,
                StrokeEndLineCap = System.Windows.Media.PenLineCap.Round,
                StrokeLineJoin = System.Windows.Media.PenLineJoin.Round,
            };
            bin.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Muted");
            var remove = Ui.Button("", Ask, "Link");
            remove.Content = bin;
            remove.ToolTip = "Uninstall";
            remove.Padding = new Thickness(7);
            remove.Margin = new Thickness(0, 0, 4, 0);
            System.Windows.Automation.AutomationProperties.SetName(remove, "Uninstall " + pack.Title);
            place.Content = Across(remove, Ui.Button("Use", use));
        }

        void Ask()
        {
            var keep = Ui.Button("Keep", Offer, "Link");
            keep.Margin = new Thickness(0, 0, 4, 0);
            var sure = Ui.Button("Delete files", () => Remove(), "Primary");
            sure.ToolTip = $"Frees {Ui.FileSize(pack.Bytes)}. You can download it again later.";
            place.Content = Across(keep, sure);
        }

        async void Remove()
        {
            place.IsEnabled = false;
            try
            {
                // A language model that was used earlier may still be loaded, which holds its file.
                var language = ModelPack.Reasoners.Contains(pack);
                await Task.Run(() =>
                {
                    if (language)
                    {
                        _services.Reasoner.Unload();
                        _services.Delegates?.Unload();
                    }
                    ModelManager.Uninstall(pack);
                    if (pack.ImagePart is { } part) ModelManager.Uninstall(part);
                });
                _removeNote = "";
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                _removeNote = $"{pack.Title} could not be removed: {e.Message}";
            }

            Refresh();
        }

        Offer();
        return place;
    }

    private UIElement DownloadRow(ModelPack pack, string title, string about)
    {
        if (_downloads.TryGetValue(pack.Id, out var running))
        {
            (running.Parent as Panel)?.Children.Remove(running);
            return running;
        }

        var size = Ui.FileSize(pack.Bytes);
        var bar = new ProgressBar { Maximum = 100, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
        var status = Ui.Text($"{about} Downloads from {pack.Source}.", "Hint");
        var button = Ui.Button("Download", () => { });
        button.ToolTip = $"{size} download"; // there for anyone on a slow or limited connection
        Border? row = null;

        // A model that can be given pictures needs an extra file for it, which is the user's choice.
        var pictures = false;
        FrameworkElement? choice = null;
        if (pack.ImagePart is { } extra && !ModelManager.IsInstalled(extra))
        {
            var label = Ui.Text("Also get the image part, to look at the screen", "Hint");
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Margin = new Thickness(8, 0, 0, 0);
            var toggle = Ui.Switch(false, "Also get the image part", v => pictures = v);
            toggle.ToolTip = $"{Ui.FileSize(extra.Bytes)} more";
            choice = new DockPanel { Margin = new Thickness(0, 6, 0, 0), Children = { toggle, label } };
        }

        button.Click += async (_, _) =>
        {
            button.IsEnabled = false;
            bar.Visibility = Visibility.Visible;
            var progress = new Progress<DownloadProgress>(p =>
            {
                bar.Value = p.Received * 100.0 / Math.Max(1, p.Total);
                status.Text = Ui.Downloading(p);
            });
            _downloads[pack.Id] = row!;
            var finished = false;
            try
            {
                await ModelManager.InstallAsync(pack, progress);
                if (pictures) await ModelManager.InstallAsync(pack.ImagePart!, progress);
                finished = true;
            }
            catch (Exception e) when (e is System.IO.IOException or System.Net.Http.HttpRequestException or System.IO.InvalidDataException)
            {
                status.Text = "Download failed: " + e.Message;
                button.IsEnabled = true;
            }
            finally
            {
                _downloads.Remove(pack.Id);
            }

            if (!finished) return;
            _ = _services.Engine.LoadAsync();
            Refresh();
        };

        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Ui.Text(title));
        words.Children.Add(status);
        if (choice is not null) words.Children.Add(choice);
        words.Children.Add(bar);
        return row = Ui.Line(words, button);
    }

    private void Window_()
    {
        var body = Ui.Section(_right, "Window and sound");
        body.Children.Add(Ui.Row("Appearance", "", Ui.Choice(
            [(AppTheme.Light, "Light"), (AppTheme.Dark, "Dark"), (AppTheme.System, "Match Windows")],
            S.Appearance, "Appearance", v =>
            {
                S.Appearance = v;
                Save();
                Theme.Apply(v);
                Refresh();
            })));
        body.Children.Add(Ui.Row("Marker on screen", "The small one above the taskbar",
            Ui.Switch(S.ShowOverlay, "On-screen status", v =>
            {
                S.ShowOverlay = v;
                Save();
            })));
        body.Children.Add(Ui.Row("Sounds", "A short tone when the mode changes",
            Ui.Switch(S.SoundCues, "Sounds", v =>
            {
                S.SoundCues = v;
                Save();
            })));
    }

    private void Commands()
    {
        var body = Ui.Section(_left, "Commands and startup");
        body.Children.Add(Ui.Row("Ask before risky actions", "Sending, deleting, quitting",
            Ui.Switch(S.ConfirmDestructive, "Confirm destructive actions", v =>
            {
                S.ConfirmDestructive = v;
                Save();
            })));
        body.Children.Add(Ui.Row("Press things by name", "Say a button's name to press it",
            Ui.Switch(S.RemoteEnabled, "Press by name", v =>
            {
                S.RemoteEnabled = v;
                Save();
            })));
        body.Children.Add(Ui.Row("Start with Windows", "Quietly, in the notification area",
            Ui.Switch(S.LaunchAtStartup, "Start with Windows", v =>
            {
                S.LaunchAtStartup = v;
                StartupRegistration.Apply(v);
                Save();
            })));
    }

    private void Data()
    {
        var body = Ui.Section(_right, "Your data");
        body.Children.Add(Ui.Row("Keep history", "Encrypted, only on this computer",
            Ui.Switch(S.SaveHistory, "Save history", v =>
            {
                S.SaveHistory = v;
                Save();
            })));
        body.Children.Add(Ui.Row("Erase history", "", Ui.Button("Erase", () =>
        {
            var answer = MessageBox.Show(Window.GetWindow(this)!, "Erase all history? This cannot be undone.",
                "Nova", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (answer == MessageBoxResult.Yes) _services.Data.History.Clear();
        })));
        body.Children.Add(Ui.Row("Data folder", "", Ui.Button("Open", () =>
        {
            using var _ = Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_services.Data.Directory}\""));
        })));
        body.Children.Add(Ui.Row("Setup", "", Ui.Button("Run again", _runSetup)));

        var credits = Ui.Text(
            "Built on open models and libraries: NVIDIA Parakeet TDT 0.6B and 110M and Canary 180M Flash (CC BY 4.0), " +
            "Silero VAD (MIT), sherpa-onnx (Apache 2.0), Qwen2.5 and Qwen3.5 (Apache 2.0), Gemma 4 (Apache 2.0), " +
            "llama.cpp and LLamaSharp (MIT) and NAudio (MIT).", "Hint");
        _right.Children.Add(credits);
    }
}
