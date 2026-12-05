using MatboHub.Services;

namespace HubLogic;

// Third pass: install, upgrade and uninstall as a journey.
public static class JourneyTests
{
    public static void All()
    {
        T.Run("a second upgrade before the first has started keeps the last version that did start", () =>
        {
            var unconfirmed = new PendingMarker.Pending { Id = "transfer", Version = "2", PreviousVersion = "1" };
            T.Eq("1", PendingMarker.RollbackBase("2", unconfirmed), "rollback target");
        });
        T.Run("with nothing pending the replaced version is the rollback target", () =>
        {
            T.Eq("2", PendingMarker.RollbackBase("2", null), "no marker");
            var other = new PendingMarker.Pending { Id = "transfer", Version = "5", PreviousVersion = "4" };
            T.Eq("2", PendingMarker.RollbackBase("2", other), "marker for another version");
            var noPrev = new PendingMarker.Pending { Id = "transfer", Version = "2", PreviousVersion = "" };
            T.Eq("2", PendingMarker.RollbackBase("2", noPrev), "marker without a previous");
        });
        T.Run("the newest version folder on disk is found, and non-version folders are ignored", () =>
        {
            T.Eq("0.1.10", DiskVersions.Newest(new[] { "0.1.9", "_archive", "0.1.10", "0.1.2.part", "notes" }), "newest");
            T.Eq("", DiskVersions.Newest(new[] { "_archive", "x" }), "none");
            T.Eq("", DiskVersions.Newest(System.Array.Empty<string>()), "empty");
        });
    }
}
