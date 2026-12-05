using System;
using System.Collections.Generic;

namespace MatboHub.Services;

/// <summary>
/// Which releases the automatic updater has already tried, so a release that crashes the
/// install is not tried again on every check.
///
/// A release that only failed to download is not "tried": a network blip is not a reason to
/// give up on a version for good. It is retried after a pause, and the pause is kept in memory
/// so a bad connection costs one attempt every half hour and nothing more.
/// </summary>
public sealed class AutoAttempts
{
    public static readonly TimeSpan DownloadPause = TimeSpan.FromMinutes(30);
    private const int Keep = 20;

    private readonly List<string> _tried;
    private readonly Dictionary<string, DateTimeOffset> _pausedUntil;

    /// <summary>
    /// The saved list is the one inside the settings object being saved, so it survives a restart.
    /// The pauses are passed in by the caller and kept for the session; the settings are loaded
    /// afresh on every run, so this object must not outlive one.
    /// </summary>
    public AutoAttempts(List<string> saved, Dictionary<string, DateTimeOffset> pauses)
    {
        _tried = saved;
        _pausedUntil = pauses;
    }

    public static string Key(string id, string version) => id + "@" + version;

    public bool MayTry(string key, DateTimeOffset now)
    {
        if (_tried.Exists(x => string.Equals(x, key, StringComparison.OrdinalIgnoreCase))) return false;
        return !_pausedUntil.TryGetValue(key, out var until) || now >= until;
    }

    /// <summary>Written before the download, so a crash during the install never loops on one release.</summary>
    public void Started(string key)
    {
        if (!_tried.Exists(x => string.Equals(x, key, StringComparison.OrdinalIgnoreCase))) _tried.Add(key);
        while (_tried.Count > Keep) _tried.RemoveAt(0);
    }

    /// <summary>The download did not finish: take the release back off the list and wait a while.</summary>
    public void DownloadFailed(string key, DateTimeOffset now)
    {
        _tried.RemoveAll(x => string.Equals(x, key, StringComparison.OrdinalIgnoreCase));
        _pausedUntil[key] = now + DownloadPause;
    }
}
