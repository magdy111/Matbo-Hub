using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AppsHub.Models;
using Microsoft.UI.Dispatching;

namespace AppsHub.Services;

public enum CheckState
{
    Idle,
    Checking,
    Ok,
    NoSource,
    Failed
}

public sealed class UpdateService
{
    private readonly DispatcherQueue? _dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly List<AppRow> _rows = new();
    private Timer? _timer;
    private CancellationTokenSource? _cts;

    public event EventHandler? StateChanged;

    public CheckState State { get; private set; } = CheckState.Idle;
    public string StatusText { get; private set; } = "Not checked yet";
    public DateTimeOffset? LastChecked { get; private set; }
    public int UpdateCount { get; private set; }
    public IReadOnlyList<AppRow> Rows => _rows;
    public string Channel { get; private set; } = "stable";

    public void Start()
    {
        var settings = SettingsStore.Load();
        Channel = settings.Channel;
        _ = CheckAsync();
        var interval = TimeSpan.FromHours(Math.Clamp(settings.CheckIntervalHours, 1, 24));
        _timer = new Timer(_ => _ = CheckAsync(), null, interval, interval);
        Log.Info($"Background check scheduled every {interval.TotalHours:0} h");
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
        _cts?.Cancel();
    }

    public async Task CheckAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        var settings = SettingsStore.Load();
        Channel = settings.Channel;
        LastChecked = DateTimeOffset.Now;
        SetState(CheckState.Checking, "Checking GitHub Releases...");

        var entries = AppRegistry.All;
        var installed = InstalledStore.Load();
        var withRepo = entries.Count(e => e.HasRepo);

        if (withRepo == 0)
        {
            BuildRows(entries, installed, null);
            SetState(CheckState.NoSource, "No app has a repository yet");
            return;
        }

        var latest = new Dictionary<string, ReleasesResult>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries.Where(e => e.HasRepo))
        {
            if (token.IsCancellationRequested) return;
            var result = await ReleasesClient.GetLatestAsync(entry, Channel, token);
            latest[entry.Id] = result;
        }

        if (token.IsCancellationRequested) return;

        BuildRows(entries, installed, latest);

        var succeeded = latest.Values.Count(r => r.Ok);
        if (succeeded == 0)
        {
            var first = latest.Values.FirstOrDefault();
            SetState(CheckState.Failed, first?.Message ?? "Could not read any release");
            return;
        }

        var summary = UpdateCount == 0
            ? "Up to date"
            : $"{UpdateCount} update{(UpdateCount == 1 ? "" : "s")} available";
        SetState(CheckState.Ok, summary);
    }

    private void BuildRows(
        IReadOnlyList<RegistryEntry> entries,
        Dictionary<string, InstalledApp> installed,
        Dictionary<string, ReleasesResult>? latest)
    {
        _rows.Clear();
        var updates = 0;

        foreach (var entry in entries)
        {
            installed.TryGetValue(entry.Id, out var local);
            var installedVersion = local?.Version ?? "";
            var row = new AppRow
            {
                Id = entry.Id,
                Title = entry.Name,
                Description = entry.Description,
                InstalledVersion = installedVersion,
                HasRepo = entry.HasRepo
            };

            if (!entry.HasRepo)
            {
                row.Status = "Waiting on the repository name";
                _rows.Add(row);
                continue;
            }

            // Look the result up first and only then ask whether it carries a release.
            // Keeping the lookup and the null check in one short-circuited condition left
            // "result" unassigned whenever "latest" was null, which the compiler rejects.
            ReleasesResult? result = null;
            if (latest is not null && latest.TryGetValue(entry.Id, out var found))
            {
                result = found;
            }

            var release = result?.Release;

            if (release is null)
            {
                row.Status = result?.Message ?? "Not checked";
                _rows.Add(row);
                continue;
            }

            row.AvailableVersion = release.Version;

            var asset = release.AppAsset(entry.Id);
            if (asset is null)
            {
                row.Status = "The latest release has no Windows build";
                _rows.Add(row);
                continue;
            }

            if (string.IsNullOrEmpty(installedVersion))
            {
                row.Status = $"Not installed, {release.Version} available";
            }
            else if (VersionUtil.Compare(release.Version, installedVersion) > 0)
            {
                row.Status = $"Update {installedVersion} to {release.Version}";
                row.HasUpdate = true;
                updates++;
            }
            else
            {
                row.Status = $"Up to date, {installedVersion}";
            }

            _rows.Add(row);
        }

        UpdateCount = updates;
    }

    private void SetState(CheckState state, string text)
    {
        State = state;
        StatusText = text;
        Log.Info($"Check state: {state} - {text}");
        if (_dispatcher is null)
        {
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            _dispatcher.TryEnqueue(() => StateChanged?.Invoke(this, EventArgs.Empty));
        }
    }
}
