using System;
using System.Collections.Generic;
using System.IO;

namespace MatboHub.Services;

/// <summary>
/// Finds the folder UXP gave the panel for its own data (...\data\&lt;panel id&gt;), where the panel
/// writes what he changed in Premiere.
///
/// An answer of "not found" is not kept. The first search of a Hub session usually runs before
/// the panel has ever been opened in Premiere, so it finds nothing; remembering that meant the
/// panel's changes were not read until the Hub was restarted. A folder that was found is kept,
/// and checked still to exist.
/// </summary>
public sealed class PanelDataLocator
{
    private string? _found;

    public string? Find(IEnumerable<string> roots, string panelId, int maxDepth = 5)
    {
        if (_found is not null && Directory.Exists(_found)) return _found;
        _found = null;

        foreach (var root in roots)
        {
            try
            {
                var start = Path.Combine(root, "Adobe");
                if (!Directory.Exists(start)) continue;

                var queue = new Queue<(string Path, int Depth)>();
                queue.Enqueue((start, 0));
                while (queue.Count > 0)
                {
                    var (current, depth) = queue.Dequeue();
                    if (depth > maxDepth) continue;

                    string[] children;
                    try { children = Directory.GetDirectories(current); }
                    catch (Exception) { continue; }

                    foreach (var child in children)
                    {
                        if (string.Equals(Path.GetFileName(child), panelId, StringComparison.OrdinalIgnoreCase)
                            && string.Equals(Path.GetFileName(Path.GetDirectoryName(child) ?? ""), "data", StringComparison.OrdinalIgnoreCase))
                        {
                            _found = child;
                            Log.Info($"Panel: the panel's data folder is {child}");
                            return _found;
                        }
                        queue.Enqueue((child, depth + 1));
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"Panel: the panel's data folder could not be searched for ({ex.GetType().Name}: {ex.Message})");
            }
        }

        return null;
    }
}
