using System;
using System.Collections.Generic;

namespace MatboHub.Services;

/// <summary>
/// App files live per machine under Program Files, but the Hub's list of what is installed is per
/// Windows user. A second user who opens the Hub would see apps that are already on the disk as "not
/// installed". These two helpers let that Hub find the newest version folder that is really there.
/// </summary>
public static class DiskVersions
{
    /// <summary>Only names this app produced, like 0.1.13, are version folders.</summary>
    public static bool IsVersionName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        var digit = false;
        foreach (var c in name)
        {
            if (char.IsDigit(c)) { digit = true; continue; }
            if (c != '.') return false;
        }
        return digit;
    }

    /// <summary>The newest version among folder names, ignoring anything that is not a version. Empty when none.</summary>
    public static string Newest(IEnumerable<string> folderNames)
    {
        var best = "";
        foreach (var name in folderNames)
        {
            if (!IsVersionName(name)) continue;
            if (best.Length == 0 || VersionUtil.Compare(name, best) > 0) best = name;
        }
        return best;
    }
}
