using MatboHub.Services;

namespace HubLogic;

// Finding: the first search of a session ran before the panel had ever been opened, found
// nothing, and the "not found" answer was kept for the whole session.
public static class PanelDataLocatorTests
{
    const string Id = "com.matbo.videoassets.premiere";

    public static void All()
    {
        Log.DataDirectoryOverride = T.TempDir("loclog");

        T.Run("not found now, found on the next pass once the panel has run", () =>
        {
            var root = T.TempDir("appdata");
            Directory.CreateDirectory(Path.Combine(root, "Adobe", "UXP", "PluginsStorage"));
            var loc = new PanelDataLocator();
            T.True(loc.Find(new[] { root }, Id) is null, "first search finds nothing");

            var folder = Path.Combine(root, "Adobe", "UXP", "PluginsStorage", "PPRO", "data", Id);
            Directory.CreateDirectory(folder);
            T.Eq(folder, loc.Find(new[] { root }, Id), "second search finds it");
        });

        T.Run("a folder that was found is kept, and dropped if it goes away", () =>
        {
            var root = T.TempDir("appdata");
            var folder = Path.Combine(root, "Adobe", "a", "data", Id);
            Directory.CreateDirectory(folder);
            var loc = new PanelDataLocator();
            T.Eq(folder, loc.Find(new[] { root }, Id), "found");
            Directory.Delete(folder);
            T.True(loc.Find(new[] { root }, Id) is null, "gone");
        });

        T.Run("a folder with the right name but not under data is not it", () =>
        {
            var root = T.TempDir("appdata");
            Directory.CreateDirectory(Path.Combine(root, "Adobe", "a", "other", Id));
            T.True(new PanelDataLocator().Find(new[] { root }, Id) is null, "not found");
        });
    }
}
