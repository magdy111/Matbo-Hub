using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace MatboHub.Services;

/// <summary>
/// Decides whether the Builder and the machine-specific options are switched on. The decision is
/// read from %LOCALAPPDATA%\MatboHub\builder.grant, which stores three parts of the machine
/// identity separately; the gate stays on while any two of them still match, and the marker is
/// rewritten with the current values. A file named builder.unlock in the same folder also
/// switches it on and is never removed. A machine with earlier Hub history is recorded once on
/// the first run after this version.
///
/// This is a simple switch, not a security boundary, and nothing here is hardened on purpose.
/// </summary>
public static class BuilderGate
{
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
            string[]? grant = null;
            if (File.Exists(GrantFile))
            {
                grant = File.ReadAllText(GrantFile).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            }

            var verdict = GateRules.Decide(false, MachineFingerprint(), grant, Parts(), HasHistoryFromAnEarlierVersion);

            if (verdict.Reason.Length > 0) Log.Info("Builder: " + verdict.Reason);

            if (verdict.Action == GateAction.Enroll) TryEnroll();
            else if (verdict.Action == GateAction.Revoke) TryRevoke();

            return verdict.Open;
        }
        catch (Exception ex)
        {
            Log.Warn($"Builder: the gate could not be read ({ex.Message}), so the Builder stays hidden");
            return false;
        }
    }

    /// <summary>Withdraws an enrollment that the history does not support. The unlock file is untouched.</summary>
    private static void TryRevoke()
    {
        try { if (File.Exists(GrantFile)) File.Delete(GrantFile); }
        catch (Exception ex) { Log.Warn($"Builder: the marker could not be removed ({ex.Message})"); }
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
        SafeFile.WriteAll(GrantFile, "v3\n" + Dash(p[0]) + "\n" + Dash(p[1]) + "\n" + Dash(p[2]) + "\n");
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

    /// <summary>Reads what is on this machine and asks the rules whether the Hub ran here before the gate existed.</summary>
    private static bool HasHistoryFromAnEarlierVersion()
    {
        var others = new System.Collections.Generic.List<DateTimeOffset?>();
        try
        {
            // The Hub records itself in installed.json on every launch, so its own entry
            // proves nothing. Only another app counts, and only when it was installed before the gate.
            foreach (var pair in InstalledStore.Load())
            {
                if (!string.Equals(pair.Key, "matbo-hub", StringComparison.OrdinalIgnoreCase)) others.Add(pair.Value.InstalledAt);
            }
        }
        catch
        {
        }

        string? first = null;
        try
        {
            if (File.Exists(Log.LogFile))
            {
                using var reader = new StreamReader(Log.LogFile);
                first = reader.ReadLine();
            }
        }
        catch
        {
        }

        var folders = new System.Collections.Generic.List<string>();
        try
        {
            var apps = Path.Combine(InstallService.InstallRoot, "apps", "matbo-hub");
            if (Directory.Exists(apps))
            {
                foreach (var folder in Directory.GetDirectories(apps)) folders.Add(Path.GetFileName(folder));
            }
        }
        catch
        {
        }

        return GateRules.HasEarlierHistory(others, first, folders);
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
