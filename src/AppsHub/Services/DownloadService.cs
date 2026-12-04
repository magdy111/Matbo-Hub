using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AppsHub.Models;

namespace AppsHub.Services;

public sealed class DownloadResult
{
    public bool Ok { get; init; }
    public string Message { get; init; } = "";
    public string Sha256 { get; init; } = "";
    public string? FilePath { get; init; }
}

/// <summary>
/// Downloads a release asset and refuses to hand it back unless its SHA-256 and its
/// byte size match what GitHub published. No checksum means no install.
/// </summary>
public static class DownloadService
{
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    public static async Task<DownloadResult> DownloadAndVerifyAsync(
        ReleaseInfo release,
        ReleaseAsset asset,
        string tempDir,
        IProgress<double>? progress,
        CancellationToken token)
    {
        Directory.CreateDirectory(tempDir);
        var file = Path.Combine(tempDir, asset.Name);
        if (File.Exists(file)) File.Delete(file);

        try
        {
            using var response = await Http.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, token);
            if (!response.IsSuccessStatusCode)
            {
                return new DownloadResult { Message = $"Download failed with {(int)response.StatusCode}" };
            }

            var total = response.Content.Headers.ContentLength ?? asset.Size;
            long written = 0;
            var buffer = new byte[81920];

            using (var input = await response.Content.ReadAsStreamAsync(token))
            using (var output = File.Create(file))
            {
                int read;
                while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), token)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), token);
                    written += read;
                    if (total > 0) progress?.Report((double)written / total);
                }
            }

            var actualSize = new FileInfo(file).Length;
            if (asset.Size > 0 && actualSize != asset.Size)
            {
                File.Delete(file);
                return new DownloadResult { Message = $"Size mismatch: GitHub says {asset.Size} bytes, the file is {actualSize}" };
            }

            var sha = await ComputeSha256Async(file, token);
            var expected = NormalizeDigest(asset.Digest);

            if (string.IsNullOrEmpty(expected))
            {
                expected = await FetchChecksumAsync(release, asset.Name, token);
            }

            if (string.IsNullOrEmpty(expected))
            {
                File.Delete(file);
                return new DownloadResult { Message = "This release publishes no checksum, so it will not be installed" };
            }

            if (!string.Equals(expected, sha, StringComparison.OrdinalIgnoreCase))
            {
                Log.Warn($"Download: hash mismatch for {asset.Name}: expected {expected}, got {sha}");
                File.Delete(file);
                return new DownloadResult { Message = $"Checksum mismatch: expected {expected}, got {sha}" };
            }

            Log.Info($"Download: {asset.Name} verified, sha256 {sha}");
            return new DownloadResult { Ok = true, Sha256 = sha, FilePath = file };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log.Error($"Download failed for {asset.Name}", ex);
            try { if (File.Exists(file)) File.Delete(file); } catch { }
            return new DownloadResult { Message = $"Download failed: {ex.Message}" };
        }
    }

    private static async Task<string> FetchChecksumAsync(ReleaseInfo release, string assetName, CancellationToken token)
    {
        var checksum = release.ChecksumAsset();
        if (checksum is null || string.IsNullOrWhiteSpace(checksum.DownloadUrl)) return "";

        try
        {
            var text = await Http.GetStringAsync(checksum.DownloadUrl, token);
            foreach (var line in text.Split('\n'))
            {
                var trimmed = line.Trim();
                if (trimmed.Length == 0) continue;
                if (trimmed.Contains(assetName, StringComparison.OrdinalIgnoreCase))
                {
                    var token0 = trimmed.Split(' ', '\t', '*')[0].Trim();
                    if (token0.Length == 64) return token0.ToLowerInvariant();
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Checksum file could not be read: {ex.Message}");
        }

        return "";
    }

    private static string NormalizeDigest(string? digest)
    {
        if (string.IsNullOrWhiteSpace(digest)) return "";
        var value = digest.Trim();
        if (value.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) value = value["sha256:".Length..];
        return value.Length == 64 ? value.ToLowerInvariant() : "";
    }

    private static async Task<string> ComputeSha256Async(string path, CancellationToken token)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, token);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
