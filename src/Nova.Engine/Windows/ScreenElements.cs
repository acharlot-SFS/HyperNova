using System.Windows.Automation;
using Nova.Engine.Input;

namespace Nova.Engine.Windows;

public sealed record ScreenElement(AutomationElement Element, string Name, ControlType Type, System.Windows.Rect Bounds);

/// <summary>
/// Reads the names of buttons and links in the window in front (through Windows UI Automation,
/// not screenshots) and presses the one you name.
/// </summary>
public static class ScreenElements
{
    private static readonly ControlType[] Clickable =
    [
        ControlType.Button, ControlType.Hyperlink, ControlType.MenuItem, ControlType.TabItem,
        ControlType.ListItem, ControlType.CheckBox, ControlType.RadioButton, ControlType.SplitButton,
        ControlType.TreeItem, ControlType.DataItem, ControlType.ComboBox,
    ];

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(6);

    public static List<ScreenElement> Find(nint window, params ControlType[] types)
    {
        if (types.Length == 0) types = Clickable;
        var found = Bounded(() => Query(window, types)) ?? [];

        // Browsers build their accessibility tree only once somebody asks for it.
        if (found.Count < 5)
        {
            Thread.Sleep(350);
            found = Bounded(() => Query(window, types)) ?? found;
        }

        return found;
    }

