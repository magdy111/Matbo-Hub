using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AppsHub.Models;

namespace AppsHub.Services;

public sealed class ReleasesResult
{
    public ReleaseInfo? Release { get; init; }
    public string Message { get; init; } = "";
    public bool NotFound { get; init; }
    public bool RateLimited { get; init; }
    public bool NoRelease { get; init; }

    public bool Ok => Release is not null;
}

/// <summary>
/// Reads GitHub Releases directly. No catalog file, nothing to host: the repository
/// is the source of truth, and the release body is the "what's new" text.
/// </summary>
public static class ReleasesClient
{
    private const string ApiVersion = "2022-11-28";
    private const string UserAgent = "AppsHub-Windows/0.1.10";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    // repo -> (etag, body). Kept for the session so repeated checks cost a 304, not a full read.
    private static readonly Dictionary<string, (string Etag, string Json)> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static async Task<ReleasesResult> GetLatestAsync(RegistryEntry entry, string channel, CancellationToken token)
    {
        if (!entry.HasRepo)
        {
            return new ReleasesResult { Message = "No repository configured" };
        }

        var url = $"https://api.github.com/repos/{entry.Repo}/releases?per_page=20";
        var key = entry.Repo;

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.UserAgent.ParseAdd(UserAgent);
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", ApiVersion);
        if (Cache.TryGetValue(key, out var cached))
        {
            request.Headers.TryAddWithoutValidation("If-None-Match", cached.Etag);
        }

        HttpResponseMessage response;
        try
        {
            response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log.Warn($"Releases: could not reach GitHub for {entry.Repo}: {ex.GetType().Name}: {ex.Message}");
            return new ReleasesResult { Message = "Could not reach GitHub" };
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotModified && Cache.TryGetValue(key, out var hit))
            {
                Log.Info($"Releases: {entry.Repo} unchanged (304)");
                return FromJson(hit.Json, entry, channel);
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                Log.Warn($"Releases: {entry.Repo} returned 404");
                return new ReleasesResult
                {
                    NotFound = true,
                    Message = "Repository not found, private, or the name is wrong"
                };
            }

            var code = (int)response.StatusCode;
            if (code == 403 || code == 429)
            {
                Log.Warn($"Releases: {entry.Repo} rate limited ({code})");
                return new ReleasesResult
                {
                    RateLimited = true,
                    Message = "GitHub rate limit reached, try again later"
                };
            }

            if (!response.IsSuccessStatusCode)
            {
                Log.Warn($"Releases: {entry.Repo} returned {code}");
                return new ReleasesResult { Message = $"GitHub returned {code}" };
            }

            var json = await response.Content.ReadAsStringAsync(token);
            var etag = response.Headers.ETag?.Tag;
            if (!string.IsNullOrWhiteSpace(etag))
            {
                Cache[key] = (etag!, json);
            }

            return FromJson(json, entry, channel);
        }
    }

    private static ReleasesResult FromJson(string json, RegistryEntry entry, string channel)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return new ReleasesResult { Message = "Unexpected answer from GitHub" };
            }

            var wantsBeta = string.Equals(channel, "beta", StringComparison.OrdinalIgnoreCase);

            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (item.TryGetProperty("draft", out var draft) && draft.GetBoolean()) continue;

                var prerelease = item.TryGetProperty("prerelease", out var pre) && pre.GetBoolean();
                if (prerelease && !wantsBeta) continue;

                var tag = item.TryGetProperty("tag_name", out var t) ? (t.GetString() ?? "") : "";
                var version = NormalizeTag(tag);
                if (string.IsNullOrEmpty(version)) continue;

                var release = new ReleaseInfo
                {
                    Version = version,
                    Tag = tag,
                    Notes = item.TryGetProperty("body", out var body) ? (body.GetString() ?? "") : "",
                    Prerelease = prerelease,
                    PublishedAt = item.TryGetProperty("published_at", out var pub) && pub.ValueKind == JsonValueKind.String
                        ? pub.GetDateTimeOffset()
                        : null
                };

                if (item.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
                {
                    foreach (var asset in assets.EnumerateArray())
                    {
                        release.Assets.Add(new ReleaseAsset
                        {
                            Name = asset.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "",
                            DownloadUrl = asset.TryGetProperty("browser_download_url", out var u) ? (u.GetString() ?? "") : "",
                            Digest = asset.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String
                                ? d.GetString()
                                : null,
                            Size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var size) ? size : 0
                        });
                    }
                }

                Log.Info($"Releases: {entry.Repo} latest {channel} is {version} with {release.Assets.Count} assets");
                return new ReleasesResult { Release = release };
            }

            return new ReleasesResult { NoRelease = true, Message = "No release yet" };
        }
        catch (Exception ex)
        {
            Log.Error($"Releases: could not read the answer for {entry.Repo}", ex);
            return new ReleasesResult { Message = "Could not read the release list" };
        }
    }

    public static string NormalizeTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return "";
        var value = tag.Trim();
        if (value.StartsWith("v", StringComparison.OrdinalIgnoreCase)) value = value[1..];
        return value;
    }
}
