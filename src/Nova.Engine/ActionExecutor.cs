using System.Diagnostics;
using System.Globalization;
using Nova.Core.Commands;
using Nova.Engine.Input;
using Nova.Engine.Windows;

namespace Nova.Engine;

/// <param name="Ok">Whether it worked.</param>
/// <param name="Message">Shown on screen.</param>
/// <param name="ConfirmPrompt">Set when nothing was done yet and a "yes" is needed.</param>
public sealed record ActionResult(bool Ok, string Message, string? ConfirmPrompt = null)
{
    public static ActionResult Done(string message) => new(true, message);
    public static ActionResult Failed(string message) => new(false, message);
}

/// <summary>Carries out actions on the computer. Tests substitute a recording version.</summary>
public interface IActionExecutor
{
    ForegroundApp Foreground();

    /// <summary>The label of the thing on screen a request is about, or null. Presses nothing.</summary>
    string? OnScreen(string request) => null;

    /// <summary>
    /// Shows a model the front window along with the request, and says what it made of it; null if
    /// the window could not be shown to it. Presses nothing.
    /// </summary>
    Sight? InPicture(string request, Reasoning.IImageChooser eyes) => null;
    ActionResult Execute(VoiceAction action, bool confirmed);
    ActionResult Insert(string text);

    /// <summary>Leaves text on the clipboard when it cannot safely be typed.</summary>
    void Copy(string text);

    /// <summary>Whether something with this name is on screen to press.</summary>
    bool CanSee(string name);

    /// <summary>The user pressed a key themselves, so the cursor may have moved.</summary>
    void UserTyped();
}

