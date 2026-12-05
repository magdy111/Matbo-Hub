using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace MatboHub.Services;

/// <summary>
/// Puts every installed app into Settings > Apps > Installed apps, with its name, icon,
/// publisher, version, size and a working Uninstall button.
///
/// Windows builds that list from registry keys under
/// HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall, so this needs no MSIX package and
/// no signing certificate. It is written per user and from the unelevated Hub on purpose: the
/// elevated helper can run under an administrator's account, and its HKCU would then be the
/// wrong hive, so the entry would never show up for the person who installed the app.
///
/// Registry access is through advapi32 directly rather than a package, so nothing new has to be
/// restored to build this.
/// </summary>
public static class InstalledAppsService
{
    private const string UninstallRoot = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string KeyPrefix = "MatboHub.";
    private const string PublisherName = "Matbo's Hub";

    private static readonly IntPtr HkeyCurrentUser = new(unchecked((int)0x80000001));
    private const uint KeyAllAccess = 0xF003F;
    private const uint RegSz = 1;
    private const uint RegDword = 4;

    /// <summary>Ids this Hub has written a key for, so a key can be taken away when its app is gone.</summary>
    private static string KnownKeysFile => Path.Combine(Log.DataDirectory, "uninstall-keys.json");

    public static string KeyName(string id) => KeyPrefix + id;

    /// <summary>What the app is called: the registry name, then a name the Builder gave it, then the id.</summary>
    public static string DisplayName(string id)
    {
        foreach (var entry in Models.AppRegistry.All)
        {
            if (string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase)) return entry.Name;
        }

        foreach (var local in LocalCatalog.All())
        {
            if (string.Equals(local.Id, id, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(local.Name))
            {
                return local.Name;
            }
        }

        return id;
    }

    /// <summary>Where the app keeps its own data, if it declares one. Empty means it keeps none.</summary>
    public static string DataFolder(string id)
    {
        var name = "";
        foreach (var entry in Models.AppRegistry.All)
        {
            if (string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase)) name = entry.DataFolder;
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            foreach (var local in LocalCatalog.All())
            {
                if (string.Equals(local.Id, id, StringComparison.OrdinalIgnoreCase)) name = local.DataFolder;
            }
        }

        if (string.IsNullOrWhiteSpace(name)) return "";

