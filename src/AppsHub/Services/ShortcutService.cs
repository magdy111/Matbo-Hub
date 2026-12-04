using System;
using System.IO;

namespace AppsHub.Services;

/// <summary>
/// Keeps the Start menu shortcut pointing at the version that is actually current.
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
