using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace MatboHub.Services;

/// <summary>
/// Puts the Premiere Pro panel where Premiere looks for it, and keeps it there.
///
/// Nothing here asks the user anything: the panel folder is written by the Hub, the UXP
/// plugin cache is refreshed only when it has actually lost our panel, and the whole pass
/// runs again on every Hub start. A Premiere update, a wiped cache or a user who deleted
/// the folder is repaired by the next start.
///
/// What this cannot do: make Premiere load a folder that Adobe's UXP decides to ignore.
/// The folder-drop path is unsupported by Adobe, so the repair below (drop the stale
/// cache so the host rescans) is the strongest lever available. Every step is logged and
/// every destructive step keeps a backup.
/// </summary>
public static class PanelInstall
{
    public const string PanelId = "com.matbo.videoassets.premiere";
    public const string PanelVersion = "0.1.0";
    public const string HostName = "Adobe Premiere Pro";

    private static readonly object Gate = new();
    private static string _state = "";

    /// <summary>The last thing the panel pass did, for the Video Assets page.</summary>
    public static string State
    {
        get { lock (Gate) return _state; }
    }

    private static string AppData =>
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    private static string LocalData =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VideoAssets");

    /// <summary>%APPDATA%\Adobe\UXP\Plugins\External - the user-level folder UXP loads from.</summary>
    public static string ExternalRoot =>
        Path.Combine(AppData, "Adobe", "UXP", "Plugins", "External");

    public static string PanelFolder => Path.Combine(ExternalRoot, PanelId);

    /// <summary>%APPDATA%\Adobe\UXP\PluginsInfo\v1 - UXP's own cache of what it loaded last time.</summary>
    private static string PluginsInfoRoot =>
        Path.Combine(AppData, "Adobe", "UXP", "PluginsInfo", "v1");

    /// <summary>The panel files that ship next to the Hub exe.</summary>
    private static string SourceFolder => Path.Combine(AppContext.BaseDirectory, "Panel");

    private static string StampFile => Path.Combine(PanelFolder, "install-stamp.json");

    private static string DataFolder => Path.Combine(PanelFolder, "data");

    private static string PanelStateFile => Path.Combine(LocalData, "panel-state.json");

    /// <summary>
    /// The whole pass: detect Premiere, mirror the panel files, hand the panel its library,
    /// repair the cache if the panel is missing from it. Never throws.
    /// </summary>
    public static void Ensure()
    {
        lock (Gate)
        {
            try
            {
                if (!PremiereInstalled(out var hostVersion))
                {
                    _state = "not-installed";
                    Log.Info("Panel: Premiere Pro is not on this machine, nothing to install");
                    return;
                }

                if (!Directory.Exists(SourceFolder) || !File.Exists(Path.Combine(SourceFolder, "manifest.json")))
                {
                    _state = "no-files";
                    Log.Warn($"Panel: the panel files are missing next to the Hub ({SourceFolder}), nothing installed");
                    return;
                }

                var stamp = ReadStamp();
                var filesChanged = SyncFiles();

                // WriteLibrary reads what the panel left behind first, so a favourite set in
                // the panel survives this pass.
                var dataChanged = WriteLibrary();

                var lostFromCache = !CacheKnowsPanel();
                var hostChanged = stamp is not null && !string.Equals(stamp.Value.Host, hostVersion, StringComparison.OrdinalIgnoreCase);

                if (filesChanged || lostFromCache || hostChanged)
                {
                    var repaired = RepairCache(filesChanged, lostFromCache, hostChanged);
                    _state = repaired ? "repaired" : "installed";
                }
                else
                {
                    _state = "installed";
                }

                if (filesChanged || hostChanged || stamp is null)
                {
                    WriteStamp(hostVersion);
                }

                Log.Info($"Panel: {_state} (files changed: {filesChanged}, cache repaired: {(filesChanged || lostFromCache || hostChanged)}, data changed: {dataChanged}, host {hostVersion})");
            }
            catch (Exception ex)
            {
                _state = "failed";
                Log.Error("Panel: the install pass failed", ex);
            }
        }
    }

