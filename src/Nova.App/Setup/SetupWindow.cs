using System.Windows;
using System.Windows.Controls;
using Nova.App.Pages;

namespace Nova.App.Setup;

/// <summary>The one small window for installing, updating and uninstalling.</summary>
internal sealed class SetupWindow : Window
{
    private readonly TextBox _said = Ui.Text("", "Hint");
    private readonly Button _go;
    private readonly Button _cancel;

    private SetupWindow(string title, string explanation, string go, UIElement? option, Func<Task> work)
    {
        Title = "Nova";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI");
        SetResourceReference(BackgroundProperty, "Bg");
        SetResourceReference(ForegroundProperty, "Text");

        var heading = Ui.Text(title, "PageTitle");
        var words = Ui.Text(explanation);
        words.TextWrapping = TextWrapping.Wrap;
        words.Margin = new Thickness(0, 10, 0, 0);
        _said.TextWrapping = TextWrapping.Wrap;
        _said.Margin = new Thickness(0, 10, 0, 0);

        _cancel = Ui.Button("Cancel", Close);
        _cancel.Margin = new Thickness(0, 0, 8, 0);
        _go = Ui.Button(go, () => { }, "Primary");
        _go.IsDefault = true;
        _go.Click += async (_, _) =>
        {
            _go.IsEnabled = _cancel.IsEnabled = false;
            _said.Text = "Working…";
            try
            {
                await work();
                Close();
            }
            catch (Exception e)
            {
                Nova.Engine.Log.Error("Setup", e);
                _said.Text = "That did not work: " + e.Message;
                _go.IsEnabled = _cancel.IsEnabled = true;
            }
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 18, 0, 0),
            Children = { _cancel, _go },
        };

        var body = new StackPanel { Margin = new Thickness(24), Children = { heading, words } };
        if (option is not null) body.Children.Add(option);
        body.Children.Add(_said);
        body.Children.Add(buttons);
        Content = body;
    }

    public static SetupWindow ForInstall(InstallPlace place)
    {
        var (now, had) = (Installer.ThisVersion, Installer.InstalledVersion(place));
        var (title, explanation, go) = had is null
            ? ($"Install Nova {now}", "Nova is installed for you alone, with a Start menu entry. No administrator is needed.", "Install")
            : had < now
                ? ("Update Nova", $"You have Nova {had}. This updates it to {now}. Your settings, history and models are kept.", "Update")
                : had > now
                    ? ("A newer Nova is installed", $"You have Nova {had}, and this is {now}. Replace it with the older one?", "Replace")
                    : ($"Reinstall Nova {now}", "This version is already installed. Your settings, history and models are kept.", "Reinstall");
        if (had is not null) explanation += " Nova is closed while this happens, then opened again.";

        return new SetupWindow(title, explanation, go, null, async () =>
        {
            await Task.Run(() => Installer.Install(place));
            Installer.Open(place);
        });
    }

    public static SetupWindow ForUninstall(InstallPlace place)
    {
        var data = false;
        var label = Ui.Text("Also delete my settings, history and downloaded models", "Hint");
        label.VerticalAlignment = VerticalAlignment.Center;
        label.Margin = new Thickness(10, 0, 0, 0);
        var option = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 14, 0, 0),
            Children = { Ui.Switch(false, "Delete my data too", v => data = v), label },
        };

        return new SetupWindow("Uninstall Nova", "Nova is closed and removed from this computer.", "Uninstall", option,
            () => Task.Run(() => Installer.Uninstall(place, data)));
    }
}
