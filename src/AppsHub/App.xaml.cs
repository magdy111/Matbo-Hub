using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AppsHub.Services;
using Microsoft.UI.Xaml;

namespace AppsHub;

public partial class App : Application
{
    private static bool _shuttingDown;
    private static Mutex? _instanceMutex;

    public static MainWindow? Main { get; private set; }
    public static TrayIcon? Tray { get; private set; }
    public static UpdateService Updates { get; } = new();

    public App()
    {
        ApplyStateOverride(Environment.GetCommandLineArgs());
        Log.Info("App: constructor, loading application resources");
        try
        {
            InitializeComponent();
            Log.Info("App: application resources loaded");
        }
        catch (Exception ex)
        {
            Log.Fatal("The application resources could not be loaded", ex);
            Environment.Exit(1);
            return;
        }

        UnhandledException += (_, e) =>
        {
            Log.Fatal("An unhandled exception stopped AppsHub", e.Exception);
            e.Handled = true;
            Environment.Exit(1);
        };

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.Fatal("An unhandled exception stopped AppsHub", e.ExceptionObject as Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            if (TryRunHelperModes())
            {
                return;
            }

            if (TryRunElevatedInstall())
            {
                return;
            }

            LogStartupInfo();

            // Before the single-instance wait, not after: the copy that started this one is
            // holding the mutex and waiting for this line. Confirming later would leave both
            // copies waiting on each other and roll back a perfectly good update.
            HealthWatch.ConfirmStarted("appshub", InstallService.RunningVersion("appshub"));

            if (!TakeSingleInstance())
            {
                Log.Info("OnLaunched: another copy of the Hub is already running, this one exits");
                Environment.Exit(0);
                return;
            }

            InstallService.AdoptIfInstallerCopy("appshub");

            // Repaired on every start, not only after an install, so a shortcut that was
            // deleted or left pointing at an old version fixes itself with nobody asked.
            ShortcutService.Ensure();

            // Best effort, on a background thread: old version folders and leftover
            // downloads. Failing here changes nothing about the start.
            _ = Task.Run(() => Housekeeping.Run("appshub"));

            Log.Info("OnLaunched: creating the window");
            Main = new MainWindow();
            Log.Info("OnLaunched: window created");

            Main.Activate();
            Log.Info("OnLaunched: window activated");

            Log.Info("OnLaunched: creating the tray icon");
            Tray = new TrayIcon();
            Tray.OpenRequested += (_, _) => ShowMainWindow();
            Tray.CheckRequested += async (_, _) => await Updates.CheckAsync(force: true);
            Tray.ExitRequested += (_, _) => Shutdown();
            Tray.Show("AppsHub - Windows apps");
            Log.Info("OnLaunched: tray icon done");

            Updates.StateChanged += (_, _) =>
            {
                Tray?.SetTooltip(Updates.UpdateCount > 0
                    ? $"AppsHub - {Updates.UpdateCount} update(s) available"
                    : $"AppsHub - {Updates.StatusText}");
                Tray?.SetUpdateAvailable(Updates.UpdateCount > 0);
            };

            Updates.Start();
            Log.Info("OnLaunched: done");
        }
        catch (Exception ex)
        {
            Log.Fatal("AppsHub could not start", ex);
            Environment.Exit(1);
        }
    }


    /// <summary>
    /// One Hub per user session. A copy started by the update hand-off waits for the old one
    /// to let go, so the two never overlap and no second window or stray tray icon appears.
    /// If the lock cannot be taken at all, the app starts anyway rather than refusing to run.
    /// </summary>
    private static bool TakeSingleInstance()
    {
        try
        {
            _instanceMutex = new Mutex(false, @"Local\AppsHub.SingleInstance");
            var wait = HasRelaunchFlag() ? TimeSpan.FromSeconds(30) : TimeSpan.Zero;

            try
            {
                if (_instanceMutex.WaitOne(wait))
                {
                    Log.Info("Single instance: this copy owns the Hub");
                    return true;
                }
            }
            catch (AbandonedMutexException)
            {
                Log.Info("Single instance: the previous copy did not let go cleanly, taking over");
                return true;
            }

            return false;
        }
        catch (Exception ex)
        {
            Log.Warn($"Single instance: the check failed, starting anyway ({ex.Message})");
            return true;
        }
    }

