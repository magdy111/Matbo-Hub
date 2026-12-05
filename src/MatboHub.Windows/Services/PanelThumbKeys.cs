using System;
using System.Security.Cryptography;
using System.Text;

namespace MatboHub.Services;

/// <summary>
/// The name Video Assets gives a cached thumbnail, worked out the same way here so the panel
/// can be handed the picture the app already made. This has to stay in step with the app's
/// own ThumbKey: when the app began to include the file's own path in the key (so two projects
/// with the same relative name stopped sharing a picture), a Hub still using the old key found
/// no thumbnails at all. A test compiles the app's ThumbKey and compares.
/// </summary>
public static class PanelThumbKeys
{
    /// <summary>The key the app uses now: the file's own path, its relative name, size and stamp.</summary>
    public static string Current(string fullPath, string relative, long bytes, string stamp) =>
        Hash(fullPath + "|" + relative + "|" + bytes + "|" + stamp);

    /// <summary>The key older versions of the app used, for pictures cached before the change.</summary>
    public static string Legacy(string relative, long bytes, string stamp) =>
        Hash(relative + "|" + bytes + "|" + stamp);

    private static string Hash(string key) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)), 0, 10).ToLowerInvariant();
}
