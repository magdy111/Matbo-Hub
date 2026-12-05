using MatboHub.Services;
using VideoAssets.Models;
using VideoAssets.Services;

namespace HubLogic;

// Cross-app finding: Video Assets changed its thumbnail cache key (the file's own path was added),
// and the Hub still looked pictures up by the old key, so the Premiere panel lost every thumbnail.
public static class PanelThumbKeysTests
{
    public static void All()
    {
        T.Run("the Hub names a thumbnail exactly as Video Assets does", () =>
        {
            var full = @"D:\Footage\Trip\Unsorted\IMG_0001.jpg";
            var item = new MediaItem { Path = full, Relative = "Unsorted/IMG_0001.jpg", Bytes = 123456 };
            T.Eq(ThumbKey.For(item, "638000000000000000"), PanelThumbKeys.Current(full, item.Relative, item.Bytes, "638000000000000000"), "key");
        });

        T.Run("the old key no longer matches, which is what broke the panel", () =>
        {
            var full = @"D:\Footage\Trip\Unsorted\IMG_0001.jpg";
            var item = new MediaItem { Path = full, Relative = "Unsorted/IMG_0001.jpg", Bytes = 9 };
            T.True(ThumbKey.For(item, "1") != PanelThumbKeys.Legacy(item.Relative, item.Bytes, "1"), "differs");
        });

        T.Run("two projects with the same relative name get different keys", () =>
        {
            var a = PanelThumbKeys.Current(@"D:\A\Unsorted\IMG_0001.jpg", "Unsorted/IMG_0001.jpg", 5, "1");
            var b = PanelThumbKeys.Current(@"D:\B\Unsorted\IMG_0001.jpg", "Unsorted/IMG_0001.jpg", 5, "1");
            T.True(a != b, "distinct");
        });
    }
}