    private static bool HasRelaunchFlag()
    {
        var args = Environment.GetCommandLineArgs();
        return Array.Exists(args, a => a.Equals("--relaunch", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Starts the newly installed copy, waits for it to say it came up, and either steps
    /// aside or puts this version back. Deliberately unelevated with UseShellExecute off:
    /// the install ran elevated, but the window the person uses must not be an
    /// administrator window. A null result means the new copy started and this one is
    /// closing; anything else is the one line to show when it did not.
    /// </summary>
    public static async Task<string?> RelaunchAndWatchAsync(
        string? exePath,
        string id,
        string newVersion,
        string previousVersion)
    {
        if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
        {
            Log.Warn($"Relaunch: there is no exe at '{exePath}'");
            return $"The new version is not on disk, so nothing was started. You are still on {previousVersion}.";
        }

        // Written before the new copy starts, so a copy that confirms itself instantly is
        // still seen as confirmed.
        HealthWatch.Write(id, newVersion, previousVersion);

        using var process = StartNewCopy(exePath);
        if (process is null)
        {
            HealthWatch.Clear();
            return $"Windows would not start {newVersion}. You are still on {previousVersion}.";
        }

        // Out of sight but alive: the tray stays, the window goes, so the person sees one
        // Hub at a time instead of two windows during the hand-off.
        Main?.HideForUpdate();

        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(500);

            if (HealthWatch.Read() is null)
            {
                Log.Info($"Relaunch: {newVersion} confirmed it started, closing {previousVersion}");
                Shutdown();
                return null;
            }

            if (process.HasExited)
            {
                Log.Warn($"Relaunch: {newVersion} exited with code {process.ExitCode} before confirming");
                break;
            }
        }

        // The new copy never confirmed. Stay on this one and say so in one line.
        HealthWatch.Clear();
        InstallService.SetPointer(id, previousVersion);
        ShortcutService.PointAt(Environment.ProcessPath);
        Main?.ShowAfterFailedUpdate();

        Log.Warn($"Relaunch: {newVersion} did not start, staying on {previousVersion}");
        return $"{newVersion} did not start. You are still on {previousVersion}.";
    }

    private static Process? StartNewCopy(string exePath)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = "--relaunch",
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? ""
            };

            var process = Process.Start(startInfo);
            if (process is null)
            {
                Log.Warn("Relaunch: Windows did not start the new copy");
                return null;
            }

            Log.Info($"Relaunch: started {exePath} (pid {process.Id})");
            return process;
        }
        catch (Exception ex)
        {
            Log.Warn($"Relaunch: the new copy did not start ({ex.Message})");
            return null;
        }
    }

    /// <summary>
    /// The elevated install instance is told which folder to keep its state in, so the record
    /// lands in the profile of the person who started the install even when Windows runs the
    /// elevated process under another administrator account.
    /// </summary>
    private static void ApplyStateOverride(string[] args)
    {
        var install = Array.FindIndex(args, x => x.Equals("--install", StringComparison.OrdinalIgnoreCase));
        if (install < 0) return;

        var state = Array.FindIndex(args, x => x.Equals("--state", StringComparison.OrdinalIgnoreCase));
        if (state < 0 || args.Length < state + 2) return;

        var folder = args[state + 1];
        if (!string.IsNullOrWhiteSpace(folder))
        {
            Log.DataDirectoryOverride = folder;
        }
    }

    /// <summary>
    /// The elevated instance of this same exe starts with "--install id version zip sha256",
    /// does the work with no window, writes a small result file, and exits. Nothing else
    /// in the app runs in that mode.
    /// </summary>
    /// <summary>
    /// Two ways of running with no window at all: as the elevated helper, and as the one-time
    /// registration the setup exe calls so the first update never shows a prompt.
    /// </summary>
    private static bool TryRunHelperModes()
    {
        var args = Environment.GetCommandLineArgs();

        if (args.Any(a => a.Equals("--helper-serve", StringComparison.OrdinalIgnoreCase)))
        {
            Log.Info("Helper: running as the elevated helper");
            var code = HelperServer.Run(idleMinutes: 360);
            Environment.Exit(code);
            return true;
        }

        if (args.Any(a => a.Equals("--helper-register", StringComparison.OrdinalIgnoreCase)))
        {
            var exe = Environment.ProcessPath ?? "";
            var ok = HelperTask.Register(exe, out var message);
            Log.Info($"Helper register: ok={ok} {message}");

            if (ok)
            {
                HelperTask.Start(out var started);
                Log.Info($"Helper register: start {started}");
            }

            Environment.Exit(ok ? 0 : 1);
            return true;
        }

        return false;
    }

    private static bool TryRunElevatedInstall()
    {
        var args = Environment.GetCommandLineArgs();
        var index = Array.FindIndex(args, a => a.Equals("--install", StringComparison.OrdinalIgnoreCase));
        if (index < 0) return false;

        if (args.Length < index + 5)
        {
            Log.Error("Elevated install: not enough arguments");
            Environment.Exit(2);
            return true;
        }

        var id = args[index + 1];
        var version = args[index + 2];
        var zipPath = args[index + 3];
        var sha256 = args[index + 4];

        Log.Info($"Elevated install: {id} {version} from {zipPath}");
        InstallResult result;
        try
        {
            result = InstallService.ExecuteElevated(id, version, zipPath, sha256);
        }
        catch (Exception ex)
        {
            Log.Fatal("Elevated install failed", ex, showBox: false);
            result = new InstallResult { Message = ex.Message };
        }

        InstallService.WriteResultFile(result);
        Log.Info($"Elevated install finished: ok={result.Ok} {result.Message}");

        // This copy is already elevated, so registering the helper here costs nothing and
        // means the update after this one does not ask for permission at all.
        if (result.Ok && string.Equals(id, "appshub", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrEmpty(result.ExePath))
        {
            var registered = HelperTask.Register(result.ExePath, out var message);
            Log.Info($"Elevated install: helper registration ok={registered} {message}");

            if (registered)
            {
                HelperTask.Start(out var started);
                Log.Info($"Elevated install: helper start {started}");
            }
        }

        Environment.Exit(result.Ok ? 0 : 1);
        return true;
    }

    private static void LogStartupInfo()
    {
        Log.Info($"AppsHub 0.1.16.1 starting");
        Log.Info($"OS: {Environment.OSVersion} (64-bit process: {Environment.Is64BitProcess})");
        Log.Info($".NET: {Environment.Version}");
        Log.Info($"App folder: {AppContext.BaseDirectory}");

        foreach (var name in new[] { "Microsoft.WindowsAppRuntime.dll", "Microsoft.ui.xaml.dll", "AppsHub.dll", "resources.pri" })
        {
            var path = Path.Combine(AppContext.BaseDirectory, name);
            Log.Info($"{name}: {(File.Exists(path) ? "present" : "MISSING")}");
        }
    }

    public static void ShowMainWindow()
    {
        if (Main is null) return;
        Main.Activate();
    }

    public static void Shutdown()
    {
        if (_shuttingDown) return;
        _shuttingDown = true;

        Log.Info("AppsHub shutting down");
        try
        {
            _instanceMutex?.ReleaseMutex();
        }
        catch (Exception)
        {
            // not owned here, nothing to release
        }

        try
        {
            Updates.Stop();
            Tray?.Dispose();
            Tray = null;
        }
        catch (Exception ex)
        {
            Log.Error("Cleanup during shutdown failed", ex);
        }

        try
        {
            Current?.Exit();
        }
        catch (Exception ex)
        {
            Log.Error("Application.Exit failed", ex);
        }

        // The UI loop can keep a hidden window alive after Exit(); a tray app must really go.
        Environment.Exit(0);
    }
}