        try
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), name);
        }
        catch (Exception)
        {
            return "";
        }
    }

    public static void Write(string id, string displayName, string version, string exePath, string installFolder)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
        {
            Log.Warn($"Installed apps: nothing written for {id}, the exe is not there: {exePath}");
            return;
        }

        var path = UninstallRoot + "\\" + KeyName(id);
        var created = RegCreateKeyExW(HkeyCurrentUser, path, 0, null, 0, KeyAllAccess, IntPtr.Zero, out var key, out _);
        if (created != 0)
        {
            Log.Warn($"Installed apps: the key for {id} could not be opened ({created})");
            return;
        }

        try
        {
            SetString(key, "DisplayName", string.IsNullOrWhiteSpace(displayName) ? id : displayName);
            SetString(key, "DisplayVersion", version ?? "");
            SetString(key, "Publisher", PublisherName);
            SetString(key, "DisplayIcon", exePath);
            SetString(key, "InstallLocation", string.IsNullOrEmpty(installFolder)
                ? Path.GetDirectoryName(exePath) ?? ""
                : installFolder);
            SetString(key, "InstallDate", DateTime.Now.ToString("yyyyMMdd"));
            SetString(key, "UninstallString", UninstallCommand(id));
            SetDword(key, "EstimatedSize", FolderSizeKb(installFolder));
            SetDword(key, "NoModify", 1);
            SetDword(key, "NoRepair", 1);

            Remember(id);
            Log.Info($"Installed apps: {DisplayName(id)} {version} is listed, uninstall runs {UninstallCommand(id)}");
        }
        catch (Exception ex)
        {
            Log.Warn($"Installed apps: the key for {id} could not be written ({ex.Message})");
        }
        finally
        {
            RegCloseKey(key);
        }
    }

    public static void Remove(string id)
    {
        try
        {
            var path = UninstallRoot + "\\" + KeyName(id);
            RegDeleteTreeW(HkeyCurrentUser, path);
            Forget(id);
            Log.Info($"Installed apps: the key for {id} is gone");
        }
        catch (Exception ex)
        {
            Log.Warn($"Installed apps: the key for {id} could not be removed ({ex.Message})");
        }
    }

    /// <summary>
    /// Every installed app, rewritten from what is actually on disk. Runs on start and after
    /// every install, so an entry always points at the exe that exists now, and a key whose app
    /// was deleted by hand does not sit in the list forever.
    /// </summary>
    public static void Sync()
    {
        try
        {
            var installed = InstalledStore.Load();
            var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Entries written under the old product name are removed here and written again
            // below under the new one, so the list in Settings never shows an app twice.
            foreach (var oldId in installed.Keys)
            {
                RegDeleteTreeW(HkeyCurrentUser, UninstallRoot + "\\" + Legacy.OldKeyPrefix + oldId);
            }

            foreach (var oldId in Known())
            {
                RegDeleteTreeW(HkeyCurrentUser, UninstallRoot + "\\" + Legacy.OldKeyPrefix + oldId);
            }

            foreach (var pair in installed)
            {
                // The Hub itself is not listed here on purpose. Its uninstall button would have
                // to delete the exe that is running and every other app's uninstall command with
                // it, which is a different job from removing an app. It is removed the way it
                // was installed until that gets its own flow.
                if (string.Equals(pair.Key, "matbo-hub", StringComparison.OrdinalIgnoreCase))
                {
                    // On purpose, not a failure: removing the Hub means deleting the exe that is
                    // running and every app's uninstall command with it. It is removed the way it
                    // was installed. The line says so, so the log does not read like a fault.
                    Remove(pair.Key);
                    Log.Info("Installed apps: the Hub itself is not listed here on purpose");
                    continue;
                }

                var state = pair.Value;
                if (state is null || string.IsNullOrEmpty(state.Path) || !File.Exists(state.Path))
                {
                    Remove(pair.Key);
                    continue;
                }

                var folder = Path.GetDirectoryName(state.Path) ?? "";
                Write(pair.Key, DisplayName(pair.Key), state.Version, state.Path, folder);
                present.Add(pair.Key);
            }

            foreach (var id in Known())
            {
                if (!present.Contains(id)) Remove(id);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Installed apps: the list could not be synced ({ex.Message})");
        }
    }

    private static string UninstallCommand(string id)
    {
        // The running copy is not always the right target: the entry is rewritten by whichever
        // copy starts next, and the version folder named here can be pruned right afterwards.
        // The pointer names the Hub build that is current, so the command keeps working.
        var hub = Environment.ProcessPath ?? "";

        try
        {
            var version = InstallService.CurrentVersion("matbo-hub");
            if (!string.IsNullOrEmpty(version))
            {
                var candidate = InstallService.ExePathFor("matbo-hub", version);
                if (File.Exists(candidate)) hub = candidate;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Installed apps: the Hub's own path could not be resolved ({ex.Message})");
        }

        if (string.IsNullOrEmpty(hub)) hub = "MatboHub.exe";
        return $"\"{hub}\" --remove {id} --state \"{Log.DataDirectory}\"";
    }

    private static long FolderSizeKb(string folder)
    {
        try
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return 0;

            long total = 0;
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                try
                {
                    total += new FileInfo(file).Length;
                }
                catch (Exception)
                {
                    // a file that vanished mid-count is not worth failing over
                }
            }

            var kb = total / 1024;
            return kb <= 0 ? 0 : Math.Min(kb, int.MaxValue);
        }
        catch (Exception ex)
        {
            Log.Warn($"Installed apps: the size of {folder} could not be measured ({ex.Message})");
            return 0;
        }
    }

    private static List<string> Known()
    {
        try
        {
            if (!File.Exists(KnownKeysFile)) return new List<string>();
            return JsonSerializer.Deserialize<List<string>>(File.ReadAllText(KnownKeysFile)) ?? new List<string>();
        }
        catch (Exception)
        {
            return new List<string>();
        }
    }

    private static void Remember(string id)
    {
        var known = Known();
        if (known.Exists(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase))) return;
        known.Add(id);
        SaveKnown(known);
    }

    private static void Forget(string id)
    {
        var known = Known();
        if (known.RemoveAll(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase)) == 0) return;
        SaveKnown(known);
    }

    private static void SaveKnown(List<string> known)
    {
        try
        {
            Directory.CreateDirectory(Log.DataDirectory);
            File.WriteAllText(KnownKeysFile, JsonSerializer.Serialize(known));
        }
        catch (Exception ex)
        {
            Log.Warn($"Installed apps: the key list could not be saved ({ex.Message})");
        }
    }

    private static void SetString(IntPtr key, string name, string value)
    {
        var bytes = Encoding.Unicode.GetBytes((value ?? "") + "\0");
        var result = RegSetValueExW(key, name, 0, RegSz, bytes, bytes.Length);
        if (result != 0) Log.Warn($"Installed apps: '{name}' could not be written ({result})");
    }

    private static void SetDword(IntPtr key, string name, long value)
    {
        var bytes = BitConverter.GetBytes((int)Math.Clamp(value, 0, int.MaxValue));
        var result = RegSetValueExW(key, name, 0, RegDword, bytes, bytes.Length);
        if (result != 0) Log.Warn($"Installed apps: '{name}' could not be written ({result})");
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegCreateKeyExW(IntPtr key, string subKey, int reserved, string? className,
        uint options, uint access, IntPtr security, out IntPtr result, out uint disposition);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegSetValueExW(IntPtr key, string valueName, int reserved, uint type,
        byte[] data, int size);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegDeleteTreeW(IntPtr key, string subKey);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern int RegCloseKey(IntPtr key);
}
