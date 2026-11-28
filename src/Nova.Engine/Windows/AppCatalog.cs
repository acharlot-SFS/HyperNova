using System.Diagnostics;
using System.Runtime.InteropServices;
using Nova.Core.Commands;

namespace Nova.Engine.Windows;

public sealed record InstalledApp(string Name, string Id);

/// <summary>Everything in the Start menu, including Store apps.</summary>
public sealed class AppCatalog
{
    private readonly Lock _gate = new();
    private List<InstalledApp> _apps = [];
    private DateTime _loadedAt = DateTime.MinValue;

    public IReadOnlyList<InstalledApp> All()
    {
        lock (_gate)
        {
            if (DateTime.UtcNow - _loadedAt < TimeSpan.FromMinutes(5)) return _apps;
            try
            {
                _apps = StaThread.Run(Load);
                _loadedAt = DateTime.UtcNow;
            }
            catch (Exception e) when (e is COMException or InvalidCastException)
            {
                Log.Error("Listing installed apps", e);
            }

            return _apps;
        }
    }

    private static List<InstalledApp> Load()
    {
        var type = Type.GetTypeFromProgID("Shell.Application") ?? throw new COMException("Shell is unavailable.");
        dynamic shell = Activator.CreateInstance(type)!;
        var apps = new List<InstalledApp>();
        try
        {
            foreach (var item in shell.NameSpace("shell:AppsFolder").Items())
            {
                string name = item.Name;
                string id = item.Path;
                // Help files, web links and uninstallers are not apps to switch to.
                if (name.Contains("uninstall", StringComparison.OrdinalIgnoreCase) ||
                    id.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    continue;
                apps.Add(new InstalledApp(name, id));
            }
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
        }

        return apps;
    }

    /// <summary>The app a spoken name most plausibly means, or null.</summary>
    public InstalledApp? Find(string spoken) => AppMatcher.Best(spoken, All(), app => app.Name);

    /// <summary>An open window of this app, so "open" switches to it instead of starting another.</summary>
    public static nint FindWindow(string appName)
    {
        var wanted = AppMatcher.Key(appName);
        var compact = wanted.Replace(" ", "");
        var shortName = wanted.StartsWith("microsoft ") ? wanted["microsoft ".Length..] : wanted;
        var windows = WindowTools.TaskbarWindows();

        foreach (var window in windows)
        {
            var process = ForegroundApp.For(window.Handle).Process.ToLowerInvariant();
            if (process == compact || process == shortName.Replace(" ", "") ||
                (wanted == "google chrome" && process == "chrome") ||
                (wanted == "microsoft edge" && process == "msedge") ||
                (wanted == "visual studio code" && process == "code") ||
                (wanted == "file explorer" && process == "explorer"))
                return window.Handle;
        }

        // Store apps and web apps are recognised by their window title ("Inbox - Outlook").
        foreach (var window in windows)
        {
            var title = AppMatcher.Key(window.Title);
            if (title == shortName || title.EndsWith(" " + shortName)) return window.Handle;
        }

        return 0;
    }

    public static void Launch(InstalledApp app)
    {
        var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
        start.ArgumentList.Add("shell:AppsFolder\\" + app.Id);
        using var _ = Process.Start(start);
    }
}
