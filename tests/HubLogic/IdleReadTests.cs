using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MatboHub.Services;

namespace HubLogic;

// Second pass: a download on a connection that died without closing waited forever.
public static class IdleReadTests
{
    private sealed class Silent : Stream
    {
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => 0; public override long Position { get => 0; set { } }
        public override void Flush() { }
        public override int Read(byte[] b, int o, int c) => 0;
        public override long Seek(long o, SeekOrigin s) => 0; public override void SetLength(long v) { }
        public override void Write(byte[] b, int o, int c) { }
        public override async ValueTask<int> ReadAsync(Memory<byte> m, CancellationToken t = default)
        { await Task.Delay(Timeout.Infinite, t); return 0; }
    }

    public static void All()
    {
        T.Run("a read with no data for the idle time ends in a timeout", () =>
        {
            var threw = false;
            try { IdleRead.ReadAsync(new Silent(), new byte[8], TimeSpan.FromMilliseconds(150), CancellationToken.None).GetAwaiter().GetResult(); }
            catch (TimeoutException) { threw = true; }
            T.True(threw, "timeout");
        });
        T.Run("a read that gets data returns it", () =>
        {
            var n = IdleRead.ReadAsync(new MemoryStream(new byte[] { 1, 2, 3 }), new byte[8], TimeSpan.FromSeconds(5), CancellationToken.None).GetAwaiter().GetResult();
            T.Eq(3, n, "bytes");
        });
        T.Run("the caller's own cancel still reads as a cancel, not a timeout", () =>
        {
            using var cts = new CancellationTokenSource(100);
            var cancelled = false;
            try { IdleRead.ReadAsync(new Silent(), new byte[8], TimeSpan.FromSeconds(30), cts.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { cancelled = true; }
            T.True(cancelled, "cancel");
        });
    }
}
