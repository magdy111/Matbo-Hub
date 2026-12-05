using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace MatboHub.Services;

/// <summary>
/// Puts the Video Assets panel into the folder DaVinci Resolve scans for Workflow
/// Integrations, and keeps it there.
///
/// The shape of this pass is the Premiere one: mirror the panel files that ship with the Hub,
/// hand the panel the open project's scenes and thumbnails, and run again on every start so a
/// Resolve update or a hand-deleted folder repairs itself. What is different is the location.
/// Resolve reads plugins from ProgramData, which is shared by every user on the machine, so the
/// first write needs an administrator. This pass never asks for it on its own: the install runs
/// from the button in the app, which is the user's answer, and a machine where the folder is
/// not writable only says so until that button is pressed.
///
/// What this cannot do: Resolve loads Workflow Integration panels only in the Studio version,
/// and the panel needs Blackmagic's own WorkflowIntegration.node beside main.js. That file
/// belongs to Blackmagic, so it is copied from the Resolve install on this machine rather than
/// shipped with the Hub.
/// </summary>
public static class ResolvePanelInstall
{
    public const string PanelId = "com.matbo.videoassets";
    public const string PanelVersion = "0.1.0";
    public const string HostName = "DaVinci Resolve";

    private static readonly object Gate = new();
    private static string _state = "";

    /// <summary>
    /// Set when a panel file could not be replaced because the folder belongs to the elevated
    /// install. The library still gets written, but the state says the button is needed again so
    /// an updated panel never runs old code without anyone noticing.
    /// </summary>
    private static bool _filesStale;

    /// <summary>The last thing the Resolve panel pass did, for the Video Assets page.</summary>
    public static string State
    {
        get { lock (Gate) return _state; }
    }

    private static string ProgramData =>
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

    /// <summary>%PROGRAMDATA%\Blackmagic Design\DaVinci Resolve\Support\Workflow Integration Plugins.</summary>
    public static string PluginsRoot =>
        Path.Combine(ProgramData, "Blackmagic Design", "DaVinci Resolve", "Support", "Workflow Integration Plugins");

    public static string PanelFolder => Path.Combine(PluginsRoot, PanelId);

    /// <summary>Where the panel reads its library from. The Hub owns this folder.</summary>
    private static string DataFolder => Path.Combine(PanelFolder, "data");

    /// <summary>The panel files that ship next to the Hub exe.</summary>
    private static string SourceFolder => Path.Combine(AppContext.BaseDirectory, "Panel.Resolve");

    /// <summary>Blackmagic's bridge library, taken from the Resolve install and never from us.</summary>
    private static string BridgeFile => Path.Combine(PanelFolder, "WorkflowIntegration.node");

    /// <summary>True once the panel folder is on disk with its manifest, whatever the state of its data.</summary>
    public static bool Installed => File.Exists(Path.Combine(PanelFolder, "manifest.xml"));

    /// <summary>
    /// The button in the app. When the plugin folder is writable the pass runs right here; when
    /// it is not, this relaunches the Hub through Windows' single permission prompt and the
    /// elevated copy runs the same pass. Returns the state to show, and never throws.
    /// </summary>
    public static async Task<string> InstallAsync()
    {
        if (CanWrite())
        {
            return await Task.Run(() => { Ensure(); return State; });
        }

        return await Task.Run(Elevate);
    }

