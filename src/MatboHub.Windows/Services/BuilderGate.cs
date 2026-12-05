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
///
/// He can never be locked out of his own tool. Two things keep him in:
///   1. The marker stores the three parts of the identity separately and the Builder stays
///      available while any two of them still match, so a renamed PC or a replaced drive
///      changes nothing. The marker is then rewritten with the new values.
///   2. If the machine ever reads as a different one (a clean Windows install changes all
///      three), he creates an empty file named builder.unlock in %LOCALAPPDATA%\MatboHub.
///      On the next start the Builder is back. The file stays, so it keeps working.
///      No new build and no network call.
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

    /// <summary>
    /// The way back in. Its content does not matter, only that it exists. It is never deleted
    /// by the app and never written to a log or a report, so it keeps working after every update.
    /// </summary>
    public static string UnlockFile => Path.Combine(Log.DataDirectory, "builder.unlock");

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
        // The way back comes first and stands alone: it needs no machine identity, writes
        // nothing the answer depends on, and says nothing in the log. File.Exists never throws.
        if (UnlockFileExists())
        {
            TryEnroll();
            return true;
        }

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
                var lines = File.ReadAllText(GrantFile).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                var current = Parts();

                // The marker the earlier versions wrote: one line, the whole fingerprint.
                if (lines.Length == 1)
                {
                    var same = string.Equals(lines[0], fingerprint, StringComparison.OrdinalIgnoreCase);
                    if (same) TryEnroll();
                    else Log.Info("Builder: this is not the enrolled machine, so the Builder stays hidden");
                    return same;
                }

                if (lines.Length == 4 && lines[0] == "v2")
                {
                    var matches = 0;
                    for (var i = 0; i < 3; i++)
                    {
                        if (current[i].Length > 0 && string.Equals(lines[i + 1], current[i], StringComparison.OrdinalIgnoreCase)) matches++;
                    }

                    if (matches >= 2)
                    {
                        if (matches < 3) TryEnroll();
                        return true;
                    }

                    Log.Info("Builder: this is not the enrolled machine, so the Builder stays hidden");
                    return false;
                }

                Log.Info("Builder: the marker could not be read, so the Builder stays hidden");
                return false;
            }

            if (!HasHistoryFromAnEarlierVersion())
            {
                Log.Info("Builder: first run on this machine, so the Builder stays hidden");
                return false;
            }

            TryEnroll();
            Log.Info("Builder: enrolled this machine once, the Builder is available from here on");
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"Builder: the gate could not be read ({ex.Message}), so the Builder stays hidden");
            return false;
        }
    }

    private static bool UnlockFileExists()
    {
        try { return File.Exists(UnlockFile); }
        catch { return false; }
    }

    /// <summary>
    /// Records this machine so the marker matches again. Best effort and silent: the unlock file
    /// already decided the answer, so a failure here changes nothing and is not worth a log line.
    /// </summary>
    private static void TryEnroll()
    {
        try
        {
            var p = Parts();
            if (p[0].Length == 0 && p[1].Length == 0 && p[2].Length == 0) return;
            Enroll();
        }
        catch
        {
        }
    }

    /// <summary>Writes this machine's three identity hashes as the new marker.</summary>
    private static void Enroll()
    {
        var p = Parts();
        Directory.CreateDirectory(Log.DataDirectory);
        // A dash stands in for a part that could not be read, so the marker always has four lines.
        File.WriteAllText(GrantFile, "v2\n" + Dash(p[0]) + "\n" + Dash(p[1]) + "\n" + Dash(p[2]) + "\n");
    }

    private static string Dash(string part) => part.Length == 0 ? "-" : part;

    /// <summary>The machine guid, the system volume serial and the PC name, each hashed alone. Empty when unreadable.</summary>
    private static string[] Parts() => new[]
    {
        HashPart("guid", MachineGuid()),
        HashPart("volume", VolumeSerial()),
        HashPart("name", Environment.MachineName ?? "")
    };

    private static string HashPart(string label, string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("buildergate:" + label + ":" + value))).ToLowerInvariant();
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
