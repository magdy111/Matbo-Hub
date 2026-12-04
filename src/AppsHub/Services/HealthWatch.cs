using System;
using System.IO;
using System.Text.Json;

namespace AppsHub.Services;

/// <summary>
/// The marker that makes a failed update recoverable. The installer writes it before it
/// finishes, the new copy deletes it once its window is up, and the copy that started the
/// new one waits for it to disappear. A marker still there means the new version never
/// made it, and the version that was running stays current.
/// </summary>
public static class HealthWatch
{
    public sealed class PendingUpdate
    {
        public string Id { get; set; } = "";
        public string Version { get; set; } = "";
        public string PreviousVersion { get; set; } = "";
        public DateTimeOffset At { get; set; }
    }

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private static string FilePath => Path.Combine(Log.DataDirectory, "pending-update.json");

    public static void Write(string id, string version, string previousVersion)
    {
        try
        {
            Directory.CreateDirectory(Log.DataDirectory);
            var pending = new PendingUpdate
            {
                Id = id,
                Version = version,
                PreviousVersion = previousVersion,
                At = DateTimeOffset.Now
            };
            File.WriteAllText(FilePath, JsonSerializer.Serialize(pending, Options));
            Log.Info($"Health: waiting for {id} {version} to confirm it started (coming from {previousVersion})");
        }
        catch (Exception ex)
        {
            Log.Warn($"Health: the pending update marker could not be written ({ex.Message})");
        }
    }

    public static PendingUpdate? Read()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            return JsonSerializer.Deserialize<PendingUpdate>(File.ReadAllText(FilePath), Options);
        }
        catch (Exception ex)
        {
            Log.Warn($"Health: the pending update marker could not be read ({ex.Message})");
            return null;
        }
    }

    public static void Clear()
    {
        try
        {
            if (File.Exists(FilePath)) File.Delete(FilePath);
        }
        catch (Exception ex)
        {
            Log.Warn($"Health: the pending update marker could not be cleared ({ex.Message})");
        }
    }

    /// <summary>
    /// Called by the copy that just started. When the marker names this version, the start
    /// is confirmed and the marker goes away, which is what the waiting copy is looking for.
    /// </summary>
    public static bool ConfirmStarted(string id, string runningVersion)
    {
        var pending = Read();
        if (pending is null) return false;

        if (!string.Equals(pending.Id, id, StringComparison.OrdinalIgnoreCase)) return false;

        if (!string.Equals(pending.Version, runningVersion, StringComparison.OrdinalIgnoreCase))
        {
            Log.Info($"Health: the marker is for {pending.Version} and this copy is {runningVersion}, leaving it alone");
            return false;
        }

        Clear();
        Log.Info($"Health: {id} {runningVersion} started, update confirmed");
        return true;
    }

    private static string NoticeFile => Path.Combine(Log.DataDirectory, "notice.txt");

    /// <summary>
    /// One line left for the next start to show, used when an update had to be put back.
    /// A plain file, so the copy that writes it needs no window and no elevation.
    /// </summary>
    public static void WriteNotice(string message)
    {
        try
        {
            Directory.CreateDirectory(Log.DataDirectory);
            File.WriteAllText(NoticeFile, message);
            Log.Info($"Health: notice written: {message}");
        }
        catch (Exception ex)
        {
            Log.Warn($"Health: the notice could not be written ({ex.Message})");
        }
    }

    public static string ReadNotice()
    {
        try
        {
            return File.Exists(NoticeFile) ? File.ReadAllText(NoticeFile).Trim() : "";
        }
        catch (Exception)
        {
            return "";
        }
    }

    public static void ClearNotice()
    {
        try
        {
            if (File.Exists(NoticeFile)) File.Delete(NoticeFile);
        }
        catch (Exception ex)
        {
            Log.Warn($"Health: the notice could not be cleared ({ex.Message})");
        }
    }

    /// <summary>The version a pending update was coming from, for the start-up cleanup to keep.</summary>
    public static string PreviousVersionFor(string id)
    {
        var pending = Read();
        if (pending is null) return "";
        return string.Equals(pending.Id, id, StringComparison.OrdinalIgnoreCase) ? pending.PreviousVersion : "";
    }
}
