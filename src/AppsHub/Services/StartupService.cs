using System;
using System.Runtime.InteropServices;
using System.Text;

namespace AppsHub.Services;

/// <summary>
/// "Open with Windows": one value under the current user's Run key, written per user with no
/// service and no scheduled task, so it keeps working when the helper does not. The switch on
/// the Settings page reads that value back instead of a stored copy, so it can never show a
/// state the machine is not in.
/// </summary>
public static class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "AppsHub";
    private const string Switch = "--tray";

    private static readonly IntPtr HkeyCurrentUser = new(unchecked((int)0x80000001));
    private const uint KeyAllAccess = 0xF003F;
    private const uint RegSz = 1;

    /// <summary>The Hub build that is current, so the entry never names a folder that was pruned.</summary>
    public static string CurrentExePath()
    {
        try
        {
            var version = InstallService.CurrentVersion("appshub");
            if (!string.IsNullOrEmpty(version))
            {
                var candidate = InstallService.ExePathFor("appshub", version);
                if (System.IO.File.Exists(candidate)) return candidate;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Startup: the Hub's own path could not be resolved ({ex.Message})");
        }

        return Environment.ProcessPath ?? "";
    }

    public static string Read()
    {
        IntPtr key;
        if (RegOpenKeyExW(HkeyCurrentUser, RunKey, 0, KeyAllAccess, out key) != 0) return "";

        try
        {
            var size = 0;
            if (RegQueryValueExW(key, ValueName, IntPtr.Zero, out var type, null, ref size) != 0) return "";
            if (size <= 0 || type != RegSz) return "";

            var buffer = new byte[size];
            if (RegQueryValueExW(key, ValueName, IntPtr.Zero, out type, buffer, ref size) != 0) return "";

            return Encoding.Unicode.GetString(buffer, 0, Math.Max(0, size)).TrimEnd('\0');
        }
        finally
        {
            RegCloseKey(key);
        }
    }

    public static bool IsEnabled() => !string.IsNullOrEmpty(Read());

    public static bool Apply(bool enabled, out string message)
    {
        var created = RegCreateKeyExW(HkeyCurrentUser, RunKey, 0, null, 0, KeyAllAccess, IntPtr.Zero, out var key, out _);
        if (created != 0)
        {
            message = $"The startup entry could not be opened ({created})";
            Log.Warn($"Startup: {message}");
            return false;
        }

        try
        {
            if (enabled)
            {
                var exe = CurrentExePath();
                if (string.IsNullOrEmpty(exe) || !System.IO.File.Exists(exe))
                {
                    message = "The Hub executable was not found";
                    Log.Warn($"Startup: {message}");
                    return false;
                }

                var bytes = Encoding.Unicode.GetBytes($"\"{exe}\" {Switch}" + "\0");
                var result = RegSetValueExW(key, ValueName, 0, RegSz, bytes, bytes.Length);
                message = result == 0 ? "On" : $"Windows refused the entry ({result})";
                Log.Info($"Startup: opening with Windows is {(result == 0 ? "on" : message)}");
                return result == 0;
            }

            var deleted = RegDeleteValueW(key, ValueName);

            // 2 is "the value is not there", which is exactly the state being asked for.
            message = deleted == 0 || deleted == 2 ? "Off" : $"Windows refused the change ({deleted})";
            Log.Info($"Startup: opening with Windows is {message}");
            return deleted == 0 || deleted == 2;
        }
        finally
        {
            RegCloseKey(key);
        }
    }

    /// <summary>
    /// Called on every start: an entry that survived an update must name the build that runs now,
    /// or it would start a folder that no longer exists.
    /// </summary>
    public static void Repair()
    {
        try
        {
            if (!IsEnabled()) return;

            var exe = CurrentExePath();
            if (string.IsNullOrEmpty(exe) || !System.IO.File.Exists(exe)) return;

            var wanted = $"\"{exe}\" {Switch}";
            if (string.Equals(Read(), wanted, StringComparison.OrdinalIgnoreCase)) return;

            Log.Info("Startup: the entry points at an older build, rewriting it");
            Apply(true, out _);
        }
        catch (Exception ex)
        {
            Log.Warn($"Startup: the entry could not be repaired ({ex.Message})");
        }
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegCreateKeyExW(IntPtr key, string subKey, int reserved, string? className,
        uint options, uint access, IntPtr security, out IntPtr result, out uint disposition);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegOpenKeyExW(IntPtr key, string subKey, int options, uint access, out IntPtr result);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegSetValueExW(IntPtr key, string valueName, int reserved, uint type, byte[] data, int size);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegQueryValueExW(IntPtr key, string valueName, IntPtr reserved, out uint type, byte[]? data, ref int size);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegDeleteValueW(IntPtr key, string valueName);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern int RegCloseKey(IntPtr key);
}
