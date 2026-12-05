using System;
using System.IO;

namespace MatboHub.Services;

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
                var pending = HealthWatch.PreviousVersionFor(appId);

                // Pruning under Program Files needs administrator rights. The helper has
                // them; without it the local attempt fails quietly, as it always did.
                if (!HelperClient.TryPrune(appId, running, pending))
                {
                    InstallService.PruneOtherVersions(appId, running, pending);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Housekeeping: version cleanup skipped: {ex.Message}");
        }

        CleanTemp();
        CleanDownloads();
    }

    /// <summary>
    /// Downloads live in the profile now so they can resume, which means they are no longer
    /// cleared by Windows. Anything untouched for three days is stale: long enough that a
    /// download someone means to finish is safe, short enough that the folder does not grow.
    /// </summary>
    private static void CleanDownloads()
    {
        try
        {
            var root = Path.Combine(Log.DataDirectory, "downloads");
            if (!Directory.Exists(root)) return;

            var cutoff = DateTime.UtcNow.AddDays(-3);
            foreach (var folder in Directory.GetDirectories(root))
            {
                try
                {
                    if (Directory.GetLastWriteTimeUtc(folder) > cutoff) continue;
                    Directory.Delete(folder, true);
                    Log.Info($"Housekeeping: removed the stale download folder {folder}");
                }
                catch (Exception ex)
                {
                    Log.Warn($"Housekeeping: {folder} could not be removed: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Housekeeping: download cleanup skipped: {ex.Message}");
        }
    }

    /// <summary>
    /// A download that was interrupted or refused leaves its zip in the temp folder. It is
    /// only removed once it is a day old, so a download running right now is never touched.
    /// </summary>
    private static void CleanTemp()
    {
        try
        {
            var root = Path.Combine(Path.GetTempPath(), "MatboHub");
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
