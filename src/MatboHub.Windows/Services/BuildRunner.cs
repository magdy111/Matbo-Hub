using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MatboHub.Models;

namespace MatboHub.Services;

public enum BuildStepState
{
    Waiting,
    Running,
    Done,
    Failed,
    Skipped
}

public sealed class BuildResult
{
    public bool Ok { get; init; }
    public bool Cancelled { get; init; }
    public string Message { get; init; } = "";
    public string Version { get; init; } = "";
    public string ZipPath { get; init; } = "";
    public string Sha256 { get; init; } = "";
    public long ZipSize { get; init; }
    public string ExePath { get; init; } = "";
    public string LogPath { get; init; } = "";
    public string FailedStep { get; init; } = "";
    public int Warnings { get; init; }
    public int Errors { get; init; }
    public TimeSpan Elapsed { get; init; }
}

/// <summary>
/// The five steps the page draws: read the project, restore, build, package, register.
/// Nothing here needs administrator rights until the last step, which installs through the
/// same path a downloaded update uses.
/// </summary>
public sealed class BuildRunner
{
    public static readonly string[] StepNames = { "Read project", "Restore", "Build", "Package", "Register" };

    private readonly BuildProject _original;
    private BuildProject _project;
    private string _logPath = "";
    private int _warnings;
    private int _errors;

    public BuildRunner(BuildProject project)
    {
        _original = project;
        _project = project;
    }

    public event Action<int, BuildStepState>? StepChanged;

    /// <summary>Raised for every line of output, already stamped with the local time.</summary>
    public event Action<string, string>? LineAdded;

    public event Action<int, int>? CountsChanged;

    public BuildResult Last { get; private set; } = new();

