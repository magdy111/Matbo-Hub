using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace AppsHub.Services;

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

        foreach (var process in Process.GetProcesses())
        {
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

    /// <summary>Asks each copy to close, then ends the ones that ignored it.</summary>
    public static void CloseUnder(string versionFolder, TimeSpan grace)
    {
        if (string.IsNullOrEmpty(versionFolder)) return;

        var root = Path.GetFullPath(versionFolder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var closed = 0;

        foreach (var process in Process.GetProcesses())
        {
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

                process.Kill(entireProcessTree: true);
                process.WaitForExit(5000);
                closed++;
                Log.Info($"Update: ended {Path.GetFileName(path)} (pid {process.Id})");
            }
            catch (Exception ex)
            {
                Log.Warn($"Update: a running copy could not be closed ({ex.Message})");
            }
            finally
            {
                process.Dispose();
            }
        }

        if (closed == 0) Log.Info("Update: nothing was running from the old folder");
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
