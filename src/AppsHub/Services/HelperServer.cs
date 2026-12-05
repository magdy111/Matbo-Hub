using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text.RegularExpressions;
using System.Threading;

namespace AppsHub.Services;

/// <summary>
/// The elevated side. It runs from the scheduled task with no window, listens on a named
/// pipe and does the two things that need administrator rights: writing a version folder
/// under Program Files, and pruning old ones. It verifies a signature before it reads a
/// request, and it re-checks the download's hash itself.
/// </summary>
public static class HelperServer
{
    private static readonly HashSet<string> Seen = new(StringComparer.Ordinal);
    private static readonly object SeenLock = new();
    private static bool _exitRequested;

    private static readonly Regex IdPattern = new("^[a-z0-9][a-z0-9-]{0,40}$", RegexOptions.Compiled);
    private static readonly Regex VersionPattern = new("^[0-9A-Za-z][0-9A-Za-z.+_-]{0,31}$", RegexOptions.Compiled);

    public static int Run(int idleMinutes)
    {
        Log.Info($"Helper: starting, idle exit after {idleMinutes} minutes");

        var key = HelperProtocol.LoadKey();
        if (key is null)
        {
            // No key means the Hub has never run here, and nothing could be verified.
            Log.Warn("Helper: no key yet, so there is nothing to verify against. Starting the Hub once fixes this.");
            return 3;
        }

        var idle = TimeSpan.FromMinutes(Math.Max(1, idleMinutes));
        var refusals = 0;
        while (true)
        {
            using var cts = new CancellationTokenSource(idle);
            // The security descriptor is what lets the unelevated Hub reach a helper that runs
            // under another account; without it every request is refused with access denied.
            using var server = new NamedPipeServerStream(
                HelperProtocol.PipeName,
                PipeDirection.InOut,
                1,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous,
                0,
                0,
                HelperProtocol.CreatePipeSecurity());

            try
            {
                server.WaitForConnectionAsync(cts.Token).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                Log.Info("Helper: nothing to do for a while, exiting until it is needed again");
                return 0;
            }
            catch (Exception ex)
            {
                // Usually another helper already holds the one instance of this pipe, which
                // is not an error worth looping on: it means the work is covered.
                refusals++;
                Log.Warn($"Helper: could not listen ({ex.Message})");

                if (refusals >= 5)
                {
                    Log.Info("Helper: another helper is already listening, exiting");
                    return 4;
                }

                Thread.Sleep(1000);
                continue;
            }

            refusals = 0;

            try
            {
                var json = HelperProtocol.ReadFrame(server);
                if (json is not null)
                {
                    var reply = Handle(key, json);
                    HelperProtocol.WriteFrame(server, HelperProtocol.SerializeReply(reply));
                    server.WaitForPipeDrain();
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"Helper: the request failed ({ex.Message})");
            }

            if (_exitRequested)
            {
                Log.Info("Helper: exiting so the new version can take over");
                return 0;
            }
        }
    }

    private static HelperReply Handle(byte[] key, string json)
    {
        var envelope = HelperProtocol.ParseEnvelope(json);
        if (envelope is null) return Refuse("The request could not be read");

        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (Math.Abs(now - envelope.At) > HelperProtocol.MaxSkewSeconds * 1000L)
        {
            Log.Warn("Helper: refused a request whose timestamp is outside the window");
            return Refuse("The request is out of date");
        }

        lock (SeenLock)
        {
            if (!Seen.Add(envelope.Nonce))
            {
                Log.Warn("Helper: refused a request that was already used");
                return Refuse("The request was already used");
            }

            if (Seen.Count > 2000) Seen.Clear();
        }

        if (!HelperProtocol.Verify(key, envelope))
        {
            Log.Warn("Helper: refused a request that was not signed with this user's key");
            return Refuse("The request was not signed by this Hub");
        }

        var request = HelperProtocol.ParseRequest(envelope.Body);
        if (request is null) return Refuse("The request body could not be read");

        return request.Op switch
        {
            "ping" => new HelperReply
            {
                Ok = true,
                Message = "ready",
                Ops = new List<string>(HelperProtocol.SupportedOps)
            },
            "install" => Install(request),
            "prune" => Prune(request),
            "register-task" => RegisterTask(request),
            "uninstall" => RemoveApp(request.Id ?? ""),
            _ => Refuse($"Unknown request '{request.Op}'")
        };
    }

