using MatboHub.Services;
using static MatboHub.Services.LaunchWatch;

namespace HubLogic;

// Finding: the launcher rolled an update back after 25 s even when the new build was alive and
// still starting (first run, antivirus scan), then reported it as a failed start.
public static class LaunchWatchTests
{
    public static void All()
    {
        T.Run("a slow but alive build is not rolled back at 25 s, 60 s or 119 s", () =>
        {
            foreach (var s in new[] { 25, 26, 60, 119 })
                T.Eq(Verdict.Wait, Decide(true, false, false, s), s + " s");
        });

        T.Run("a slow build that confirms late is accepted", () =>
        {
            T.Eq(Verdict.Confirmed, Decide(true, true, false, 70), "confirmed at 70 s");
        });

        T.Run("a build that is still silent after two minutes is rolled back", () =>
        {
            T.Eq(Verdict.RollBack, Decide(true, false, false, 120), "120 s");
        });

        T.Run("a build that exited without confirming is rolled back at once", () =>
        {
            T.Eq(Verdict.RollBack, Decide(true, false, true, 1), "exited");
            T.Eq(Verdict.RollBack, Decide(false, false, true, 1), "exited, unwatched");
        });

        T.Run("without a marker, a build alive after ten seconds counts as started", () =>
        {
            T.Eq(Verdict.Wait, Decide(false, false, false, 9), "9 s");
            T.Eq(Verdict.RunningWithoutMarker, Decide(false, false, false, 10), "10 s");
        });
    }
}
