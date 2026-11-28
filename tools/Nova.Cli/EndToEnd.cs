using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Nova.Core.Commands;
using Nova.Engine;
using Nova.Engine.Input;
using Nova.Engine.Windows;

namespace Nova.Cli;

/// <summary>
/// Types and clicks for real, but only inside a window this test creates. Every step first
/// checks that window is still in front and stops if it is not.
/// </summary>
internal static class EndToEnd
{
    private sealed class Target
    {
        public required Window Window;
        public required TextBox Box;
        public required Button Compose;
        public required ListBox List;
        public nint Handle;
        public int ComposeClicks;
        public int DeleteClicks;

        public T Read<T>(Func<T> read) => Window.Dispatcher.Invoke(read);
        public void Do(Action action) => Window.Dispatcher.Invoke(action);
    }

    public static int Run()
    {
        var target = Open();
        var savedClipboard = TextInjector.ReadClipboard();
        var failures = 0;
        try
        {
            WindowTools.Focus(target.Handle);
            Thread.Sleep(600);
            if (Native() != target.Handle)
            {
                Console.WriteLine("SKIPPED typing checks: the test window could not be brought to the front (screen locked, or another app is busy).");
                Console.WriteLine("Checking the parts that need no keyboard or mouse:");
                return ScreenReadingOnly(target) ? 2 : 1;
            }

            var executor = new ActionExecutor(new AppCatalog(), () => true);

            Step("types dictated text", () =>
            {
                executor.Insert("Hello from Nova.");
                return Expect("Hello from Nova.", Text());
            });
            Step("adds a space between sentences", () =>
            {
                executor.Insert("Second sentence.");
                return Expect("Hello from Nova. Second sentence.", Text());
            });
            Step("“scratch that” removes only the last piece", () =>
            {
                executor.Execute(new ScratchLast(), false);
                return Expect("Hello from Nova.", Text());
            });
            Step("key commands: select all, then delete", () =>
            {
                executor.Execute(new PressKeys(Modifiers.Ctrl, Key.A), false);
                executor.Execute(new PressKeys(Key.Backspace), false);
                return Expect("", Text());
            });
            Step("types accents, symbols and emoji", () =>
            {
                executor.Insert("Café costs €5 — nice 🎉");
                return Expect("Café costs €5 — nice 🎉", Text());
            });
            Step("pastes multi-line text and restores the clipboard", () =>
            {
                target.Do(() => target.Box.Clear());
                TextInjector.CopyToClipboard("what I had copied");
                executor.UserTyped();
                executor.Insert("Line one\nLine two");
                var typed = Expect("Line one\nLine two", Text().Replace("\r\n", "\n"));
                return typed ?? Expect("what I had copied", TextInjector.ReadClipboard());
            });
            Step("“send it” presses Enter exactly once", () =>
            {
                target.Do(() => target.Box.Clear());
                executor.Execute(new Send(), false);
                return Expect("\r\n", Text());
            });
            Step("presses a button by name", () =>
            {
                var result = executor.Execute(new ClickByName("compose"), false);
                Thread.Sleep(300);
                return result.Ok && target.ComposeClicks == 1 ? null : $"{result.Message}, clicks={target.ComposeClicks}";
            });
            Step("asks before pressing a risky button", () =>
            {
                var ask = executor.Execute(new ClickByName("delete draft"), false);
                Thread.Sleep(300);
                if (ask.ConfirmPrompt is null || target.DeleteClicks != 0) return $"no question asked, clicks={target.DeleteClicks}";
                executor.Execute(new ClickByName("delete draft"), true);
                Thread.Sleep(300);
                return target.DeleteClicks == 1 ? null : $"after yes, clicks={target.DeleteClicks}";
            });
            Step("opens the second item in a list", () =>
            {
                var result = executor.Execute(new ClickByPosition(2, "item"), false);
                Thread.Sleep(300);
                var index = target.Read(() => target.List.SelectedIndex);
                return result.Ok && index == 1 ? null : $"{result.Message}, selected={index}";
            });
            Step("reports a button it cannot find", () =>
            {
                var result = executor.Execute(new ClickByName("nonexistent thing"), false);
                return !result.Ok && result.Message.Contains("Couldn't find") ? null : result.Message;
            });
            Step("“click in the text box” moves the cursor there", () =>
            {
                target.Do(() => target.Compose.Focus());
                var result = executor.Execute(new FocusTextBox(), false);
                Thread.Sleep(300);
                return result.Ok && target.Read(() => target.Box.IsKeyboardFocused) ? null : result.Message;
            });
            Step("with nowhere to type, keeps the words on the clipboard", () =>
            {
                target.Do(() => target.Compose.Focus());
                Thread.Sleep(200);
                var result = executor.Insert("saved for later");
                return result.Message.Contains("Copied") ? Expect("saved for later", TextInjector.ReadClipboard()) : result.Message;
            });
        }
        finally
        {
            if (savedClipboard.Length > 0) TextInjector.CopyToClipboard(savedClipboard);
            target.Do(() => target.Window.Close());
            target.Window.Dispatcher.InvokeShutdown();
        }

        Console.WriteLine(failures == 0 ? "All end-to-end checks passed." : $"{failures} check(s) failed.");
        return failures == 0 ? 0 : 1;

        string Text()
        {
            Thread.Sleep(250);
            return target.Read(() => target.Box.Text);
        }

        static string? Expect(string expected, string actual) =>
            expected == actual ? null : $"expected “{Show(expected)}” but got “{Show(actual)}”";

        static string Show(string s) => s.Replace("\r", "\\r").Replace("\n", "\\n");

        void Step(string name, Func<string?> step)
        {
            // Never send input to a window this test does not own.
            if (Native() != target.Handle)
                throw new InvalidOperationException("The test window lost focus; stopping before touching anything else.");
            var problem = step();
            if (problem is not null) failures++;
            Console.WriteLine(problem is null ? $"ok    {name}" : $"FAIL  {name}: {problem}");
        }
    }

