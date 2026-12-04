using System;
using System.IO;

namespace AppsHub.Services;

/// <summary>
/// Tidying at start-up that must never get in the way: every step swallows its own
/// errors, and the only folders it ever deletes are ones this app named itself.
/// </summary>
public static class Housekeeping
{
    public static void Run(string appId)
    {
        try
        {
            var running = InstallService.RunningVersion(appId);
            if (!string.IsNullOrEmpty(running))
            {
                InstallService.PruneOtherVersions(appId, running, InstallService.PreviousVersion(appId));
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Housekeeping: version cleanup skipped: {ex.Message}");
        }

        CleanTemp();
    }

    /// <summary>
    /// A download that was interrupted or refused leaves its zip in the temp folder. It is
    /// only removed once it is a day old, so a download running right now is never touched.
    /// </summary>
    private static void CleanTemp()
    {
        try
        {
            var root = Path.Combine(Path.GetTempPath(), "AppsHub");
            if (!Directory.Exists(root)) return;

            var cutoff = DateTime.UtcNow.AddDays(-1);
            foreach (var folder in Directory.GetDirectories(root))
            {
                try
                {
                    if (Directory.GetLastWriteTimeUtc(folder) > cutoff) continue;
                    Directory.Delete(folder, true);
                    Log.Info($"Housekeeping: removed the leftover download folder {folder}");
                }
                catch (Exception ex)
                {
                    Log.Warn($"Housekeeping: {folder} could not be removed: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Housekeeping: temp cleanup skipped: {ex.Message}");
        }
    }
}
