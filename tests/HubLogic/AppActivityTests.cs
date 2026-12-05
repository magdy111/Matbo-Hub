using MatboHub.Services;
using static MatboHub.Services.AppActivity;

namespace HubLogic;

// Finding: the automatic update closed (and then killed) apps that were in the middle of work.
// These tests are the rules that decide "busy", and the decisions the updater makes from them.
public static class AppActivityTests
{
    static readonly DateTimeOffset T0 = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    static Sample S(double seconds, params ProcessSample[] p) => new(T0.AddSeconds(seconds), p);
    static ProcessSample P(int pid, long io, double cpuSeconds) => new(pid, io, TimeSpan.FromSeconds(cpuSeconds));

    static void FreshData() => Log.DataDirectoryOverride = T.TempDir("activity");

    static void WriteBusyFile(string id, string json, DateTime writtenUtc)
    {
        Directory.CreateDirectory(BusyDirectory);
        var path = MarkerPath(id);
        File.WriteAllText(path, json);
        File.SetLastWriteTimeUtc(path, writtenUtc);
    }

    public static void All()
    {
        // ---- the measurement ----
        T.Run("a copy in progress (2 MB/s of disk traffic) is busy", () =>
        {
            T.True(Decide(S(0, P(1, 0, 1)), S(2, P(1, 4_000_000, 1.0)), out _), "busy");
        });

        T.Run("an open but idle app is not busy", () =>
        {
            T.True(!Decide(S(0, P(1, 1_000_000, 5)), S(2, P(1, 1_010_000, 5.02)), out _), "idle");
        });

        T.Run("heavy processor use with no disk traffic is busy (building an archive)", () =>
        {
            T.True(Decide(S(0, P(1, 0, 5)), S(2, P(1, 0, 6.5)), out _), "busy");
        });

        T.Run("work in a child process counts", () =>
        {
            T.True(Decide(S(0, P(1, 0, 1), P(2, 0, 1)), S(2, P(1, 0, 1), P(2, 3_000_000, 1)), out _), "busy");
        });

        T.Run("thresholds: just under is idle, at the line is busy", () =>
        {
            var under = (long)(BusyBytesPerSecond * 2) - 1;
            var at = (long)(BusyBytesPerSecond * 2);
            T.True(!Decide(S(0, P(1, 0, 0)), S(2, P(1, under, 0)), out _), "just under idle");
            T.True(Decide(S(0, P(1, 0, 0)), S(2, P(1, at, 0)), out _), "at the line busy");
            T.True(!Decide(S(0, P(1, 0, 0)), S(2, P(1, 0, 0.19)), out _), "cpu just under idle");
            T.True(Decide(S(0, P(1, 0, 0)), S(2, P(1, 0, 0.2)), out _), "cpu at the line busy");
        });

        T.Run("a counter that went backwards (recycled pid) counts as zero, not as work", () =>
        {
            T.True(!Decide(S(0, P(1, 9_000_000, 9)), S(2, P(1, 10, 0.1)), out _), "idle");
        });

        T.Run("when nothing can be compared the app is treated as busy", () =>
        {
            T.True(Decide(S(0, P(1, 0, 0)), S(2, P(2, 0, 0)), out _), "different processes");
            T.True(Decide(S(0), S(2), out _), "no processes");
            T.True(Decide(S(0, P(1, 0, 0)), S(0.01, P(1, 0, 0)), out _), "samples too close");
        });

        // ---- the app's own note ----
        T.Run("a fresh busy note means busy, even when the app looks idle", () =>
        {
            FreshData();
            WriteBusyFile("transfer", "{\"Pid\":4242,\"What\":\"copying 3 files\"}", T0.UtcDateTime.AddSeconds(-30));
            var a = Evaluate("transfer", true, () => throw new Exception("must not sample"), _ => { }, T0, pid => pid == 4242);
            T.True(a.Busy && a.Reason.Contains("copying 3 files"), "busy with the app's own words");
        });

        T.Run("a stale busy note is ignored", () =>
        {
            FreshData();
            WriteBusyFile("transfer", "{\"Pid\":4242}", T0.UtcDateTime.AddMinutes(-10));
            T.True(!CooperativeBusy("transfer", T0, _ => true, out _), "stale");
        });

        T.Run("a busy note from a process that is gone is ignored", () =>
        {
            FreshData();
            WriteBusyFile("transfer", "{\"Pid\":4242}", T0.UtcDateTime.AddSeconds(-5));
            T.True(!CooperativeBusy("transfer", T0, _ => false, out _), "dead pid");
        });

        T.Run("a busy note that cannot be read counts as busy", () =>
        {
            FreshData();
            WriteBusyFile("transfer", "not json", T0.UtcDateTime.AddSeconds(-5));
            T.True(CooperativeBusy("transfer", T0, _ => true, out _), "corrupt");
        });

        // ---- the whole check ----
        T.Run("not running: nothing to wait for, and nothing is sampled", () =>
        {
            FreshData();
            var a = Evaluate("transfer", false, () => throw new Exception("must not sample"), _ => { }, T0, _ => true);
            T.True(!a.Running && !a.Busy, "not running");
        });

        T.Run("running and copying: busy", () =>
        {
            FreshData();
            var n = 0;
            var a = Evaluate("transfer", true, () => n++ == 0 ? S(0, P(1, 0, 0)) : S(2, P(1, 8_000_000, 0)), _ => { }, T0, _ => true);
            T.True(a.Running && a.Busy, "busy");
        });

        T.Run("running and idle: not busy", () =>
        {
            FreshData();
            var n = 0;
            var a = Evaluate("transfer", true, () => n++ == 0 ? S(0, P(1, 0, 0)) : S(2, P(1, 100, 0)), _ => { }, T0, _ => true);
            T.True(a.Running && !a.Busy, "idle");
        });

        T.Run("if it cannot be measured, the app is treated as busy", () =>
        {
            FreshData();
            var a = Evaluate("transfer", true, () => throw new InvalidOperationException("no access"), _ => { }, T0, _ => true);
            T.True(a.Running && a.Busy, "busy");
        });

        // ---- what the updater does with it ----
        var busyTransfer = new Activity(true, true, "copying");
        var idle = new Activity(true, false, "idle");

        T.Run("updater: a busy Transfer is skipped and the Hub update still goes ahead", () =>
        {
            var rows = new[] { "transfer", "matbo-hub" };
            var skipped = new List<string>();
            var pick = AutoUpdateGate.PickRow(rows, _ => true, r => r == "matbo-hub",
                r => r == "transfer" ? busyTransfer : idle, (r, why) => skipped.Add(r));
            T.Eq("matbo-hub", pick, "picked");
            T.Eq("transfer", string.Join(",", skipped), "deferred");
        });

        T.Run("updater: only a busy app has an update, so nothing is installed", () =>
        {
            var pick = AutoUpdateGate.PickRow(new[] { "transfer" }, _ => true, _ => false, _ => busyTransfer, (_, _) => { });
            T.True(pick is null, "nothing picked");
        });

        T.Run("updater: an idle running app is updated", () =>
        {
            var pick = AutoUpdateGate.PickRow(new[] { "transfer" }, _ => true, _ => false, _ => idle, (_, _) => { });
            T.Eq("transfer", pick, "picked");
        });

        T.Run("updater: an app that is not running is updated without any measuring", () =>
        {
            var pick = AutoUpdateGate.PickRow(new[] { "transfer" }, _ => true, _ => false, _ => Activity.NotRunning, (_, _) => { });
            T.Eq("transfer", pick, "picked");
        });

        T.Run("updater: after the install, an app that became busy is left running", () =>
        {
            T.Eq(AutoUpdateGate.AfterInstall.LeaveRunning, AutoUpdateGate.DecideAfterInstall(busyTransfer), "busy");
            T.Eq(AutoUpdateGate.AfterInstall.Relaunch, AutoUpdateGate.DecideAfterInstall(idle), "idle");
            T.Eq(AutoUpdateGate.AfterInstall.Nothing, AutoUpdateGate.DecideAfterInstall(Activity.NotRunning), "closed");
        });
    }
}
