using System;
using System.Collections.Generic;
using System.IO;

namespace MatboHub.Services;

/// <summary>
/// Brings the installed panel folder in line with the files that ship with the Hub, file by
/// file, in place.
///
/// The old way renamed the live folder to ".old" and moved a ".new" copy in. Windows refuses to
/// rename a folder while Premiere has files open inside it, so with Premiere running the update
/// failed half way, and the plugin scan folder could hold three folders with the same plugin id.
/// Now there is only ever the one folder. A file Premiere holds open is skipped and retried on
/// the next pass; every other file is updated, and no file is ever missing.
/// </summary>
public static class PanelFolderSync
{
    /// <summary>Written by the Hub into the panel folder, not part of the shipped files.</summary>
    public const string StampName = "install-stamp.json";

    public sealed class Result
    {
        public bool Changed { get; set; }
        public List<string> Failed { get; } = new();
    }

    /// <summary>Only the panel's own "data" folder at the top is the panel's. A parent folder named data is not.</summary>
    public static bool IsDataPath(string relative)
    {
        var first = relative.Replace('/', Path.DirectorySeparatorChar)
            .Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        return first.Length > 0 && string.Equals(first[0], "data", StringComparison.OrdinalIgnoreCase);
    }

    public static Result Sync(string source, string target)
    {
        var result = new Result();

        // What an older Hub left next to the live folder: full copies with the same plugin id.
        RemoveFolder(target + ".new", result);
        RemoveFolder(target + ".old", result);

        Directory.CreateDirectory(target);

        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            if (IsDataPath(relative)) continue;
            wanted.Add(relative);

            var destination = Path.Combine(target, relative);
            try
            {
                var info = new FileInfo(file);
                var existing = new FileInfo(destination);
                if (existing.Exists && existing.Length == info.Length &&
                    Math.Abs((existing.LastWriteTimeUtc - info.LastWriteTimeUtc).TotalSeconds) < 2) continue;

                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination, true);
                File.SetLastWriteTimeUtc(destination, info.LastWriteTimeUtc);
                result.Changed = true;
            }
            catch (Exception ex)
            {
                result.Failed.Add(relative);
                Log.Warn($"Panel: {relative} could not be updated, it is probably open in Premiere; the next pass tries again ({ex.GetType().Name}: {ex.Message})");
            }
        }

        // Files the new version no longer ships.
        foreach (var file in Directory.GetFiles(target, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(target, file);
            if (IsDataPath(relative)) continue;
            if (string.Equals(relative, StampName, StringComparison.OrdinalIgnoreCase)) continue;
            if (wanted.Contains(relative)) continue;

            try
            {
                File.Delete(file);
                result.Changed = true;
            }
            catch (Exception ex)
            {
                result.Failed.Add(relative);
                Log.Warn($"Panel: {relative} could not be removed ({ex.GetType().Name}: {ex.Message})");
            }
        }

        return result;
    }

    private static void RemoveFolder(string folder, Result result)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
                Log.Info($"Panel: removed {folder}, left by an earlier Hub");
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Panel: {folder} could not be removed ({ex.GetType().Name}: {ex.Message})");
        }
    }
}
