using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Xml.Linq;

namespace AppsHub.Services;

/// <summary>What the Hub shows about its helper: whether the task exists, what it runs, whether it answers.</summary>
public sealed class HelperState
{
    public bool Registered { get; init; }
    public string TaskExe { get; init; } = "";
    public bool Running { get; init; }
    public bool KeyPresent { get; init; }
}

/// <summary>
/// The scheduled task that gives the helper its administrator rights once, at logon, so an
/// update never shows a permission prompt. Creating the task needs elevation; running it
/// does not.
/// </summary>
public static class HelperTask
{
    public const string TaskName = "AppsHub\\Helper";

    public static bool IsElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static bool Register(string exePath, out string message)
    {
        if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
        {
            message = "The Hub executable was not found";
            return false;
        }

        // Highest privileges, at logon, for this user: the helper then does the writing
        // under Program Files without a prompt. /F replaces any earlier registration.
        var arguments =
            $"/Create /TN \"{TaskName}\" /TR \"\\\"{exePath}\\\" --helper-serve\" " +
            "/SC ONLOGON /RL HIGHEST /F";

        var (code, output) = Run(arguments, unicode: false);
        message = code == 0 ? "Registered" : $"Windows would not create the task ({OneLine(output)})";
        Log.Info($"Helper task: create exited {code}: {OneLine(output)}");
        return code == 0;
    }

    public static bool Delete(out string message)
    {
        var (code, output) = Run($"/Delete /TN \"{TaskName}\" /F", unicode: false);
        message = code == 0 ? "Removed" : $"Windows would not remove the task ({OneLine(output)})";
        return code == 0;
    }

    public static bool Start(out string message)
    {
        var (code, output) = Run($"/Run /TN \"{TaskName}\"", unicode: false);
        message = code == 0 ? "Started" : $"The task did not start ({OneLine(output)})";
        return code == 0;
    }

    /// <summary>
    /// The task's own XML, not the text report: the report is translated on a non-English
    /// Windows and cannot be parsed reliably.
    /// </summary>
    public static bool IsRegistered(out string exePath)
    {
        exePath = "";
        var (code, output) = Run($"/Query /TN \"{TaskName}\" /XML", unicode: true);
        if (code != 0 || string.IsNullOrWhiteSpace(output)) return false;

        try
        {
            var document = XDocument.Parse(output);
            var command = document.Descendants()
                .FirstOrDefault(e => e.Name.LocalName.Equals("Command", StringComparison.OrdinalIgnoreCase));
            exePath = (command?.Value ?? "").Trim().Trim('"');
        }
        catch (Exception ex)
        {
            Log.Warn($"Helper task: the task exists but its XML could not be read ({ex.Message})");
        }

        return true;
    }

    public static HelperState Query()
    {
        var registered = IsRegistered(out var exe);
        var running = registered && HelperClient.Ping();
        return new HelperState
        {
            Registered = registered,
            TaskExe = exe,
            Running = running,
            KeyPresent = File.Exists(HelperProtocol.KeyFile)
        };
    }

    /// <summary>
    /// Called from the setup exe it is already elevated and simply does the work. Called
    /// from the running Hub it relaunches itself once through "runas", which is the single
    /// permission prompt this whole design exists to stop repeating on every update.
    /// </summary>
    public static bool RequestRegistration(out string message)
    {
        var exe = Environment.ProcessPath ?? "";
        if (IsElevated()) return Register(exe, out message);

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = "--helper-register --quiet",
                UseShellExecute = true,
                Verb = "runas"
            };

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                message = "Windows did not start the permission prompt";
                return false;
            }

            if (!process.WaitForExit(120 * 1000))
            {
                message = "The permission prompt was not answered";
                return false;
            }

            message = process.ExitCode == 0
                ? "Registered"
                : $"Windows would not create the task (code {process.ExitCode})";
            return process.ExitCode == 0;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            message = "Cancelled at the permission prompt";
            return false;
        }
        catch (Exception ex)
        {
            message = $"Could not ask Windows: {ex.Message}";
            return false;
        }
    }

    private static (int Code, string Output) Run(string arguments, bool unicode)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "schtasks.exe"),
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            if (unicode) startInfo.StandardOutputEncoding = Encoding.Unicode;

            using var process = Process.Start(startInfo);
            if (process is null) return (-1, "schtasks.exe did not start");

            var output = process.StandardOutput.ReadToEnd();
            var error = process.StandardError.ReadToEnd();
            process.WaitForExit(60 * 1000);

            var text = string.IsNullOrWhiteSpace(output) ? error : output;
            return (process.HasExited ? process.ExitCode : -1, text);
        }
        catch (Exception ex)
        {
            Log.Warn($"Helper task: schtasks failed ({ex.Message})");
            return (-1, ex.Message);
        }
    }

    private static string OneLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "no output";
        var flat = string.Join(' ', text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)).Trim();
        return flat.Length <= 200 ? flat : flat[..200] + "...";
    }
}
