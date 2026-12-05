using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace MatboHub.Services;

/// <summary>
/// What a start that failed leaves behind. It is written to startup-error.txt next to the short
/// line Log.Fatal adds, so one file answers: which exception, with which HRESULT, which Windows
/// App SDK and WinUI files this process really loaded, whether the XAML resources are beside the
/// exe, and what is in the app folder. Every step is guarded: this must never throw.
/// </summary>
public static class StartupDiagnostics
{
    public static void Write(Exception ex)
    {
        var sb = new StringBuilder();
        void Line(string s = "") => sb.AppendLine(s);

        Line("===== startup diagnostics " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " =====");
        Step(sb, "exception", () =>
        {
            Line("-- exception (ToString, includes every inner exception) --");
            Line(ex.ToString());
            Line("-- chain --");
            var depth = 0;
            for (Exception? e = ex; e is not null; e = e.InnerException, depth++)
            {
                var code = e is System.Runtime.InteropServices.ExternalException ext ? $" ErrorCode=0x{ext.ErrorCode:X8}" : "";
                Line($"[{depth}] {e.GetType().FullName} HRESULT=0x{e.HResult:X8}{code} :: {e.Message}");
            }
            if (ex is AggregateException agg)
            {
                foreach (var inner in agg.InnerExceptions) Line("aggregate member: " + inner);
            }
        });

        Step(sb, "environment", () =>
        {
            Line("-- environment --");
            Line($"OS: {Environment.OSVersion} 64-bit OS: {Environment.Is64BitOperatingSystem} 64-bit process: {Environment.Is64BitProcess}");
            Line($".NET: {Environment.Version} ({System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription})");
            Line($"Exe: {Environment.ProcessPath}");
            Line($"App folder: {AppContext.BaseDirectory}");
            Line($"Self-contained .NET (hostfxr beside exe): {File.Exists(Path.Combine(AppContext.BaseDirectory, "hostfxr.dll"))}, coreclr.dll beside exe: {File.Exists(Path.Combine(AppContext.BaseDirectory, "coreclr.dll"))}");
            Line($"Windows App SDK self-contained (Microsoft.WindowsAppRuntime.dll beside exe): {File.Exists(Path.Combine(AppContext.BaseDirectory, "Microsoft.WindowsAppRuntime.dll"))}");
            foreach (var name in new[] { "MICROSOFT_WINDOWSAPPRUNTIME_BASE_DIRECTORY", "DOTNET_ROOT", "DOTNET_gcServer", "PROCESSOR_ARCHITECTURE" })
            {
                Line($"env {name} = {Environment.GetEnvironmentVariable(name) ?? "(not set)"}");
            }
        });

        Step(sb, "files beside exe", () =>
        {
            Line("-- files beside the exe --");
            var dir = AppContext.BaseDirectory;
            foreach (var name in new[] { "MatboHub.exe", "MatboHub.dll", "resources.pri", "MatboHub.pri", "Microsoft.UI.Xaml.dll", "Microsoft.ui.xaml.dll", "Microsoft.WindowsAppRuntime.dll", "Microsoft.WindowsAppRuntime.Bootstrap.dll", "Microsoft.WinUI.dll", "WinRT.Runtime.dll", "app.manifest" })
            {
                var path = Path.Combine(dir, name);
                Line($"{name}: {(File.Exists(path) ? "present, " + new FileInfo(path).Length + " bytes" : "MISSING")}");
            }
            // The compiled XAML (.xbf) is normally packed inside the .pri, so loose .xbf files are
            // not expected. Look for the names inside resources.pri to see they were compiled in.
            var loose = Directory.EnumerateFiles(dir, "*.xbf", SearchOption.AllDirectories).Count();
            Line($"loose .xbf files beside the exe: {loose}");
            foreach (var pri in new[] { "resources.pri", "MatboHub.pri" })
            {
                var priPath = Path.Combine(dir, pri);
                if (!File.Exists(priPath)) continue;
                var text = Encoding.ASCII.GetString(File.ReadAllBytes(priPath));
                foreach (var xbf in new[] { "App.xbf", "MainWindow.xbf", "HomePage.xbf", "AppsPage.xbf", "SettingsPage.xbf", "Tokens.xbf" })
                {
                    Line($"{pri} mentions {xbf}: {text.Contains(xbf, StringComparison.Ordinal)}");
                }
            }
            Line("-- app folder listing --");
            var files = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            Line($"{files.Count} files");
            foreach (var f in files.Take(600))
            {
                Line($"{Path.GetRelativePath(dir, f)}  {new FileInfo(f).Length}");
            }
            if (files.Count > 600) Line("... list cut at 600 files");
        });

        Step(sb, "loaded modules", () =>
        {
            Line("-- native modules this process loaded (Microsoft / WinUI / XAML / runtime) --");
            foreach (ProcessModule m in Process.GetCurrentProcess().Modules)
            {
                var n = m.ModuleName ?? "";
                if (n.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) ||
                    n.Contains("xaml", StringComparison.OrdinalIgnoreCase) ||
                    n.Contains("WinUI", StringComparison.OrdinalIgnoreCase) ||
                    n.Contains("WindowsAppRuntime", StringComparison.OrdinalIgnoreCase) ||
                    n.StartsWith("coreclr", StringComparison.OrdinalIgnoreCase) ||
                    n.StartsWith("hostfxr", StringComparison.OrdinalIgnoreCase) ||
                    n.StartsWith("MRM", StringComparison.OrdinalIgnoreCase) ||
                    n.StartsWith("dcomp", StringComparison.OrdinalIgnoreCase))
                {
                    var v = "";
                    try { v = m.FileVersionInfo.ProductVersion ?? m.FileVersionInfo.FileVersion ?? ""; } catch { }
                    Line($"{n}  {v}  {m.FileName}");
                }
            }
        });

        Step(sb, "managed assemblies", () =>
        {
            Line("-- managed assemblies loaded (WinUI / Windows App SDK / WinRT) --");
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies().OrderBy(a => a.GetName().Name))
            {
                var n = a.GetName();
                if (n.Name is null) continue;
                if (n.Name.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase) ||
                    n.Name.StartsWith("WinRT", StringComparison.OrdinalIgnoreCase) ||
                    n.Name.Equals("MatboHub", StringComparison.OrdinalIgnoreCase))
                {
                    string location;
                    try { location = a.Location; } catch { location = "?"; }
                    Line($"{n.Name} {n.Version}  {location}");
                }
            }
        });

        Line();
        try
        {
            Directory.CreateDirectory(Log.DataDirectory);
            File.AppendAllText(Log.StartupErrorFile, sb.ToString());
            Log.Info("Startup diagnostics written to " + Log.StartupErrorFile);
        }
        catch
        {
            // nothing more can be done
        }
    }

    private static void Step(StringBuilder sb, string name, Action body)
    {
        try
        {
            body();
        }
        catch (Exception e)
        {
            sb.AppendLine($"(diagnostic step '{name}' failed: {e.GetType().Name}: {e.Message})");
        }
    }
}
