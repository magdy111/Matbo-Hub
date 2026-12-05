namespace MatboHub.Services;

/// <summary>
/// What the automatic report queue does after one send attempt. Only the queue's behaviour
/// lives here: nothing about what is sent, where, or with which key.
///
/// Before, every failure other than "slow down" ended the pass with the entry still at the
/// head. A report the server refused for good (a rejected body, say) was then retried on every
/// start, and the reports queued behind it never went out.
/// </summary>
public static class ReportQueueRules
{
    /// <summary>A refused report is given up on after this many refusals, over as many starts.</summary>
    public const int RefusalsBeforeDropping = 3;

    public enum Step
    {
        /// <summary>It went. Take it off the queue and carry on.</summary>
        Sent,
        /// <summary>The server asked for quiet. Stop everything until its wait is over.</summary>
        GoQuiet,
        /// <summary>No answer, or a server fault. Keep it and stop: what is behind it would fail the same way.</summary>
        StopKeepAll,
        /// <summary>The server said no to this report. Keep it for another try, and move on to the next one.</summary>
        KeepAndContinue,
        /// <summary>Refused too often. Take it off for good, and carry on.</summary>
        Drop
    }

    /// <param name="status">The HTTP status, or 0 when there was no answer.</param>
    /// <param name="refusalsIncludingThisOne">How many times this entry has been refused, this one counted.</param>
    public static Step Decide(bool ok, int status, int refusalsIncludingThisOne)
    {
        if (ok) return Step.Sent;
        if (status == 429) return Step.GoQuiet;
        if (status == 0 || status == 408 || status >= 500) return Step.StopKeepAll;
        return refusalsIncludingThisOne >= RefusalsBeforeDropping ? Step.Drop : Step.KeepAndContinue;
    }
}