    private static string Elevate()
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe))
        {
            Log.Warn("Resolve panel: the Hub executable could not be found, so nothing was elevated");
            return "failed";
        }

        var result = ResultFile(Log.DataDirectory);
        try { if (File.Exists(result)) File.Delete(result); } catch (Exception) { }

        var startInfo = new ProcessStartInfo
        {
            FileName = exe,
            Arguments = $"--panel-resolve-install --state \"{Log.DataDirectory}\"",
            UseShellExecute = true,
            Verb = "runas"
        };

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                Log.Warn("Resolve panel: Windows did not start the elevated process");
                return "failed";
            }

            Log.Info($"Resolve panel: waiting for the elevated process (pid {process.Id})");
            if (!process.WaitForExit(5 * 60 * 1000))
            {
                Log.Warn("Resolve panel: the elevated install did not finish within five minutes");
                return "failed";
            }

            return ReadResult(result, "failed");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            Log.Info("Resolve panel: the permission prompt was cancelled");
            return "cancelled";
        }
        catch (Exception ex)
        {
            Log.Error("Resolve panel: the elevated install could not be started", ex);
            return "failed";
        }
    }

    /// <summary>
    /// The elevated copy: the same pass, run where the plugin folder is writable, then the data
    /// folder is opened to this machine's users so the Hub can keep the library current without
    /// asking for permission a second time.
    /// </summary>
    internal static int RunElevated(string stateDirectory)
    {
        try
        {
            Ensure();
            GrantDataFolder();
        }
        catch (Exception ex)
        {
            Log.Error("Resolve panel: the elevated install failed", ex);
        }

        try
        {
            var directory = string.IsNullOrWhiteSpace(stateDirectory) ? Log.DataDirectory : stateDirectory;
            Directory.CreateDirectory(directory);
            File.WriteAllText(ResultFile(directory), JsonSerializer.Serialize(new { state = State, message = "" }));
        }
        catch (Exception ex)
        {
            Log.Warn($"Resolve panel: the result could not be written ({ex.GetType().Name}: {ex.Message})");
        }

        return State == "installed" ? 0 : 1;
    }

    private static string ResultFile(string directory) => Path.Combine(directory, "panel-resolve-install.json");

    private static string ReadResult(string path, string fallback)
    {
        try
        {
            if (!File.Exists(path)) return fallback;
            var json = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(path));
            var state = json.TryGetProperty("state", out var value) ? value.GetString() ?? "" : "";
            return state.Length == 0 ? fallback : state;
        }
        catch (Exception ex)
        {
            Log.Warn($"Resolve panel: the elevated result could not be read ({ex.GetType().Name}: {ex.Message})");
            return fallback;
        }
    }

    /// <summary>The whole pass: detect Resolve, mirror the panel files, copy the bridge, hand the
    /// panel its library. Never throws.</summary>
    public static void Ensure()
    {
        lock (Gate)
        {
            try
            {
                if (!ResolveInstalled(out var hostVersion))
                {
                    _state = "not-installed";
                    Log.Info("Resolve panel: DaVinci Resolve is not on this machine, nothing to install");
                    return;
                }

                if (!Directory.Exists(SourceFolder) || !File.Exists(Path.Combine(SourceFolder, "manifest.xml")))
                {
                    _state = "no-files";
                    Log.Warn($"Resolve panel: the panel files are missing next to the Hub ({SourceFolder}), nothing installed");
                    return;
                }

                if (!CanWrite())
                {
                    _state = "needs-admin";
                    Log.Info($"Resolve panel: {PanelFolder} is not writable for this user; the install waits for the button");
                    return;
                }

                _filesStale = false;
                var filesChanged = SyncFiles();
                var bridgeCopied = EnsureBridge();

                var dataChanged = false;
                try { dataChanged = PanelInstall.WriteLibrary(DataFolder); }
                catch (Exception ex) { Log.Warn($"Resolve panel: the library could not be written ({ex.GetType().Name}: {ex.Message})"); }

                _state = !File.Exists(BridgeFile) ? "needs-bridge" : (_filesStale ? "needs-admin" : "installed");

                Log.Info($"Resolve panel: {_state} (files changed: {filesChanged}, bridge copied: {bridgeCopied}, data changed: {dataChanged}, host {hostVersion})");
            }
            catch (Exception ex)
            {
                _state = "failed";
                Log.Error("Resolve panel: the install pass failed", ex);
            }
        }
    }

    /// <summary>
    /// Is DaVinci Resolve installed, and which version? Read from the uninstall entries, which
    /// the Resolve installer writes, and confirmed against the folder it keeps in ProgramData.
    /// </summary>
    public static bool ResolveInstalled(out string version)
    {
        version = "";
        var found = false;

        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall is null) continue;

                foreach (var name in uninstall.GetSubKeyNames())
                {
                    using var entry = uninstall.OpenSubKey(name);
                    var display = entry?.GetValue("DisplayName") as string;
                    if (string.IsNullOrWhiteSpace(display)) continue;
                    if (display.IndexOf("DaVinci Resolve", StringComparison.OrdinalIgnoreCase) < 0) continue;

                    version = (entry?.GetValue("DisplayVersion") as string) ?? "";
                    found = true;
                    break;
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"Resolve panel: the registry could not be read for Resolve ({ex.GetType().Name}: {ex.Message})");
            }

            if (found) break;
        }

        // The uninstall entry is the honest signal, but Resolve also leaves its support folder
        // behind on every install, so a machine where only that is readable still counts.
        if (!found)
        {
            try
            {
                var support = Path.Combine(ProgramData, "Blackmagic Design", "DaVinci Resolve", "Support");
                if (Directory.Exists(support)) found = true;
            }
            catch (Exception)
            {
                // Nothing readable, which leaves the answer as it was.
            }
        }

        return found;
    }

    /// <summary>
    /// Can this user keep the panel up to date? The panel folder once it exists, the plugin
    /// folder before that. Checked by trying, so a read-only ProgramData answers honestly.
    /// </summary>
    private static bool CanWrite()
    {
        var probe = Installed ? DataFolder : PluginsRoot;
        while (!string.IsNullOrEmpty(probe) && !Directory.Exists(probe))
        {
            probe = Path.GetDirectoryName(probe) ?? "";
        }

        if (string.IsNullOrEmpty(probe)) return false;

        var test = Path.Combine(probe, "matbo-write-test-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
        try
        {
            File.WriteAllText(test, "probe");
            File.Delete(test);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Open the panel's data folder to this machine's users, so the Hub can rewrite the library
    /// on every start without a second permission prompt. The plugin files themselves stay as
    /// the elevated install left them.
    /// </summary>
    private static void GrantDataFolder()
    {
        try
        {
            Directory.CreateDirectory(DataFolder);

            var startInfo = new ProcessStartInfo
            {
                FileName = "icacls.exe",
                Arguments = $"\"{DataFolder}\" /grant *S-1-5-32-545:(OI)(CI)M /T /C /Q",
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(startInfo);
            process?.WaitForExit(30_000);
            Log.Info($"Resolve panel: the data folder was opened to this machine's users (exit {process?.ExitCode})");
        }
        catch (Exception ex)
        {
            Log.Warn($"Resolve panel: the data folder permissions could not be set ({ex.GetType().Name}: {ex.Message})");
        }
    }

    /// <summary>True when the panel folder already holds exactly the files that ship with this Hub.
    /// A file that cannot be replaced is logged and skipped, so a locked plugin file never stops
    /// the library from being written.</summary>
    private static bool SyncFiles()
    {
        var changed = false;

        try { Directory.CreateDirectory(PanelFolder); }
        catch (Exception ex)
        {
            Log.Warn($"Resolve panel: the plugin folder could not be created ({ex.GetType().Name}: {ex.Message})");
            return false;
        }

        foreach (var source in Directory.GetFiles(SourceFolder, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(SourceFolder, source);
            if (IsDataPath(relative)) continue;

            var target = Path.Combine(PanelFolder, relative);
            if (SameFile(new FileInfo(source), target)) continue;

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target) ?? PanelFolder);
                File.Copy(source, target, true);
                changed = true;
            }
            catch (Exception ex)
            {
                _filesStale = true;
                Log.Warn($"Resolve panel: {relative} could not be written ({ex.GetType().Name}: {ex.Message})");
            }
        }

        // A file this Hub used to ship and no longer does: taken away, unless it is the bridge
        // Blackmagic put there or something the panel wrote.
        foreach (var target in Directory.GetFiles(PanelFolder, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(PanelFolder, target);
            if (IsDataPath(relative)) continue;
            if (string.Equals(Path.GetFileName(target), "WorkflowIntegration.node", StringComparison.OrdinalIgnoreCase)) continue;
            if (File.Exists(Path.Combine(SourceFolder, relative))) continue;

            TryDelete(target);
            changed = true;
        }

        return changed;
    }

    private static bool SameFile(FileInfo source, string target)
    {
        try
        {
            var info = new FileInfo(target);
            return info.Exists
                && info.Length == source.Length
                && info.LastWriteTimeUtc == source.LastWriteTimeUtc;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Anything under the panel's own data folder belongs to the panel, never to the Hub's mirror.</summary>
    private static bool IsDataPath(string relative) =>
        relative.StartsWith("data" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
        || string.Equals(relative, "data", StringComparison.OrdinalIgnoreCase);

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex)
        {
            Log.Warn($"Resolve panel: {path} could not be removed ({ex.GetType().Name}: {ex.Message})");
        }
    }

    /// <summary>
    /// Put Blackmagic's WorkflowIntegration.node beside main.js. It ships with Resolve, not with
    /// the Hub, so it is taken from the developer package the Resolve install keeps, and a
    /// machine where that package was never installed is left with the panel asking for it
    /// rather than a broken plugin.
    /// </summary>
    private static bool EnsureBridge()
    {
        if (File.Exists(BridgeFile)) return false;

        var support = Path.Combine(ProgramData, "Blackmagic Design", "DaVinci Resolve", "Support");
        var candidate = Path.Combine(support, "Developer", "Workflow Integrations", "Examples", "SamplePlugin", "WorkflowIntegration.node");

        if (!File.Exists(candidate))
        {
            candidate = "";
            try
            {
                if (Directory.Exists(support))
                {
                    candidate = Directory.GetFiles(support, "WorkflowIntegration.node", SearchOption.AllDirectories)
                        .FirstOrDefault() ?? "";
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"Resolve panel: the Resolve folder could not be searched for the bridge ({ex.GetType().Name}: {ex.Message})");
            }
        }

        if (candidate.Length == 0 || !File.Exists(candidate))
        {
            Log.Warn("Resolve panel: WorkflowIntegration.node was not found in the Resolve install; the panel will ask for it until it is there");
            return false;
        }

        try
        {
            Directory.CreateDirectory(PanelFolder);
            File.Copy(candidate, BridgeFile, true);
            Log.Info($"Resolve panel: WorkflowIntegration.node copied from {candidate}");
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"Resolve panel: WorkflowIntegration.node could not be copied ({ex.GetType().Name}: {ex.Message})");
            return false;
        }
    }
}
