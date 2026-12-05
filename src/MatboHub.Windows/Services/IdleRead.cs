using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MatboHub.Services;

/// <summary>
/// A read that gives up when no bytes arrive for a while. A connection that dies without being
/// closed never fails by itself, so a download waited forever; this turns that into a timeout the
/// caller already knows how to retry.
/// </summary>
public static class IdleRead
{
    public static readonly TimeSpan DefaultIdle = TimeSpan.FromSeconds(60);

    public static async Task<int> ReadAsync(Stream input, Memory<byte> buffer, TimeSpan idle, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(idle);
        try
        {
            return await input.ReadAsync(buffer, limit.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException($"No data for {(int)idle.TotalSeconds} seconds");
        }
    }
}
