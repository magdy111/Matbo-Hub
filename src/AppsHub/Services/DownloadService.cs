using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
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
/// byte size match what the release published. No checksum means no install.
///
/// The file comes down in parallel ranged parts when the server supports ranges,
/// because one stream is slow on a poor connection. Everything about that is best
/// effort: if ranges are not offered, or any part fails, or the assembled file does
/// not verify, the whole download is redone as a single stream. A download must never
/// fail because of the fast path.
/// </summary>
public static class DownloadService
{
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    // Below this, splitting costs more than it saves.
    private const long ParallelThreshold = 4 * 1024 * 1024;
    private const int MaxParts = 8;
    private const long PartSize = 2 * 1024 * 1024;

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
            var parallel = false;
            try
            {
                parallel = await TryParallelAsync(asset, file, progress, token);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Info($"Download: the parallel attempt for {asset.Name} stopped ({ex.Message}), using one stream");
                parallel = false;
            }

            if (!parallel)
            {
                TryDelete(file);
                var single = await DownloadSingleAsync(asset, file, progress, token);
                if (!single)
                {
                    return new DownloadResult { Message = "Download failed" };
                }
            }

            var actualSize = new FileInfo(file).Length;
            if (asset.Size > 0 && actualSize != asset.Size)
            {
                TryDelete(file);
                return new DownloadResult { Message = $"Size mismatch: the release says {asset.Size} bytes, the file is {actualSize}" };
            }

            var sha = await ComputeSha256Async(file, token);
            var expected = NormalizeDigest(asset.Digest);

            if (string.IsNullOrEmpty(expected))
            {
                expected = await FetchChecksumAsync(release, asset.Name, token);
            }

            if (string.IsNullOrEmpty(expected))
            {
                TryDelete(file);
                return new DownloadResult { Message = "This release publishes no checksum, so it will not be installed" };
            }

