using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace MatboHub.Services;

/// <summary>
/// The Builder is the owner's own tool, so it is available on his machine and absent
/// everywhere else. On the first run after this version, a machine that already carried
/// Hub history is enrolled once, by writing this machine's fingerprint into
/// %LOCALAPPDATA%\MatboHub\builder.grant. Every later version reads the same file, so the
/// unlock survives updates, and it is bound to the machine rather than to the install.
///
/// This is a courtesy lock, not a security boundary. It stops the ordinary case: he
/// forwards the Hub and the Builder is not there. Anyone who patches the exe or edits the
/// marker gets past it, and that is fine. Nothing here is hardened on purpose.
/// </summary>
public static class BuilderGate
{
    /// <summary>
    /// The version that introduced this gate. Only evidence from BEFORE it counts, so a
    /// machine whose first Hub is this version or a later one never enrolls, however many
    /// updates it takes later.
    /// </summary>
    private static readonly Version Baseline = new(0, 1, 18, 1);

    private static bool? _unlocked;

    public static string GrantFile => Path.Combine(Log.DataDirectory, "builder.grant");

    /// <summary>Hashed machine identity, safe to put in a report. Empty when it cannot be read.</summary>
    public static string MachineFingerprint()
    {
        try
        {
            var machine = MachineGuid();
            var volume = VolumeSerial();
            if (machine.Length == 0 && volume.Length == 0) return "";

            var raw = machine + "|" + volume + "|" + Environment.MachineName;
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
        }
        catch
        {
            return "";
        }
    }

    public static bool IsUnlocked()
    {
        if (_unlocked.HasValue) return _unlocked.Value;
        _unlocked = Decide();
        return _unlocked.Value;
    }

    private static bool Decide()
    {
        try
        {
            var fingerprint = MachineFingerprint();
            if (fingerprint.Length == 0)
            {
                Log.Info("Builder: no machine identity could be read, so the Builder stays hidden");
                return false;
            }

            if (File.Exists(GrantFile))
            {
                var saved = File.ReadAllText(GrantFile).Trim();
                var same = string.Equals(saved, fingerprint, StringComparison.OrdinalIgnoreCase);
                if (!same) Log.Info("Builder: this is not the enrolled machine, so the Builder stays hidden");
                return same;
            }

            if (!HasHistoryFromAnEarlierVersion())
            {
                Log.Info("Builder: first run on this machine, so the Builder stays hidden");
                return false;
            }

            Directory.CreateDirectory(Log.DataDirectory);
            File.WriteAllText(GrantFile, fingerprint);
            Log.Info("Builder: enrolled this machine once, the Builder is available from here on");
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"Builder: the gate could not be read ({ex.Message}), so the Builder stays hidden");
            return false;
        }
    }

    /// <summary>
    /// Any one of these means the Hub ran on this machine before this version existed.
    /// A fresh install has none of them.
    /// </summary>
    private static bool HasHistoryFromAnEarlierVersion()
    {
        try
        {
            // The Hub records itself in installed.json on every launch, so its own entry
            // proves nothing. Only another app installed by an earlier Hub counts.
            foreach (var id in InstalledStore.Load().Keys)
            {
                if (!string.Equals(id, "matbo-hub", StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        catch
        {
        }

        try
        {
            if (File.Exists(Log.LogFile))
            {
                string? first;
                using (var reader = new StreamReader(Log.LogFile))
                {
                    first = reader.ReadLine();
                }

                if (!string.IsNullOrEmpty(first))
                {
                    // A line reads like "2026-12-04 22:00:00 INFO MatboHub 0.1.17 starting".
                    var marker = first.IndexOf("MatboHub ", StringComparison.Ordinal);
                    if (marker >= 0)
                    {
                        var rest = first.Substring(marker + "MatboHub ".Length).Trim();
                        var space = rest.IndexOf(' ');
                        var version = space > 0 ? rest.Substring(0, space) : rest;
                        if (Version.TryParse(version, out var older) && older < Baseline) return true;
                    }
                }
            }
        }
        catch
        {
        }

        try
        {
            var apps = Path.Combine(InstallService.InstallRoot, "apps", "matbo-hub");
            if (Directory.Exists(apps))
            {
                foreach (var folder in Directory.GetDirectories(apps))
                {
                    if (Version.TryParse(Path.GetFileName(folder), out var older) && older < Baseline) return true;
                }
            }
        }
        catch
        {
        }

        return false;
    }

    private static string MachineGuid()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            return key?.GetValue("MachineGuid") as string ?? "";
        }
        catch
        {
            return "";
        }
    }

    private static string VolumeSerial()
    {
        try
        {
            var system = Environment.SystemDirectory;
            var root = Path.GetPathRoot(system) ?? "C:\\";
            var drive = root.TrimEnd('\\');
            if (drive.Length == 0) return "";

            var name = new StringBuilder(261);
            var fileSystem = new StringBuilder(261);
            if (!GetVolumeInformation(drive + "\\", name, name.Capacity, out var serial, out _, out _, fileSystem, fileSystem.Capacity))
            {
                return "";
            }

            return serial.ToString("X8");
        }
        catch
        {
            return "";
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetVolumeInformation(
        string rootPathName,
        StringBuilder volumeNameBuffer,
        int volumeNameSize,
        out uint volumeSerialNumber,
        out uint maximumComponentLength,
        out uint fileSystemFlags,
        StringBuilder fileSystemNameBuffer,
        int fileSystemNameSize);
}
