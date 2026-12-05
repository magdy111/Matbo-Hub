using System;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace MatboHub.Services;

/// <summary>
/// The Hub's own eyes. Started with <c>--capture &lt;folder&gt;</c>, it walks the pages it is
/// judged on, renders each one to a PNG and exits with 0 when every page was written.
///
/// This exists because a green build says nothing about whether a page looks right, and the
/// person who kept finding the broken ones was the one using the app. CI runs it on every
/// build and uploads the pictures, so a layout that is wrong is seen before a tag.
/// </summary>
public static class CaptureMode
{
    /// <summary>The folder from the command line, or null when this is a normal start.</summary>
    public static string? FolderFrom(string[] args)
    {
        // Only a machine the Hub is set up on may render its pages; anywhere else this is a
        // normal start and the argument is ignored.
        if (!BuilderGate.IsUnlocked()) return null;

        var index = Array.FindIndex(args, a => a.Equals("--capture", StringComparison.OrdinalIgnoreCase));
        if (index < 0 || args.Length < index + 2) return null;
        var folder = args[index + 1];
        return string.IsNullOrWhiteSpace(folder) ? null : folder.Trim('"');
    }

    public static async Task RunAsync(MainWindow window, string folder)
    {
        var failed = 0;
        try
        {
            Directory.CreateDirectory(folder);
            Log.Info($"Capture: writing the pages to {folder}");

            // The size a window opens at on a desktop, then a narrow one where the columns drop.
            window.CaptureSize(1440, 960);
            await SettleAsync(3200);

            failed += await ShotAsync(window, folder, "01-home", () => window.CaptureNavigate("home"));

            // The three card treatments, on the real Home page. Each one rebuilds the page,
            // because a treatment is chosen when the card is built.
            foreach (var (style, name) in new[]
                     {
                         (Pages.CardStyle.Plate, "01a-home-plate"),
                         (Pages.CardStyle.Window, "01b-home-window"),
                         (Pages.CardStyle.Shelf, "01c-home-shelf")
                     })
            {
                Pages.CardStyles.Current = style;
                failed += await ShotAsync(window, folder, name, () =>
                {
                    window.CaptureNavigate("apps");
                    window.CaptureNavigate("home");
                });
            }

            Pages.CardStyles.Current = Pages.CardStyle.Shelf;
            failed += await ShotAsync(window, folder, "02-apps", () => window.CaptureNavigate("apps"));
            failed += await ShotAsync(window, folder, "03-app-project-archiver",
                () => window.CaptureOpenApp("project-archiver"));
            failed += await ShotAsync(window, folder, "04-builder", () => window.CaptureNavigate("builder"));

            // The same page on a machine with no SDK, which is the only honest way to show the
            // install button: the path is stripped of every dotnet folder, so the app really does
            // fail to find one and takes its own no-SDK branch.
            var pathBefore = Environment.GetEnvironmentVariable("PATH") ?? "";
            try
            {
                var stripped = string.Join(';', pathBefore
                    .Split(';', StringSplitOptions.RemoveEmptyEntries)
                    .Where(part => !part.Contains("dotnet", StringComparison.OrdinalIgnoreCase)));

                Environment.SetEnvironmentVariable("PATH", stripped);
                // Away and back: the page reads the toolchain when it loads, and navigating to
                // the page it is already on is a no-op, so the second visit is the one that
                // really takes the no-SDK branch.
                failed += await ShotAsync(window, folder, "09-builder-no-sdk", () =>
                {
                    window.CaptureNavigate("updates");
                    window.CaptureNavigate("builder");
                });
            }
            finally
            {
                Environment.SetEnvironmentVariable("PATH", pathBefore);
            }

            // The Updates page carries the catalog trust line: which catalog is in use, and how
            // far it can be trusted. It is a page of its own, so it gets its own picture.
            failed += await ShotAsync(window, folder, "08-updates", () => window.CaptureNavigate("updates"));

            window.CaptureSize(960, 820);
            await SettleAsync(1200);

            failed += await ShotAsync(window, folder, "05-home-narrow", () => window.CaptureNavigate("home"));

            foreach (var (style, name) in new[]
                     {
                         (Pages.CardStyle.Plate, "05a-home-plate-narrow"),
                         (Pages.CardStyle.Window, "05b-home-window-narrow"),
                         (Pages.CardStyle.Shelf, "05c-home-shelf-narrow")
                     })
            {
                Pages.CardStyles.Current = style;
                failed += await ShotAsync(window, folder, name, () =>
                {
                    window.CaptureNavigate("apps");
                    window.CaptureNavigate("home");
                });
            }

            Pages.CardStyles.Current = Pages.CardStyle.Shelf;
            failed += await ShotAsync(window, folder, "06-app-narrow",
                () => window.CaptureOpenApp("project-archiver"));
            failed += await ShotAsync(window, folder, "07-builder-narrow", () => window.CaptureNavigate("builder"));
        }
        catch (Exception ex)
        {
            failed++;
            Log.Warn($"Capture: stopped early ({ex.Message})");
        }

        Log.Info($"Capture: done, {failed} page(s) failed");
        Environment.Exit(failed == 0 ? 0 : 2);
    }

    private static async Task<int> ShotAsync(MainWindow window, string folder, string name, Action go)
    {
        try
        {
            go();

            // Long enough for the page's own work: the reveal, the pictures that come off the
            // network, and the layout passes that follow them. A page caught mid-reveal would
            // be a picture of an animation, not of the page.
            await SettleAsync(2200);

            var bitmap = new RenderTargetBitmap();
            await bitmap.RenderAsync(window.CaptureRoot);
            var buffer = await bitmap.GetPixelsAsync();

            // Read through DataReader rather than an IBuffer extension: this is the shape that
            // compiles against the WinRT projection without a helper package.
            var pixels = new byte[(int)buffer.Length];
            using (var reader = DataReader.FromBuffer(buffer))
            {
                reader.ReadBytes(pixels);
            }

            var target = await StorageFolder.GetFolderFromPathAsync(folder);
            var file = await target.CreateFileAsync(name + ".png", CreationCollisionOption.ReplaceExisting);
            using (var stream = await file.OpenAsync(FileAccessMode.ReadWrite))
            {
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
                encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                    (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, pixels);
                await encoder.FlushAsync();
            }

            Log.Info($"Capture: {name}.png {bitmap.PixelWidth}x{bitmap.PixelHeight}");
            return 0;
        }
        catch (Exception ex)
        {
            Log.Warn($"Capture: {name} could not be written ({ex.Message})");
            return 1;
        }
    }

    /// <summary>
    /// Waits for the page to finish moving, then for the frame to be drawn. The delay is the
    /// point: the reveals and the pictures both land after the navigation returns.
    /// </summary>
    private static async Task SettleAsync(int milliseconds)
    {
        await Task.Delay(milliseconds);
        try
        {
            App.Main?.CaptureRoot.UpdateLayout();
        }
        catch
        {
            // A layout pass that cannot run here changes nothing: the render reads the tree.
        }
    }
}
