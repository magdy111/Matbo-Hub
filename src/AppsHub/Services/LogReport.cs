using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AppsHub.Services;

public enum LogReportOutcome
{
    /// <summary>The Worker took it and GitHub has an issue.</summary>
    Sent,

    /// <summary>The Worker was not reachable, so the pre-filled new-issue page was opened.</summary>
    BrowserOpened,

    /// <summary>Too long even for the browser link: the text is on the clipboard and the link is shown.</summary>
    ClipboardOnly,

    Failed
}

public sealed class LogReportResult
{
    public LogReportOutcome Outcome { get; init; } = LogReportOutcome.Failed;

    /// <summary>Short human text: the issue number, or why it did not go.</summary>
    public string Message { get; init; } = "";

    public string IssueUrl { get; init; } = "";

    /// <summary>The report as text, for the clipboard.</summary>
    public string Text { get; init; } = "";

    /// <summary>The pre-filled link, shown when it could not be opened or was too long.</summary>
    public string Url { get; init; } = "";
}

/// <summary>
/// One click on the report button: the log goes to the Worker, the Worker opens an issue in
/// the logs repository. If the Worker is unreachable the pre-filled GitHub page opens instead,
/// and if the text does not fit in a URL it goes to the clipboard. The button never does nothing.
///
/// What is sent is the summary and the log tail only: no machine name, no user name, no
/// fingerprint, and the user's own folder is written as %USERPROFILE%.
/// </summary>
public static class LogReport
{
    /// <summary>
    /// The filter the Worker checks. It is compiled into the app, so it keeps scanners out and
    /// is not a secret: the Worker's own caps and limits are what actually protect it.
    /// </summary>
    private const string ReportKey = "3c78af211d33a70c879309d379ab8fbc2dfed1e4";

    /// <summary>
    /// Baked in so the button works with no setup. Empty means the server path is off and the
    /// browser path is used. This is the Worker in the account's own workers.dev name; a value
    /// in settings.json wins over it, so a broken endpoint can be fixed without shipping a build.
    /// </summary>
    public const string DefaultEndpoint = "https://appshub-logs.magdy-matbouly.workers.dev";

    /// <summary>Kept well under what browsers and GitHub take, so nothing is cut silently.</summary>
    public const int MaxUrlLength = 7000;

    private const string IssuesNewUrl = "https://github.com/magdy111/appshub-logs/issues/new";

    private const int LogLines = 400;

    public static string Endpoint()
    {
        try
        {
            var saved = SettingsStore.Load().LogEndpoint;
            if (!string.IsNullOrWhiteSpace(saved)) return saved.Trim();
        }
        catch (Exception ex)
        {
            Log.Warn($"Report: settings could not be read for the endpoint ({ex.Message})");
        }

        return DefaultEndpoint;
    }

    public static async Task<LogReportResult> SendAsync(string appId, string appName)
    {
        var appVersion = Version(appId);
        var title = $"Report from {appName} {appVersion}";
        var summary = Summary(appId, appName, appVersion);
        var log = Tail(LogLines);

        var endpoint = Endpoint();
        if (endpoint.Length > 0)
        {
            var sent = await PostAsync(endpoint, appId, appVersion, title, summary, log).ConfigureAwait(false);
            if (sent is not null) return sent;
        }
        else
        {
            Log.Info("Report: no endpoint set, going to the browser");
        }

        return Fallback(title, summary, log);
    }

    private static async Task<LogReportResult?> PostAsync(string endpoint, string appId, string appVersion,
        string title, string summary, string log)
    {
        try
        {
            var payload = JsonSerializer.Serialize(new Payload
            {
                app = appId,
                appVersion = appVersion,
                hubVersion = HubVersion(),
                os = $"{Environment.OSVersion.VersionString} ({System.Runtime.InteropServices.RuntimeInformation.OSArchitecture})",
                kind = "log",
                summary = summary,
                log = log
            });

            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            request.Headers.TryAddWithoutValidation("x-report-key", ReportKey);
            request.Headers.TryAddWithoutValidation("user-agent", "AppsHub-Windows");

            using var response = await client.SendAsync(request, CancellationToken.None).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                Log.Warn($"Report: the server answered {(int)response.StatusCode} {Shorten(body, 160)}");
                return null;
            }

            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True)
            {
                var url = root.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String
                    ? u.GetString() ?? ""
                    : "";
                var number = root.TryGetProperty("number", out var n) && n.ValueKind == JsonValueKind.Number
                    ? n.GetInt32()
                    : 0;

                Log.Info($"Report: sent to the server, issue {number}");
                return new LogReportResult
                {
                    Outcome = LogReportOutcome.Sent,
                    Message = number > 0 ? $"#{number}" : "sent",
                    IssueUrl = url
                };
            }

