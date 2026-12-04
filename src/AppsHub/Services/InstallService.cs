using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using AppsHub.Models;

namespace AppsHub.Services;

public sealed class InstallResult
{
    public bool Ok { get; init; }
    public string Message { get; init; } = "";
    public string Folder { get; init; } = "";
    public string ExePath { get; init; } = "";
    public bool Cancelled { get; init; }
}

/// <summary>
/// Installs under C:\Program Files\AppsHub\apps\&lt;id&gt;\&lt;version&gt;, the way normal Windows
/// apps install. Version folders are written only by an elevated instance; the mutable
/// state (pointer, installed.json, logs) stays in the user's profile so rollback and
/// version checks never need a prompt.
/// </summary>
public static class InstallService
{
    public static string InstallRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "AppsHub");

    public static string AppRoot(string id) => Path.Combine(InstallRoot, "apps", id);

    public static string VersionFolder(string id, string version) => Path.Combine(AppRoot(id), version);

    private static string PointerFolder => Path.Combine(Log.DataDirectory, "pointers");

    private static string PointerFile(string id) => Path.Combine(PointerFolder, id + ".txt");

    private static string ResultFile => Path.Combine(Log.DataDirectory, "install-result.txt");

    public static string CurrentVersion(string id)
    {
        try
        {
            var pointer = PointerFile(id);
            return File.Exists(pointer) ? File.ReadAllText(pointer).Trim() : "";
        }
        catch (Exception ex)
        {
            Log.Warn($"Install: could not read the pointer for {id}: {ex.Message}");
            return "";
        }
    }

    /// <summary>
    /// Unelevated side: relaunch this same exe with "runas" so Windows shows its one
    /// permission prompt, wait for it, and read back what it did.
    /// </summary>
    public static InstallResult RequestInstall(string id, string version, string zipPath, string sha256)
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe) || !exe.EndsWith("AppsHub.exe", StringComparison.OrdinalIgnoreCase))
        {
            return new InstallResult { Message = "Could not find the Hub executable to elevate" };
        }

        try { if (File.Exists(ResultFile)) File.Delete(ResultFile); } catch { }

        var arguments =
            $"--install \"{id}\" \"{version}\" \"{zipPath}\" \"{sha256}\" --state \"{Log.DataDirectory}\"";
        var startInfo = new ProcessStartInfo
        {
            FileName = exe,
            Arguments = arguments,
            UseShellExecute = true,
            Verb = "runas"
        };

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return new InstallResult { Message = "Windows did not start the elevated process" };
            }

            Log.Info($"Install: waiting for the elevated process (pid {process.Id})");
            if (!process.WaitForExit(10 * 60 * 1000))
            {
                return new InstallResult { Message = "The elevated install did not finish within ten minutes" };
            }

            Log.Info($"Install: elevated process exited with {process.ExitCode}");
            return ReadResultFile();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            Log.Info("Install: the user cancelled the permission prompt");
            return new InstallResult { Cancelled = true, Message = "The install was cancelled at the Windows permission prompt" };
        }
        catch (Exception ex)
        {
            Log.Error("Install: could not start the elevated process", ex);
            return new InstallResult { Message = $"Could not start the elevated install: {ex.Message}" };
        }
    }

    /// <summary>
    /// Elevated side: runs in the elevated instance of the same exe, with no window.
    /// It re-checks the hash itself, because the file passed on the command line has
    /// been sitting in a temp folder the unelevated process could also write to.
    /// </summary>
    public static InstallResult ExecuteElevated(string id, string version, string zipPath, string expectedSha)
    {
        try
        {
            if (!File.Exists(zipPath))
            {
                return new InstallResult { Message = $"The downloaded file is gone: {zipPath}" };
            }

            var actual = ComputeSha256(zipPath);
            if (string.IsNullOrEmpty(expectedSha) || !string.Equals(actual, expectedSha, StringComparison.OrdinalIgnoreCase))
            {
                Log.Warn($"Install: hash changed before install. expected {expectedSha}, got {actual}");
                return new InstallResult { Message = "The file changed after it was checked, so it was not installed" };
            }

            var root = AppRoot(id);
            Directory.CreateDirectory(root);

            var target = VersionFolder(id, version);
            if (Directory.Exists(target))
            {
                Log.Info($"Install: replacing the existing {id} {version} folder");
                Directory.Delete(target, true);
            }
            Directory.CreateDirectory(target);

            // .NET refuses entries that would land outside the target folder, so a
            // crafted zip cannot escape into the rest of the disk.
            ZipFile.ExtractToDirectory(zipPath, target);
            Log.Info($"Install: extracted into {target}");

            var exe = FindExe(target, id);
            if (exe is null)
            {
                Directory.Delete(target, true);
                return new InstallResult { Message = "The zip contains no .exe file" };
            }

            var all = InstalledStore.Load();
            all.TryGetValue(id, out var previous);
            var previousVersion = previous?.Version ?? "";

            Directory.CreateDirectory(PointerFolder);
            File.WriteAllText(PointerFile(id), version);

            all[id] = new InstalledApp
            {
                Version = version,
                Path = exe,
                Sha256 = actual,
                PreviousVersion = previousVersion,
                InstalledAt = DateTimeOffset.Now
            };
            InstalledStore.Save(all);

            PruneOldVersions(id, version, previousVersion);

            Log.Info($"Install: {id} {version} is now current, previous was '{previousVersion}'");
            return new InstallResult { Ok = true, Message = "Installed", Folder = target, ExePath = exe };
        }
        catch (UnauthorizedAccessException ex)
        {
            Log.Error($"Install: access denied for {id}", ex);
            return new InstallResult { Message = "Windows refused the write to Program Files" };
        }
        catch (Exception ex)
        {
            Log.Error($"Install failed for {id} {version}", ex);
            return new InstallResult { Message = $"Install failed: {ex.Message}" };
        }
    }

    /// <summary>
    /// The setup exe writes the app into apps\appshub\&lt;version&gt; and then starts it. This
    /// notices that, and records the install the same way the Hub records its own, without
    /// asking Windows for anything. It also repairs the pointer when a newer setup replaced
    /// an older version while the pointer still named the old one.
    /// </summary>
    public static bool AdoptIfInstallerCopy(string id)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return false;

            var folder = Path.GetDirectoryName(exe);
            if (string.IsNullOrEmpty(folder)) return false;
            folder = folder.TrimEnd(Path.DirectorySeparatorChar);

            var root = AppRoot(id).TrimEnd(Path.DirectorySeparatorChar);
            if (!folder.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var version = Path.GetFileName(folder);
            if (string.IsNullOrEmpty(version)) return false;

            var pointerVersion = CurrentVersion(id);
            if (string.Equals(pointerVersion, version, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var all = InstalledStore.Load();
            all.TryGetValue(id, out var previous);

            Directory.CreateDirectory(PointerFolder);
            File.WriteAllText(PointerFile(id), version);

            all[id] = new InstalledApp
            {
                Version = version,
                Path = exe,
                Sha256 = "",
                PreviousVersion = previous?.Version ?? "",
                InstalledAt = DateTimeOffset.Now
            };
            InstalledStore.Save(all);

            Log.Info($"Install: adopted the installed copy {version} at {folder}, pointer was '{pointerVersion}'");
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"Install: the installed copy could not be recorded: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Keeps the version the pointer names and the one a rollback would go to, and deletes
    /// every other version folder for this app. Runs inside the same elevated install, so
    /// it costs no extra prompt, and it is best effort: a file still in use, or a folder
    /// that will not go away, is logged and retried on the next install. Cleanup never
    /// turns a good install into a failed one.
    /// </summary>
    private static void PruneOldVersions(string id, string keepVersion, string keepPrevious)
    {
        try
        {
            var root = AppRoot(id);
            if (!Directory.Exists(root)) return;

            var runningFolder = "";
            var processPath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(processPath))
            {
                var directory = Path.GetDirectoryName(processPath);
                if (!string.IsNullOrEmpty(directory))
                {
                    runningFolder = directory.TrimEnd(Path.DirectorySeparatorChar);
                }
            }

            foreach (var folder in Directory.GetDirectories(root))
            {
                var name = Path.GetFileName(folder);
                if (string.Equals(name, keepVersion, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(keepPrevious) &&
                    string.Equals(name, keepPrevious, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(runningFolder) &&
                    string.Equals(folder.TrimEnd(Path.DirectorySeparatorChar), runningFolder, StringComparison.OrdinalIgnoreCase)) continue;

                try
                {
                    Directory.Delete(folder, true);
                    Log.Info($"Install: removed the old version folder {folder}");
                }
                catch (Exception ex)
                {
                    Log.Warn($"Install: {folder} could not be removed yet, next install will retry: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Install: old version cleanup was skipped: {ex.Message}");
        }
    }

    public static void WriteResultFile(InstallResult result)
    {
        try
        {
            Directory.CreateDirectory(Log.DataDirectory);
            File.WriteAllLines(ResultFile, new[]
            {
                result.Ok ? "OK" : "FAIL",
                result.Message ?? "",
                result.Folder ?? "",
                result.ExePath ?? ""
            });
        }
        catch (Exception ex)
        {
            Log.Error("Install: could not write the result file", ex);
        }
    }

    private static InstallResult ReadResultFile()
    {
        try
        {
            if (!File.Exists(ResultFile))
            {
                return new InstallResult { Message = "The elevated process left no result behind" };
            }

            var lines = File.ReadAllLines(ResultFile);
            var message = lines.Length > 1 ? lines[1] : "";
            if (lines.Length > 0 && lines[0] == "OK")
            {
                return new InstallResult
                {
                    Ok = true,
                    Message = message,
                    Folder = lines.Length > 2 ? lines[2] : "",
                    ExePath = lines.Length > 3 ? lines[3] : ""
                };
            }

            return new InstallResult { Message = string.IsNullOrWhiteSpace(message) ? "The elevated install failed" : message };
        }
        catch (Exception ex)
        {
            Log.Error("Install: could not read the result file", ex);
            return new InstallResult { Message = "Could not read the result of the elevated install" };
        }
    }

    /// <summary>
    /// Pointer switch only, so it needs no elevation: the version folders are already
    /// on disk and both are readable by the user.
    /// </summary>
    public static InstallResult Rollback(string id)
    {
        try
        {
            var all = InstalledStore.Load();
            if (!all.TryGetValue(id, out var state) || string.IsNullOrEmpty(state.PreviousVersion))
            {
                return new InstallResult { Message = "There is no earlier version to go back to" };
            }

            var folder = VersionFolder(id, state.PreviousVersion);
            if (!Directory.Exists(folder))
            {
                return new InstallResult { Message = $"The earlier version folder is gone: {folder}" };
            }

            var exe = FindExe(folder, id);
            if (exe is null)
            {
                return new InstallResult { Message = "The earlier version folder has no .exe file" };
            }

            var currentVersion = state.Version;
            Directory.CreateDirectory(PointerFolder);
            File.WriteAllText(PointerFile(id), state.PreviousVersion);

            state.PreviousVersion = currentVersion;
            state.Version = CurrentVersion(id);
            state.Path = exe;
            state.Sha256 = "";
            state.InstalledAt = DateTimeOffset.Now;
            all[id] = state;
            InstalledStore.Save(all);

            Log.Info($"Install: rolled {id} back to {state.Version}");
            return new InstallResult { Ok = true, Message = "Rolled back", Folder = folder, ExePath = exe };
        }
        catch (Exception ex)
        {
            Log.Error($"Rollback failed for {id}", ex);
            return new InstallResult { Message = $"Rollback failed: {ex.Message}" };
        }
    }

    private static string ComputeSha256(string path)
    {
        using var stream = File.OpenRead(path);
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
    }

    private static string? FindExe(string folder, string id)
    {
        var files = Directory.GetFiles(folder, "*.exe", SearchOption.AllDirectories);
        if (files.Length == 0) return null;

        var squashedId = id.Replace("-", "", StringComparison.Ordinal).ToLowerInvariant();
        var named = files.FirstOrDefault(f =>
            Path.GetFileNameWithoutExtension(f).Replace("-", "", StringComparison.Ordinal).ToLowerInvariant() == squashedId);
        if (named is not null) return named;

        return files.OrderBy(f => f.Count(c => c == Path.DirectorySeparatorChar)).First();
    }
}
