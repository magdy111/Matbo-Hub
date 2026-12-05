using System.Text.Json;
using MatboHub.Services;

namespace HubLogic;

public static class BuilderTests
{
    private static readonly string[] Same = { "g", "v", "n" };
    private static readonly DateTimeOffset Before = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset After = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    public static void All()
    {
        Ids();
        Manifest();
        Versions();
        Traversal();
        Output();
        Lock();
        States();
        Prune();
        Gate();
    }

    private static void Ids()
    {
        T.Run("builder: every shipped id is refused, in any case", () =>
        {
            foreach (var id in new[] { "matbo-hub", "appshub", "project-archiver", "transfer", "video-assets", "Transfer", " matbo-hub " })
                T.True(BuilderRules.CheckBuildableId(id.Trim().ToLowerInvariant()) is not null, id + " refused");
            T.True(BuilderRules.IsShipped("MATBO-HUB"), "case does not matter");
        });
        T.Run("builder: an ordinary id is accepted, a bad one is not", () =>
        {
            T.True(BuilderRules.CheckBuildableId("my-tool") is null, "my-tool");
            T.True(BuilderRules.CheckBuildableId("transfer-2") is null, "transfer-2 is its own app");
            foreach (var bad in new[] { "", "-x", "A", "a b", "a/b", "..", new string('a', 42) })
                T.True(BuilderRules.CheckId(bad) is not null, "'" + bad + "' refused");
        });
    }

    private static string Project(string manifest)
    {
        var dir = T.TempDir("m");
        File.WriteAllText(Path.Combine(dir, "hubbuild.json"), manifest);
        return dir;
    }

    private static void Manifest()
    {
        T.Run("manifest: a shipped id is refused with a reason", () =>
        {
            foreach (var id in new[] { "matbo-hub", "transfer", "project-archiver", "video-assets", "appshub" })
            {
                var (p, err) = BuildManifest.Read(Project("{\"id\":\"" + id + "\",\"build\":\"x\",\"output\":\"o\"}"));
                T.True(p is null && err.Contains("ships"), id + ": " + err);
            }
        });
        T.Run("manifest: a version that is a path is refused before any build", () =>
        {
            foreach (var v in new[] { "..\\..\\Windows", "../../x", "1/2", "C:\\x", "a b" })
            {
                var (p, err) = BuildManifest.Read(Project("{\"id\":\"mine\",\"version\":\"" + v + "\",\"build\":\"x\",\"output\":\"o\"}"));
                T.True(p is null && err.Contains("version"), v + ": " + err);
            }
        });
        T.Run("manifest: an ordinary project, 'exe' and an empty version still read", () =>
        {
            foreach (var v in new[] { "1.2.3", "exe", "" })
            {
                var (p, err) = BuildManifest.Read(Project("{\"id\":\"mine\",\"version\":\"" + v + "\",\"build\":\"x\",\"output\":\"o\"}"));
                T.True(p is not null, v + ": " + err);
            }
        });
        T.Run("manifest: a .csproj named like a shipped app is refused, a bad csproj version too", () =>
        {
            var dir = T.TempDir("c");
            File.WriteAllText(Path.Combine(dir, "Transfer.csproj"), "<Project><PropertyGroup><Version>1.0.0</Version></PropertyGroup></Project>");
            var (p, err) = BuildManifest.Read(dir);
            T.True(p is null && err.Contains("ships"), err);
            var dir2 = T.TempDir("c");
            File.WriteAllText(Path.Combine(dir2, "Mine.csproj"), "<Project><PropertyGroup><Version>..\\..\\x</Version></PropertyGroup></Project>");
            var (p2, err2) = BuildManifest.Read(dir2);
            T.True(p2 is null && err2.Contains("version"), err2);
        });
    }

    private static void Versions()
    {
        T.Run("builder: normal versions pass, folder-like ones do not", () =>
        {
            foreach (var ok in new[] { "0.1.35", "1.0.0-beta.2", "2.0.0+abc123", "1.2.3.4", "7" })
                T.True(BuilderRules.CheckVersion(ok) is null, ok);
            foreach (var bad in new[] { "", " ", "..", ".", "1/2", "1\\2", "..\\x", "../x", "C:\\x", "1 0", "-1", new string('1', 33), "1.0\0" })
                T.True(BuilderRules.CheckVersion(bad) is not null, "'" + bad + "' refused");
        });
    }

