using System;

namespace MatboHub.Services;

/// <summary>
/// The conditions under which the automatic updater waits. Kept apart from the updater so the
/// rules can be tested on their own.
/// </summary>
public static class AutoUpdateGate
{
    /// <summary>
    /// Only the Hub's own update can hold the updater: a new Hub that has not yet shown it
    /// started. Another app's install says nothing about whether the Hub may update.
    /// </summary>
    public static bool HubUpdatePending() => PendingMarker.Read(PendingMarker.HubId) is not null;

    /// <summary>Why the updater has to wait now, or null when it may go ahead.</summary>
    public static string? WaitReason(bool installing, bool hubUpdatePending, bool buildRunning, bool windowQuiet, bool offline = false)
    {
        if (offline) return "there is no live answer from the network, only the saved catalog";
        if (installing) return "an install is running";
        if (hubUpdatePending) return "an update of the Hub is still waiting to confirm it started";
        if (buildRunning) return "a build is running";
        if (!windowQuiet) return "the window is in use";
        return null;
    }

    /// <summary>
    /// The first row the updater may install now. An app that is running and busy is skipped,
    /// and not marked as attempted, so the next check looks at it again. The Hub itself is
    /// never judged by this: it has its own handoff.
    /// </summary>
    public static T? PickRow<T>(
        System.Collections.Generic.IEnumerable<T> rows,
        Func<T, bool> eligible,
        Func<T, bool> isHub,
        Func<T, AppActivity.Activity> activity,
        Action<T, string> deferred) where T : class
    {
        foreach (var row in rows)
        {
            if (!eligible(row)) continue;
            if (isHub(row)) return row;

            var state = activity(row);
            if (state.Busy)
            {
                deferred(row, state.Reason);
                continue;
            }

            return row;
        }

        return null;
    }

    public enum AfterInstall { Nothing, Relaunch, LeaveRunning }

    /// <summary>
    /// What to do with a running copy once its update is installed. A copy that turned busy
    /// while the download ran is left alone; it picks up the new version the next time it starts.
    /// </summary>
    public static AfterInstall DecideAfterInstall(AppActivity.Activity now) =>
        !now.Running ? AfterInstall.Nothing : now.Busy ? AfterInstall.LeaveRunning : AfterInstall.Relaunch;
}
