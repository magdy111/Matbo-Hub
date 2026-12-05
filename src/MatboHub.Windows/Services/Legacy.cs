using System;
using System.IO;
using System.Text.Json.Nodes;

namespace MatboHub.Services;

/// <summary>
/// The one place the old product name still lives. Before 0.1.32 the Hub was called AppsHub,
/// and an upgrade has to find what that build left behind and carry it over, so nobody starts
/// empty. Everything here is quiet and safe to run twice. Nothing else in the app may use the
/// old name: new code reads the new names, and this file moves the old state to them.
/// </summary>
public static class Legacy
{
    // The old names. Kept only here and in the installer's [InstallDelete] list.
    public const string OldDataFolderName = "AppsHub";
    public const string OldRunValue = "AppsHub";
    public const string OldTaskName = "AppsHub\\Helper";
    public const string OldKeyPrefix = "AppsHub.";
    public const string OldInstallFolderName = "AppsHub";
    public const string OldHubId = "appshub";
    public const string OldExeName = "AppsHub.exe";

    /// <summary>
    /// First thing the app does, before the log opens (opening it would create the new folder
    /// and hide that it was missing). When the new data folder is not there and the old one is,
    /// the old one is copied across and then removed. A failed copy leaves the old folder alone
    /// and the next start tries again. Skipped when a state folder was passed on the command
    /// line, because that run is an elevated copy working on someone else's behalf.
    /// </summary>
    public static void MigrateData()
    {
        try
        {
            if (Log.DataDirectoryOverride is not null) return;

            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(local)) return;

            var oldDir = Path.Combine(local, OldDataFolderName);
            var newDir = Path.Combine(local, "MatboHub");
            if (!Directory.Exists(oldDir) || Directory.Exists(newDir)) return;

            // Copy into a sibling name first and rename at the end, so a copy that stops half
            // way is never mistaken for a finished migration by the "new folder is absent" test.
            var staging = newDir + ".migrating";
            if (Directory.Exists(staging)) Directory.Delete(staging, true);

            CopyFolder(oldDir, staging);
            FixRecords(staging);
            Directory.Move(staging, newDir);

            try { Directory.Delete(oldDir, true); } catch { /* left behind, harmless: it is never read again */ }
        }
        catch (Exception)
        {
            // The log is not open yet and a migration must never stop the app from starting.
        }
    }

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from))
        {
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)), true);
        }

        foreach (var dir in Directory.GetDirectories(from))
        {
            CopyFolder(dir, Path.Combine(to, Path.GetFileName(dir)));
        }
    }

    /// <summary>
    /// The old Hub's own records name a folder that the upgrade removes, so they are dropped
    /// here and the new Hub writes them again on its first start. The records of the other
    /// apps are kept exactly as they are.
    /// </summary>
    private static void FixRecords(string folder)
    {
        // The pointer holds a version number of the old Hub's folder. It would point the new
        // Hub at a version that is not there.
        TryDelete(Path.Combine(folder, "pointers", OldHubId + ".txt"));

        var installed = Path.Combine(folder, "installed.json");
        try
        {
            if (File.Exists(installed))
            {
                var node = JsonNode.Parse(File.ReadAllText(installed)) as JsonObject;
                if (node is not null)
                {
                    foreach (var pair in node)
                    {
                        if (string.Equals(pair.Key, OldHubId, StringComparison.OrdinalIgnoreCase))
                        {
                            node.Remove(pair.Key);
                            break;
                        }
                    }

                    File.WriteAllText(installed, node.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
                }
            }
        }
        catch (Exception) { /* unreadable: the Hub rebuilds the file */ }

        var keys = Path.Combine(folder, "uninstall-keys.json");
        try
        {
            if (File.Exists(keys))
            {
                var list = JsonNode.Parse(File.ReadAllText(keys)) as JsonArray;
                if (list is not null)
                {
                    for (var i = list.Count - 1; i >= 0; i--)
                    {
                        var id = list[i]?.GetValue<string>() ?? "";
                        if (string.Equals(id, OldHubId, StringComparison.OrdinalIgnoreCase)) list.RemoveAt(i);
                    }

                    File.WriteAllText(keys, list.ToJsonString());
                }
            }
        }
        catch (Exception) { /* same */ }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    /// <summary>
    /// The install folder the sibling apps already live in. On a machine that had the old Hub,
    /// Video Assets and the other apps sit under Program Files\AppsHub\apps. Moving them would
    /// break their uninstall entries, shortcuts and records, so that folder stays the root and
    /// only the Hub's own folder inside it changes. A machine that never had it uses MatboHub.
    /// </summary>
    public static string InstallRootName()
    {
        try
        {
            var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var apps = Path.Combine(pf ?? "", OldInstallFolderName, "apps");
            if (!string.IsNullOrEmpty(pf) && Directory.Exists(apps))
            {
                // Same rule as the installer: the old Hub's own folder alone does not count.
                foreach (var dir in Directory.GetDirectories(apps))
                {
                    if (!string.Equals(Path.GetFileName(dir), OldHubId, StringComparison.OrdinalIgnoreCase))
                    {
                        return OldInstallFolderName;
                    }
                }
            }
        }
        catch (Exception) { }

        return "MatboHub";
    }
}