    private static void Traversal()
    {
        var root = Path.Combine(T.TempDir("apps"), "apps");
        T.Run("install guard: no version can leave the app's own folder", () =>
        {
            foreach (var version in new[] { "..", "../..", "..\\..", "..\\..\\Windows", "../other", "a/../../b", "/etc", "C:\\Windows", "1.0/..", "1.0\\.." })
                T.True(BuilderRules.CheckInstallTarget(root, "my-tool", version) is not null, "'" + version + "' reaches a delete path");
        });
        T.Run("install guard: no id can leave the apps folder", () =>
        {
            foreach (var id in new[] { "..", "../x", "..\\x", "a/b", "C:\\x", "", "x/.." })
                T.True(BuilderRules.CheckInstallTarget(root, id, "1.0.0") is not null, "'" + id + "' refused");
        });
        T.Run("install guard: real installs still pass", () =>
        {
            T.True(BuilderRules.CheckInstallTarget(root, "matbo-hub", "0.1.35") is null, "hub update");
            T.True(BuilderRules.CheckInstallTarget(root, "transfer", "1.0.4") is null, "transfer update");
            T.True(BuilderRules.CheckInstallTarget(root, "matbo-hub", "0.1.18.1") is null, "four-part version");
            T.True(BuilderRules.CheckInstallTarget(root, "my-tool", "2.0.0-rc.1") is null, "prerelease");
        });
    }

