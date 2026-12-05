using System;
using System.IO;
using System.Linq;
using System.IO.Pipes;
using System.Threading.Tasks;

namespace AppsHub.Services;

/// <summary>
/// The Hub's side of the helper. Every call is signed, so a helper that is running can tell
/// a request from this user's Hub from anything else that happens to reach the pipe. A null
/// answer means the helper is not there, and the caller falls back to a permission prompt.
/// </summary>
public static class HelperClient
{
    public static HelperReply? Send(HelperRequest request, int connectMs)
    {
        try
        {
            var key = HelperProtocol.LoadOrCreateKey();

            using var pipe = new NamedPipeClientStream(".", HelperProtocol.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            pipe.Connect(connectMs);

            var body = HelperProtocol.SerializeRequest(request);
            var nonce = Guid.NewGuid().ToString("N");
            var at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var envelope = new HelperEnvelope
            {
                Body = body,
                Nonce = nonce,
                At = at,
                Sig = HelperProtocol.Sign(key, body, nonce, at)
            };

            HelperProtocol.WriteFrame(pipe, HelperProtocol.SerializeEnvelope(envelope));

            var replyJson = HelperProtocol.ReadFrame(pipe);
            return replyJson is null ? null : HelperProtocol.ParseReply(replyJson);
        }
        catch (TimeoutException)
        {
            Log.Info("Helper: it is not running");
            return null;
        }
        catch (IOException ex)
        {
            Log.Info($"Helper: it is not answering ({ex.Message})");
            return null;
        }
        catch (UnauthorizedAccessException ex)
        {
            // Windows refused the pipe itself: the helper is running under an account this Hub
            // cannot talk to. Said plainly, because the next line in the log is a permission prompt.
            Log.Warn($"Helper: Windows refused the pipe, so the helper cannot be used ({ex.Message})");
            return null;
        }
        catch (Exception ex)
        {
            Log.Warn($"Helper: the request failed ({ex.Message})");
            return null;
        }
    }

    public static bool Ping(int connectMs = 600)
    {
        var reply = Send(new HelperRequest { Op = "ping" }, connectMs);
        return reply is not null && reply.Ok;
    }

    /// <summary>
    /// Null means the helper never answered and the caller should ask Windows for permission
    /// instead. A reply with Ok=false is an answer: the helper refused, and repeating the
    /// same request elevated would only refuse again.
    /// </summary>
    public static async Task<InstallResult?> InstallAsync(string id, string version, string zipPath, string sha256)
    {
        var request = new HelperRequest
        {
            Op = "install",
            Id = id,
            Version = version,
            ZipPath = zipPath,
            Sha256 = sha256
        };

        HelperReply? reply;
        try
        {
            reply = await Task.Run(() => Send(request, 1500)).WaitAsync(TimeSpan.FromMinutes(10));
        }
        catch (TimeoutException)
        {
            Log.Warn("Helper: the install did not answer within ten minutes");
            return null;
        }

        if (reply is null) return null;

        return new InstallResult
        {
            Ok = reply.Ok,
            Message = reply.Message,
            Folder = reply.Folder,
            ExePath = reply.ExePath
        };
    }

    /// <summary>
    /// Whether the helper that answers right now knows a given op. An older helper sends no
    /// list, so the answer is no and the caller takes the permission-prompt path instead.
    /// </summary>
    public static bool Supports(string op, int connectMs = 800)
    {
        var reply = Send(new HelperRequest { Op = "ping" }, connectMs);
        return reply is not null && reply.Ok && reply.Ops is not null &&
               reply.Ops.Any(x => string.Equals(x, op, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Null means nothing answered; a reply with Ok=false is the helper's answer.</summary>
    public static HelperReply? Uninstall(string id, int connectMs = 5000)
    {
        return Send(new HelperRequest { Op = "uninstall", Id = id }, connectMs);
    }

    public static bool TryPrune(string id, string keepVersion, string keepWhilePending)
    {
        var reply = Send(new HelperRequest
        {
            Op = "prune",
            Id = id,
            KeepVersion = keepVersion,
            KeepWhilePending = keepWhilePending
        }, 800);

        return reply is not null && reply.Ok;
    }
}
