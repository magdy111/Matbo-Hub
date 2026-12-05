namespace MatboHub.Services;

/// <summary>
/// The launcher's decision while it watches a new build come up, kept apart so it can be tested.
///
/// It used to give a started build 25 seconds. A build that was alive but slow, on its first run
/// or under an antivirus scan, was rolled back anyway: the old version was put back, a failure
/// was reported and "did not start" was shown, while the new copy was still coming up. Now a
/// build that is alive is given up to two minutes. Only one that has exited, or one that is still
/// silent after that, counts as not having started.
/// </summary>
public static class LaunchWatch
{
    public const int UnwatchedSeconds = 10;
    public const int AliveCeilingSeconds = 120;

    public enum Verdict { Wait, Confirmed, RunningWithoutMarker, RollBack }

    public static Verdict Decide(bool watched, bool markerGone, bool startFailedOrExited, int elapsedSeconds)
    {
        if (watched && markerGone) return Verdict.Confirmed;
        if (startFailedOrExited) return Verdict.RollBack;

        if (!watched)
            return elapsedSeconds >= UnwatchedSeconds ? Verdict.RunningWithoutMarker : Verdict.Wait;

        return elapsedSeconds >= AliveCeilingSeconds ? Verdict.RollBack : Verdict.Wait;
    }
}