    private static string Make(string root, params string[] files)
    {
        foreach (var f in files)
        {
            var full = Path.Combine(root, f);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, "x");
        }
        return root;
    }

    private static void Output()
    {
        T.Run("output: the Builder's own publish folder is emptied", () =>
        {
            var p = Make(T.TempDir("p"), "a.csproj", ".hubbuild/publish/old.dll");
            var o = Path.Combine(p, ".hubbuild", "publish");
            T.True(BuilderRules.WhyNotClearOutput(p, p, o, true) is null, "owned");
        });
        T.Run("output: a build folder inside the project is emptied", () =>
        {
            var p = Make(T.TempDir("p"), "src/a.cs", "dist/old.js");
            T.True(BuilderRules.WhyNotClearOutput(p, p, Path.Combine(p, "dist"), false) is null, "dist");
        });
        T.Run("output: source is never emptied", () =>
        {
            var p = Make(T.TempDir("p"), "hubbuild.json", "src/a.cs", "out/x.exe");
            T.True(BuilderRules.WhyNotClearOutput(p, p, p, false) is not null, "the project itself");
            T.True(BuilderRules.WhyNotClearOutput(p, Path.Combine(p, "src"), p + Path.DirectorySeparatorChar, false) is not null, "root with a trailing slash");
            T.True(BuilderRules.WhyNotClearOutput(p, Path.Combine(p, "src"), Path.GetDirectoryName(p)!, false) is not null, "the parent");
            T.True(BuilderRules.WhyNotClearOutput(p, Path.Combine(p, "src"), Path.Combine(p, "src"), false) is not null, "the working directory");
            var q = Make(T.TempDir("q"), "pkg/package.json", "pkg/index.js");
            T.True(BuilderRules.WhyNotClearOutput(q, q, Path.Combine(q, "pkg"), false) is not null, "a folder with package.json");
            var r = Make(T.TempDir("r"), "app/App.csproj");
            T.True(BuilderRules.WhyNotClearOutput(r, r, Path.Combine(r, "app"), false) is not null, "a folder with a csproj");
            var g = Make(T.TempDir("g"), "w/.git/HEAD");
            T.True(BuilderRules.WhyNotClearOutput(g, g, Path.Combine(g, "w"), false) is not null, "a git folder");
        });
        T.Run("output: a folder outside the project is left alone", () =>
        {
            var p = Make(T.TempDir("p"), "a.cs");
            var other = Make(T.TempDir("o"), "keep.txt");
            T.True(BuilderRules.WhyNotClearOutput(p, p, other, false) is not null, "outside");
        });
    }

    private static void Lock()
    {
        T.Run("build lock: a second build is refused until the first lets go", () =>
        {
            using var a = new CancellationTokenSource();
            using var b = new CancellationTokenSource();
            T.True(!BuildLock.IsBusy, "idle at the start");
            T.True(BuildLock.TryAcquire("one", a), "first");
            T.True(BuildLock.IsBusy && BuildLock.CurrentId == "one", "busy with one");
            T.True(!BuildLock.TryAcquire("two", b), "second refused, from any page");
            BuildLock.Release();
            T.True(!BuildLock.IsBusy, "free again");
            T.True(BuildLock.TryAcquire("two", b), "second now");
            BuildLock.Release();
        });
        T.Run("build lock: a stop request cancels the build and kills its process", () =>
        {
            using var a = new CancellationTokenSource();
            var killed = false;
            BuildLock.TryAcquire("one", a);
            BuildLock.SetKiller(() => killed = true);
            BuildLock.RequestStop();
            T.True(a.IsCancellationRequested, "token cancelled");
            T.True(killed, "process tree killed");
            BuildLock.Release();
            BuildLock.RequestStop();
            T.True(!BuildLock.IsBusy, "a stop with no build is harmless");
        });
    }

    private sealed class Row { public string Id { get; set; } = ""; public string N { get; set; } = ""; }

    private static void States()
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        T.Run("state file: a missing file is an empty list", () =>
        {
            var path = Path.Combine(T.TempDir("s"), "none.json");
            T.True(StateFile.TryReadList<Row>(path, options, "test", out var list) && list.Count == 0, "empty and ok");
        });
        T.Run("state file: a good file reads back", () =>
        {
            var path = Path.Combine(T.TempDir("s"), "ok.json");
            SafeFile.WriteAll(path, "[{\"id\":\"a\",\"n\":\"x\"}]");
            T.True(StateFile.TryReadList<Row>(path, options, "test", out var list) && list.Count == 1 && list[0].Id == "a", "one row");
        });
        T.Run("state file: a torn file is kept as .bad before anything can overwrite it", () =>
        {
            var path = Path.Combine(T.TempDir("s"), "torn.json");
            File.WriteAllText(path, "[{\"id\":\"a\",\"n\":\"x\"},{\"id\":\"b\",\"n\"");
            T.True(StateFile.TryReadList<Row>(path, options, "test", out var list) && list.Count == 0, "reads as empty");
            T.True(File.Exists(path + ".bad") && File.ReadAllText(path + ".bad").Contains("\"b\""), "copy kept");
        });
        T.Run("state file: a file that is locked is reported, not read as empty", () =>
        {
            var path = Path.Combine(T.TempDir("s"), "locked.json");
            File.WriteAllText(path, "[]");
            using var hold = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            if (OperatingSystem.IsWindows())
                T.True(!StateFile.TryReadList<Row>(path, options, "test", out _), "locked file is not an empty list");
        });
        T.Run("state file: SafeFile leaves no temp file and replaces whole", () =>
        {
            var dir = T.TempDir("s");
            var path = Path.Combine(dir, "w.json");
            SafeFile.WriteAll(path, "[1]"); SafeFile.WriteAll(path, "[2]");
            T.Eq("[2]", File.ReadAllText(path), "content");
            T.Eq(1, Directory.GetFiles(dir).Length, "files");
        });
    }

    private static void Prune()
    {
        T.Run("prune: the newest three builds and the current one stay", () =>
        {
            var gone = BuilderRules.VersionsToPrune(new[] { "1.0.0", "1.0.10", "1.0.2", "1.0.3", "0.9.0" }, new[] { "1.0.2" }, 3);
            gone.Sort();
            T.Eq("0.9.0,1.0.0", string.Join(",", gone), "removed");
        });
        T.Run("prune: unpacked projects in use stay, unused go", () =>
        {
            var root = T.TempDir("st");
            var a = Path.Combine(root, "a"); var b = Path.Combine(root, "b"); var c = Path.Combine(root, "c");
            var gone = BuilderRules.StagingToPrune(new[] { a, b, c }, new[] { Path.Combine(a, "inner"), b + Path.DirectorySeparatorChar, "/elsewhere/x" });
            T.Eq(c, string.Join(",", gone), "only c");
        });
    }

    private static void Gate()
    {
        T.Run("gate: a fresh public machine stays closed and nothing is written", () =>
        {
            var v = GateRules.Decide(false, "fp", null, Same, () => GateRules.HasEarlierHistory(new DateTimeOffset?[0], "2026-12-05 10:00:00 INFO MatboHub 0.1.35 starting", new[] { "0.1.35" }));
            T.True(!v.Open && v.Action == GateAction.None, "closed");
        });
        T.Run("gate: installing a public app does not open it", () =>
        {
            bool Evidence() => GateRules.HasEarlierHistory(new DateTimeOffset?[] { After }, "2026-12-05 10:00:00 INFO MatboHub 0.1.35 starting", new[] { "0.1.35" });
            var v = GateRules.Decide(false, "fp", null, Same, Evidence);
            T.True(!v.Open && v.Action == GateAction.None, "closed, not enrolled");
        });
        T.Run("gate: a machine wrongly enrolled earlier is closed and its marker withdrawn", () =>
        {
            bool Evidence() => GateRules.HasEarlierHistory(new DateTimeOffset?[] { After }, null, new[] { "0.1.34" });
            var v2 = GateRules.Decide(false, "fp", new[] { "v2", "g", "v", "n" }, Same, Evidence);
            T.True(!v2.Open && v2.Action == GateAction.Revoke, "v2 marker");
            var v1 = GateRules.Decide(false, "fp", new[] { "fp" }, Same, Evidence);
            T.True(!v1.Open && v1.Action == GateAction.Revoke, "one-line marker");
            var after = GateRules.Decide(false, "fp", null, Same, Evidence);
            T.True(!after.Open && after.Action == GateAction.None, "stays closed on the launch after");
        });
        T.Run("gate: a machine with history from before the gate keeps it, and the marker is upgraded", () =>
        {
            bool Evidence() => GateRules.HasEarlierHistory(new DateTimeOffset?[] { Before }, null, new string[0]);
            var v = GateRules.Decide(false, "fp", new[] { "v2", "g", "v", "n" }, Same, Evidence);
            T.True(v.Open && v.Action == GateAction.Enroll, "kept, rewritten as v3");
            var one = GateRules.Decide(false, "fp", new[] { "fp" }, Same, Evidence);
            T.True(one.Open && one.Action == GateAction.Enroll, "one-line marker kept");
        });
        T.Run("gate: an upgraded marker is not asked for evidence again", () =>
        {
            bool Never() => throw new Exception("evidence asked");
            var all = GateRules.Decide(false, "fp", new[] { "v3", "g", "v", "n" }, Same, Never);
            T.True(all.Open && all.Action == GateAction.None, "three of three");
            var two = GateRules.Decide(false, "fp", new[] { "v3", "g", "v", "other" }, Same, Never);
            T.True(two.Open && two.Action == GateAction.Enroll, "two of three, rewritten");
            var one = GateRules.Decide(false, "fp", new[] { "v3", "g", "x", "y" }, Same, Never);
            T.True(!one.Open && one.Action == GateAction.None, "one of three is another machine");
        });
        T.Run("gate: the unlock file stands alone", () =>
        {
            var v = GateRules.Decide(true, "", new[] { "garbage" }, Same, () => throw new Exception("not needed"));
            T.True(v.Open, "open");
        });
        T.Run("gate: a marker from another machine is closed and left alone", () =>
        {
            var v = GateRules.Decide(false, "fp", new[] { "v2", "a", "b", "c" }, Same, () => true);
            T.True(!v.Open && v.Action == GateAction.None, "closed, no revoke");
        });
        T.Run("gate: evidence only counts from before the gate", () =>
        {
            T.True(!GateRules.HasEarlierHistory(new DateTimeOffset?[] { After }, null, new[] { "0.1.19" }), "later apps and later folders say nothing");
            T.True(GateRules.HasEarlierHistory(new DateTimeOffset?[] { null }, null, new string[0]), "an app with no install time is the oldest kind");
            T.True(GateRules.HasEarlierHistory(new DateTimeOffset?[0], "2026-12-04 22:00:00 INFO MatboHub 0.1.17 starting", new string[0]), "an old first log line");
            T.True(!GateRules.HasEarlierHistory(new DateTimeOffset?[0], "2026-12-04 22:00:00 INFO MatboHub 0.1.18.1 starting", new string[0]), "the gate's own version is not before it");
            T.True(GateRules.HasEarlierHistory(new DateTimeOffset?[0], null, new[] { "0.1.18", "0.1.35" }), "an older Hub folder");
        });
    }
}
