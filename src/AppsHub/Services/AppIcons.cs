using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AppsHub.Models;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;

namespace AppsHub.Services;

/// <summary>
/// The picture on an app card. An installed app shows its own icon, read from the Start menu
/// entry the Hub keeps for it, so it is the same picture Windows shows and it cannot drift from
/// the app. Before it is installed the icon published with the release is used, and only when
/// neither exists does the card keep the drawn placeholder.
/// </summary>
public static class AppIcons
{
    private static readonly Dictionary<string, ImageSource> Cache = new();

    public static void Fill(Border host, AppRow row)
    {
        var key = row.Id + "|" + row.InstalledVersion + "|" + row.IconUrl;
        if (Cache.TryGetValue(key, out var cached))
        {
            Show(host, cached);
            return;
        }

        _ = Load(host, row, key);
    }

    private static async Task Load(Border host, AppRow row, string key)
    {
        try
        {
            var source = await ForRow(row);
            if (source is null) return;

            Cache[key] = source;
            Show(host, source);
        }
        catch (Exception ex)
        {
            Log.Warn($"Icon: {row.Id} kept the drawn placeholder ({ex.Message})");
        }
    }

    private static async Task<ImageSource?> ForRow(AppRow row)
    {
        if (!string.IsNullOrEmpty(row.InstalledVersion))
        {
            var link = string.Equals(row.Id, "appshub", StringComparison.OrdinalIgnoreCase)
                ? ShortcutService.ShortcutPath
                : ShortcutService.AppShortcutPath(row.Title);

            var fromShell = await FromShortcut(link);
            if (fromShell is not null) return fromShell;
        }

        if (!string.IsNullOrEmpty(row.IconUrl))
        {
            return new BitmapImage { UriSource = new Uri(row.IconUrl) };
        }

        return null;
    }

    /// <summary>
    /// The shell's own picture for a shortcut, which for an app entry is the icon of the exe it
    /// points at. Nothing is copied out of the app, and nothing is written anywhere.
    /// </summary>
    private static async Task<ImageSource?> FromShortcut(string path)
    {
        try
        {
            if (!System.IO.File.Exists(path)) return null;

            var file = await StorageFile.GetFileFromPathAsync(path);
            using var thumb = await file.GetThumbnailAsync(Windows.Storage.FileProperties.ThumbnailMode.SingleItem, 64);
            if (thumb is null) return null;

            var image = new BitmapImage();
            await image.SetSourceAsync(thumb);
            return image;
        }
        catch (Exception ex)
        {
            Log.Warn($"Icon: the shell gave no icon for {System.IO.Path.GetFileName(path)} ({ex.Message})");
            return null;
        }
    }

    private static void Show(Border host, ImageSource source)
    {
        host.Background = null;
        host.Child = new Image { Source = source, Stretch = Stretch.UniformToFill };
    }
}
