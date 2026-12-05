using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;

namespace MatboHub.Services;

/// <summary>
/// The Builder's rules that need no window, no registry and no disk beyond what they are
/// handed, kept in one place so they can be tested on their own.
/// </summary>
public static class BuilderRules
{
    /// <summary>The apps the Hub ships. The Builder never builds over any of them, this machine included.</summary>
    public static readonly string[] ShippedIds = { "matbo-hub", "appshub", "project-archiver", "transfer", "video-assets" };

    private const string ManifestName = "hubbuild.json";

    private static readonly Regex IdPattern = new("^[a-z0-9][a-z0-9-]{0,40}$", RegexOptions.Compiled);
    private static readonly Regex VersionPattern = new("^[0-9A-Za-z][0-9A-Za-z.+_-]{0,31}$", RegexOptions.Compiled);

    /// <summary>Null when the id is usable as a folder name, else what is wrong with it.</summary>
    public static string? CheckId(string? id) =>
        IdPattern.IsMatch(id ?? "") ? null : "The id must be lowercase letters, digits and dashes, up to 41 characters";

    /// <summary>Null when the version is usable as a folder name, else what is wrong with it.</summary>
    public static string? CheckVersion(string? version) =>
        VersionPattern.IsMatch(version ?? "") ? null : "The version can only use letters, digits and . + _ - (up to 32 characters)";