public sealed class ActionExecutor(AppCatalog apps, Func<bool> confirmDestructive, Func<Reasoning.IItemChooser?>? chooser = null)
    : IActionExecutor
{
    private static readonly TimeSpan ChoosingPatience = TimeSpan.FromSeconds(10);

    // What was pressed for a description, so that "yes" presses that same thing without choosing again.
    private (nint Window, string Spoken, string Label) _chosen;

    // Obvious matches are taken at once; otherwise the on-device model chooses, or nothing is.
    private int? Pick(string description, IReadOnlyList<ScreenItem> items)
    {
        var match = ScreenMatcher.Match(description, items);
        if (match.Sure is { } sure) return sure;
        var lines = match.Shortlist.Select(i => items[i].Name).ToList();
        return chooser?.Invoke()?.Choose(description, lines, ChoosingPatience) is { } chosen ? match.Shortlist[chosen] : null;
    }

    private ScreenElement? FindDescribed(ForegroundApp app, string description, bool byMeaning)
    {
        // Real controls first. Page text is slower to read, so only look there if nothing is clear.
        var (elements, items) = ScreenElements.Describe(app.Window, includeText: false);
        if ((byMeaning ? ScreenMatcher.Exact(description, items) : ScreenMatcher.Match(description, items).Sure) is null)
        {
            var wider = ScreenElements.Describe(app.Window);
            if (wider.Elements.Count > 0) (elements, items) = wider;
        }

        // Title bar buttons are left out unless they were asked for by their own word.
        var meant = Enumerable.Range(0, elements.Count).Where(i => ScreenElements.Meant(elements[i].Name, description)).ToList();
        if (meant.Count < elements.Count)
            (elements, items) = (meant.Select(i => elements[i]).ToList(), meant.Select(i => items[i]).ToList());

        if (_chosen.Window == app.Window && _chosen.Spoken == description &&
            elements.FirstOrDefault(e => e.Name == _chosen.Label) is { } same)
            return same;

        var picked = byMeaning
            ? ScreenMatcher.ByMeaning(description, items,
                list => chooser?.Invoke()?.Choose(description, list, ChoosingPatience))
            : Pick(description, items);
        if (picked is not { } index) return null;
        _chosen = (app.Window, description, elements[index].Name);
        return elements[index];
    }
    private static readonly string[] SearchableSites =
        ["google drive", "youtube", "gmail", "github", "linkedin", "wikipedia", "amazon", "reddit", "netflix", "stack overflow"];

    private readonly Lock _gate = new();
    private (nint Window, string Text, DateTime At) _last;
    private volatile bool _moved;

    public ForegroundApp Foreground() => ForegroundApp.Current();

    // More numbers than this would cover the picture they are drawn on.
    private const int MostMarks = 80;
    private static readonly TimeSpan LookingPatience = TimeSpan.FromSeconds(60);

    // The thing last picked from a picture.
    private (nint Window, ScreenElement Element)? _seen;

    public Sight? InPicture(string request, Reasoning.IImageChooser eyes)
    {
        try
        {
            _seen = null;
            var app = Foreground();
            if (app.OutOfReach || app.Window == 0) return null;
            var elements = ScreenElements.Pressable(app.Window)
                .Where(e => ScreenElements.Meant(e.Name, request))
                .Take(MostMarks)
                .ToList();
            if (WindowPicture.Numbered(app.Window, [.. elements.Select(e => e.Bounds)]) is not { } picture) return null;

            var where = app.Title.Length > 0 ? $"{app.DisplayName} ({app.Title})" : app.DisplayName;
            var reply = eyes.Decide(picture, request, where, [.. elements.Select(e => e.Name.Trim())], LookingPatience);
            if (reply is null) return new Sight(null, null);
            if (Nova.Core.Intents.SeeingPrompt.Pressed(reply, elements.Count) is not { } index)
                return new Sight(null, reply);

            _seen = (app.Window, elements[index]);
            return new Sight(new ClickSeen(elements[index].Name.Trim()), reply);
        }
        catch (Exception e)
        {
            Log.Error($"Looking at a picture of the window failed with {e.GetType().Name}");
            return null;
        }
    }

    private ActionResult PressSeen(ForegroundApp app, ClickSeen click, bool confirmed)
    {
        if (_seen is not { } seen || seen.Window != app.Window)
            return ActionResult.Failed("The window changed, so nothing was pressed");

        // With no name there is no telling what it does, so it is asked about like a risky one.
        if (click.Label.Length > 0) return Click(app, seen.Element, click.Label, confirmed);
        if (confirmDestructive() && !confirmed)
            return new ActionResult(true, "", $"Press a button with no name in {app.DisplayName}? Say “yes” or “no”.");
        ScreenElements.Press(seen.Element);
        return ActionResult.Done("Pressed it");
    }

    public string? OnScreen(string request)
    {
        try
        {
            var app = Foreground();
            return app.OutOfReach || app.Window == 0 ? null : FindDescribed(app, request, byMeaning: true)?.Name;
        }
        catch (Exception e)
        {
            Log.Error($"Looking at the window failed with {e.GetType().Name}");
            return null;
        }
    }

    // Called from the keyboard hook, so it must never wait on a lock.
    public void UserTyped() => _moved = true;

    public void Copy(string text) => TextInjector.CopyToClipboard(text);

    public bool CanSee(string name)
    {
        try
        {
            // Only by its own name: anything looser is for the model to judge.
            return ScreenMatcher.Exact(name, ScreenElements.Describe(Foreground().Window, includeText: false).Items) is not null;
        }
        catch (Exception e)
        {
            Log.Error($"Looking at the window failed with {e.GetType().Name}");
            return false;
        }
    }

    public ActionResult Insert(string text)
    {
        var app = Foreground();
        // With nowhere to type, keep the words ready to paste instead of losing them.
        if (app.OutOfReach)
        {
            return TextInjector.CopyToClipboard(text)
                ? ActionResult.Done($"{app.DisplayName} runs as administrator. Copied, press Ctrl+V")
                : ActionResult.Failed($"{app.DisplayName} runs as administrator, so Nova can't type there");
        }

        if (app.Kind == AppKind.Shell || app.Window == 0 ||
            (app.Kind != AppKind.Terminal && ScreenElements.FocusAcceptsText() == false))
        {
            return TextInjector.CopyToClipboard(text)
                ? ActionResult.Done("Nowhere to type. Copied, press Ctrl+V")
                : ActionResult.Failed("Nowhere to type");
        }

        lock (_gate)
        {
            // Two sentences dictated one after another need a space between them.
            var continues = !_moved && _last.Window == app.Window && DateTime.UtcNow - _last.At < TimeSpan.FromSeconds(60) &&
                            !string.IsNullOrEmpty(_last.Text) && !char.IsWhiteSpace(_last.Text[^1]) &&
                            (char.IsLetterOrDigit(text[0]) || text[0] is '"' or '(' or '$');
            var toType = continues && app.Kind != AppKind.Terminal ? " " + text : text;
            TextInjector.Insert(toType, app);
            _last = (app.Window, toType, DateTime.UtcNow);
            _moved = false;
        }

        return ActionResult.Done("Typed");
    }

    public ActionResult Execute(VoiceAction action, bool confirmed)
    {
        try
        {
            var result = Perform(action, confirmed);
            if (action is not (TypeText or ScratchLast)) UserTyped();
            return result;
        }
        catch (Exception e)
        {
            // The message can quote a spoken search or app name, so only the kind of failure is logged.
            Log.Error($"Running {action.GetType().Name} failed with {e.GetType().Name}");
            return ActionResult.Failed(e is InvalidOperationException ? e.Message : "That did not work");
        }
    }

    private ActionResult Perform(VoiceAction action, bool confirmed)
    {
        var app = Foreground();
        // Windows does not let an ordinary program read or press anything in an administrator's
        // window. Saying so beats claiming it was done.
        if (app.OutOfReach && action is Send or PressKeys or ScratchLast or ClickByName or ClickSeen or ClickByPosition or
                Scroll or FocusTextBox or ControlWindow or SearchSite)
            return ActionResult.Failed($"{app.DisplayName} runs as administrator, so Windows won't let Nova control it");

        switch (action)
        {
            case Send:
                InputSender.WaitForModifiers(TimeSpan.FromSeconds(1.5));
                InputSender.Press(new KeyChord(Modifiers.None, Key.Enter));
                break;

            case PressKeys keys:
                InputSender.WaitForModifiers(TimeSpan.FromSeconds(1.5));
                InputSender.Press(keys.Chord, keys.Times);
                break;

            case ScratchLast:
                return Scratch(app);

            case OpenApp open:
                return Open(open.Name);

            case OpenUrl url:
                return OpenAddress(url);

            case Volume volume:
                switch (volume.Change)
                {
                    case VolumeChange.Up: SystemControl.StepVolume(10); break;
                    case VolumeChange.Down: SystemControl.StepVolume(-10); break;
                    case VolumeChange.Set: SystemControl.SetVolume(volume.Level); break;
                    case VolumeChange.Mute: SystemControl.SetMute(true); break;
                    case VolumeChange.Unmute: SystemControl.SetMute(false); break;
                }

                break;

            case Media media:
                SystemControl.Media(media.Command);
                break;

            case RunSystem system:
                switch (system.Command)
                {
                    case SystemCommand.Lock: SystemControl.Lock(); break;
                    case SystemCommand.DarkMode: SystemControl.SetDarkMode(true); break;
                    case SystemCommand.LightMode: SystemControl.SetDarkMode(false); break;
                    case SystemCommand.Screenshot: SystemControl.Screenshot(); return ActionResult.Done("Saved to Pictures\\Screenshots");
                    case SystemCommand.EmptyTrash: SystemControl.EmptyRecycleBin(); break;
                    case SystemCommand.ShowDesktop: SystemControl.ShowDesktop(); break;
                }

                break;

            case ControlWindow window:
                return Window(window.Command, app);

            case Scroll scroll:
                ScrollWindow(scroll.Direction, app);
                break;

            case ClickByName click:
                if (!confirmed) _chosen = default;
                return Click(app, FindDescribed(app, click.Name, click.ByMeaning), click.Name, confirmed);

            case ClickSeen seen:
                return PressSeen(app, seen, confirmed);

            case ClickByPosition position:
                return Click(app, ScreenElements.FindByPosition(app.Window, position.Position, position.Kind),
                    $"{Ordinal(position.Position)} {position.Kind}", confirmed);

            case SwitchBrowserTab tab:
                return SelectTab(app, tab.Title)
                    ? ActionResult.Done(action.Describe())
                    : ActionResult.Failed($"Couldn't find a tab called “{tab.Title}”");

            case SearchSite search:
                return Search(app, search.Query);

            case FocusTextBox:
                return ScreenElements.FocusTextBox(app.Window)
                    ? ActionResult.Done("In the text box")
                    : ActionResult.Failed("Couldn't find a text box");

            case RunApp { Command: AppCommand.NewTerminalTab }:
                if (app.Process.Equals("WindowsTerminal", StringComparison.OrdinalIgnoreCase))
                    InputSender.Press(new KeyChord(Modifiers.Ctrl | Modifiers.Shift, Key.T));
                else
                    StartTerminal();
                break;

            case RunApp { Command: AppCommand.NewExplorerWindow }:
                InputSender.Press(new KeyChord(Modifiers.Win, Key.E));
                break;

            default:
                return ActionResult.Failed("Not supported");
        }

        return ActionResult.Done(action.Describe());
    }

    private ActionResult Scratch(ForegroundApp app)
    {
        lock (_gate)
        {
            // After the user has typed, counting back would delete their words instead.
            if (_moved || _last.Window != app.Window || string.IsNullOrEmpty(_last.Text))
                return ActionResult.Failed("Nothing recent to remove here");

            var characters = new StringInfo(_last.Text.Replace("\r", "")).LengthInTextElements;
            InputSender.WaitForModifiers(TimeSpan.FromSeconds(1.5));
            InputSender.Press(new KeyChord(Modifiers.None, Key.Backspace), Math.Min(characters, 3000));
            _last = default;
        }

        return ActionResult.Done("Removed");
    }

    // Web mail that is already open wins, then an installed mail program, then Gmail.
    private ActionResult OpenMail()
    {
        foreach (var title in Mail.TabTitles)
        {
            if (SwitchToTab(title)) return ActionResult.Done("Switched to your mail");
        }

        var installed = apps.All();
        if (Mail.PreferredApp(installed.Select(a => a.Name)) is { } preferred)
        {
            var existing = AppCatalog.FindWindow(preferred);
            if (existing != 0 && WindowTools.Focus(existing)) return ActionResult.Done("Switched to " + preferred);
            AppCatalog.Launch(installed.First(a => a.Name == preferred));
            return ActionResult.Done("Opening " + preferred);
        }

        return OpenAddress(new OpenUrl("https://mail.google.com"), "gmail");
    }

    // Selects a tab with this in its title, in any browser window.
    private static bool SwitchToTab(string title)
    {
        foreach (var window in WindowTools.TaskbarWindows().Take(12))
        {
            var app = ForegroundApp.For(window.Handle);
            if (app.Kind != AppKind.Browser) continue;
            if (ScreenElements.FindTab(window.Handle, title) is not { } tab) continue;
            WindowTools.Focus(window.Handle);
            ScreenElements.Press(tab);
            return true;
        }

        return false;
    }

    private ActionResult Open(string name)
    {
        if (Mail.Means(name)) return OpenMail();

        var site = Sites.Find(name);
        var installed = apps.Find(name);

        // For a well-known site, only an app of exactly that name wins over the website.
        if (installed is not null && site is not null &&
            !installed.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            installed = null;

        if (installed is not null)
        {
            var existing = AppCatalog.FindWindow(installed.Name);
            if (existing != 0 && WindowTools.Focus(existing)) return ActionResult.Done("Switched to " + installed.Name);
            AppCatalog.Launch(installed);
            return ActionResult.Done("Opening " + installed.Name);
        }

        if (site is not null) return OpenAddress(new OpenUrl(site.Url), site.Name);

        var window = AppCatalog.FindWindow(name);
        if (window != 0 && WindowTools.Focus(window)) return ActionResult.Done("Switched to " + name);
        return ActionResult.Failed($"Couldn't find “{name}”");
    }

    private static ActionResult OpenAddress(OpenUrl url, string? siteName = null)
    {
        siteName ??= Sites.Known.FirstOrDefault(s => s.Url == url.Url)?.Name;

        // Go to the tab that is already open rather than opening a second one.
        if (url.Browser is null && siteName is { Length: > 2 } && SwitchToTab(siteName))
            return ActionResult.Done("Switched to " + siteName);

        SystemControl.OpenUrl(url.Url, url.Browser);
        return ActionResult.Done(url.Describe());
    }

    private static ActionResult Window(WindowCommand command, ForegroundApp app)
    {
        if (app.Window == 0 || WindowTools.IsShellWindow(app.Window)) return ActionResult.Failed("No window in front");
        switch (command)
        {
            case WindowCommand.Minimize:
                WindowTools.Minimize(app.Window);
                break;
            case WindowCommand.Close:
                WindowTools.Close(app.Window);
                break;
            case WindowCommand.Quit:
                // Ask every window to close, so apps can still offer to save.
                if (app.Process.Equals("explorer", StringComparison.OrdinalIgnoreCase))
                    WindowTools.Close(app.Window);
                else
                    foreach (var window in WindowTools.TaskbarWindows().Where(w => w.ProcessId == app.ProcessId))
                        WindowTools.Close(window.Handle);
                break;
        }

        return ActionResult.Done($"{command} {app.DisplayName}");
    }

    private static void ScrollWindow(ScrollDirection direction, ForegroundApp app)
    {
        if (direction is ScrollDirection.Top or ScrollDirection.Bottom)
        {
            InputSender.Press(new KeyChord(Modifiers.Ctrl, direction == ScrollDirection.Top ? Key.Home : Key.End));
            return;
        }

        // The wheel scrolls whatever is under the pointer, so point at the front window, then put it back.
        var had = Native.GetCursorPos(out var pointer);
        if (Native.GetWindowRect(app.Window, out var r))
            Native.SetCursorPos((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
        for (var i = 0; i < 5; i++)
        {
            InputSender.Wheel(direction == ScrollDirection.Down ? -1 : 1);
            Thread.Sleep(15);
        }

        Thread.Sleep(60);
        if (had) Native.SetCursorPos(pointer.X, pointer.Y);
    }

    private ActionResult Click(ForegroundApp app, ScreenElement? element, string spoken, bool confirmed)
    {
        if (element is null) return ActionResult.Failed($"Couldn't find “{spoken}”");

        var label = element.Name.Length > 0 ? element.Name : spoken;
        var risky = confirmDestructive() && SensitiveNames.NeedsConfirmation(label);
        if (risky && !confirmed)
        {
            _asked = (app.Window, label);
            return new ActionResult(true, "", $"Press “{Short(label)}” in {app.DisplayName}? Say “yes” or “no”.");
        }

        // A "yes" applies only to the button, in the window, that was asked about.
        if (risky && _asked != (app.Window, label))
            return ActionResult.Failed("The window changed, so nothing was pressed");

        _asked = default;
        ScreenElements.Press(element);
        return ActionResult.Done("Pressed " + Short(label));
    }

    private (nint Window, string Label) _asked;

    private static string Short(string label) => label.Length <= 40 ? label : label[..39] + "…";

    // Looks across every browser window, front first, including minimised ones.
    private bool SelectTab(ForegroundApp app, string description)
    {
        var windows = new List<nint> { app.Window };
        windows.AddRange(WindowTools.TaskbarWindows()
            .Where(w => w.Handle != app.Window && ForegroundApp.For(w.Handle).Kind == AppKind.Browser)
            .Select(w => w.Handle));

        var tabs = windows.SelectMany(w => ScreenElements.Tabs(w).Select(tab => (Window: w, Tab: tab))).ToList();
        var items = tabs.Select(t => new ScreenItem(t.Tab.Name, "tab")).ToList();
        if (items.Count == 0 || Pick(description, items) is not { } index) return false;

        var (window, chosen) = tabs[index];
        WindowTools.Focus(window);
        ScreenElements.Press(chosen);
        return true;
    }

    private static ActionResult Search(ForegroundApp app, string query)
    {
        if (app.Kind == AppKind.Browser)
        {
            var title = app.Title.ToLowerInvariant();
            var site = SearchableSites.FirstOrDefault(s => title.Contains(s));
            var template = site is null ? null : Sites.Find(site)?.SearchUrl;

            // The address bar of the tab in front: a new tab is only opened when asked for.
            InputSender.WaitForModifiers(TimeSpan.FromSeconds(1.5));
            InputSender.Press(new KeyChord(Modifiers.Ctrl, Key.L));
            Thread.Sleep(150);
            // A leading "?" makes the browser search rather than treat the words as an address.
            InputSender.TypeText(template is null
                ? "? " + query
                : string.Format(CultureInfo.InvariantCulture, template, Uri.EscapeDataString(query)));
            // Drop any ending the browser suggested from history before pressing Enter.
            InputSender.Press(new KeyChord(Modifiers.None, Key.Delete));
            Thread.Sleep(80);
            InputSender.Press(new KeyChord(Modifiers.None, Key.Enter));
            return ActionResult.Done(template is null ? "Searched the web" : $"Searched {site}");
        }
        else if (app.Kind != AppKind.Shell && ScreenElements.FindSearchBox(app.Window) is { } box)
        {
            ScreenElements.Press(box);
            Thread.Sleep(120);
            InputSender.TypeText(query);
            InputSender.Press(new KeyChord(Modifiers.None, Key.Enter));
            return ActionResult.Done("Searched " + app.DisplayName);
        }

        SystemControl.OpenUrl(Sites.WebSearch(query));
        return ActionResult.Done("Searched the web");
    }

    private static void StartTerminal()
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo("wt.exe") { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            using var _ = Process.Start(new ProcessStartInfo("powershell.exe") { UseShellExecute = true });
        }
    }

    private static string Ordinal(int n) => n switch
    {
        1 => "first", 2 => "second", 3 => "third", 4 => "fourth", 5 => "fifth",
        _ => n.ToString(CultureInfo.InvariantCulture) + "th",
    };
}
