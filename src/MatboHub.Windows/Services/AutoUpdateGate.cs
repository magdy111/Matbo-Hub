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
    public static string? WaitReason(bool installing, bool hubUpdatePending, bool buildRunning, bool windowQuiet)
    {
        if (installing) return "an install is running";
        if (hubUpdatePending) return "an update of the Hub is still waiting to confirm it started";
        if (buildRunning) return "a build is running";
        if (!windowQuiet) return "the window is in use";
        return null;
    }
}
