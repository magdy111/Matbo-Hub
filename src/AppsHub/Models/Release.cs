using System;
using System.Collections.Generic;
using System.Linq;

namespace AppsHub.Models;

public sealed class ReleaseAsset
{
    public string Name { get; init; } = "";
    public string DownloadUrl { get; init; } = "";
    public string? Digest { get; init; }
    public long Size { get; init; }
}

public sealed class ReleaseInfo
{
    public string Version { get; init; } = "";
    public string Tag { get; init; } = "";
    public string Notes { get; init; } = "";
    public DateTimeOffset? PublishedAt { get; init; }
    public bool Prerelease { get; init; }
    public List<ReleaseAsset> Assets { get; init; } = new();

    public ReleaseAsset? AppAsset(string id)
    {
        var zips = Assets.Where(a => a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)).ToList();
        if (zips.Count == 0) return null;
        var named = zips.FirstOrDefault(a => a.Name.StartsWith(id, StringComparison.OrdinalIgnoreCase));
        return named ?? zips[0];
    }

    public ReleaseAsset? ChecksumAsset() =>
        Assets.FirstOrDefault(a =>
            a.Name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase) ||
            a.Name.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase));
}
