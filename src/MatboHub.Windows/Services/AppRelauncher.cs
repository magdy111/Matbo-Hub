using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace MatboHub.Services;

/// <summary>
/// The same courtesy for an app the Hub updates: if the old build was running, it is closed
/// and the new one is started, instead of leaving him with the old window and a new folder.
/// </summary>
public static class AppRelauncher
{
    public static bool IsRunningUnder(string versionFolder)
    {
        if (string.IsNullOrEmpty(versionFolder)) return false;

        var root = Path.GetFullPath(versionFolder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var names = ExeNamesIn(versionFolder);
        if (names.Length == 0) return false;

        foreach (var process in Process.GetProcesses())
        {
            if (!NameMatches(process, names))
            {
                process.Dispose();
                continue;
            }

            try
            {
                var path = process.MainModule?.FileName ?? "";
                if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch (Exception)
            {
                // Another user's process, or one that will not tell us: not ours to judge.
            }
            finally
            {
                process.Dispose();
            }
        }

        return false;
    }

    /// <summary>The processes running from this version folder. The caller disposes them.</summary>
    public static System.Collections.Generic.List<Process> FindUnder(string versionFolder)
    {
        var found = new System.Collections.Generic.List<Process>();
        if (string.IsNullOrEmpty(versionFolder)) return found;

        var root = Path.GetFullPath(versionFolder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var names = ExeNamesIn(versionFolder);
        if (names.Length == 0) return found;

        foreach (var process in Process.GetProcesses())
        {
            var keep = false;
            try
            {
                if (NameMatches(process, names))
                {
                    var path = process.MainModule?.FileName ?? "";
                    keep = path.StartsWith(root, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (Exception)
            {
                // Not ours to judge.
            }

            if (keep) found.Add(process);
            else process.Dispose();
        }

        return found;
    }

    /// <summary>
    /// Asks each copy to close. With allowKill, the ones that ignored the request are ended;
    /// without it nothing is ever ended, and a copy that did not close counts as still running.
    /// Returns true when nothing is left running from the folder.
    /// </summary>
    public static bool CloseUnder(string versionFolder, TimeSpan grace, bool allowKill = true)
    {
        if (string.IsNullOrEmpty(versionFolder)) return true;

        var root = Path.GetFullPath(versionFolder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var names = ExeNamesIn(versionFolder);
        if (names.Length == 0) return true;

        var closed = 0;
        var left = 0;

        foreach (var process in Process.GetProcesses())
        {
            if (!NameMatches(process, names))
            {
                process.Dispose();
                continue;
            }

            try
            {
                var path = process.MainModule?.FileName ?? "";
                if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;

                if (process.CloseMainWindow() && process.WaitForExit((int)grace.TotalMilliseconds))
                {
                    closed++;
                    Log.Info($"Update: closed {Path.GetFileName(path)} (pid {process.Id})");
                    continue;
                }

                if (!allowKill)
                {
                    left++;
                    Log.Info($"Update: {Path.GetFileName(path)} (pid {process.Id}) did not close, leaving it running");
                    continue;
                }

                process.Kill(entireProcessTree: true);
                process.WaitForExit(5000);
                closed++;
                Log.Info($"Update: ended {Path.GetFileName(path)} (pid {process.Id})");
            }
            catch (Exception ex)
            {
                left++;
                Log.Warn($"Update: a running copy could not be closed ({ex.Message})");
            }
            finally
            {
                process.Dispose();
            }
        }

        if (closed == 0 && left == 0) Log.Info("Update: nothing was running from the old folder");
        return left == 0;
    }

    /// <summary>
    /// The exe names that live in one version folder. The Hub asks about a running process only
    /// when its file name is one of these, so it never opens anything else on the machine: not
    /// the game, not the anti-cheat, not another program. A file name is all the process list
    /// gives without a handle, and that is all this reads.
    /// </summary>
    private static string[] ExeNamesIn(string versionFolder)
    {
        try
        {
            if (!Directory.Exists(versionFolder)) return Array.Empty<string>();

            var files = Directory.GetFiles(versionFolder, "*.exe");
            var names = new string[files.Length];
            for (var i = 0; i < files.Length; i++) names[i] = Path.GetFileName(files[i]);
            return names;
        }
        catch (Exception ex)
        {
            Log.Warn($"Update: the exe names in '{versionFolder}' could not be read ({ex.Message})");
            return Array.Empty<string>();
        }
    }

    private static bool NameMatches(Process process, string[] names)
    {
        if (names.Length == 0) return false;

        string name;
        try
        {
            name = process.ProcessName + ".exe";
        }
        catch (Exception)
        {
            // A process that vanished while the list was being walked.
            return false;
        }

        foreach (var candidate in names)
        {
            if (string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    public static bool Start(string? exePath)
    {
        try
        {
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
            {
                Log.Warn($"Update: there is no exe to start at '{exePath}'");
                return false;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? "",
                UseShellExecute = false
            });

            Log.Info($"Update: started {exePath}");
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"Update: {exePath} did not start ({ex.Message})");
            return false;
        }
    }
}
