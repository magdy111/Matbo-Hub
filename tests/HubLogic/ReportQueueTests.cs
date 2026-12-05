using MatboHub.Services;
using static MatboHub.Services.ReportQueueRules;

namespace HubLogic;

// Finding: one report the server refused for good sat at the head of the queue, was retried on
// every start, and kept the reports behind it from ever going out.
public static class ReportQueueTests
{
    // The queue pass, driven by the real rule: each entry has its server answer for every start.
    static List<string> Run(List<(string name, int status, int refusals)> queue, int starts)
    {
        var sent = new List<string>();
        var held = queue.ToList();
        for (var s = 0; s < starts; s++)
        {
            foreach (var e in held.ToList())
            {
                var refusals = e.status is not 0 and not 408 and < 500 and not 200 ? e.refusals + 1 : e.refusals;
                var i = held.FindIndex(x => x.name == e.name);
                held[i] = (e.name, e.status, refusals);
                var step = Decide(e.status == 200, e.status, refusals);
                if (step == Step.Sent) { sent.Add(e.name); held.RemoveAt(i); continue; }
                if (step == Step.Drop) { held.RemoveAt(i); continue; }
                if (step == Step.KeepAndContinue) continue;
                break; // GoQuiet and StopKeepAll end the pass
            }
        }
        return sent;
    }

    public static void All()
    {
        T.Run("a report the server keeps refusing no longer blocks the ones behind it", () =>
        {
            var sent = Run(new() { ("refused", 422, 0), ("good", 200, 0) }, starts: 1);
            T.Eq("good", string.Join(",", sent), "the second one went on the very first start");
        });

        T.Run("a refused report is given up on after three refusals", () =>
        {
            T.Eq(Step.KeepAndContinue, Decide(false, 422, 1), "first");
            T.Eq(Step.KeepAndContinue, Decide(false, 422, 2), "second");
            T.Eq(Step.Drop, Decide(false, 422, 3), "third");
        });

        T.Run("no network or a server fault keeps everything and stops", () =>
        {
            foreach (var status in new[] { 0, 408, 500, 502, 503 })
                T.Eq(Step.StopKeepAll, Decide(false, status, 0), "status " + status);
        });

        T.Run("a transient failure never counts toward giving up", () =>
        {
            var sent = Run(new() { ("a", 0, 0), ("b", 200, 0) }, starts: 5);
            T.True(sent.Count == 0, "nothing goes while the network is down, and nothing is dropped");
        });

        T.Run("slow down still means quiet, and success is success", () =>
        {
            T.Eq(Step.GoQuiet, Decide(false, 429, 0), "429");
            T.Eq(Step.Sent, Decide(true, 200, 0), "ok");
        });

        T.Run("auth refusals (403) and oversize (413) are treated as refusals, not outages", () =>
        {
            T.Eq(Step.KeepAndContinue, Decide(false, 403, 1), "403");
            T.Eq(Step.KeepAndContinue, Decide(false, 413, 1), "413");
        });
    }
}