            if (!string.Equals(expected, sha, StringComparison.OrdinalIgnoreCase))
            {
                Log.Warn($"Download: hash mismatch for {asset.Name}: expected {expected}, got {sha}");

                if (parallel)
                {
                    // The parts may have been assembled in a way we got wrong. One plain
                    // attempt before telling the person the file is bad.
                    Log.Info($"Download: retrying {asset.Name} as one stream after a mismatch");
                    TryDelete(file);
                    if (await DownloadSingleAsync(asset, file, progress, token))
                    {
                        sha = await ComputeSha256Async(file, token);
                        if (string.Equals(expected, sha, StringComparison.OrdinalIgnoreCase))
                        {
                            Log.Info($"Download: {asset.Name} verified on the single-stream retry, sha256 {sha}");
                            return new DownloadResult { Ok = true, Sha256 = sha, FilePath = file };
                        }
                    }
                }

                TryDelete(file);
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
            TryDelete(file);
            return new DownloadResult { Message = $"Download failed: {ex.Message}" };
        }
    }

    // ---- one stream --------------------------------------------------------------------

    private static async Task<bool> DownloadSingleAsync(
        ReleaseAsset asset,
        string file,
        IProgress<double>? progress,
        CancellationToken token)
    {
        try
        {
            using var response = await Http.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, token);
            if (!response.IsSuccessStatusCode)
            {
                Log.Warn($"Download: {asset.Name} answered {(int)response.StatusCode}");
                return false;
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
                    if (total > 0) progress?.Report(Math.Clamp((double)written / total, 0, 1));
                }
            }

            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log.Warn($"Download: one stream failed for {asset.Name}: {ex.Message}");
            return false;
        }
    }

    // ---- parallel parts ----------------------------------------------------------------

    private static async Task<bool> TryParallelAsync(
        ReleaseAsset asset,
        string file,
        IProgress<double>? progress,
        CancellationToken token)
    {
        if (string.IsNullOrEmpty(asset.DownloadUrl)) return false;

        var total = await ProbeTotalAsync(asset.DownloadUrl, token);
        if (total < ParallelThreshold) return false;
        if (asset.Size > 0 && asset.Size != total)
        {
            Log.Info($"Download: {asset.Name} reports {total} bytes but the release says {asset.Size}, using one stream");
            return false;
        }

        var parts = (int)Math.Clamp(total / PartSize, 2, MaxParts);
        var chunk = (total + parts - 1) / parts;
        var counter = new ProgressCounter(total, progress);
        var partFiles = new List<string>();
        var tasks = new List<Task>();

        for (var index = 0; index < parts; index++)
        {
            var start = index * chunk;
            if (start >= total) break;

            var end = Math.Min(total - 1, start + chunk - 1);
            var path = file + ".part" + index;
            partFiles.Add(path);

            var from = start;
            var to = end;
            tasks.Add(Task.Run(() => DownloadPartAsync(asset.DownloadUrl, path, from, to, counter, token), token));
        }

        if (tasks.Count < 2)
        {
            CleanupParts(partFiles);
            return false;
        }

        try
        {
            await Task.WhenAll(tasks);
        }
        catch (Exception ex)
        {
            Log.Info($"Download: a part of {asset.Name} failed ({ex.Message}), using one stream");
            CleanupParts(partFiles);
            return false;
        }

        try
        {
            using (var output = File.Create(file))
            {
                foreach (var part in partFiles)
                {
                    using var input = File.OpenRead(part);
                    await input.CopyToAsync(output, token);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Info($"Download: the parts of {asset.Name} could not be joined ({ex.Message}), using one stream");
            CleanupParts(partFiles);
            TryDelete(file);
            return false;
        }

        CleanupParts(partFiles);

        var assembled = new FileInfo(file).Length;
        if (assembled != total)
        {
            Log.Info($"Download: joined {assembled} bytes of {asset.Name} but expected {total}, using one stream");
            TryDelete(file);
            return false;
        }

        Log.Info($"Download: {asset.Name} came down in {tasks.Count} parts");
        return true;
    }

    /// <summary>
    /// Asks for a single byte and reads how much there is. Zero means the server will
    /// not do ranges, and the caller falls back to one stream.
    /// </summary>
    private static async Task<long> ProbeTotalAsync(string url, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Range = new RangeHeaderValue(0, 0);

        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        if (response.StatusCode != HttpStatusCode.PartialContent)
        {
            Log.Info($"Download: the server answered {(int)response.StatusCode} to a range request, so no parallel download");
            return 0;
        }

        var range = response.Content.Headers.ContentRange;
        if (range is null || !range.HasLength || range.Length is null)
        {
            return 0;
        }

        return range.Length.Value;
    }

    private static async Task DownloadPartAsync(
        string url,
        string path,
        long start,
        long end,
        ProgressCounter counter,
        CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Range = new RangeHeaderValue(start, end);

        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        if (response.StatusCode != HttpStatusCode.PartialContent)
        {
            throw new InvalidOperationException($"range request answered {(int)response.StatusCode}");
        }

        await using var input = await response.Content.ReadAsStreamAsync(token);
        await using var output = File.Create(path);

        var buffer = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), token)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), token);
            counter.Add(read);
        }
    }

    /// <summary>
    /// One counter for the whole download, so the bar moves on the total of all parts
    /// instead of jumping around per part.
    /// </summary>
    private sealed class ProgressCounter
    {
        private readonly long _total;
        private readonly IProgress<double>? _progress;
        private long _written;

        public ProgressCounter(long total, IProgress<double>? progress)
        {
            _total = total;
            _progress = progress;
        }

        public void Add(long bytes)
        {
            var now = Interlocked.Add(ref _written, bytes);
            if (_progress is not null && _total > 0)
            {
                _progress.Report(Math.Clamp((double)now / _total, 0, 1));
            }
        }
    }

    private static void CleanupParts(List<string> parts)
    {
        foreach (var part in parts)
        {
            TryDelete(part);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // a file left behind is a mess, not a failure
        }
    }

    // ---- verification ------------------------------------------------------------------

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
                    var first = trimmed.Split(' ', '\t', '*')[0].Trim();
                    if (first.Length == 64) return first.ToLowerInvariant();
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