    // A hung application must not hang Nova with it.
    private static T? Bounded<T>(Func<T> query) where T : class
    {
        var task = Task.Run(() =>
        {
            try
            {
                return query();
            }
            catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or
                                          System.Runtime.InteropServices.COMException)
            {
                Log.Error("Reading the window", e);
                return null;
            }
        });
        return task.Wait(Timeout) ? task.Result : null;
    }

    private static List<ScreenElement> Query(nint window, ControlType[] types)
    {
        var root = AutomationElement.FromHandle(window);
        var cache = new CacheRequest { AutomationElementMode = AutomationElementMode.Full };
        cache.Add(AutomationElement.NameProperty);
        cache.Add(AutomationElement.ControlTypeProperty);
        cache.Add(AutomationElement.BoundingRectangleProperty);

        Condition type = types.Length == 1
            ? new PropertyCondition(AutomationElement.ControlTypeProperty, types[0])
            : new OrCondition([.. types.Select(t => (Condition)new PropertyCondition(AutomationElement.ControlTypeProperty, t))]);
        var condition = new AndCondition(
            new PropertyCondition(AutomationElement.IsOffscreenProperty, false),
            new PropertyCondition(AutomationElement.IsEnabledProperty, true),
            type);

        var result = new List<ScreenElement>();
        using (cache.Activate())
        {
            foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, condition))
            {
                var bounds = element.Cached.BoundingRectangle;
                if (bounds.IsEmpty || bounds.Width < 2 || bounds.Height < 2) continue;
                result.Add(new ScreenElement(element, element.Cached.Name ?? "", element.Cached.ControlType, bounds));
            }
        }

        result.RemoveAll(IsSystemMenu);
        return result;
    }

    // The menu behind a window's title bar icon is called "System", and was pressed in place of
    // the thing of that name inside the window.
    private static bool IsSystemMenu(ScreenElement e) =>
        e.Type == ControlType.MenuItem && e.Name == "System" &&
        TreeWalker.RawViewWalker.GetParent(e.Element)?.Current.AutomationId == "SystemMenuBar";

    internal static string Plain(string text) =>
        string.Join(' ', new string([.. text.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ')])
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>How well a spoken name matches a label; 0 means not at all.</summary>
    public static int NameScore(string label, string spoken)
    {
        var name = Plain(label);
        var wanted = Plain(spoken);
        if (name.Length == 0 || wanted.Length == 0) return 0;
        if (name == wanted) return 100;
        if (name.Replace(" ", "") == wanted.Replace(" ", "")) return 95;
        // "Fix my resume" picks "Fix my resume for the Google role".
        if (name.StartsWith(wanted + " ")) return wanted.Contains(' ') ? 80 : 60;
        if (wanted.Contains(' ') && (" " + name + " ").Contains(" " + wanted + " ")) return 55;
        // A single word buried in a long label is too weak to click on.
        if (!wanted.Contains(' ') && name.Split(' ').Length <= 3 && name.Split(' ').Contains(wanted)) return 45;
        return 0;
    }

    private static readonly string[] WindowVerbs = ["close", "minimize", "maximize", "restore"];

    /// <summary>
    /// False for "Close Settings" and the like when "close" was not said: "click settings" must
    /// never shut the Settings window.
    /// </summary>
    public static bool Meant(string label, string spoken)
    {
        var first = Plain(label).Split(' ')[0];
        return !WindowVerbs.Contains(first) || Plain(spoken).Split(' ').Contains(first);
    }

    public static ScreenElement? FindByName(nint window, string spoken)
    {
        return Find(window)
            .Where(e => Meant(e.Name, spoken))
            .Select(e => (element: e, score: NameScore(e.Name, spoken)))
            .Where(x => x.score > 0)
            .OrderByDescending(x => x.score)
            .ThenByDescending(x => x.element.Type == ControlType.Button || x.element.Type == ControlType.Hyperlink)
            .ThenBy(x => x.element.Name.Length)
            .Select(x => x.element)
            .FirstOrDefault();
    }

    /// <summary>The nth result, email, tab or button, counting from the top.</summary>
    public static ScreenElement? FindByPosition(nint window, int position, string kind)
    {
        ControlType[] types = kind switch
        {
            "result" or "link" or "video" => [ControlType.Hyperlink],
            "button" => [ControlType.Button],
            "tab" => [ControlType.TabItem],
            "option" => [ControlType.MenuItem, ControlType.ListItem, ControlType.RadioButton],
            _ => [ControlType.ListItem, ControlType.DataItem],
        };

        var elements = Find(window, types);
        if (kind is "result" or "link" or "video")
        {
            // Menus and toolbars are short labels; real results have titles.
            elements = elements.Where(e => e.Name.Length >= 12).ToList();
        }

        if (kind is "one" && elements.Count < position)
            elements = Find(window, ControlType.Hyperlink).Where(e => e.Name.Length >= 12).ToList();

        var ordered = new List<ScreenElement>();
        foreach (var element in elements.OrderBy(e => e.Bounds.Top).ThenBy(e => e.Bounds.Left))
        {
            // One entry per row, so a title and its thumbnail do not count twice.
            if (ordered.Count > 0 && kind != "tab" && kind != "button" && Math.Abs(ordered[^1].Bounds.Top - element.Bounds.Top) < 12)
                continue;
            if (ordered.Any(o => o.Name == element.Name && element.Name.Length > 0 && kind is "result" or "link" or "video"))
                continue;
            ordered.Add(element);
        }

        return position >= 1 && position <= ordered.Count ? ordered[position - 1] : null;
    }

    public static ScreenElement? FindTab(nint window, string title) =>
        Tabs(window)
            .Where(e => Plain(e.Name).Contains(Plain(title)))
            .OrderBy(e => e.Name.Length)
            .FirstOrDefault();

    /// <summary>
    /// Every tab in a window, including ones scrolled out of sight or in a minimised window,
    /// which a search for visible controls misses.
    /// </summary>
    public static List<ScreenElement> Tabs(nint window) => Bounded(() =>
    {
        var result = new List<ScreenElement>();
        var root = AutomationElement.FromHandle(window);
        var condition = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem);
        foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, condition))
        {
            var name = TabSuffix(element.Current.Name ?? "");
            if (name.Length > 0)
                result.Add(new ScreenElement(element, name, ControlType.TabItem, element.Current.BoundingRectangle));
        }

        return result;
    }) ?? [];

    // Browsers append notes such as " - Memory usage - 120 MB" to a tab's name.
    private static string TabSuffix(string name) =>
        System.Text.RegularExpressions.Regex.Replace(name,
            @"\s+[-–]\s+(Memory usage|Sleeping|Part of group|Audio playing|Pinned)\b.*$", "",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();

    /// <summary>
    /// Everything that might be pressed, described for matching. Web apps often make plain
    /// text or pictures clickable, so those are included after the real controls.
    /// </summary>
    public static (List<ScreenElement> Elements, List<Nova.Core.Commands.ScreenItem> Items) Describe(nint window, bool includeText = true)
    {
        ControlType[] also = [ControlType.Edit, ControlType.Image, ControlType.Custom, ControlType.Text];
        var found = Find(window, includeText ? [.. Clickable, .. also] : Clickable)
            .Where(e => e.Name.Trim().Length is > 0 and <= 160)
            .OrderBy(e => Array.IndexOf(also, e.Type))
            .ThenBy(e => e.Bounds.Top).ThenBy(e => e.Bounds.Left)
            .DistinctBy(e => (e.Name, (int)(e.Bounds.Top / 12), (int)(e.Bounds.Left / 40)))
            .ToList();

        Native.GetWindowRect(window, out var frame);
        double width = Math.Max(1, frame.Right - frame.Left), height = Math.Max(1, frame.Bottom - frame.Top);
        var items = found.Select(e =>
        {
            var x = (e.Bounds.Left + e.Bounds.Width / 2 - frame.Left) / width;
            var y = (e.Bounds.Top + e.Bounds.Height / 2 - frame.Top) / height;
            var place = (y < 0.33 ? "top" : y > 0.66 ? "bottom" : "middle") + (x < 0.4 ? " left" : x > 0.6 ? " right" : "");
            return new Nova.Core.Commands.ScreenItem(e.Name.Trim(), KindName(e.Type), place);
        }).ToList();
        return (found, items);
    }

    /// <summary>Everything that can be pressed, named or not, from the top down.</summary>
    public static List<ScreenElement> Pressable(nint window) => Find(window, Clickable)
        .Where(e => e.Bounds.Width >= 4 && e.Bounds.Height >= 4 && !IsSystemMenu(e))
        .OrderBy(e => e.Bounds.Top).ThenBy(e => e.Bounds.Left)
        .DistinctBy(e => ((int)(e.Bounds.Top / 12), (int)(e.Bounds.Left / 24)))
        .ToList();

    private static string KindName(ControlType type) =>
        type == ControlType.Hyperlink ? "link"
        : type == ControlType.Edit ? "box"
        : type == ControlType.ListItem || type == ControlType.DataItem || type == ControlType.TreeItem ? "item"
        : type == ControlType.TabItem ? "tab"
        : type == ControlType.CheckBox ? "checkbox"
        : type == ControlType.MenuItem ? "menu"
        : type == ControlType.Image ? "image"
        : type == ControlType.Text || type == ControlType.Custom ? "text"
        : "button";

    public static void Press(ScreenElement target)
    {
        var element = target.Element;
        if (element.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke))
        {
            ((InvokePattern)invoke).Invoke();
        }
        else if (element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var select))
        {
            ((SelectionItemPattern)select).Select();
        }
        else if (element.TryGetCurrentPattern(TogglePattern.Pattern, out var toggle))
        {
            ((TogglePattern)toggle).Toggle();
        }
        else if (element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var expand))
        {
            ((ExpandCollapsePattern)expand).Expand();
        }
        else
        {
            var b = target.Bounds;
            InputSender.Click((int)(b.Left + b.Width / 2), (int)(b.Top + b.Height / 2));
        }
    }

    /// <summary>Puts the cursor in the main text box of the window.</summary>
    public static bool FocusTextBox(nint window)
    {
        var boxes = Find(window, ControlType.Edit);
        if (boxes.Count == 0) boxes = Find(window, ControlType.Document);
        var best = boxes
            .Where(b => b.Bounds.Width >= 80)
            // The message box of a chat or editor is the large one, usually near the bottom.
            .OrderByDescending(b => b.Bounds.Width * b.Bounds.Height)
            .ThenByDescending(b => b.Bounds.Top)
            .FirstOrDefault();
        if (best is null) return false;

        try { best.Element.SetFocus(); }
        catch (InvalidOperationException)
        {
            InputSender.Click((int)(best.Bounds.Left + best.Bounds.Width / 2), (int)(best.Bounds.Top + best.Bounds.Height / 2));
        }

        return true;
    }

    public static ScreenElement? FindSearchBox(nint window) =>
        Find(window, ControlType.Edit, ControlType.ComboBox)
            .FirstOrDefault(e => Plain(e.Name).Contains("search"));

    /// <summary>
    /// False only when the focused thing clearly cannot take text (a button, the desktop).
    /// Null when Windows cannot tell, which covers terminals and many editors.
    /// </summary>
    public static bool? FocusAcceptsText()
    {
        var task = Task.Run<bool?>(() =>
        {
            try
            {
                var element = AutomationElement.FocusedElement;
                if (element is null) return null;
                var type = element.Current.ControlType;
                var readOnly = element.TryGetCurrentPattern(ValuePattern.Pattern, out var value)
                    ? ((ValuePattern)value).Current.IsReadOnly
                    : (bool?)null;

                if (type == ControlType.Edit) return readOnly != true;
                if (readOnly == false) return true;
                if (type == ControlType.Button || type == ControlType.ListItem || type == ControlType.MenuItem ||
                    type == ControlType.Hyperlink || type == ControlType.Image || type == ControlType.CheckBox ||
                    type == ControlType.RadioButton || type == ControlType.TabItem || type == ControlType.TreeItem)
                    return false;
                if (type == ControlType.Document && readOnly == true) return false;
                return null;
            }
            catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or
                                          System.Runtime.InteropServices.COMException)
            {
                return null;
            }
        });
        return task.Wait(TimeSpan.FromMilliseconds(800)) ? task.Result : null;
    }
}