    private static HelperReply Install(HelperRequest request)
    {
        if (!IdPattern.IsMatch(request.Id ?? "")) return Refuse("That app id is not allowed");
        if (!VersionPattern.IsMatch(request.Version ?? "")) return Refuse("That version is not allowed");
        if (string.IsNullOrEmpty(request.Sha256)) return Refuse("No checksum was given");

        // Only a file inside the Hub's own data folder, so the elevated side can never be
        // pointed at a zip somewhere else on the disk.
        var dataRoot = Path.GetFullPath(Log.DataDirectory).TrimEnd(Path.DirectorySeparatorChar);
        string full;
        try
        {
            full = Path.GetFullPath(request.ZipPath ?? "");
        }
        catch (Exception)
        {
            return Refuse("That file path is not valid");
        }

        if (!full.StartsWith(dataRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return Refuse("The file to install must be inside the Hub's own folder");
        }

        Log.Info($"Helper: installing {request.Id} {request.Version}");
        var result = InstallService.ExecuteCore(request.Id, request.Version, full, request.Sha256);

        if (result.Ok && string.Equals(request.Id, "appshub", StringComparison.OrdinalIgnoreCase))
        {
            // The task runs this exe, and this exe lives in the folder that is now the
            // previous version. Point the task at the new one, then step out of the way.
            if (HelperTask.Register(result.ExePath, out var message))
            {
                Log.Info($"Helper: the task now runs {result.ExePath}");
            }
            else
            {
                Log.Warn($"Helper: the task could not be pointed at the new version ({message})");
            }

            _exitRequested = true;
        }

        return new HelperReply
        {
            Ok = result.Ok,
            Message = result.Message,
            Folder = result.Folder,
            ExePath = result.ExePath
        };
    }

    private static HelperReply Prune(HelperRequest request)
    {
        if (!IdPattern.IsMatch(request.Id ?? "")) return Refuse("That app id is not allowed");
        if (!VersionPattern.IsMatch(request.KeepVersion ?? "")) return Refuse("That version is not allowed");

        // Never delete the folder this helper is running from: Windows would refuse anyway,
        // but a half-deleted folder is worse than one left alone for the next start.
        var keep = request.KeepWhilePending ?? "";
        if (string.Equals(request.Id, "appshub", StringComparison.OrdinalIgnoreCase))
        {
            var mine = InstallService.RunningVersion(request.Id);
            if (!string.IsNullOrEmpty(mine)) keep = mine;
        }

        Log.Info($"Helper: pruning {request.Id}, keeping {request.KeepVersion} and '{keep}'");
        InstallService.PruneOtherVersions(request.Id, request.KeepVersion, keep);
        return new HelperReply { Ok = true, Message = "Pruned" };
    }

    /// <summary>
    /// Deletes one app's folder under Program Files. The Hub sends an id and nothing else, so
    /// there is no path here to get wrong: the folder is rebuilt from the id and then checked
    /// against the shape it must have before anything is touched. Everything outside Program
    /// Files - the registry entry, the Start menu entry, the Hub's own records, the app's data
    /// folder - belongs to the unelevated Hub, which is the only side that can touch the
    /// signed-in user's profile safely.
    /// </summary>
    public static HelperReply RemoveApp(string id)
    {
        if (!IdPattern.IsMatch(id ?? "")) return Refuse("That app id is not allowed");
        if (string.Equals(id, "appshub", StringComparison.OrdinalIgnoreCase))
        {
            return Refuse("The Hub cannot remove itself");
        }

        try
        {
            var apps = Path.GetFullPath(Path.Combine(InstallService.InstallRoot, "apps"))
                .TrimEnd(Path.DirectorySeparatorChar);
            var target = Path.GetFullPath(InstallService.AppRoot(id)).TrimEnd(Path.DirectorySeparatorChar);

            // Exactly one level under "apps", and nothing that is "apps" itself.
            var parent = Path.GetDirectoryName(target);
            if (string.IsNullOrEmpty(parent) || !string.Equals(parent, apps, StringComparison.OrdinalIgnoreCase))
            {
                Log.Warn($"Helper: refused to remove '{target}', it is not an app folder");
                return Refuse("That is not an app folder");
            }

            if (!Directory.Exists(target))
            {
                Log.Info($"Helper: {target} is already gone");
                return new HelperReply { Ok = true, Message = "Already removed" };
            }

            Directory.Delete(target, true);
            Log.Info($"Helper: removed {target}");
            return new HelperReply { Ok = true, Message = "Removed", Folder = target };
        }
        catch (Exception ex)
        {
            Log.Warn($"Helper: the app folder could not be removed ({ex.Message})");
            return new HelperReply { Ok = false, Message = $"Could not remove the app folder: {ex.Message}" };
        }
    }

    private static HelperReply RegisterTask(HelperRequest request)
    {
        var exe = string.IsNullOrEmpty(request.ExePath) ? Environment.ProcessPath ?? "" : request.ExePath;
        if (!File.Exists(exe)) return Refuse("That exe is not on disk");

        var ok = HelperTask.Register(exe, out var message);
        return new HelperReply { Ok = ok, Message = message };
    }

    private static HelperReply Refuse(string message)
    {
        Log.Warn($"Helper: refused. {message}");
        return new HelperReply { Ok = false, Message = message };
    }
}
