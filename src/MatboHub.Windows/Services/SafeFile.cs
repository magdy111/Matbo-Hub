using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace MatboHub.Services;

/// <summary>
/// Small state files (settings, the installed list) are written whole to a temporary file and
/// swapped in, under one lock, so a crash or a second writer can never leave half a file, and
/// two saves in the same moment cannot interleave.
/// </summary>
public static class SafeFile
{
    private static readonly object Gate = new();

    public static void WriteAll(string path, string text)
    {
        lock (Gate)
        {
            var temp = path + "." + Environment.ProcessId + ".tmp";
            try
            {
                File.WriteAllText(temp, text, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception) { /* leftover temp is harmless */ }
            }
        }
    }

    /// <summary>Ids are matched without regard to case everywhere else, so a loaded list must be too.</summary>
    public static Dictionary<string, T> IgnoreCase<T>(Dictionary<string, T> data) =>
        new(data, StringComparer.OrdinalIgnoreCase);
}
