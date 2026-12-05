using System;
using System.IO;

namespace MatboHub.Services;

/// <summary>
/// Keeps the Start menu entries present and pointing at the version that is actually current.
///
/// A shortcut stores one absolute path, and every update lands in a new version folder, so
/// without this the entry keeps opening the build from before the update, or a folder that the
/// next update deletes. Every entry is written into the per-user Start menu
/// (%APPDATA%\Microsoft\Windows\Start Menu\Programs), which needs no elevation: the Hub runs
/// unelevated and the install itself happens in an elevated helper, so writing the entry here
/// is the only way to put it in the folder of the account that is actually looking at it.
/// </summary>
public static class ShortcutService
{
    public static string ProgramsFolder =>
        Environment.GetFolderPath(Environment.SpecialFolder.Programs);

    /// <summary>The Hub's own entry.</summary>
    public static string ShortcutPath => Path.Combine(ProgramsFolder, "MatboHub.lnk");

    /// <summary>An app's entry, named after what the catalog calls it.</summary>
    public static string AppShortcutPath(string displayName) =>
        Path.Combine(ProgramsFolder, SafeFileName(displayName) + ".lnk");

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
            if (!exe.EndsWith("MatboHub.exe", StringComparison.OrdinalIgnoreCase)) return;

            // Only a copy living in the install folder owns the Start menu entry. A build
            // run from somewhere else must not repoint it.
            var folder = Path.GetDirectoryName(exe) ?? "";
            if (!InstallService.IsUnderFolder(folder, InstallService.AppRoot("matbo-hub")))
            {
                Log.Info("Shortcut: this copy is not in the install folder, leaving the entry alone");
                return;
            }

            var path = ShortcutPath;
            if (File.Exists(path))
            {
                var target = TargetOf(path);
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

    /// <summary>
    /// An app's Start menu entry, written after every successful install. An update lands in a
    /// new version folder, so an entry that already exists is rewritten to the new exe; the old
    /// folder is deleted a moment later and an entry left pointing at it would be a dead click.
    /// </summary>
    public static void EnsureApp(string displayName, string? exePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                Log.Warn("Shortcut: an app was installed without a name, so it gets no entry");
                return;
            }

            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
            {
                Log.Warn($"Shortcut: '{displayName}' not written, the exe is not there: {exePath}");
                return;
            }

            var path = AppShortcutPath(displayName);
            if (File.Exists(path))
            {
                var target = TargetOf(path);
                if (string.Equals(target.Trim(), exePath.Trim(), StringComparison.OrdinalIgnoreCase)) return;

                Log.Info($"Shortcut: '{displayName}' pointed at '{target}', moving it to {exePath}");
            }
            else
            {
                Log.Info($"Shortcut: '{displayName}' was missing, creating it");
            }

            Write(path, exePath, displayName);
        }
        catch (Exception ex)
        {
            Log.Warn($"Shortcut: '{displayName}' could not be written: {ex.Message}");
        }
    }

    /// <summary>
    /// Takes the app's entry away. Called when an app is removed, so the Start menu does not keep
    /// a shortcut to a folder that no longer exists.
    /// </summary>
    public static void RemoveApp(string displayName)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(displayName)) return;

            var path = AppShortcutPath(displayName);
            if (!File.Exists(path)) return;

            File.Delete(path);
            Log.Info($"Shortcut: '{displayName}' removed");
        }
        catch (Exception ex)
        {
            Log.Warn($"Shortcut: '{displayName}' could not be removed: {ex.Message}");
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

            // The build called Apps Hub put a shortcut with that name here. Drop it so there are not two.
            try { File.Delete(Path.Combine(ProgramsFolder, "Apps Hub.lnk")); } catch (Exception) { }

            Write(ShortcutPath, exePath, "MatboHub");
        }
        catch (Exception ex)
        {
            Log.Warn($"Shortcut: could not be written: {ex.Message}");
        }
    }

    private static void Write(string path, string exePath, string description)
    {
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
        dynamic link = shell.CreateShortcut(path);
        link.TargetPath = exePath;
        link.WorkingDirectory = folder;
        link.IconLocation = exePath;
        link.Description = description;
        link.Save();

        Log.Info($"Shortcut: '{Path.GetFileName(path)}' now points at {exePath}");
    }

    private static string TargetOf(string path)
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

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var text = name.Trim();
        foreach (var c in invalid)
        {
            text = text.Replace(c, '-');
        }

        return text.Length == 0 ? "App" : text;
    }
}
