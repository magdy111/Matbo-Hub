using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace MatboHub.Services;

public sealed class ProblemReportResult
{
    public bool Ok { get; init; }
    public string Path { get; init; } = "";
    public string Message { get; init; } = "";
}

/// <summary>
/// One zip in the user's own folder with everything needed to see what went wrong: the Hub's
/// log tail, the settings, what is installed, and a summary. Nothing is uploaded and nothing
/// leaves the machine; he decides what to do with the file.
/// </summary>
public static class ProblemReport
{
    public static string Folder => Path.Combine(Log.DataDirectory, "reports");

    public static ProblemReportResult Create(string appId, string appName)
    {
        var temp = Path.Combine(Path.GetTempPath(), "MatboHub-report-" + Guid.NewGuid().ToString("N"));

        try
        {
            Directory.CreateDirectory(Folder);
            Directory.CreateDirectory(temp);

            var stamp = DateTimeOffset.Now.ToString("yyyyMMdd-HHmm");
            var zipPath = Path.Combine(Folder, $"matbo-hub-{Slug(appId)}-{stamp}.zip");

            File.WriteAllText(Path.Combine(temp, "summary.txt"), Summary(appId, appName));
            CopyTail(Log.LogFile, Path.Combine(temp, "hub.log"), 500);
            CopyIfExists(Path.Combine(Log.DataDirectory, "settings.json"), Path.Combine(temp, "settings.json"));
            CopyIfExists(Path.Combine(Log.DataDirectory, "installed.json"), Path.Combine(temp, "installed.json"));
            CopyIfExists(Path.Combine(Log.DataDirectory, "startup-error.txt"), Path.Combine(temp, "startup-error.txt"));

            if (File.Exists(zipPath)) File.Delete(zipPath);
            ZipFile.CreateFromDirectory(temp, zipPath, CompressionLevel.Optimal, false);

            Log.Info($"Report: wrote {zipPath}");
            return new ProblemReportResult { Ok = true, Path = zipPath, Message = "Saved" };
        }
        catch (Exception ex)
        {
            Log.Error("Report: the report could not be written", ex);
            return new ProblemReportResult { Message = $"The report could not be written: {ex.Message}" };
        }
        finally
        {
            try
            {
                if (Directory.Exists(temp)) Directory.Delete(temp, true);
            }
            catch (Exception)
            {
                // a leftover temp folder is not worth reporting
            }
        }
    }

    private static string Summary(string appId, string appName)
    {
        var version = InstallService.CurrentVersion(appId);
        var text = new StringBuilder();
        text.AppendLine("Matbo's Hub problem report");
        text.AppendLine($"Created: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        text.AppendLine($"Hub version: {HubVersion()}");
        text.AppendLine($"App: {appName} ({appId})");
        text.AppendLine($"App version on disk: {(string.IsNullOrEmpty(version) ? "not installed" : version)}");
        text.AppendLine($"App folder: {(string.IsNullOrEmpty(version) ? "" : InstallService.VersionFolder(appId, version))}");
        text.AppendLine($"Windows: {Environment.OSVersion.VersionString} (build {Environment.OSVersion.Version.Build})");
        text.AppendLine($"Architecture: {RuntimeInformation.OSArchitecture}");
        text.AppendLine($"Data folder: {Log.DataDirectory}");
        text.AppendLine($"Install root: {InstallService.InstallRoot}");
        text.AppendLine($"Machine name: {Environment.MachineName}");
        text.AppendLine($"Machine fingerprint: {BuilderGate.MachineFingerprint()}");
        text.AppendLine();
        text.AppendLine("This file was made by the Hub on this machine. Nothing was uploaded.");
        return text.ToString();
    }

    private static string HubVersion()
    {
        try
        {
            return Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "unknown";
        }
        catch (Exception)
        {
            return "unknown";
        }
    }

    /// <summary>The last lines only: a long-running log should not turn into a huge report.</summary>
    private static void CopyTail(string source, string destination, int lines)
    {
        try
        {
            if (!File.Exists(source)) return;

            using var stream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            var all = new System.Collections.Generic.Queue<string>(lines);
            while (reader.ReadLine() is { } line)
            {
                if (all.Count == lines) all.Dequeue();
                all.Enqueue(line);
            }

            File.WriteAllLines(destination, all);
        }
        catch (Exception ex)
        {
            Log.Warn($"Report: the log tail could not be copied ({ex.Message})");
        }
    }

    private static void CopyIfExists(string source, string destination)
    {
        try
        {
            if (File.Exists(source)) File.Copy(source, destination, true);
        }
        catch (Exception ex)
        {
            Log.Warn($"Report: {Path.GetFileName(source)} could not be copied ({ex.Message})");
        }
    }

    private static string Slug(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "app";
        var builder = new StringBuilder();
        foreach (var c in text)
        {
            builder.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-');
        }

        return builder.ToString().Trim('-');
    }
}
