using System;

namespace MatboHub.Services;

public static class VersionUtil
{
    /// <summary>Returns 1 when a is newer, -1 when b is newer, 0 when equal.</summary>
    public static int Compare(string a, string b)
    {
        var pa = Split(a);
        var pb = Split(b);
        var len = Math.Max(pa.Length, pb.Length);
        for (var i = 0; i < len; i++)
        {
            var x = i < pa.Length ? pa[i] : 0;
            var y = i < pb.Length ? pb[i] : 0;
            if (x != y) return x > y ? 1 : -1;
        }
        return 0;
    }

    private static int[] Split(string version)
    {
        if (string.IsNullOrWhiteSpace(version)) return Array.Empty<int>();
        var core = version.Trim().TrimStart('v', 'V');
        var cut = core.IndexOfAny(new[] { '-', '+' });
        if (cut >= 0) core = core[..cut];
        var parts = core.Split('.');
        var result = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            result[i] = int.TryParse(parts[i], out var value) ? value : 0;
        }
        return result;
    }
}
