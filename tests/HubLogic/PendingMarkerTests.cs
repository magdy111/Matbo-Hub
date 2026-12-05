using MatboHub.Services;

namespace HubLogic;

// Finding: one non-Hub install stopped automatic updates for everything.
// The install wrote the single shared marker, and only the Hub starting cleared it.
public static class PendingMarkerTests
{
    static string Fresh()
    {
        var d = T.TempDir("marker");
        Log.DataDirectoryOverride = d;
        return d;
    }

    public static void All()
    {
        T.Run("installing Transfer does not stop the Hub from updating", () =>
        {
            Fresh();
            // What InstallService does at the end of an install of Transfer.
            PendingMarker.Write("transfer", "1.0.0", "0.9.0");
            T.True(!AutoUpdateGate.HubUpdatePending(), "no Hub update is pending");
            T.Eq<string?>(null, AutoUpdateGate.WaitReason(false, AutoUpdateGate.HubUpdatePending(), false, true), "the updater may go ahead");
        });

        T.Run("the same still holds after every non-Hub app has been installed", () =>
        {
            Fresh();
            foreach (var id in new[] { "transfer", "project-archiver", "video-assets" })
                PendingMarker.Write(id, "1.0.0", "");
            T.True(!AutoUpdateGate.HubUpdatePending(), "no Hub update is pending");
        });

        T.Run("a Hub update still holds the updater until the new Hub confirms", () =>
        {
            Fresh();
            PendingMarker.Write("matbo-hub", "0.1.35", "0.1.34");
            T.True(AutoUpdateGate.HubUpdatePending(), "pending");
            T.True(AutoUpdateGate.WaitReason(false, AutoUpdateGate.HubUpdatePending(), false, true) is not null, "waits");
            T.True(!PendingMarker.Confirm("matbo-hub", "0.1.34"), "the old version does not confirm it");
            T.True(AutoUpdateGate.HubUpdatePending(), "still pending");
            T.True(PendingMarker.Confirm("matbo-hub", "0.1.35"), "the new version confirms it");
            T.True(!AutoUpdateGate.HubUpdatePending(), "cleared");
        });

        T.Run("the leftover file a 0.1.34 Transfer install made is ignored and then removed", () =>
        {
            var d = Fresh();
            // 0.1.34 wrote the shared file name with Transfer's id in it.
            File.WriteAllText(Path.Combine(d, "pending-update.json"),
                "{\"Id\":\"transfer\",\"Version\":\"1.0.0\",\"PreviousVersion\":\"\",\"At\":\"2026-12-05T10:00:00+02:00\"}");
            T.True(!AutoUpdateGate.HubUpdatePending(), "the Hub ignores it at once");
            PendingMarker.ClearStale(DateTimeOffset.Now);
            T.True(!File.Exists(Path.Combine(d, "pending-update.json")), "start-up removes it");
        });

        T.Run("start-up never removes a real Hub marker", () =>
        {
            Fresh();
            PendingMarker.Write("matbo-hub", "0.1.35", "0.1.34");
            PendingMarker.ClearStale(DateTimeOffset.Now);
            T.True(AutoUpdateGate.HubUpdatePending(), "still there");
        });

        T.Run("another app's marker expires, a recent one stays", () =>
        {
            var d = Fresh();
            PendingMarker.Write("transfer", "1.0.0", "");
            PendingMarker.ClearStale(DateTimeOffset.Now);
            T.True(File.Exists(PendingMarker.PathFor("transfer")), "recent stays");
            PendingMarker.ClearStale(DateTimeOffset.Now + TimeSpan.FromDays(2));
            T.True(!File.Exists(PendingMarker.PathFor("transfer")), "old goes");
        });

        T.Run("the Hub's marker keeps its old file name and fields", () =>
        {
            var d = Fresh();
            PendingMarker.Write("matbo-hub", "0.1.35", "0.1.34");
            var raw = File.ReadAllText(Path.Combine(d, "pending-update.json"));
            foreach (var key in new[] { "\"Id\"", "\"Version\"", "\"PreviousVersion\"", "\"At\"" })
                T.True(raw.Contains(key), "field " + key);
            T.Eq("0.1.34", PendingMarker.PreviousVersionFor("matbo-hub"), "previous version");
        });

        T.Run("an id with odd characters cannot escape the data folder", () =>
        {
            var d = Fresh();
            var p = PendingMarker.PathFor("..\\..\\evil/x");
            T.Eq(d, Path.GetDirectoryName(p)!, "folder");
        });

        T.Run("the other waiting reasons still work", () =>
        {
            T.True(AutoUpdateGate.WaitReason(true, false, false, true) is not null, "install");
            T.True(AutoUpdateGate.WaitReason(false, false, true, true) is not null, "build");
            T.True(AutoUpdateGate.WaitReason(false, false, false, false) is not null, "window in use");
            T.Eq<string?>(null, AutoUpdateGate.WaitReason(false, false, false, true), "idle");
        });
    }
}