    /// <summary>True once the panel folder is on disk with its manifest.</summary>
    public static bool Installed => File.Exists(Path.Combine(PanelFolder, "manifest.json"));

    /// <summary>
    /// The button in the app. Premiere's plugin folder lives in this user's own profile, so the
    /// pass runs without a permission prompt and there is nothing to elevate.
    /// </summary>
    public static async Task<string> InstallAsync()
    {
        return await Task.Run(() => { Ensure(); return State; });
    }

    /// <summary>
    /// Is Premiere Pro installed, and which version? Read from the uninstall entries, which
    /// every Adobe installer writes, and confirmed against the program folder when it exists.
    /// </summary>
    public static bool PremiereInstalled(out string version)
    {
        version = "";
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall is null) continue;

                foreach (var name in uninstall.GetSubKeyNames())
                {
                    using var entry = uninstall.OpenSubKey(name);
                    var display = entry?.GetValue("DisplayName") as string;
                    if (string.IsNullOrWhiteSpace(display)) continue;
                    if (!display.StartsWith("Adobe Premiere Pro", StringComparison.OrdinalIgnoreCase)) continue;

                    version = (entry?.GetValue("DisplayVersion") as string) ?? "";
                    return true;
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"Panel: the registry could not be read for Premiere ({ex.GetType().Name}: {ex.Message})");
            }
        }
        return false;
    }

    /// <summary>True when the panel folder already holds exactly the files that ship with this Hub.</summary>
    private static bool SyncFiles()
    {
        var source = new DirectoryInfo(SourceFolder);
        var files = source.GetFiles("*", SearchOption.AllDirectories)
            .Where(f => !IsDataPath(f.FullName))
            .ToList();

        if (Directory.Exists(PanelFolder) && files.All(f => SameFile(f)))
        {
            return false;
        }

        var staging = PanelFolder + ".new";
        var aside = PanelFolder + ".old";

        Directory.CreateDirectory(ExternalRoot);
        TryDelete(staging);
        CopyTree(SourceFolder, staging);

        TryDelete(aside);
        if (Directory.Exists(PanelFolder)) Directory.Move(PanelFolder, aside);
        Directory.Move(staging, PanelFolder);

        // Whatever the panel wrote into data/ last run comes along: the outbox the Hub has
        // not read yet must not be lost because a CSS file changed.
        var oldData = Path.Combine(aside, "data");
        if (Directory.Exists(oldData))
        {
            foreach (var file in Directory.GetFiles(oldData, "*", SearchOption.AllDirectories))
            {
                try
                {
                    var relative = Path.GetRelativePath(oldData, file);
                    var destination = Path.Combine(DataFolder, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    File.Copy(file, destination, true);
                }
                catch (Exception ex)
                {
                    Log.Warn($"Panel: a file in the panel's data folder could not be carried over ({ex.GetType().Name}: {ex.Message})");
                }
            }
        }

        TryDelete(aside);
        Log.Info($"Panel: the panel files were written to {PanelFolder}");
        return true;
    }

    private static bool SameFile(FileInfo source)
    {
        var relative = Path.GetRelativePath(SourceFolder, source.FullName);
        var target = Path.Combine(PanelFolder, relative);
        var info = new FileInfo(target);
        if (!info.Exists) return false;
        if (info.Length != source.Length) return false;
        return Math.Abs((info.LastWriteTimeUtc - source.LastWriteTimeUtc).TotalSeconds) < 2;
    }

    private static bool IsDataPath(string path) =>
        path.Contains(Path.DirectorySeparatorChar + "data" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static void CopyTree(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var dir in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
        {
            if (IsDataPath(dir + Path.DirectorySeparatorChar)) continue;
            var relative = Path.GetRelativePath(from, dir);
            Directory.CreateDirectory(Path.Combine(to, relative));
        }

        foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            if (IsDataPath(file)) continue;
            var relative = Path.GetRelativePath(from, file);
            var destination = Path.Combine(to, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, true);
        }
    }

    private static void TryDelete(string folder)
    {
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
        catch (Exception ex)
        {
            Log.Warn($"Panel: {folder} could not be deleted ({ex.GetType().Name}: {ex.Message})");
        }
    }

    /// <summary>
    /// Does UXP's own cache mention our panel? When the cache exists and has no trace of
    /// the id, Premiere starts with a plugin list that does not include it and the folder on
    /// disk is ignored - the failure the repair below exists for.
    /// </summary>
    private static bool CacheKnowsPanel()
    {
        try
        {
            if (!Directory.Exists(PluginsInfoRoot)) return true; // no cache yet: Premiere builds it from disk
            var files = Directory.GetFiles(PluginsInfoRoot, "*.json", SearchOption.TopDirectoryOnly);
            if (files.Length == 0) return false;

            foreach (var file in files)
            {
                try
                {
                    if (new FileInfo(file).Length > 4 * 1024 * 1024) continue;
                    if (File.ReadAllText(file).Contains(PanelId, StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch (Exception)
                {
                    // an unreadable cache file is not evidence either way
                }
            }
            return false;
        }
        catch (Exception ex)
        {
            Log.Warn($"Panel: the UXP cache could not be inspected ({ex.GetType().Name}: {ex.Message})");
            return true;
        }
    }

    /// <summary>
    /// Move UXP's cache aside so Premiere rescans the folders on disk and finds the panel
    /// again. The previous cache is kept as a backup rather than deleted.
    /// </summary>
    private static bool RepairCache(bool filesChanged, bool lostFromCache, bool hostChanged)
    {
        if (!Directory.Exists(PluginsInfoRoot)) return false;

        var backup = PluginsInfoRoot + ".matbo-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
        try
        {
            Directory.Move(PluginsInfoRoot, backup);
            PruneBackups();
            Log.Info($"Panel: UXP's plugin cache was moved aside to {backup} so Premiere rescans it (files changed: {filesChanged}, panel missing from cache: {lostFromCache}, host changed: {hostChanged})");
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"Panel: UXP's plugin cache could not be moved aside ({ex.GetType().Name}: {ex.Message}). If Premiere is open, the panel shows up after it is closed and the Hub runs again.");
            return false;
        }
    }

    private static void PruneBackups()
    {
        try
        {
            var parent = Path.GetDirectoryName(PluginsInfoRoot);
            if (parent is null || !Directory.Exists(parent)) return;
            var backups = Directory.GetDirectories(parent, "v1.matbo-*")
                .OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase)
                .Skip(1);
            foreach (var old in backups)
            {
                try { Directory.Delete(old, true); } catch (Exception) { }
            }
        }
        catch (Exception)
        {
            // keeping an extra backup is never a problem worth a line in the log
        }
    }

    private readonly record struct InstallStamp(string Version, string Host, string At);

    private static InstallStamp? ReadStamp()
    {
        try
        {
            if (!File.Exists(StampFile)) return null;
            var node = JsonNode.Parse(File.ReadAllText(StampFile))?.AsObject();
            if (node is null) return null;
            return new InstallStamp(
                node["version"]?.GetValue<string>() ?? "",
                node["host"]?.GetValue<string>() ?? "",
                node["at"]?.GetValue<string>() ?? "");
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void WriteStamp(string hostVersion)
    {
        try
        {
            Directory.CreateDirectory(PanelFolder);
            var stamp = new JsonObject
            {
                ["version"] = PanelVersion,
                ["host"] = hostVersion,
                ["at"] = DateTimeOffset.Now.ToString("O")
            };
            File.WriteAllText(StampFile, stamp.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            Log.Warn($"Panel: the install stamp could not be written ({ex.GetType().Name}: {ex.Message})");
        }
    }

    private sealed class UsedEntry
    {
        public string Scene { get; set; } = "";
        public string Image { get; set; } = "";
    }

    /// <summary>What the panel changed while Premiere was open. The Hub owns this file.</summary>
    private sealed class PanelState
    {
        public List<string> Favourites { get; set; } = new();
        public List<UsedEntry> Used { get; set; } = new();
        public long ActionsOffset { get; set; }
    }

    private readonly record struct PanelAction(string Type, string Scene, List<string> Images, bool Value);

    private static PanelState LoadPanelState()
    {
        try
        {
            if (!File.Exists(PanelStateFile)) return new PanelState();
            return JsonSerializer.Deserialize<PanelState>(File.ReadAllText(PanelStateFile)) ?? new PanelState();
        }
        catch (Exception ex)
        {
            Log.Warn($"Panel: the panel state could not be read, starting fresh ({ex.GetType().Name}: {ex.Message})");
            return new PanelState();
        }
    }

    private static void SavePanelState(PanelState state)
    {
        try
        {
            Directory.CreateDirectory(LocalData);
            File.WriteAllText(PanelStateFile, JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            Log.Warn($"Panel: the panel state could not be saved ({ex.GetType().Name}: {ex.Message})");
        }
    }

    private static string? _panelDataFolder;
    private static bool _panelDataSearched;

    /// <summary>
    /// Where UXP put the panel's own data folder. Adobe documents getDataFolder() as surviving
    /// host upgrades but not where it lives, so this looks for it: the panel writes its outbox
    /// there, and the Hub reads it back. When it is not found the panel still works, and only
    /// the write-back waits for the next version.
    /// </summary>
    private static string? FindPanelDataFolder()
    {
        if (_panelDataSearched) return _panelDataFolder;
        _panelDataSearched = true;

        foreach (var root in new[] { AppData, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) })
        {
            try
            {
                var start = Path.Combine(root, "Adobe");
                if (!Directory.Exists(start)) continue;

                var queue = new Queue<(string Path, int Depth)>();
                queue.Enqueue((start, 0));
                while (queue.Count > 0)
                {
                    var (current, depth) = queue.Dequeue();
                    if (depth > 5) continue;

                    string[] children;
                    try { children = Directory.GetDirectories(current); }
                    catch (Exception) { continue; }

                    foreach (var child in children)
                    {
                        if (string.Equals(Path.GetFileName(child), PanelId, StringComparison.OrdinalIgnoreCase)
                            && string.Equals(Path.GetFileName(Path.GetDirectoryName(child) ?? ""), "data", StringComparison.OrdinalIgnoreCase))
                        {
                            _panelDataFolder = child;
                            Log.Info($"Panel: the panel's data folder is {child}");
                            return _panelDataFolder;
                        }
                        queue.Enqueue((child, depth + 1));
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"Panel: the panel's data folder could not be searched for ({ex.GetType().Name}: {ex.Message})");
            }
        }

        Log.Info("Panel: the panel's data folder was not found; the panel's own favourites will start syncing after its first run in Premiere");
        return null;
    }

    /// <summary>Read the lines the panel appended since the last pass, and only complete lines.</summary>
    private static List<PanelAction> ReadPanelActions(PanelState state)
    {
        var actions = new List<PanelAction>();
        try
        {
            var folder = FindPanelDataFolder();
            if (folder is null) return actions;

            var file = Path.Combine(folder, "actions.jsonl");
            if (!File.Exists(file)) return actions;

            var info = new FileInfo(file);
            if (info.Length < state.ActionsOffset) state.ActionsOffset = 0; // the panel started a new file
            if (info.Length == state.ActionsOffset) return actions;

            var bytes = new byte[info.Length - state.ActionsOffset];
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                stream.Seek(state.ActionsOffset, SeekOrigin.Begin);
                var read = 0;
                while (read < bytes.Length)
                {
                    var got = stream.Read(bytes, read, bytes.Length - read);
                    if (got <= 0) break;
                    read += got;
                }
                if (read < bytes.Length) Array.Resize(ref bytes, read);
            }

            var text = Encoding.UTF8.GetString(bytes);
            var cut = text.LastIndexOf('\n');
            if (cut < 0) return actions; // half a line: wait for the next pass

            var complete = text.Substring(0, cut + 1);
            state.ActionsOffset += Encoding.UTF8.GetByteCount(complete);

            foreach (var line in complete.Split('\n'))
            {
                var trimmed = line.Trim();
                if (trimmed.Length == 0) continue;
                try
                {
                    var node = JsonNode.Parse(trimmed)?.AsObject();
                    if (node is null) continue;

                    var type = node["type"]?.GetValue<string>() ?? "";
                    var scene = node["scene"]?.GetValue<string>() ?? "";
                    var value = node["value"]?.GetValue<bool>() ?? false;
                    var images = new List<string>();
                    if (node["images"] is JsonArray array)
                    {
                        foreach (var item in array)
                        {
                            var name = item?.GetValue<string>();
                            if (!string.IsNullOrWhiteSpace(name)) images.Add(name!);
                        }
                    }

                    if (type.Length > 0 && scene.Length > 0) actions.Add(new PanelAction(type, scene, images, value));
                }
                catch (Exception)
                {
                    // a line the panel wrote in a shape this version does not know: skip it
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Panel: the panel's outbox could not be read ({ex.GetType().Name}: {ex.Message})");
        }
        return actions;
    }

    private static void ApplyActions(PanelState state, List<PanelAction> actions)
    {
        foreach (var action in actions)
        {
            if (string.Equals(action.Type, "favourite", StringComparison.OrdinalIgnoreCase))
            {
                var has = state.Favourites.Any(f => string.Equals(f, action.Scene, StringComparison.OrdinalIgnoreCase));
                if (action.Value && !has) state.Favourites.Add(action.Scene);
                if (!action.Value && has)
                {
                    state.Favourites = state.Favourites
                        .Where(f => !string.Equals(f, action.Scene, StringComparison.OrdinalIgnoreCase)).ToList();
                }
            }
            else if (string.Equals(action.Type, "used", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var image in action.Images)
                {
                    var exists = state.Used.Any(u =>
                        string.Equals(u.Scene, action.Scene, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(u.Image, image, StringComparison.OrdinalIgnoreCase));
                    if (!exists) state.Used.Add(new UsedEntry { Scene = action.Scene, Image = image });
                }
            }
        }
    }

    /// <summary>
    /// Write the library the panel reads: the current project's scenes, each with its words and
    /// the images the panel can insert, plus a copy of every thumbnail next to them. The panel
    /// reads this folder through the UXP plugin API, so nothing outside it has to be reachable.
    /// </summary>
    private static bool WriteLibrary() => WriteLibrary(DataFolder);

    /// <summary>
    /// The same library, written into any panel's data folder. The Resolve panel lives
    /// outside UXP, so it gets its own copy instead of reaching into Premiere's.
    /// </summary>
    internal static bool WriteLibrary(string dataFolder)
    {
        var state = LoadPanelState();
        var actions = ReadPanelActions(state);
        ApplyActions(state, actions);
        SavePanelState(state);

        var library = BuildLibrary(state, dataFolder);
        Directory.CreateDirectory(dataFolder);

        var target = Path.Combine(dataFolder, "library.json");
        var text = library.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
        if (File.Exists(target) && File.ReadAllText(target) == text) return false;

        File.WriteAllText(target, text);
        return true;
    }

    private static JsonObject BuildLibrary(PanelState state, string dataFolder)
    {
        var library = new JsonObject
        {
            ["schema"] = 1,
            ["updatedAt"] = DateTimeOffset.Now.ToString("O"),
            ["project"] = new JsonObject { ["id"] = "", ["name"] = "" },
            ["scenes"] = new JsonArray()
        };

        var currentId = "";
        var currentName = "";
        try
        {
            var settingsFile = Path.Combine(LocalData, "settings.json");
            if (File.Exists(settingsFile))
            {
                var settings = JsonNode.Parse(File.ReadAllText(settingsFile))?.AsObject();
                currentId = settings?["CurrentId"]?.GetValue<string>()
                    ?? settings?["currentId"]?.GetValue<string>() ?? "";
                var list = (settings?["Projects"] as JsonArray) ?? (settings?["projects"] as JsonArray);
                if (list is not null)
                {
                    foreach (var project in list)
                    {
                        if (project is not JsonObject entry) continue;
                        var id = entry["Id"]?.GetValue<string>() ?? entry["id"]?.GetValue<string>() ?? "";
                        if (!string.Equals(id, currentId, StringComparison.OrdinalIgnoreCase)) continue;
                        currentName = entry["Name"]?.GetValue<string>() ?? entry["name"]?.GetValue<string>() ?? "";
                        break;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Panel: Video Assets' settings could not be read ({ex.GetType().Name}: {ex.Message})");
        }

        if (currentId.Length == 0) return library;

        var indexFile = Path.Combine(LocalData, "projects", currentId + ".json");
        if (!File.Exists(indexFile))
        {
            Log.Warn($"Panel: the index for the open project is missing ({indexFile})");
            return library;
        }

        try
        {
            var index = JsonNode.Parse(File.ReadAllText(indexFile))?.AsObject();
            if (index is null) return library;

            var folder = index["Folder"]?.GetValue<string>() ?? index["folder"]?.GetValue<string>() ?? "";
            var name = index["Name"]?.GetValue<string>() ?? index["name"]?.GetValue<string>() ?? currentName;
            if (name.Length == 0) name = currentName;

            library["project"] = new JsonObject { ["id"] = currentId, ["name"] = name };

            var items = index["Items"] as JsonArray ?? index["items"] as JsonArray;
            var scenes = index["Scenes"] as JsonArray ?? index["scenes"] as JsonArray;
            if (items is null) return library;

            var keys = new List<string>();
            foreach (var item in items)
            {
                var key = item?["Scene"]?.GetValue<string>() ?? item?["scene"]?.GetValue<string>() ?? "";
                if (key.Length == 0) key = "مشاهد متفرقة";
                if (!keys.Contains(key, StringComparer.OrdinalIgnoreCase)) keys.Add(key);
            }
            keys.Sort(StringComparer.OrdinalIgnoreCase);

            var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sceneArray = new JsonArray();

            foreach (var key in keys)
            {
                var script = "";
                var note = "";
                if (scenes is not null)
                {
                    foreach (var scene in scenes)
                    {
                        var sceneKey = scene?["Key"]?.GetValue<string>() ?? scene?["key"]?.GetValue<string>() ?? "";
                        if (!string.Equals(sceneKey, key, StringComparison.OrdinalIgnoreCase)) continue;
                        script = scene?["Script"]?.GetValue<string>() ?? scene?["script"]?.GetValue<string>() ?? "";
                        note = scene?["Note"]?.GetValue<string>() ?? scene?["note"]?.GetValue<string>() ?? "";
                        break;
                    }
                }

                var images = new JsonArray();
                var anyFavourite = false;
                var anyUsed = false;

                foreach (var item in items)
                {
                    if (item is not JsonObject entry) continue;
                    var sceneKey = entry["Scene"]?.GetValue<string>() ?? entry["scene"]?.GetValue<string>() ?? "";
                    if (sceneKey.Length == 0) sceneKey = "مشاهد متفرقة";
                    if (!string.Equals(sceneKey, key, StringComparison.OrdinalIgnoreCase)) continue;

                    if (entry["Favourite"]?.GetValue<bool>() ?? entry["favourite"]?.GetValue<bool>() ?? false) anyFavourite = true;
                    if (entry["Used"]?.GetValue<bool>() ?? entry["used"]?.GetValue<bool>() ?? false) anyUsed = true;

                    var relative = entry["Relative"]?.GetValue<string>() ?? entry["relative"]?.GetValue<string>() ?? "";
                    var fileName = entry["Name"]?.GetValue<string>() ?? entry["name"]?.GetValue<string>() ?? Path.GetFileName(relative);
                    if (relative.Length == 0) continue;

                    var bytes = entry["Bytes"]?.GetValue<long>() ?? entry["bytes"]?.GetValue<long>() ?? 0;
                    var full = Path.Combine(folder, relative.Replace('/', '\\'));
                    var thumb = CopyThumb(full, relative, bytes, wanted, dataFolder);

                    images.Add(new JsonObject
                    {
                        ["name"] = fileName,
                        ["path"] = full,
                        ["thumb"] = thumb,
                        ["video"] = entry["IsVideo"]?.GetValue<bool>() ?? entry["isVideo"]?.GetValue<bool>() ?? false,
                        ["used"] = entry["Used"]?.GetValue<bool>() ?? entry["used"]?.GetValue<bool>() ?? false
                    });
                }

                var favourite = anyFavourite || state.Favourites.Any(f => string.Equals(f, key, StringComparison.OrdinalIgnoreCase));
                var used = anyUsed || state.Used.Any(u => string.Equals(u.Scene, key, StringComparison.OrdinalIgnoreCase));

                sceneArray.Add(new JsonObject
                {
                    ["key"] = key,
                    ["number"] = keys.IndexOf(key) + 1,
                    ["heading"] = key,
                    ["script"] = script,
                    ["note"] = note,
                    ["favourite"] = favourite,
                    ["used"] = used,
                    ["images"] = images
                });
            }

            library["scenes"] = sceneArray;
            PruneThumbs(wanted, dataFolder);
        }
        catch (Exception ex)
        {
            Log.Warn($"Panel: the project index could not be turned into a library ({ex.GetType().Name}: {ex.Message})");
        }

        return library;
    }

    /// <summary>
    /// Copy the thumbnail Video Assets already rendered for this file, using the same cache key
    /// its ThumbService uses, so the panel shows the picture the app shows.
    /// </summary>
    private static string CopyThumb(string fullPath, string relative, long bytes, HashSet<string> wanted, string dataFolder)
    {
        try
        {
            var stamp = "0";
            try { stamp = new FileInfo(fullPath).LastWriteTimeUtc.Ticks.ToString(); }
            catch (Exception) { /* a file that cannot be read still gets a key from its name */ }

            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(relative + "|" + bytes + "|" + stamp));
            var name = Convert.ToHexString(hash, 0, 10).ToLowerInvariant() + ".jpg";

            var source = Path.Combine(LocalData, "thumbs", name);
            if (!File.Exists(source)) return "";

            var folder = Path.Combine(dataFolder, "thumbs");
            Directory.CreateDirectory(folder);
            var target = Path.Combine(folder, name);
            if (!File.Exists(target) || new FileInfo(target).Length != new FileInfo(source).Length)
            {
                File.Copy(source, target, true);
            }

            wanted.Add(name);
            return "thumbs/" + name;
        }
        catch (Exception ex)
        {
            Log.Warn($"Panel: a thumbnail could not be copied for {relative} ({ex.GetType().Name}: {ex.Message})");
            return "";
        }
    }

    /// <summary>Drop thumbnails nothing points at any more, so the panel folder does not grow.</summary>
    private static void PruneThumbs(HashSet<string> wanted, string dataFolder)
    {
        try
        {
            var folder = Path.Combine(dataFolder, "thumbs");
            if (!Directory.Exists(folder)) return;
            foreach (var file in Directory.GetFiles(folder, "*.jpg"))
            {
                if (wanted.Contains(Path.GetFileName(file))) continue;
                try { File.Delete(file); } catch (Exception) { }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Panel: old thumbnails could not be removed ({ex.GetType().Name}: {ex.Message})");
        }
    }
}
