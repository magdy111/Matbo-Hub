using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using MatboHub.Models;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.UI;

namespace MatboHub.Services;

/// <summary>
/// The colour a card's field takes from the app's own icon.
///
/// Nothing here is drawn or chosen by hand: the icon is decoded, the pixels that carry colour
/// are averaged, and the result is dimmed into a field dark enough for white text. An app whose
/// icon is warm gets a warm card and an app whose icon is cold gets a cold one, which is the
/// only way a row of cards can feel like one family without painting art for each of them.
/// </summary>
public static class IconPalette
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    // Null is a real answer here: an icon with no colour in it gets no field, and the card
    // keeps the neutral one it was built with.
    private static readonly System.Collections.Generic.Dictionary<string, Color?> Cache = new();

    /// <summary>Fills the host with the field its icon suggests, when the icon can be read.</summary>
    public static void Apply(Border host, AppRow row)
    {
        _ = ApplyAsync(brush => host.Background = brush, row);
    }

    /// <summary>The same field on a card that is a button, so a tile can wear it too.</summary>
    public static void Apply(Button host, AppRow row)
    {
        _ = ApplyAsync(brush => host.Background = brush, row);
    }

    private static async Task ApplyAsync(Action<Brush> paint, AppRow row)
    {
        try
        {
            var tint = await TintAsync(row);

            // Honest degradation: an icon that is near-black or carries no colour gets no
            // field of its own. Painting one anyway would invent a colour the app does not
            // have, so the host keeps the neutral tile and its edge.
            if (tint is null) return;

            var top = Dim(tint.Value, 0.42);
            var bottom = Color.FromArgb(255, 0x1A, 0x1A, 0x1A);

            var brush = new LinearGradientBrush
            {
                StartPoint = new Windows.Foundation.Point(0, 0),
                EndPoint = new Windows.Foundation.Point(1, 1)
            };
            brush.GradientStops.Add(new GradientStop { Color = top, Offset = 0 });
            brush.GradientStops.Add(new GradientStop { Color = bottom, Offset = 1 });

            paint(brush);
        }
        catch (Exception ex)
        {
            Log.Warn($"Card: the field colour for {row.Id} could not be taken from its icon ({ex.Message})");
        }
    }

    private static async Task<Color?> TintAsync(AppRow row)
    {
        var key = row.Id + "|" + row.IconUrl;
        lock (Cache)
        {
            if (Cache.TryGetValue(key, out var known)) return known;
        }

        var bytes = await BytesAsync(row);
        if (bytes is null || bytes.Length == 0) return null;

        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream))
        {
            writer.WriteBytes(bytes);
            await writer.StoreAsync();
            await writer.FlushAsync();
            writer.DetachStream();
        }

        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var data = await decoder.GetPixelDataAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied,
            new BitmapTransform { ScaledWidth = 40, ScaledHeight = 40 },
            ExifOrientationMode.IgnoreExifOrientation,
            ColorManagementMode.DoNotColorManage);

        var pixels = data.DetachPixelData();

        double red = 0, green = 0, blue = 0, weight = 0, saturationSum = 0, brightnessSum = 0;
        for (var i = 0; i + 3 < pixels.Length; i += 4)
        {
            var alpha = pixels[i + 3];
            if (alpha < 40) continue;

            double b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
            var high = Math.Max(r, Math.Max(g, b));
            var low = Math.Min(r, Math.Min(g, b));

            // Colour, not brightness: a grey icon stays grey and a warm one stays warm.
            var saturation = (high - low) / 255.0;
            var w = 0.15 + saturation;

            red += r * w;
            green += g * w;
            blue += b * w;
            weight += w;
            saturationSum += saturation;
            brightnessSum += high;
        }

        if (weight <= 0)
        {
            lock (Cache) Cache[key] = null;
            return null;
        }

        var meanSaturation = saturationSum / weight;
        var meanBrightness = brightnessSum / weight;

        // A grey icon is not a colour: no saturation means the field would be a muddy wash,
        // which is worse than the neutral tile. A near-black icon has nothing to take either.
        if (meanSaturation < 0.12 || meanBrightness < 34)
        {
            Log.Info($"Card: {row.Id} has no colour in its icon, so its card keeps the neutral field");
            lock (Cache) Cache[key] = null;
            return null;
        }

        var tint = Color.FromArgb(255,
            (byte)Math.Clamp(red / weight, 0, 255),
            (byte)Math.Clamp(green / weight, 0, 255),
            (byte)Math.Clamp(blue / weight, 0, 255));

        lock (Cache) Cache[key] = tint;
        return tint;
    }

    private static async Task<byte[]?> BytesAsync(AppRow row)
    {
        try
        {
            var source = row.IconUrl;
            if (string.IsNullOrWhiteSpace(source)) return null;

            if (source.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                return await Http.GetByteArrayAsync(source);
            }

            if (File.Exists(source)) return await File.ReadAllBytesAsync(source);
        }
        catch (Exception ex)
        {
            Log.Warn($"Card: the icon for {row.Id} could not be read for its colour ({ex.Message})");
        }

        return null;
    }

    /// <summary>Pulls a colour down to a field: bright enough to read as colour, dark enough for white text.</summary>
    private static Color Dim(Color colour, double amount)
    {
        var peak = Math.Max(colour.R, Math.Max(colour.G, colour.B));
        if (peak <= 0) return Color.FromArgb(255, 0x2A, 0x2A, 0x2A);

        var scale = (255.0 * amount) / peak;
        return Color.FromArgb(255,
            (byte)Math.Clamp(colour.R * scale, 18, 255),
            (byte)Math.Clamp(colour.G * scale, 18, 255),
            (byte)Math.Clamp(colour.B * scale, 18, 255));
    }
}
