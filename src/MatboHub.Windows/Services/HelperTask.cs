using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Xml.Linq;

namespace MatboHub.Services;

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
    public const string TaskName = "MatboHub\\Helper";

    /// <summary>
    /// The account, run level and logon type the task was registered with, read from its own XML.
    /// This is the fact that decides whether an elevated helper can be reached at all, so it goes
    /// in the report rather than being guessed at from the outside.
    /// </summary>
    public static string Principal { get; private set; } = "not read yet";

    private static bool _principalLogged;

    private static bool SameAccount(string user)
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var name = identity.Name ?? "";
            if (string.Equals(user, name, StringComparison.OrdinalIgnoreCase)) return true;
            if (identity.User is not null && string.Equals(user, identity.User.Value, StringComparison.OrdinalIgnoreCase)) return true;
            var slash = name.LastIndexOf('\\');
            var bare = slash >= 0 ? name.Substring(slash + 1) : name;
            return string.Equals(user, bare, StringComparison.OrdinalIgnoreCase) ||
                   user.EndsWith("\\" + bare, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }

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

        // Highest privileges, at logon, for this user, in this user's own session: the helper
        // then does the writing under Program Files without a prompt. /IT is the part that
        // matters: without it the task runs with a non-interactive token, where a packaged
        // runtime app can die before it writes its first line, which is exactly what the log
        // from 0.1.24 shows - the task "Started" and nothing followed. /F replaces any earlier
        // registration.
        var arguments =
            $"/Create /TN \"{TaskName}\" /TR \"\\\"{exePath}\\\" --helper-serve\" " +
            "/SC ONLOGON /RL HIGHEST /IT /F";

        var (code, output) = Run(arguments, unicode: false);
        message = code == 0 ? "Registered" : $"Windows would not create the task ({OneLine(output)})";
        Log.Info($"Helper task: create exited {code}: {OneLine(output)}");
        return code == 0;
    }

    private static string Field(System.Xml.Linq.XElement? parent, string name)
    {
        if (parent is null) return "";
        var element = parent.Elements()
            .FirstOrDefault(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase));
        return (element?.Value ?? "").Trim();
    }

    /// <summary>
    /// Used only from an elevated process: the setup exe, the one-time registration, or an
    /// elevated install. It ends whatever the old task started, deletes the task and creates it
    /// again. Without the end, a helper left running by an older registration keeps the task from
    /// starting the new one, because a logon task ignores a second start while one is running.
    /// </summary>
    public static bool Replace(string exePath, out string message)
    {
        // The task the old name registered would start the old exe at every logon, which the
        // upgrade has removed. Ending and deleting it here is best effort: it may not exist.
        Run($"/End /TN \"{Legacy.OldTaskName}\"", unicode: false);
        Run($"/Delete /TN \"{Legacy.OldTaskName}\" /F", unicode: false);

        var (endCode, endOutput) = Run($"/End /TN \"{TaskName}\"", unicode: false);
        Log.Info($"Helper task: end exited {endCode}: {OneLine(endOutput)}");

        var (deleteCode, deleteOutput) = Run($"/Delete /TN \"{TaskName}\" /F", unicode: false);
        Log.Info($"Helper task: delete exited {deleteCode}: {OneLine(deleteOutput)}");

        return Register(exePath, out message);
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
            // A stray newline or a byte-order mark in front of the document is not an error.
            output = output.TrimStart();
            var start = output.IndexOf('<');
            if (start > 0) output = output.Substring(start);

            var document = XDocument.Parse(output);
            var command = document.Descendants()
                .FirstOrDefault(e => e.Name.LocalName.Equals("Command", StringComparison.OrdinalIgnoreCase));
            exePath = (command?.Value ?? "").Trim().Trim('"');

            // The Principal element, not any UserId: a logon trigger carries a UserId of its own,
            // and reading that one would answer a different question than the one being asked.
            var principal = document.Descendants()
                .FirstOrDefault(e => e.Name.LocalName.Equals("Principal", StringComparison.OrdinalIgnoreCase));

            var user = Field(principal, "UserId");
            var run = Field(principal, "RunLevel");
            var logon = Field(principal, "LogonType");
            // Whether the task runs as this Hub's own account is the useful fact. The account
            // name itself is never written to the log, so it can never reach a report.
            var who = string.IsNullOrWhiteSpace(user) ? "no account" : SameAccount(user) ? "the Hub's own account" : "a different account";
            Principal = $"{who} run={run} logon={logon}";

            if (!_principalLogged)
            {
                _principalLogged = true;
                Log.Info($"Helper task: principal {Principal}, runs '{exePath}'");
            }
        }
        catch (Exception ex)
        {
            Principal = "unreadable";
            Log.Warn($"Helper task: the task exists but its XML could not be read ({HelperProtocol.Describe(ex)})");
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

    private static byte[] ReadBytes(Stream stream)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    /// <summary>Decodes by the byte-order mark, and by the shape of the bytes when there is none.</summary>
    private static string Decode(byte[] bytes)
    {
        if (bytes.Length == 0) return "";

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }

        // UTF-16LE puts a zero byte after every ASCII character, which UTF-8 never does.
        var zeros = 0;
        for (var i = 1; i < bytes.Length; i += 2)
        {
            if (bytes[i] == 0) zeros++;
        }

        if (bytes.Length > 3 && zeros > bytes.Length / 4) return Encoding.Unicode.GetString(bytes);

        return Encoding.UTF8.GetString(bytes);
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

            using var process = Process.Start(startInfo);
            if (process is null) return (-1, "schtasks.exe did not start");

            // The bytes are read and decoded here rather than through StandardOutputEncoding.
            // schtasks writes its XML in the console's own encoding - UTF-16LE on this machine -
            // and forcing one encoding turned the document into garbage that would not parse
            // ("Data at the root level is invalid. Line 1, position 1").
            var outBytes = ReadBytes(process.StandardOutput.BaseStream);
            var errBytes = ReadBytes(process.StandardError.BaseStream);
            process.WaitForExit(60 * 1000);

            var output = Decode(outBytes);
            var error = Decode(errBytes);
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
