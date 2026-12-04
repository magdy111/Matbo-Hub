using System;
using System.IO;
using System.Threading.Tasks;
using AppsHub.Services;
using Microsoft.UI.Xaml;

namespace AppsHub;

public partial class App : Application
{
    private static bool _shuttingDown;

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
            if (TryRunElevatedInstall())
            {
                return;
            }

            LogStartupInfo();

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

            Updates.StateChanged += (_, _) => Tray?.SetTooltip(Updates.UpdateCount > 0
                ? $"AppsHub - {Updates.UpdateCount} update(s) available"
                : $"AppsHub - {Updates.StatusText}");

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
        Environment.Exit(result.Ok ? 0 : 1);
        return true;
    }

    private static void LogStartupInfo()
    {
        Log.Info($"AppsHub 0.1.14 starting");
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