    // UI Automation presses controls in our own window directly, without synthetic input.
    private static bool ScreenReadingOnly(Target target)
    {
        var ok = true;
        void Check(string name, Func<string?> check)
        {
            var problem = check();
            ok &= problem is null;
            Console.WriteLine(problem is null ? $"ok    {name}" : $"FAIL  {name}: {problem}");
        }

        void Press(ScreenElement? element)
        {
            // Only elements that support a pattern, so nothing falls back to a mouse click.
            if (element is null) return;
            ScreenElements.Press(element);
            Thread.Sleep(300);
        }

        Check("finds and presses a button by name", () =>
        {
            var element = ScreenElements.FindByName(target.Handle, "compose");
            if (element is null) return "not found";
            Press(element);
            return target.ComposeClicks == 1 ? null : $"clicks={target.ComposeClicks}";
        });
        Check("recognises a risky button's real label", () =>
        {
            var element = ScreenElements.FindByName(target.Handle, "delete");
            return element is not null && SensitiveNames.NeedsConfirmation(element.Name) && target.DeleteClicks == 0
                ? null
                : $"found “{element?.Name}”";
        });
        Check("picks the second item in a list", () =>
        {
            var element = ScreenElements.FindByPosition(target.Handle, 2, "item");
            if (element is null) return "not found";
            Press(element);
            var index = target.Read(() => target.List.SelectedIndex);
            return index == 1 ? null : $"selected={index} ({element.Name})";
        });
        Check("finds nothing for a name that is not there", () =>
            ScreenElements.FindByName(target.Handle, "nonexistent thing") is null ? null : "matched something");
        return ok;
    }

    private static nint Native() => ForegroundApp.Current().Window;

    private static Target Open()
    {
        var ready = new TaskCompletionSource<Target>();
        var thread = new Thread(() =>
        {
            var box = new TextBox { AcceptsReturn = true, Height = 90, Margin = new Thickness(8) };
            var compose = new Button { Content = "Compose", Margin = new Thickness(8), Padding = new Thickness(8) };
            var delete = new Button { Content = "Delete draft", Margin = new Thickness(8), Padding = new Thickness(8) };
            var list = new ListBox { Margin = new Thickness(8) };
            foreach (var item in new[] { "Weekly team update", "Invoice from Acme", "Lunch on Friday" })
                list.Items.Add(new ListBoxItem { Content = item });
            var window = new Window
            {
                Title = "Nova end-to-end test",
                Width = 480,
                Height = 420,
                Topmost = true,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new StackPanel { Children = { box, compose, delete, list } },
            };
            var target = new Target { Window = window, Box = box, Compose = compose, List = list };
            compose.Click += (_, _) => target.ComposeClicks++;
            delete.Click += (_, _) => target.DeleteClicks++;
            window.ContentRendered += (_, _) =>
            {
                target.Handle = new WindowInteropHelper(window).Handle;
                window.Activate();
                box.Focus();
                ready.TrySetResult(target);
            };
            window.Show();
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return ready.Task.GetAwaiter().GetResult();
    }
}
