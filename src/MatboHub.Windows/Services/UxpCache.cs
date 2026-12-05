using System;
using System.IO;
using System.Linq;

namespace MatboHub.Services;

/// <summary>
/// Adobe's UXP plugin cache, %APPDATA%\Adobe\UXP\PluginsInfo, belongs to Adobe and is shared by
/// every UXP plugin of every Adobe app. The Hub never changes it.
///
/// An earlier build moved the whole cache folder aside whenever our panel was missing from it.
/// That removes the entry of every other plugin too. Nothing here repairs, deletes or rewrites
/// anything of Adobe's. The two things left are reading, for the log, and undoing that earlier
/// move when it left Adobe with no cache at all.
/// </summary>
public static class UxpCache
{
    public static string RootFor(string appData) =>
        Path.Combine(appData, "Adobe", "UXP", "PluginsInfo", "v1");

    /// <summary>
    /// Does the cache mention this plugin? null when it cannot be told: no cache, or unreadable.
    /// Reading only. The answer goes in the log and changes nothing.
    /// </summary>
    public static bool? KnowsPlugin(string root, string pluginId)
    {
        try
        {
            if (!Directory.Exists(root)) return null;

            var files = Directory.GetFiles(root, "*.json", SearchOption.TopDirectoryOnly);
            if (files.Length == 0) return null;

            foreach (var file in files)
            {
                try
                {
                    if (new FileInfo(file).Length > 4 * 1024 * 1024) continue;
                    if (File.ReadAllText(file).Contains(pluginId, StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch (Exception)
                {
                    // an unreadable file is not evidence either way
                }
            }

            return false;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Puts back the cache an earlier Hub moved aside (it was renamed to v1.matbo-yyyyMMdd-HHmmss),
    /// but only when Adobe has not created a new one since. When a v1 exists, nothing is touched:
    /// it is Adobe's, and it may hold plugins installed after the move.
    /// </summary>
    public static bool RestoreOurBackup(string root)
    {
        try
        {
            var parent = Path.GetDirectoryName(root);
            if (parent is null || !Directory.Exists(parent)) return false;
            if (Directory.Exists(root)) return false;

            var backup = Directory.GetDirectories(parent, "v1.matbo-*")
                .OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (backup is null) return false;

            Directory.Move(backup, root);
            Log.Info($"Panel: put Adobe's plugin cache back from {backup}, an earlier Hub had moved it aside");
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"Panel: the plugin cache could not be put back ({ex.GetType().Name}: {ex.Message})");
            return false;
        }
    }
}
