using System;
using System.Security.Cryptography;
using System.Text;
using VideoAssets.Models;

namespace VideoAssets.Services;

/// <summary>
/// The key a picture is remembered by. It names the file, not just its place inside one
/// project, so two projects that both hold Unsorted/IMG_0001.jpg never show each other's
/// frame.
/// </summary>
public static class ThumbKey
{
    public static string For(MediaItem item, string stamp)
    {
        var key = (item.Path ?? "") + "|" + item.Relative + "|" + item.Bytes + "|" + stamp;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return Convert.ToHexString(hash, 0, 10).ToLowerInvariant();
    }
}