            Log.Warn("Report: the server answered without ok");
            return null;
        }
        catch (Exception ex)
        {
            Log.Warn($"Report: the server could not be reached ({ex.GetType().Name}: {ex.Message})");
            return null;
        }
    }

    /// <summary>
    /// The old path, kept as the safety net: trim the log in steps until the link fits, and when
    /// nothing fits, hand back the text for the clipboard instead of a link that would be cut.
    /// </summary>
    private static LogReportResult Fallback(string title, string summary, string log)
    {
        int[] budgets = { int.MaxValue, 4000, 2000, 1000, 400, 0 };
        var lastText = "";
        var lastUrl = "";

        foreach (var budget in budgets)
        {
            var kept = budget == int.MaxValue ? log : TrimTo(log, budget);
            var text = Compose(summary, kept, log);
            var url = BuildUrl(title, text);

            lastText = text;
            lastUrl = url;

            if (url.Length > MaxUrlLength) continue;

            try
            {
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
                Log.Info($"Report: opened in the browser ({url.Length} characters)");
                return new LogReportResult
                {
                    Outcome = LogReportOutcome.BrowserOpened,
                    Text = text,
                    Url = url
                };
            }
            catch (Exception ex)
            {
                Log.Warn($"Report: the browser could not be opened ({ex.Message})");
                return new LogReportResult
                {
                    Outcome = LogReportOutcome.ClipboardOnly,
                    Message = ex.Message,
                    Text = text,
                    Url = url
                };
            }
        }

        Log.Warn($"Report: too long for a link even after trimming ({lastUrl.Length} characters)");
        return new LogReportResult
        {
            Outcome = LogReportOutcome.ClipboardOnly,
            Text = lastText,
            Url = lastUrl
        };
    }

    private static string Compose(string summary, string keptLog, string fullLog)
    {
        var text = new StringBuilder();
        text.AppendLine(summary);
        text.AppendLine();
        text.AppendLine("Log:");
        if (string.IsNullOrWhiteSpace(keptLog))
        {
            text.AppendLine(fullLog.Length == 0 ? "(the log is empty)" : "(the log was too long to attach)");
        }
        else
        {
            text.AppendLine(keptLog);
        }

        return text.ToString();
    }

    private static string TrimTo(string log, int budget)
    {
        if (budget <= 0) return "";
        if (log.Length <= budget) return log;

        var start = log.Length - budget;
        var newline = log.IndexOf('\n', start);
        if (newline >= 0 && newline + 1 < log.Length) start = newline + 1;

        var omitted = 0;
        for (var i = 0; i < start; i++)
        {
            if (log[i] == '\n') omitted++;
        }

        return $"(the first {omitted} lines were left out to fit)\n" + log.Substring(start);
    }

    private static string BuildUrl(string title, string body) =>
        $"{IssuesNewUrl}?title={Uri.EscapeDataString(title)}&body={Uri.EscapeDataString(body)}";

    private static string Summary(string appId, string appName, string appVersion)
    {
        var installed = InstallService.CurrentVersion(appId);
        var text = new StringBuilder();
        text.AppendLine($"Apps Hub report - {appName}");
        text.AppendLine($"App: {appName} ({appId}) {appVersion}");
        text.AppendLine($"Hub version: {HubVersion()}");
        text.AppendLine($"App on disk: {(string.IsNullOrEmpty(installed) ? "not installed" : installed)}");
        text.AppendLine($"Windows: {Environment.OSVersion.VersionString} (build {Environment.OSVersion.Version.Build})");
        text.AppendLine($"Architecture: {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}");
        text.AppendLine($"Language: {(Localization.IsArabic ? "ar" : "en")}");
        text.AppendLine("Data folder: %LOCALAPPDATA%\\AppsHub");
        text.AppendLine("Nothing else left this machine: no machine name, no user name.");
        return text.ToString();
    }

    private static string Version(string appId)
    {
        if (string.Equals(appId, "appshub", StringComparison.OrdinalIgnoreCase)) return HubVersion();
        var installed = InstallService.CurrentVersion(appId);
        return string.IsNullOrEmpty(installed) ? "not installed" : installed;
    }

    private static string HubVersion()
    {
        try
        {
            return System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "unknown";
        }
        catch (Exception)
        {
            return "unknown";
        }
    }

    /// <summary>The last lines of the log, with the user's own paths taken out.</summary>
    private static string Tail(int lines)
    {
        try
        {
            if (!File.Exists(Log.LogFile)) return "";

            using var stream = new FileStream(Log.LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            var kept = new Queue<string>(lines);
            while (reader.ReadLine() is { } line)
            {
                if (kept.Count == lines) kept.Dequeue();
                kept.Enqueue(line);
            }

            return Sanitise(string.Join(Environment.NewLine, kept));
        }
        catch (Exception ex)
        {
            Log.Warn($"Report: the log could not be read ({ex.Message})");
            return "";
        }
    }

    private static string Sanitise(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";

        try
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (profile.Length > 3) text = text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);

            var machine = Environment.MachineName;
            if (machine.Length > 2) text = text.Replace(machine, "<pc>", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            // a missing profile path is not worth failing the report over
        }

        text = text.Replace(Log.DataDirectory, "%LOCALAPPDATA%\\AppsHub", StringComparison.OrdinalIgnoreCase);
        text = Regex.Replace(text, @"gh[pousr]_[A-Za-z0-9]{20,}", "[redacted]");
        text = Regex.Replace(text, @"github_pat_[A-Za-z0-9_]{20,}", "[redacted]");
        return text;
    }

    private static string Shorten(string text, int max)
    {
        if (string.IsNullOrEmpty(text)) return "";
        text = text.Replace('\n', ' ').Replace('\r', ' ');
        return text.Length <= max ? text : text.Substring(0, max) + "...";
    }

    private sealed class Payload
    {
        public string app { get; set; } = "";
        public string appVersion { get; set; } = "";
        public string hubVersion { get; set; } = "";
        public string os { get; set; } = "";
        public string kind { get; set; } = "log";
        public string summary { get; set; } = "";
        public string log { get; set; } = "";
    }
}
