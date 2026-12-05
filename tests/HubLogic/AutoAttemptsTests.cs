using MatboHub.Services;

namespace HubLogic;

// Finding: a failed download used the version up. The updater wrote "id@version" before the
// download and never tried that version again, so one network blip meant no automatic update
// for that release. It also ran from the saved catalog while offline.
public static class AutoAttemptsTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    static AutoAttempts Make(List<string> saved, Dictionary<string, DateTimeOffset>? pauses = null) =>
        new(saved, pauses ?? new(StringComparer.OrdinalIgnoreCase));

    public static void All()
    {
        T.Run("a download that failed is tried again after the pause, and not before", () =>
        {
            var saved = new List<string>();
            var pauses = new Dictionary<string, DateTimeOffset>();
            var key = AutoAttempts.Key("transfer", "1.2.0");
            var a = Make(saved, pauses);
            a.Started(key);
            a.DownloadFailed(key, Now);
            T.True(saved.Count == 0, "not written down as tried");
            T.True(!Make(saved, pauses).MayTry(key, Now.AddMinutes(5)), "paused");
            T.True(Make(saved, pauses).MayTry(key, Now.AddMinutes(31)), "allowed again");
        });

        T.Run("a release that crashed the install is still never repeated", () =>
        {
            var saved = new List<string>();
            var key = AutoAttempts.Key("transfer", "1.2.0");
            Make(saved).Started(key);
            T.True(!Make(saved).MayTry(key, Now.AddDays(3)), "not repeated");
        });

        T.Run("the pause on one release does not hold a newer one", () =>
        {
            var saved = new List<string>();
            var pauses = new Dictionary<string, DateTimeOffset>();
            var a = Make(saved, pauses);
            a.DownloadFailed(AutoAttempts.Key("transfer", "1.2.0"), Now);
            T.True(a.MayTry(AutoAttempts.Key("transfer", "1.3.0"), Now), "next release ok");
        });

        T.Run("the saved list is trimmed to twenty", () =>
        {
            var saved = new List<string>();
            var a = Make(saved);
            for (var i = 0; i < 30; i++) a.Started("x@" + i);
            T.Eq(20, saved.Count, "kept");
            T.True(saved.Contains("x@29") && !saved.Contains("x@0"), "newest kept");
        });

        T.Run("offline: the updater waits, online it goes ahead", () =>
        {
            T.True(AutoUpdateGate.WaitReason(false, false, false, true, offline: true) is not null, "waits offline");
            T.Eq<string?>(null, AutoUpdateGate.WaitReason(false, false, false, true, offline: false), "goes online");
        });
    }
}
