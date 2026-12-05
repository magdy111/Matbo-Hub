using System;

namespace MatboHub.Services;

public static class VersionUtil
{
    /// <summary>Returns 1 when a is newer, -1 when b is newer, 0 when equal. A prerelease (1.2.0-beta) is older than its release (1.2.0).</summary>
    public static int Compare(string a, string b)
    {
        var pa = Split(a, out var prA);
        var pb = Split(b, out var prB);
        var len = Math.Max(pa.Length, pb.Length);
        for (var i = 0; i < len; i++)
        {
            var x = i < pa.Length ? pa[i] : 0;
            var y = i < pb.Length ? pb[i] : 0;
            if (x != y) return x > y ? 1 : -1;
        }
        if (prA.Length == 0 && prB.Length == 0) return 0;
        if (prA.Length == 0) return 1;
        if (prB.Length == 0) return -1;
        var n = Math.Max(prA.Length, prB.Length);
        for (var i = 0; i < n; i++)
        {
            if (i >= prA.Length) return -1;
            if (i >= prB.Length) return 1;
            var aNum = int.TryParse(prA[i], out var xa);
            var bNum = int.TryParse(prB[i], out var xb);
            int c;
            if (aNum && bNum) c = xa.CompareTo(xb);
            else if (aNum) c = -1;
            else if (bNum) c = 1;
            else c = string.CompareOrdinal(prA[i], prB[i]);
            if (c != 0) return c > 0 ? 1 : -1;
        }
        return 0;
    }

    private static int[] Split(string version, out string[] pre)
    {
        pre = Array.Empty<string>();
        if (string.IsNullOrWhiteSpace(version)) return Array.Empty<int>();
        var core = version.Trim().TrimStart('v', 'V');
        var plus = core.IndexOf('+');
        if (plus >= 0) core = core[..plus];
        var dash = core.IndexOf('-');
        if (dash >= 0)
        {
            pre = core[(dash + 1)..].Split('.', StringSplitOptions.RemoveEmptyEntries);
            core = core[..dash];
        }
        var parts = core.Split('.');
        var result = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            result[i] = int.TryParse(parts[i], out var value) ? value : 0;
        }
        return result;
    }
}