    /// <summary>The Builder refuses these ids outright: building one would replace an app the Hub ships.</summary>
    public static bool IsShipped(string? id) =>
        ShippedIds.Any(s => string.Equals(s, (id ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>What the Builder checks about an id before it builds anything.</summary>
    public static string? CheckBuildableId(string? id)
    {
        var bad = CheckId(id);
        if (bad is not null) return bad;
        return IsShipped(id)
            ? $"The id \"{id}\" belongs to an app the Hub ships, so the Builder will not build it. Give the project its own id in {ManifestName}"
            : null;
    }

    /// <summary>
    /// The check the installer runs before it touches the disk: both parts are plain names, and
    /// the folder they make is directly inside the app's own folder, never anywhere else.
    /// </summary>
    public static string? CheckInstallTarget(string appsRoot, string? id, string? version)
    {
        var bad = CheckId(id) ?? CheckVersion(version);
        if (bad is not null) return bad;

        try
        {
            var appRoot = Path.GetFullPath(Path.Combine(appsRoot, id!)).TrimEnd(Path.DirectorySeparatorChar);
            var target = Path.GetFullPath(Path.Combine(appRoot, version!)).TrimEnd(Path.DirectorySeparatorChar);
            var parent = Path.GetDirectoryName(target) ?? "";
            if (!string.Equals(parent, appRoot, StringComparison.OrdinalIgnoreCase))
            {
                return "That version does not name a folder inside the app's own folder";
            }
        }
        catch (Exception)
        {
            return "That id and version do not make a valid folder";
        }

        return null;
    }

    /// <summary>
    /// Null when the output folder may be emptied before a build: it is the Builder's own
    /// .hubbuild\publish, or it sits inside the project and looks like a build result. Otherwise
    /// the reason it is left alone. Source is never at risk.
    /// </summary>
    public static string? WhyNotClearOutput(string projectFolder, string workingDirectory, string output, bool builderOwned)
    {
        try
        {
            var root = Path.GetFullPath(projectFolder).TrimEnd(Path.DirectorySeparatorChar);
            var full = Path.GetFullPath(output).TrimEnd(Path.DirectorySeparatorChar);
            var sep = Path.DirectorySeparatorChar;

            if (builderOwned && full.EndsWith(sep + ".hubbuild" + sep + "publish", StringComparison.OrdinalIgnoreCase) &&
                full.StartsWith(root + sep, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (!full.StartsWith(root + sep, StringComparison.OrdinalIgnoreCase)) return "it is outside the project folder";

            var work = Path.GetFullPath(string.IsNullOrEmpty(workingDirectory) ? root : workingDirectory).TrimEnd(sep);
            if (string.Equals(full, work, StringComparison.OrdinalIgnoreCase) || work.StartsWith(full + sep, StringComparison.OrdinalIgnoreCase))
            {
                return "it holds the folder the build runs in";
            }

            if (Directory.Exists(full))
            {
                if (File.Exists(Path.Combine(full, ManifestName)) ||
                    Directory.Exists(Path.Combine(full, ".git")) ||
                    File.Exists(Path.Combine(full, "package.json")) ||
                    Directory.EnumerateFiles(full, "*.csproj").Any() ||
                    Directory.EnumerateFiles(full, "*.sln").Any())
                {
                    return "it looks like source, not a build result";
                }
            }

            return null;
        }
        catch (Exception ex)
        {
            return $"it could not be checked ({ex.Message})";
        }
    }

    /// <summary>The version folders of one app's build history to delete, keeping the newest few and any named.</summary>
    public static List<string> VersionsToPrune(IEnumerable<string> folderNames, IEnumerable<string> keepNames, int newest)
    {
        var names = folderNames.ToList();
        var keep = new HashSet<string>(keepNames, StringComparer.OrdinalIgnoreCase);
        var ordered = names.OrderByDescending(n => n, Comparer<string>.Create(VersionUtil.Compare)).ToList();
        foreach (var name in ordered.Take(Math.Max(0, newest))) keep.Add(name);
        return names.Where(n => !keep.Contains(n)).ToList();
    }

    /// <summary>Unpacked project folders that no project in the list lives in any more.</summary>
    public static List<string> StagingToPrune(IEnumerable<string> stagingFolders, IEnumerable<string> projectFolders)
    {
        var sep = Path.DirectorySeparatorChar;
        var projects = projectFolders.Select(p => SafeFull(p)).Where(p => p.Length > 0).ToList();
        var result = new List<string>();
        foreach (var folder in stagingFolders)
        {
            var full = SafeFull(folder);
            if (full.Length == 0) continue;
            var used = projects.Any(p =>
                string.Equals(p, full, StringComparison.OrdinalIgnoreCase) ||
                p.StartsWith(full + sep, StringComparison.OrdinalIgnoreCase));
            if (!used) result.Add(folder);
        }

        return result;
    }

    private static string SafeFull(string path)
    {
        try { return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar); }
        catch (Exception) { return ""; }
    }
}

/// <summary>One build at a time for the whole Hub, whichever page started it.</summary>
public static class BuildLock
{
    private static readonly object Gate = new();
    private static CancellationTokenSource? _source;
    private static Action? _killer;
    private static string _id = "";

    public static bool IsBusy
    {
        get { lock (Gate) return _source is not null; }
    }

    public static string CurrentId
    {
        get { lock (Gate) return _id; }
    }

    public static bool TryAcquire(string id, CancellationTokenSource source)
    {
        lock (Gate)
        {
            if (_source is not null) return false;
            _source = source;
            _id = id;
            return true;
        }
    }

    public static void Release()
    {
        lock (Gate)
        {
            _source = null;
            _killer = null;
            _id = "";
        }
    }

    /// <summary>What stops the build's process tree at once, without waiting on anything.</summary>
    public static void SetKiller(Action? killer)
    {
        lock (Gate) _killer = killer;
    }

    /// <summary>Asks the running build, if any, to stop. Safe from any thread, and never waits.</summary>
    public static void RequestStop()
    {
        CancellationTokenSource? source;
        Action? killer;
        lock (Gate)
        {
            source = _source;
            killer = _killer;
        }

        try { source?.Cancel(); } catch (ObjectDisposedException) { }
        try { killer?.Invoke(); } catch (Exception) { }
    }
}

/// <summary>Small state files: read without ever losing what is on disk, written whole.</summary>
public static class StateFile
{
    /// <summary>
    /// Reads a JSON list. A missing file is an empty list. A file that cannot be parsed is copied
    /// to a ".bad" file next to it first, so the next save cannot erase the only copy. False
    /// means the file could not even be read (in use, say): the caller must not save over it.
    /// </summary>
    public static bool TryReadList<T>(string path, JsonSerializerOptions options, string what, out List<T> list)
    {
        list = new List<T>();
        try
        {
            if (!File.Exists(path)) return true;

            string text;
            try
            {
                text = File.ReadAllText(path);
            }
            catch (IOException ex)
            {
                Log.Warn($"Builder: {what} could not be read right now ({ex.Message}), so it is left as it is");
                return false;
            }

            try
            {
                list = JsonSerializer.Deserialize<List<T>>(text, options) ?? new List<T>();
                return true;
            }
            catch (JsonException ex)
            {
                try { File.Copy(path, path + ".bad", true); } catch (Exception) { /* best effort */ }
                Log.Warn($"Builder: {what} could not be understood ({ex.Message}); a copy was kept as {Path.GetFileName(path)}.bad");
                list = new List<T>();
                return true;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Builder: {what} could not be read ({ex.Message}), so it is left as it is");
            return false;
        }
    }
}

public enum GateAction { None, Enroll, Revoke }

public readonly record struct GateVerdict(bool Open, GateAction Action, string Reason);

/// <summary>
/// The Builder gate's decision as a function of what was read, with no registry and no disk in
/// it. This is a simple switch, not a security boundary.
/// </summary>
public static class GateRules
{
    /// <summary>The version that introduced the gate. Only evidence from before it counts.</summary>
    public static readonly Version Baseline = new(0, 1, 18, 1);

    /// <summary>When that version was published. An app installed after this says nothing about earlier history.</summary>
    public static readonly DateTimeOffset BaselineShipped = new(2026, 12, 4, 23, 24, 11, TimeSpan.FromHours(2));

    public static GateVerdict Decide(bool unlockFile, string fingerprint, string[]? grant, string[] current, Func<bool> earlierHistory)
    {
        if (unlockFile) return new GateVerdict(true, GateAction.Enroll, "");

        if (string.IsNullOrEmpty(fingerprint))
        {
            return new GateVerdict(false, GateAction.None, "no machine identity could be read, so the Builder stays hidden");
        }

        if (grant is null || grant.Length == 0)
        {
            return earlierHistory()
                ? new GateVerdict(true, GateAction.Enroll, "enrolled this machine once, the Builder is available from here on")
                : new GateVerdict(false, GateAction.None, "first run on this machine, so the Builder stays hidden");
        }

        const string notEnrolled = "this is not the enrolled machine, so the Builder stays hidden";

        // The markers earlier versions wrote were given on weaker evidence than today's, so
        // they stand only while the evidence from before the gate still shows.
        GateVerdict Recheck() => earlierHistory()
            ? new GateVerdict(true, GateAction.Enroll, "")
            : new GateVerdict(false, GateAction.Revoke, "this machine has no Hub history from before the gate, so its earlier enrollment is withdrawn");

        if (grant.Length == 1)
        {
            return string.Equals(grant[0], fingerprint, StringComparison.OrdinalIgnoreCase)
                ? Recheck()
                : new GateVerdict(false, GateAction.None, notEnrolled);
        }

        if (grant.Length == 4 && (grant[0] == "v2" || grant[0] == "v3"))
        {
            var matches = 0;
            for (var i = 0; i < 3 && i < current.Length; i++)
            {
                if (current[i].Length > 0 && string.Equals(grant[i + 1], current[i], StringComparison.OrdinalIgnoreCase)) matches++;
            }

            if (matches < 2) return new GateVerdict(false, GateAction.None, notEnrolled);
            if (grant[0] == "v3") return new GateVerdict(true, matches < 3 ? GateAction.Enroll : GateAction.None, "");
            return Recheck();
        }

        return earlierHistory()
            ? new GateVerdict(true, GateAction.Enroll, "the marker could not be read, enrolled again from the history")
            : new GateVerdict(false, GateAction.None, "the marker could not be read, so the Builder stays hidden");
    }

    /// <summary>
    /// True when the Hub ran here before the gate existed: another app installed before the gate
    /// shipped (or with no install time at all, as the oldest records have), the log's first
    /// line from an older Hub, or an older Hub folder still on disk. Apps installed since say
    /// nothing, so a machine that only ever had the public Hub never qualifies.
    /// </summary>
    public static bool HasEarlierHistory(IEnumerable<DateTimeOffset?> otherAppInstallTimes, string? firstLogLine, IEnumerable<string> hubVersionFolders)
    {
        if (otherAppInstallTimes.Any(t => t is null || t.Value < BaselineShipped)) return true;

        if (!string.IsNullOrEmpty(firstLogLine))
        {
            // A line reads like "2026-12-04 22:00:00 INFO MatboHub 0.1.17 starting".
            var marker = firstLogLine.IndexOf("MatboHub ", StringComparison.Ordinal);
            if (marker >= 0)
            {
                var rest = firstLogLine.Substring(marker + "MatboHub ".Length).Trim();
                var space = rest.IndexOf(' ');
                var version = space > 0 ? rest.Substring(0, space) : rest;
                if (Version.TryParse(version, out var older) && older < Baseline) return true;
            }
        }

        return hubVersionFolders.Any(f => Version.TryParse(f, out var older) && older < Baseline);
    }
}
