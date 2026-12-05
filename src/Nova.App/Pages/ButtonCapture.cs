using Nova.Core.Data;
using System.Windows;
using Nova.Core.Input;

namespace Nova.App.Pages;

/// <summary>
/// Asks for a new talk button: covers the window, takes the next keys pressed and hands them back.
/// Used by Settings and by the first-run steps.
/// </summary>
internal static class ButtonCapture
{
    /// <summary>
    /// Starts waiting for the new button. False if keys cannot be read, after saying so through
    /// <paramref name="note"/>. Otherwise <paramref name="closed"/> is called once the cover is gone.
    /// </summary>
    public static bool Begin(FrameworkElement owner, AppServices services, Action<HotkeyKind> assign,
        Action<string> note, Action closed)
    {
        if (services.Hook is not { Installed: true } hook)
        {
            note("Keys cannot be read: the keyboard shortcut is not set up. Restart Nova.");
            return false;
        }

        var window = Window.GetWindow(owner) as MainWindow;
        // Switching away must not leave the next key pressed anywhere to be taken.
        void Left(object? sender, EventArgs e) => hook.CancelCapture();

        hook.CancelCapture();
        if (window is not null) window.Deactivated += Left;
        note("");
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
                closed();
            };
            timer.Start();
        }

        var done = false;
        hook.CaptureNextKeys(
            keys => owner.Dispatcher.BeginInvoke(() =>
            {
                if (window is not null) window.Deactivated -= Left;
                done = true;

                if (keys.Length > Hotkey.MostKeys)
                {
                    var tooMany = $"Use at most {Hotkey.MostKeys} keys together.";
                    note(tooMany);
                    cover.Finished("Too many keys", null, tooMany);
                    Close(1.8);
                }
                else if (Hotkey.Combine(keys) is { } key && Hotkey.CanBind(key))
                {
                    assign(key);
                    if (AppServices.UsedForTyping(key))
                        note($"{AppServices.KeyName(key)} is normally used for typing. Check it is not one you need.");
                    cover.Finished("Button set", AppServices.KeyName(key), "Hold it to talk.");
                    Close(1.2);
                }
                else Close(0.2); // cancelled
            }),
            keys => owner.Dispatcher.BeginInvoke(() =>
            {
                if (!done && Hotkey.Combine(keys) is { } held) cover.Holding(AppServices.KeyName(held));
            }));
        return true;
    }
}
