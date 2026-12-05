using MatboHub.Services;

namespace HubLogic;

// Finding: the panel update renamed the live folder, which fails while Premiere has files open,
// and left ".new"/".old" copies with the same plugin id in the plugin scan folder.
public static class PanelFolderSyncTests
{
    static string Make(string root, params (string path, string text)[] files)
    {
        foreach (var (path, text) in files)
        {
            var full = Path.Combine(root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, text);
        }
        return root;
    }

    public static void All()
    {
        Log.DataDirectoryOverride = T.TempDir("synclog");

        T.Run("a fresh install copies everything", () =>
        {
            var src = Make(T.TempDir("src"), ("manifest.json", "m1"), ("icons/a.png", "a"));
            var dst = Path.Combine(T.TempDir("dst"), "panel");
            var r = PanelFolderSync.Sync(src, dst);
            T.True(r.Changed && r.Failed.Count == 0, "changed, nothing failed");
            T.Eq("a", File.ReadAllText(Path.Combine(dst, "icons", "a.png")), "nested file");
        });

        T.Run("an update changes only what differs, never renames the live folder, keeps data and the stamp", () =>
        {
            var src = Make(T.TempDir("src"), ("manifest.json", "m1"), ("panel.js", "js1"));
            var dst = Path.Combine(T.TempDir("dst"), "panel");
            PanelFolderSync.Sync(src, dst);
            Make(dst, ("data/library.json", "lib"), ("data/actions.jsonl", "act"), (PanelFolderSync.StampName, "stamp"));
            File.WriteAllText(Path.Combine(src, "panel.js"), "js2-longer");
            var r = PanelFolderSync.Sync(src, dst);
            T.True(r.Changed, "changed");
            T.Eq("js2-longer", File.ReadAllText(Path.Combine(dst, "panel.js")), "new content");
            T.Eq("lib", File.ReadAllText(Path.Combine(dst, "data", "library.json")), "data kept");
            T.Eq("act", File.ReadAllText(Path.Combine(dst, "data", "actions.jsonl")), "outbox kept");
            T.Eq("stamp", File.ReadAllText(Path.Combine(dst, PanelFolderSync.StampName)), "stamp kept");
            T.True(!Directory.Exists(dst + ".new") && !Directory.Exists(dst + ".old"), "no extra folders");
        });

        T.Run("a second pass with nothing new changes nothing", () =>
        {
            var src = Make(T.TempDir("src"), ("manifest.json", "m1"));
            var dst = Path.Combine(T.TempDir("dst"), "panel");
            PanelFolderSync.Sync(src, dst);
            T.True(!PanelFolderSync.Sync(src, dst).Changed, "unchanged");
        });

        T.Run("a file that cannot be written is reported, the rest still updates, and nothing goes missing", () =>
        {
            var src = Make(T.TempDir("src"), ("manifest.json", "m1"), ("panel.js", "js1"));
            var dst = Path.Combine(T.TempDir("dst"), "panel");
            PanelFolderSync.Sync(src, dst);
            File.WriteAllText(Path.Combine(src, "panel.js"), "js2-longer");
            File.WriteAllText(Path.Combine(src, "manifest.json"), "m2-longer");
            // Stands in for a file Premiere holds open: Windows refuses the write, so does this.
            File.SetAttributes(Path.Combine(dst, "panel.js"), FileAttributes.ReadOnly);
            var r = PanelFolderSync.Sync(src, dst);
            File.SetAttributes(Path.Combine(dst, "panel.js"), FileAttributes.Normal);
            T.True(r.Failed.Contains("panel.js"), "reported");
            T.Eq("m2-longer", File.ReadAllText(Path.Combine(dst, "manifest.json")), "the other file updated");
            T.Eq("js1", File.ReadAllText(Path.Combine(dst, "panel.js")), "the locked file is still there, old");
            var again = PanelFolderSync.Sync(src, dst);
            T.True(again.Failed.Count == 0, "the next pass finishes the job");
            T.Eq("js2-longer", File.ReadAllText(Path.Combine(dst, "panel.js")), "now new");
        });

        T.Run("duplicates an older Hub left are removed", () =>
        {
            var src = Make(T.TempDir("src"), ("manifest.json", "m1"));
            var dst = Path.Combine(T.TempDir("dst"), "panel");
            Make(dst + ".new", ("manifest.json", "x"));
            Make(dst + ".old", ("manifest.json", "x"));
            PanelFolderSync.Sync(src, dst);
            T.True(!Directory.Exists(dst + ".new") && !Directory.Exists(dst + ".old"), "gone");
        });

        T.Run("files the new version no longer ships are removed", () =>
        {
            var src = Make(T.TempDir("src"), ("manifest.json", "m1"));
            var dst = Path.Combine(T.TempDir("dst"), "panel");
            Make(dst, ("manifest.json", "m1"), ("old.css", "x"));
            PanelFolderSync.Sync(src, dst);
            T.True(!File.Exists(Path.Combine(dst, "old.css")), "removed");
        });

        T.Run("a Hub installed under a folder called data still copies its panel files", () =>
        {
            var src = Make(Path.Combine(T.TempDir("src"), "data", "Panel"), ("manifest.json", "m1"), ("panel.js", "j"));
            var dst = Path.Combine(T.TempDir("dst"), "panel");
            PanelFolderSync.Sync(src, dst);
            T.True(File.Exists(Path.Combine(dst, "manifest.json")) && File.Exists(Path.Combine(dst, "panel.js")), "copied");
            T.True(PanelFolderSync.IsDataPath("data/library.json") && !PanelFolderSync.IsDataPath("icons/data/x"), "only the top data folder is the panel's");
        });
    }
}
