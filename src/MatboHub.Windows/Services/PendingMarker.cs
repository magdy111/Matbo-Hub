using System;
using System.IO;
using System.Text.Json;

namespace MatboHub.Services;

/// <summary>
/// The "an update was installed and has not proved it started yet" marker, one file per app.
///
/// It used to be a single file shared by every app, written by every install and cleared only
/// when the Hub itself started. So installing Transfer left a marker no one ever cleared, and the
/// automatic updater, which waits while a marker exists, never updated anything again. Now each
/// app has its own file, and the automatic updater only waits on the Hub's own marker, the one
/// that really is cleared by the new Hub starting.
///
/// The Hub's file keeps the name and format it always had, because the copy that installs an
/// update and the copy that starts it can be different versions of the Hub.
/// </summary>
public static class PendingMarker
{
    public const string HubId = "matbo-hub";

    /// <summary>Markers of other apps are never confirmed by anything, so they expire.</summary>
    public static readonly TimeSpan AppMarkerLifetime = TimeSpan.FromDays(1);

    public sealed class Pending
    {
        public string Id { get; set; } = "";
        public string Version { get; set; } = "";
        public string PreviousVersion { get; set; } = "";
        public DateTimeOffset At { get; set; }
    }

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private static bool IsHub(string id) => string.Equals(id, HubId, StringComparison.OrdinalIgnoreCase);

    public static string PathFor(string id)
    {
        if (IsHub(id)) return Path.Combine(Log.DataDirectory, "pending-update.json");

        var safe = new char[id.Length];
        for (var i = 0; i < id.Length; i++)
        {
            var c = id[i];
            safe[i] = char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_' || c == '.' ? c : '_';
        }

        return Path.Combine(Log.DataDirectory, "pending-update." + new string(safe) + ".json");
    }

    public static void Write(string id, string version, string previousVersion)
    {
        try
        {
            Directory.CreateDirectory(Log.DataDirectory);
            var pending = new Pending
            {
                Id = id,
                Version = version,
                PreviousVersion = previousVersion,
                At = DateTimeOffset.Now
            };
            SafeFile.WriteAll(PathFor(id), JsonSerializer.Serialize(pending, Options));
            Log.Info($"Health: waiting for {id} {version} to confirm it started (coming from {previousVersion})");
        }
        catch (Exception ex)
        {
            Log.Warn($"Health: the pending update marker could not be written ({ex.Message})");
        }
    }

    /// <summary>
    /// The marker for this app, or null. A file that names a different app is not this app's
    /// marker: an older build kept one shared file, and a leftover from another app must not
    /// hold up this one.
    /// </summary>
    public static Pending? Read(string id)
    {
        try
        {
            var path = PathFor(id);
            if (!File.Exists(path)) return null;

            var pending = JsonSerializer.Deserialize<Pending>(File.ReadAllText(path), Options);
            if (pending is null) return null;
            if (!string.Equals(pending.Id, id, StringComparison.OrdinalIgnoreCase)) return null;
            return pending;
        }
        catch (Exception ex)
        {
            Log.Warn($"Health: the pending update marker could not be read ({ex.Message})");
            return null;
        }
    }

    public static void Clear(string id)
    {
        try
        {
            var path = PathFor(id);
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex)
        {
            Log.Warn($"Health: the pending update marker could not be cleared ({ex.Message})");
        }
    }

    public static bool Confirm(string id, string runningVersion)
    {
        var pending = Read(id);
        if (pending is null) return false;

        if (!string.Equals(pending.Version, runningVersion, StringComparison.OrdinalIgnoreCase))
        {
            Log.Info($"Health: the marker is for {pending.Version} and this copy is {runningVersion}, leaving it alone");
            return false;
        }

        Clear(id);
        Log.Info($"Health: {id} {runningVersion} started, update confirmed");
        return true;
    }

    /// <summary>
    /// The version a new install should name as the one to go back to. Normally the version being
    /// replaced. But if that version is itself still unconfirmed, it has not proved it starts, so its
    /// own previous version (the last one that did start) stays the rollback target.
    /// </summary>
    public static string RollbackBase(string installedVersion, Pending? pending)
    {
        if (pending is not null &&
            !string.IsNullOrEmpty(pending.PreviousVersion) &&
            string.Equals(pending.Version, installedVersion, StringComparison.OrdinalIgnoreCase))
        {
            return pending.PreviousVersion;
        }
        return installedVersion;
    }

    public static string PreviousVersionFor(string id) => Read(id)?.PreviousVersion ?? "";

    /// <summary>
    /// Start-up tidy: the shared file an older build left behind for another app, and markers
    /// of other apps that nothing will ever confirm. The Hub's own marker is never touched here,
    /// the launcher and the new Hub own it.
    /// </summary>
    public static void ClearStale(DateTimeOffset now)
    {
        try
        {
            if (!Directory.Exists(Log.DataDirectory)) return;

            var hubFile = PathFor(HubId);
            if (File.Exists(hubFile))
            {
                var hub = JsonSerializer.Deserialize<Pending>(File.ReadAllText(hubFile), Options);
                if (hub is not null && !string.IsNullOrEmpty(hub.Id) && !IsHub(hub.Id))
                {
                    File.Delete(hubFile);
                    Log.Info($"Health: removed a leftover marker for {hub.Id} from the shared file");
                }
            }

            foreach (var file in Directory.GetFiles(Log.DataDirectory, "pending-update.*.json"))
            {
                try
                {
                    var pending = JsonSerializer.Deserialize<Pending>(File.ReadAllText(file), Options);
                    var at = pending?.At ?? DateTimeOffset.MinValue;
                    if (now - at > AppMarkerLifetime) File.Delete(file);
                }
                catch (Exception)
                {
                    File.Delete(file);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Health: stale markers could not be cleaned ({ex.Message})");
        }
    }
}