    public async Task<BuildResult> RunAsync(CancellationToken token)
    {
        var started = DateTimeOffset.Now;
        var version = string.IsNullOrWhiteSpace(_project.Version) ? "0.0.0" : _project.Version.Trim();
        _logPath = BuildStore.LogPathFor(_project.Id, version);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_logPath) ?? BuildStore.Root);
        }
        catch (Exception ex)
        {
            Log.Warn($"Builder: could not make the log folder ({ex.Message})");
        }

        Log.Info($"Builder: starting {_project.Id} from {_project.Folder}");

        // 1. Read project
        Set(0, BuildStepState.Running);
        Write($"Reading {_project.Folder}");

        var (fresh, error) = BuildManifest.Read(_original.Folder);
        if (fresh is null)
        {
            return Fail(0, error, started, token);
        }

        _project = fresh;
        version = string.IsNullOrWhiteSpace(_project.Version) ? "0.0.0" : _project.Version.Trim();
        _logPath = BuildStore.LogPathFor(_project.Id, version);
        Write($"Read {BuildManifest.FileName}  id={_project.Id}  version={version}");
        if (_project.UsedDotNetDefault) Write("No hubbuild.json, using the .NET default");
        Set(0, BuildStepState.Done);

        if (token.IsCancellationRequested) return Cancel(started);

        // 2. Restore
        Set(1, BuildStepState.Running);
        var csproj = FindCsproj(_project);
        if (csproj is null)
        {
            Write("No .NET project here, restore is part of the build command");
            Set(1, BuildStepState.Skipped);
        }
        else
        {
            var sdk = await RunAsync(DotnetSdk.Exe, "--version", _project.Folder, token);
            if (sdk.Cancelled) return Cancel(started);
            Write($"dotnet --version  {sdk.FirstLine}");

            var restore = await RunAsync(DotnetSdk.Exe, $"restore \"{csproj}\"", _project.Folder, token);
            if (restore.Cancelled) return Cancel(started);
            if (restore.ExitCode != 0) return Fail(1, $"Restore failed · exit code {restore.ExitCode}", started, token);
            Set(1, BuildStepState.Done);
        }

        if (token.IsCancellationRequested) return Cancel(started);

        // 3. Build
        Set(2, BuildStepState.Running);
        Write($"Running: {_project.BuildCommand}");
        var build = await RunCommandLineAsync(_project.BuildCommand, _project.WorkingDirectory, token);
        if (build.Cancelled) return Cancel(started);
        if (build.ExitCode != 0)
        {
            return Fail(2, $"Build failed · exit code {build.ExitCode}", started, token);
        }

        Set(2, BuildStepState.Done);

        if (token.IsCancellationRequested) return Cancel(started);

        // 4. Package
        Set(3, BuildStepState.Running);
        if (!Directory.Exists(_project.OutputDirectory))
        {
            return Fail(3, $"The build finished but there is nothing at {_project.OutputDirectory}", started, token);
        }

        var files = Directory.EnumerateFiles(_project.OutputDirectory, "*", SearchOption.AllDirectories).ToList();
        if (files.Count == 0)
        {
            return Fail(3, "The output folder is empty", started, token);
        }

        var exe = ResolveExe(_project, files);
        if (exe is null)
        {
            return Fail(3, $"No exe named {_project.ExeName} in the output", started, token);
        }

        // A version that comes from the built exe can only be read now.
        if (string.Equals(_project.Version, "exe", StringComparison.OrdinalIgnoreCase))
        {
            version = ReadExeVersion(exe);
            Write($"Version from the built exe: {version}");
        }

        var staging = BuildStore.StagingFolder(_project.Id, version);
        Directory.CreateDirectory(staging);
        var zipPath = Path.Combine(staging, $"{_project.Id}-win-x64-{version}.zip");
        if (File.Exists(zipPath)) File.Delete(zipPath);

        try
        {
            ZipFile.CreateFromDirectory(_project.OutputDirectory, zipPath, CompressionLevel.Optimal, false);
        }
        catch (Exception ex)
        {
            return Fail(3, $"Could not zip the output: {ex.Message}", started, token);
        }

        var zipSize = new FileInfo(zipPath).Length;
        var sha = ComputeSha256(zipPath);
        Write($"Packaged {files.Count} files into {Path.GetFileName(zipPath)}");
        Write($"{zipSize:N0} bytes  sha256 {sha}");
        Set(3, BuildStepState.Done);

        if (token.IsCancellationRequested) return Cancel(started);

        // 5. Register: the app appears in the Hub's list, then installs the way a downloaded
        // release does, and starts if the project asked for it.
        Set(4, BuildStepState.Running);
        LocalCatalog.Upsert(new LocalApp
        {
            Id = _project.Id,
            Name = _project.Name,
            Description = _project.Description,
            IconPath = _project.IconPath,
            Version = version,
            Folder = _project.Folder,
            BuiltAt = DateTimeOffset.Now.ToString("o"),
            Duration = FormatDuration(DateTimeOffset.Now - started)
        });
        Write($"{_project.Name} {version} added to the Hub's app list");

        Write("Installing under Program Files...");
        var install = await InstallService.RequestInstallAsync(_project.Id, version, zipPath, sha);
        if (install.Cancelled)
        {
            return Fail(4, "Install cancelled at the Windows permission prompt", started, token);
        }

        if (!install.Ok)
        {
            return Fail(4, $"Install failed: {install.Message}", started, token);
        }

        Write($"Installed in {install.Folder}");
        ShortcutService.EnsureApp(_project.Name, install.ExePath);
        InstalledAppsService.Sync();
        Set(4, BuildStepState.Done);

        if (_project.LaunchAfterInstall && !string.IsNullOrEmpty(install.ExePath))
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = install.ExePath, UseShellExecute = true, WorkingDirectory = install.Folder });
                Write($"Launched {Path.GetFileName(install.ExePath)}");
            }
            catch (Exception ex)
            {
                Write($"Installed, but it did not start: {ex.Message}");
            }
        }

        var elapsed = DateTimeOffset.Now - started;
        Write($"Done in {FormatDuration(elapsed)}");

        BuildStore.ClearFailure();
        Last = new BuildResult
        {
            Ok = true,
            Message = "Built",
            Version = version,
            ZipPath = zipPath,
            Sha256 = sha,
            ZipSize = zipSize,
            ExePath = install.ExePath,
            LogPath = _logPath,
            Warnings = _warnings,
            Errors = _errors,
            Elapsed = elapsed
        };

        Log.Info($"Builder: {_project.Id} {version} built in {FormatDuration(elapsed)}");
        return Last;
    }

    private BuildResult Fail(int step, string message, DateTimeOffset started, CancellationToken token)
    {
        Set(step, BuildStepState.Failed);
        Write(message);
        var elapsed = DateTimeOffset.Now - started;

        BuildStore.SaveFailure(new BuildFailure
        {
            ProjectId = _project.Id,
            ProjectName = _project.Name,
            Step = step >= 0 && step < StepNames.Length ? StepNames[step] : "",
            Message = message,
            LogPath = _logPath,
            At = DateTimeOffset.Now.ToString("o"),
            Duration = FormatDuration(elapsed)
        });

        Log.Warn($"Builder: {_project.Id} failed at {message}");
        Last = new BuildResult
        {
            Ok = false,
            Message = message,
            Version = _project.Version,
            LogPath = _logPath,
            FailedStep = step >= 0 && step < StepNames.Length ? StepNames[step] : "",
            Warnings = _warnings,
            Errors = _errors,
            Elapsed = elapsed
        };

        return Last;
    }

    private BuildResult Cancel(DateTimeOffset started)
    {
        Write("Cancelled");
        var elapsed = DateTimeOffset.Now - started;
        Last = new BuildResult
        {
            Ok = false,
            Cancelled = true,
            Message = "Cancelled",
            LogPath = _logPath,
            Warnings = _warnings,
            Errors = _errors,
            Elapsed = elapsed
        };

        return Last;
    }

    private void Set(int step, BuildStepState state) => StepChanged?.Invoke(step, state);

    /// <summary>Every line goes to the page and to the log file as it happens, so a crash loses nothing.</summary>
    private void Write(string text)
    {
        var time = DateTimeOffset.Now.ToString("HH:mm:ss");
        LineAdded?.Invoke(time, text);

        if (text.Contains(" warning ", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("warning ", StringComparison.OrdinalIgnoreCase))
        {
            _warnings++;
        }

        if (text.Contains(" error ", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("error ", StringComparison.OrdinalIgnoreCase))
        {
            _errors++;
        }

        CountsChanged?.Invoke(_warnings, _errors);

        try
        {
            if (!string.IsNullOrEmpty(_logPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_logPath) ?? BuildStore.Root);
                File.AppendAllText(_logPath, $"{time}  {text}{Environment.NewLine}");
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Builder: could not write the log ({ex.Message})");
        }
    }

    private async Task<(int ExitCode, bool Cancelled, string FirstLine)> RunAsync(string fileName, string arguments, string workingDirectory, CancellationToken token)
    {
        var output = new StringBuilder();
        var result = await RunProcessAsync(fileName, arguments, workingDirectory, token, line =>
        {
            Write(line);
            if (output.Length < 200) output.AppendLine(line);
        });

        return (result.ExitCode, result.Cancelled, output.ToString().Split('\n').FirstOrDefault(l => l.Trim().Length > 0)?.Trim() ?? "");
    }

    private async Task<(int ExitCode, bool Cancelled)> RunCommandLineAsync(string command, string workingDirectory, CancellationToken token)
    {
        var result = await RunProcessAsync("cmd.exe", "/d /c " + command, workingDirectory, token, Write);
        return (result.ExitCode, result.Cancelled);
    }

    private async Task<(int ExitCode, bool Cancelled)> RunProcessAsync(
        string fileName,
        string arguments,
        string workingDirectory,
        CancellationToken token,
        Action<string> onLine)
    {
        var info = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            WorkingDirectory = string.IsNullOrEmpty(workingDirectory) ? _project.Folder : workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        info.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        info.Environment["DOTNET_NOLOGO"] = "1";
        info.Environment["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1";

        using var process = new Process { StartInfo = info };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) onLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) onLine(e.Data); };

        try
        {
            if (!process.Start())
            {
                Write($"Windows did not start {fileName}");
                return (-1, false);
            }
        }
        catch (Exception ex)
        {
            Write($"Could not run {fileName}: {ex.Message}");
            return (-1, false);
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(token);
        }
        catch (OperationCanceledException)
        {
            Stop(process);
            return (-1, true);
        }

        return (process.ExitCode, false);
    }

    /// <summary>The whole tree, because dotnet starts compilers of its own that outlive it.</summary>
    private void Stop(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                Write("Stopping the build...");
                process.Kill(entireProcessTree: true);
                process.WaitForExit(10000);
            }
        }
        catch (Exception ex)
        {
            Write($"Could not stop it cleanly: {ex.Message}");
        }
    }

    private static string? FindCsproj(BuildProject project)
    {
        try
        {
            return Directory.EnumerateFiles(project.WorkingDirectory, "*.csproj", SearchOption.TopDirectoryOnly)
                .Concat(Directory.EnumerateFiles(project.Folder, "*.csproj", SearchOption.TopDirectoryOnly))
                .FirstOrDefault();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string? ResolveExe(BuildProject project, System.Collections.Generic.List<string> files)
    {
        var wanted = string.IsNullOrWhiteSpace(project.ExeName) ? project.Id + ".exe" : project.ExeName;
        return files.FirstOrDefault(f => string.Equals(Path.GetFileName(f), wanted, StringComparison.OrdinalIgnoreCase))
               ?? files.FirstOrDefault(f => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
    }

    private static string ReadExeVersion(string exePath)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(exePath);
            var version = info.ProductVersion ?? info.FileVersion ?? "";
            return string.IsNullOrWhiteSpace(version) ? "0.0.0" : version.Trim();
        }
        catch (Exception)
        {
            return "0.0.0";
        }
    }

    private static string ComputeSha256(string path)
    {
        using var stream = File.OpenRead(path);
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
    }

    public static string FormatDuration(TimeSpan span)
    {
        if (span.TotalSeconds < 60) return $"{Math.Max(1, (int)span.TotalSeconds)} s";
        var minutes = (int)span.TotalMinutes;
        var seconds = span.Seconds;
        return $"{minutes} min {seconds:00} s";
    }
}
