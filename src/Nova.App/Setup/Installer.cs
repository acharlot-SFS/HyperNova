using System.Diagnostics;
using System.IO.Compression;
using Microsoft.Win32;
using Nova.Engine.Speech;

namespace Nova.App.Setup;

/// <summary>
/// Where an installation goes: everything is for this user only, so no administrator is needed.
/// Setting NOVA_SETUP_SANDBOX to a folder puts it all there instead, under other names, for trying
/// the installer without touching a real installation.
/// </summary>
internal sealed record InstallPlace(string Folder, string Shortcut, string Name, string[] DataFolders, bool Sandbox)
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string UninstallRoot = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";

    public string Program => Path.Combine(Folder, "Nova.exe");
    public string UninstallKey => UninstallRoot + Name;

    public static InstallPlace Current()
    {
        if (Environment.GetEnvironmentVariable("NOVA_SETUP_SANDBOX") is { Length: > 0 } sandbox)
        {
            var root = Path.GetFullPath(sandbox);
            return new(Path.Combine(root, "app"), Path.Combine(root, "Nova.lnk"), "NovaVoiceSandbox",
                [Path.Combine(root, "data")], true);
        }

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return new(
            Path.Combine(local, "Programs", "NovaVoice"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Nova.lnk"),
            "NovaVoice",
            [Path.Combine(roaming, "NovaVoice"), Path.Combine(local, "NovaVoice")],
            false);
    }
}

/// <summary>
/// Puts Nova on the computer, replaces an older copy, and takes it away again. A downloaded setup
/// is Nova itself with the libraries it needs packed inside.
/// </summary>
internal static class Installer
{
    private const string Payload = "Nova.Payload.zip";

    /// <summary>This copy is a setup: it carries what has to be unpacked beside Nova.</summary>
    public static bool IsSetup => typeof(Installer).Assembly.GetManifestResourceInfo(Payload) is not null;

    public static Version ThisVersion => Short(typeof(Installer).Assembly.GetName().Version!);

    /// <summary>True when this very file is the installed one.</summary>
    public static bool IsInstalledCopy(InstallPlace place) =>
        string.Equals(Environment.ProcessPath, place.Program, StringComparison.OrdinalIgnoreCase);

    /// <summary>The version already installed, or null.</summary>
    public static Version? InstalledVersion(InstallPlace place)
    {
        if (!File.Exists(place.Program)) return null;
        var info = FileVersionInfo.GetVersionInfo(place.Program);
        return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
    }

    private static Version Short(Version version) => new(version.Major, version.Minor, Math.Max(0, version.Build));

    /// <summary>Installs this copy, over an older one if there is one. Nova is closed first.</summary>
    /// <param name="step">Told in plain words what is being done, as each part begins.</param>
    public static void Install(InstallPlace place, Action<string>? step = null)
    {
        var source = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot find this program.");
        Directory.CreateDirectory(place.Folder);

        // Copied alongside first, so a failure leaves the old program as it was.
        step?.Invoke("Getting ready");
        var arriving = place.Program + ".new";
        File.Copy(source, arriving, overwrite: true);
        CloseRunning(place, () => step?.Invoke("Closing Nova"));

        // Libraries from an older version must not be left to be loaded by the new one.
        step?.Invoke("Putting Nova in place");
        Retry(() =>
        {
            var runtimes = Path.Combine(place.Folder, "runtimes");
            if (Directory.Exists(runtimes)) Directory.Delete(runtimes, recursive: true);
        });
        using (var packed = typeof(Installer).Assembly.GetManifestResourceStream(Payload) ??
                            throw new InvalidOperationException("This copy of Nova is not a setup."))
        using (var archive = new ZipArchive(packed, ZipArchiveMode.Read))
            Retry(() => archive.ExtractToDirectory(place.Folder, overwriteFiles: true));
        Retry(() => File.Move(arriving, place.Program, overwrite: true));

        step?.Invoke("Adding Nova to Start and to Apps");
        MakeShortcut(place);
        Register(place);
    }

    /// <summary>
    /// Removes the program, its Start menu entry and its start-up entry; the settings, history and
    /// models only if asked. The program's own folder goes a moment after this process ends.
    /// </summary>
    public static void Uninstall(InstallPlace place, bool removeData, Action<string>? step = null)
    {
        step?.Invoke("Closing Nova");
        CloseRunning(place);
        step?.Invoke("Removing Nova");
        File.Delete(place.Shortcut);
        using (var run = Registry.CurrentUser.OpenSubKey(InstallPlace.RunKey, writable: true))
        {
            // Only if it starts this copy: another one may have been set to start with Windows.
            if (run?.GetValue(place.Name) is string command && command.Contains(place.Program, StringComparison.OrdinalIgnoreCase))
                run.DeleteValue(place.Name);
        }

        Registry.CurrentUser.DeleteSubKeyTree(place.UninstallKey, throwOnMissingSubKey: false);

        if (removeData)
        {
            step?.Invoke("Deleting your settings, history and models");
            foreach (var folder in place.DataFolders.Where(Directory.Exists))
                Retry(() => Directory.Delete(folder, recursive: true));
        }

        if (!File.Exists(place.Program)) return;
        if (!IsInstalledCopy(place))
        {
            Retry(() => Directory.Delete(place.Folder, recursive: true));
            return;
        }

        // A running program cannot delete itself, so Windows' command prompt does it after a pause.
        var later = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
        {
            Arguments = $"/d /c ping 127.0.0.1 -n 4 >nul & rmdir /s /q \"{place.Folder}\"",
            CreateNoWindow = true,
            UseShellExecute = false,
            WorkingDirectory = Environment.SystemDirectory,
        };
        using var _ = Process.Start(later);
    }

