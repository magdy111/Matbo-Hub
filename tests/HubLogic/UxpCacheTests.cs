using System.Security.Cryptography;
using MatboHub.Services;

namespace HubLogic;

// Finding: the Premiere panel pass moved Adobe's whole shared UXP cache aside, which drops every
// other plugin's entry. Rule: Adobe's cache is never changed. Reading for the log is allowed.
public static class UxpCacheTests
{
    const string Ours = "com.matbo.videoassets.premiere";

    // A fake %APPDATA% with Adobe's cache holding other vendors' plugins and nothing of ours.
    static string BuildAppData(bool withCache, bool withBackup = false)
    {
        var appData = T.TempDir("uxp");
        Directory.CreateDirectory(Path.Combine(appData, "Adobe", "UXP", "Plugins", "External"));
        var root = UxpCache.RootFor(appData);
        if (withCache)
        {
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "PluginsInfo.json"), "{\"plugins\":[{\"id\":\"com.other.vendor.a\"},{\"id\":\"com.other.vendor.b\"}]}");
            File.WriteAllText(Path.Combine(root, "PHSP.json"), "{\"plugins\":[{\"id\":\"com.photoshop.thing\"}]}");
            Directory.CreateDirectory(Path.Combine(root, "sub"));
            File.WriteAllText(Path.Combine(root, "sub", "x.json"), "{}");
        }
        if (withBackup)
        {
            var b = root + ".matbo-20261201-101010";
            Directory.CreateDirectory(b);
            File.WriteAllText(Path.Combine(b, "PluginsInfo.json"), "{\"plugins\":[{\"id\":\"com.other.vendor.a\"}]}");
        }
        return appData;
    }

    // Every file under the Adobe tree with its hash: any change at all shows up.
    static string Snapshot(string appData)
    {
        var adobe = Path.Combine(appData, "Adobe");
        var lines = new List<string>();
        foreach (var d in Directory.GetDirectories(adobe, "*", SearchOption.AllDirectories)) lines.Add("D " + Path.GetRelativePath(adobe, d));
        foreach (var f in Directory.GetFiles(adobe, "*", SearchOption.AllDirectories))
            lines.Add("F " + Path.GetRelativePath(adobe, f) + " " + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))));
        lines.Sort(StringComparer.Ordinal);
        return string.Join("\n", lines);
    }

    public static void All()
    {
        T.Run("cache without our panel: reading it changes nothing", () =>
        {
            Log.DataDirectoryOverride = T.TempDir("uxplog");
            var a = BuildAppData(true);
            var before = Snapshot(a);
            var known = UxpCache.KnowsPlugin(UxpCache.RootFor(a), Ours);
            T.True(known == false, "reported as not listed");
            T.Eq(before, Snapshot(a), "Adobe's tree");
        });

        T.Run("first install, our panel never loaded: the restore step leaves Adobe's cache byte for byte alone", () =>
        {
            Log.DataDirectoryOverride = T.TempDir("uxplog");
            var a = BuildAppData(true);
            var before = Snapshot(a);
            T.True(!UxpCache.RestoreOurBackup(UxpCache.RootFor(a)), "nothing restored");
            T.Eq(before, Snapshot(a), "Adobe's tree");
        });

        T.Run("no cache at all: none is created", () =>
        {
            Log.DataDirectoryOverride = T.TempDir("uxplog");
            var a = BuildAppData(false);
            var before = Snapshot(a);
            T.True(UxpCache.KnowsPlugin(UxpCache.RootFor(a), Ours) is null, "unknown");
            T.True(!UxpCache.RestoreOurBackup(UxpCache.RootFor(a)), "nothing restored");
            T.Eq(before, Snapshot(a), "Adobe's tree");
            T.True(!Directory.Exists(UxpCache.RootFor(a)), "still no cache");
        });

        T.Run("a cache that lists our panel is reported as listed", () =>
        {
            Log.DataDirectoryOverride = T.TempDir("uxplog");
            var a = BuildAppData(true);
            File.WriteAllText(Path.Combine(UxpCache.RootFor(a), "PPRO.json"), "{\"plugins\":[{\"id\":\"" + Ours + "\"}]}");
            T.True(UxpCache.KnowsPlugin(UxpCache.RootFor(a), Ours) == true, "listed");
        });

        T.Run("a cache that exists next to an old backup is not touched (Adobe may have new plugins in it)", () =>
        {
            Log.DataDirectoryOverride = T.TempDir("uxplog");
            var a = BuildAppData(true, withBackup: true);
            var before = Snapshot(a);
            T.True(!UxpCache.RestoreOurBackup(UxpCache.RootFor(a)), "nothing restored");
            T.Eq(before, Snapshot(a), "Adobe's tree");
        });

        T.Run("0.1.34 moved the cache aside and Adobe has none: the Hub puts it back", () =>
        {
            Log.DataDirectoryOverride = T.TempDir("uxplog");
            var a = BuildAppData(false, withBackup: true);
            T.True(UxpCache.RestoreOurBackup(UxpCache.RootFor(a)), "restored");
            var text = File.ReadAllText(Path.Combine(UxpCache.RootFor(a), "PluginsInfo.json"));
            T.True(text.Contains("com.other.vendor.a"), "the other plugin is listed again");
            T.True(Directory.GetDirectories(Path.GetDirectoryName(UxpCache.RootFor(a))!, "v1.matbo-*").Length == 0, "backup folder is gone, it became v1");
        });

        T.Run("the newest backup is the one put back", () =>
        {
            Log.DataDirectoryOverride = T.TempDir("uxplog");
            var a = BuildAppData(false);
            var root = UxpCache.RootFor(a);
            foreach (var (stamp, text) in new[] { ("20261101-000000", "old"), ("20261202-000000", "new") })
            {
                Directory.CreateDirectory(root + ".matbo-" + stamp);
                File.WriteAllText(Path.Combine(root + ".matbo-" + stamp, "PluginsInfo.json"), text);
            }
            T.True(UxpCache.RestoreOurBackup(root), "restored");
            T.Eq("new", File.ReadAllText(Path.Combine(root, "PluginsInfo.json")), "content");
        });
    }
}
