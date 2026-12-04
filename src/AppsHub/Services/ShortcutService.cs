using System;
using System.IO;

namespace AppsHub.Services;

/// <summary>
/// Keeps the Start menu shortcut present and pointing at the version that is actually current.
///
/// A shortcut stores one absolute path, and every update lands in a new version folder,
/// so without this the shortcut keeps opening the build from before the update. The
/// per-user Start menu folder is writable without elevation, so rewriting it costs no
/// permission prompt, and it keeps working when the Hub installed itself from inside
/// the elevated instance.
/// </summary>
public static class ShortcutService
{
    public static string ShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Apps Hub.lnk");

    /// <summary>
    /// Called on every start. If the entry is gone, or points at a version that is no
    /// longer the one running, it is written again. Nothing here is allowed to stop the
    /// app from starting: a refused write is logged and forgotten.
    /// </summary>
    public static void Ensure()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return;
            if (!exe.EndsWith("AppsHub.exe", StringComparison.OrdinalIgnoreCase)) return;

            // Only a copy living in the install folder owns the Start menu entry. A build
            // run from somewhere else must not repoint it.
            var folder = Path.GetDirectoryName(exe) ?? "";
            if (!InstallService.IsUnderFolder(folder, InstallService.AppRoot("appshub")))
            {
                Log.Info("Shortcut: this copy is not in the install folder, leaving the entry alone");
                return;
            }

            var path = ShortcutPath;
            if (File.Exists(path))
            {
                var target = ReadTarget(path);
                if (string.Equals(target.Trim(), exe.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                Log.Info($"Shortcut: it pointed at '{target}' while the app runs from '{exe}', repairing it");
            }
            else
            {
                Log.Info("Shortcut: it was missing, creating it");
            }

            PointAt(exe);
        }
        catch (Exception ex)
        {
            Log.Warn($"Shortcut: the check did not finish, starting anyway: {ex.Message}");
        }
    }

    private static string ReadTarget(string path)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return "";

            var shellObject = Activator.CreateInstance(shellType);
            if (shellObject is null) return "";

            dynamic shell = shellObject;
            dynamic link = shell.CreateShortcut(path);
            string target = link.TargetPath;
            return target ?? "";
        }
        catch (Exception ex)
        {
            Log.Warn($"Shortcut: the current target could not be read: {ex.Message}");
            return "";
        }
    }

    public static void PointAt(string? exePath)
    {
        try
        {
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
            {
                Log.Warn($"Shortcut: not written, the exe is not there: {exePath}");
                return;
            }

            var folder = Path.GetDirectoryName(exePath) ?? "";
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
            {
                Log.Warn("Shortcut: WScript.Shell is not available on this machine");
                return;
            }

            var shellObject = Activator.CreateInstance(shellType);
            if (shellObject is null)
            {
                Log.Warn("Shortcut: WScript.Shell could not be created");
                return;
            }

            dynamic shell = shellObject;
            dynamic link = shell.CreateShortcut(ShortcutPath);
            link.TargetPath = exePath;
            link.WorkingDirectory = folder;
            link.IconLocation = exePath;
            link.Description = "Apps Hub";
            link.Save();

            Log.Info($"Shortcut: now points at {exePath}");
        }
        catch (Exception ex)
        {
            Log.Warn($"Shortcut: could not be written: {ex.Message}");
        }
    }
}