    /// <summary>
    /// The speech models a fresh install needs and does not have: the speech detector, and the
    /// English recognizer unless some recognizer is already there.
    /// </summary>
    public static IReadOnlyList<ModelPack> ModelsToFetch()
    {
        var needed = new List<ModelPack>();
        if (!ModelManager.IsInstalled(ModelPack.Vad)) needed.Add(ModelPack.Vad);
        ModelPack[] recognizers = [ModelPack.ParakeetEnglish, ModelPack.ParakeetMultilingual, ModelPack.ParakeetSmall, ModelPack.Canary];
        if (!recognizers.Any(ModelManager.IsInstalled)) needed.Add(ModelPack.ParakeetEnglish);
        return needed;
    }

    /// <summary>Starts the installed copy.</summary>
    public static void Open(InstallPlace place)
    {
        using var _ = Process.Start(new ProcessStartInfo(place.Program) { UseShellExecute = false, WorkingDirectory = place.Folder });
    }

    /// <summary>
    /// Starts the installed copy once, out of sight, and waits for it to load the speech model and
    /// finish. A copy of Nova has sometimes closed on its very first start after being installed,
    /// during that load, and run perfectly on every start after. Having that first start happen here,
    /// repeated if it closes, means the start the person sees is never the first.
    /// </summary>
    public static void WarmUp(InstallPlace place)
    {
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                using var process = Process.Start(new ProcessStartInfo(place.Program, "--warmup")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = place.Folder,
                });
                if (process is null) return;
                if (!process.WaitForExit(60_000))
                {
                    process.Kill();
                    Nova.Engine.Log.Info($"First start, attempt {attempt}: still going after a minute, so it was stopped");
                    return;
                }

                Nova.Engine.Log.Info($"First start, attempt {attempt}: ended with code {process.ExitCode}");
                if (process.ExitCode == 0) return;
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Nova.Engine.Log.Error("First start", e);
                return;
            }

            Thread.Sleep(1000);
        }
    }

    // Any copy of Nova holds its files, and only one can run at a time. In a sandbox, only the
    // sandbox's own copy is touched.
    private static void CloseRunning(InstallPlace place, Action? closing = null)
    {
        foreach (var process in Process.GetProcessesByName("Nova"))
        {
            using (process)
            {
                if (process.Id == Environment.ProcessId) continue;
                try
                {
                    if (process.MainModule?.FileName is not { } path) continue;
                    var ours = place.Sandbox
                        ? path.StartsWith(place.Folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                        : FileVersionInfo.GetVersionInfo(path).ProductName == "Nova Voice";
                    if (!ours) continue;
                    closing?.Invoke();
                    closing = null; // said once
                    process.Kill();
                    process.WaitForExit(10_000);
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or
                                              IOException or UnauthorizedAccessException or NotSupportedException)
                {
                    // It has already gone, belongs to someone else, or its file cannot be looked at (a copy
                    // that was removed while running, say). None of those is a reason to stop.
                }
            }
        }
    }

    // A file can stay held for a moment after its program ends.
    private static void Retry(Action action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception e) when (attempt < 20 && e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(250);
            }
        }
    }

    private static void MakeShortcut(InstallPlace place)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Shortcuts cannot be made.");
        dynamic shell = Activator.CreateInstance(type)!;
        var link = shell.CreateShortcut(place.Shortcut);
        link.TargetPath = place.Program;
        link.WorkingDirectory = place.Folder;
        link.Description = "Voice typing and voice commands";
        link.Save();
    }

    // What lists Nova under Settings → Apps, with its Uninstall button.
    private static void Register(InstallPlace place)
    {
        using var key = Registry.CurrentUser.CreateSubKey(place.UninstallKey);
        key.SetValue("DisplayName", place.Sandbox ? "Nova (sandbox)" : "Nova");
        key.SetValue("DisplayVersion", ThisVersion.ToString());
        key.SetValue("Publisher", "acharlot-SFS");
        key.SetValue("DisplayIcon", place.Program);
        key.SetValue("InstallLocation", place.Folder);
        key.SetValue("UninstallString", $"\"{place.Program}\" --uninstall");
        key.SetValue("QuietUninstallString", $"\"{place.Program}\" --uninstall --quiet");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        var size = Directory.EnumerateFiles(place.Folder, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
        key.SetValue("EstimatedSize", (int)(size / 1024), RegistryValueKind.DWord);
    }
}
