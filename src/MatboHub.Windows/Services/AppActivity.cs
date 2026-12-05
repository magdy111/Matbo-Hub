using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;

namespace MatboHub.Services;

/// <summary>
/// Whether an app is in the middle of work, as opposed to merely having a window open.
/// An update must never close an app that is copying files or building an archive.
///
/// Two signals. An app can say so itself with a small file in the Hub's data folder
/// (busy\&lt;id&gt;.json); that is exact, and fresh for two minutes at a time. Without it the Hub
/// watches the app's own processes for a couple of seconds: steady disk traffic or a busy
/// processor means work. When the Hub cannot tell, it assumes the app is busy, because
/// waiting costs nothing and killing a copy in progress does.
/// </summary>
public static class AppActivity
{
    public static readonly TimeSpan SampleWindow = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan MarkerFresh = TimeSpan.FromMinutes(2);

    /// <summary>Disk traffic, read plus written, above which an app counts as working.</summary>
    public const double BusyBytesPerSecond = 256 * 1024;

    /// <summary>Share of one processor core above which an app counts as working.</summary>
    public const double BusyCpuShare = 0.10;

    public readonly record struct Activity(bool Running, bool Busy, string Reason)
    {
        public static Activity NotRunning => new(false, false, "not running");
    }

    public readonly record struct ProcessSample(int Pid, long IoBytes, TimeSpan Cpu);

    public sealed record Sample(DateTimeOffset At, IReadOnlyList<ProcessSample> Processes);

    public static string BusyDirectory => Path.Combine(Log.DataDirectory, "busy");

    // ---- the cooperative marker ------------------------------------------------------------

    public static string MarkerPath(string id)
    {
        var safe = new char[id.Length];
        for (var i = 0; i < id.Length; i++)
        {
            var c = id[i];
            safe[i] = char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_' ? c : '_';
        }

        return Path.Combine(BusyDirectory, new string(safe) + ".json");
    }

    private sealed class BusyFile
    {
        public int Pid { get; set; }
        public string What { get; set; } = "";
    }

    /// <summary>
    /// True when the app has said, in the last two minutes, that it is working. A marker whose
    /// process is gone is a crash leftover and means nothing; a marker that cannot be read is
    /// treated as busy, since something wrote it.
    /// </summary>
    public static bool CooperativeBusy(string id, DateTimeOffset now, Func<int, bool> alive, out string reason)
    {
        reason = "";
        try
        {
            var path = MarkerPath(id);
            if (!File.Exists(path)) return false;

            var age = now - new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero);
            if (age > MarkerFresh) return false;

            int pid = 0;
            string what = "";
            try
            {
                var file = JsonSerializer.Deserialize<BusyFile>(File.ReadAllText(path));
                pid = file?.Pid ?? 0;
                what = file?.What ?? "";
            }
            catch (Exception)
            {
                reason = "the app left a busy note the Hub could not read";
                return true;
            }

            if (pid > 0 && !alive(pid)) return false;

            reason = string.IsNullOrEmpty(what) ? "the app says it is working" : "the app says it is working: " + what;
            return true;
        }
        catch (Exception ex)
        {
            reason = "the busy note could not be checked (" + ex.Message + ")";
            return true;
        }
    }

    // ---- the measurement -------------------------------------------------------------------

    /// <summary>
    /// Compares two samples of the same processes. Only processes present in both count, a
    /// counter that went backwards (a recycled process id) counts as zero.
    /// </summary>
    public static bool Decide(Sample first, Sample second, out string reason)
    {
        var seconds = (second.At - first.At).TotalSeconds;
        if (seconds <= 0.1)
        {
            reason = "the two samples were too close to compare";
            return true;
        }

        var before = new Dictionary<int, ProcessSample>();
        foreach (var p in first.Processes) before[p.Pid] = p;

        long io = 0;
        double cpu = 0;
        var matched = 0;
        foreach (var p in second.Processes)
        {
            if (!before.TryGetValue(p.Pid, out var was)) continue;
            matched++;
            io += Math.Max(0, p.IoBytes - was.IoBytes);
            cpu += Math.Max(0, (p.Cpu - was.Cpu).TotalSeconds);
        }

        if (matched == 0)
        {
            reason = "the running processes changed during the check";
            return true;
        }

        var bytesPerSecond = io / seconds;
        var cpuShare = cpu / seconds;

        if (bytesPerSecond >= BusyBytesPerSecond)
        {
            reason = $"disk traffic {bytesPerSecond / 1024:0} KB/s";
            return true;
        }

        if (cpuShare >= BusyCpuShare)
        {
            reason = $"processor use {cpuShare * 100:0}%";
            return true;
        }

        reason = $"idle ({bytesPerSecond / 1024:0} KB/s, {cpuShare * 100:0}% of a core)";
        return false;
    }

    /// <summary>The whole decision, with the outside world passed in so it can be tested.</summary>
    public static Activity Evaluate(
        string id,
        bool running,
        Func<Sample> sample,
        Action<TimeSpan> wait,
        DateTimeOffset now,
        Func<int, bool> alive)
    {
        if (!running) return Activity.NotRunning;

        if (CooperativeBusy(id, now, alive, out var told)) return new Activity(true, true, told);

        try
        {
            var first = sample();
            wait(SampleWindow);
            var second = sample();
            var busy = Decide(first, second, out var why);
            return new Activity(true, busy, why);
        }
        catch (Exception ex)
        {
            return new Activity(true, true, "it could not be measured (" + ex.Message + ")");
        }
    }

    /// <summary>The real thing: looks at the processes under the app's current version folder.</summary>
    public static Task<Activity> CheckAsync(string id, string versionFolder) =>
        Task.Run(() =>
        {
            var found = AppRelauncher.FindUnder(versionFolder);
            try
            {
                var activity = Evaluate(
                    id,
                    found.Count > 0,
                    () => Take(found),
                    span => System.Threading.Thread.Sleep(span),
                    DateTimeOffset.UtcNow,
                    IsAlive);
                Log.Info($"Activity: {id} is {(activity.Running ? (activity.Busy ? "busy" : "idle") : "not running")}: {activity.Reason}");
                return activity;
            }
            finally
            {
                foreach (var p in found) p.Dispose();
            }
        });

    private static Sample Take(List<Process> processes)
    {
        var list = new List<ProcessSample>();
        foreach (var p in processes)
        {
            p.Refresh();
            if (p.HasExited) continue;
            list.Add(new ProcessSample(p.Id, ReadWriteBytes(p), p.TotalProcessorTime));
        }

        return new Sample(DateTimeOffset.UtcNow, list);
    }

    private static bool IsAlive(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch (Exception)
        {
            return false;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessIoCounters(IntPtr process, out IoCounters counters);

    /// <summary>Bytes read plus written. "Other" is left out: it counts every window message.</summary>
    private static long ReadWriteBytes(Process p)
    {
        if (!GetProcessIoCounters(p.Handle, out var counters))
            throw new InvalidOperationException("Windows would not give the disk counters");

        return (long)(counters.ReadTransferCount + counters.WriteTransferCount);
    }
}
