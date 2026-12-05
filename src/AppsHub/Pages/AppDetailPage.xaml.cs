using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AppsHub.Models;
using AppsHub.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace AppsHub.Pages;

public sealed partial class AppDetailPage : Page
{
    private string _id = "";
    private RegistryEntry? _entry;
    private ReleaseInfo? _release;
    private bool _busy;

    public AppDetailPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Localization.Apply(this);
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _id = e.Parameter as string ?? AppRegistry.All.FirstOrDefault()?.Id ?? "";
        App.LastDetailId = _id;
        _entry = AppRegistry.All.FirstOrDefault(x => x.Id == _id);
        _ = LoadAsync();
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (Frame.CanGoBack)
        {
            Frame.GoBack();
            return;
        }

        App.Main?.ShowApps();
    }

    private async Task LoadAsync()
    {
        if (_entry is null)
        {
            SetStatus(InfoBarSeverity.Error, "Unknown app", "This app is not in the list.");
            return;
        }

        NameText.Text = _entry.Name;
        DescText.Text = _entry.Description;
        RepoText.Text = _entry.HasRepo
            ? $"Repository: {_entry.Repo}"
            : "Repository: not set yet. This entry is a placeholder until the repository exists.";

        RefreshInstalled();

        if (!_entry.HasRepo)
        {
            InstallButton.IsEnabled = false;
            CheckButton.IsEnabled = false;
            SetStatus(InfoBarSeverity.Warning, "Waiting on the repository name",
                "Nothing to check until this app has a GitHub repository with a release in it.");
            return;
        }

        await CheckAsync();
    }

    private void RefreshInstalled()
    {
        var installed = InstalledStore.Load();
        installed.TryGetValue(_id, out var state);

        InstalledText.Text = state is null || string.IsNullOrEmpty(state.Version) ? Localization.T("state.notinstalled") : state.Version;

        var canOpen = state is not null && !string.IsNullOrEmpty(state.Path) && File.Exists(state.Path);
        OpenButton.IsEnabled = canOpen && !_busy;
        RollbackButton.IsEnabled = InstallService.CanRollback(_id) && !_busy;
    }

    private async Task CheckAsync()
    {
        if (_entry is null || !_entry.HasRepo) return;

        SetBusy(true, "Checking GitHub Releases...");
        ErrorText.Visibility = Visibility.Collapsed;

        var result = await ReleasesClient.GetLatestAsync(_entry, App.Updates.Channel, CancellationToken.None);
        _release = result.Release;

        if (_release is null)
        {
            AvailableText.Text = "-";
            SizeText.Text = "-";
            PublishedText.Text = "-";
            NotesPanel.Visibility = Visibility.Collapsed;
            InstallButton.IsEnabled = false;

            var severity = result.NotFound || result.RateLimited ? InfoBarSeverity.Error : InfoBarSeverity.Warning;
            SetStatus(severity, result.Message, result.NotFound
                ? "A private repository needs a sign-in, which comes with a later milestone."
                : "");
            SetBusy(false, "");
            return;
        }

        AvailableText.Text = _release.Version + (_release.Prerelease ? " (beta)" : "");

        var asset = _release.AppAsset(_entry.Id);
        SizeText.Text = asset is null ? "no Windows build in this release" : FormatSize(asset.Size);
        PublishedText.Text = _release.PublishedAt is null ? "-" : _release.PublishedAt.Value.LocalDateTime.ToString("yyyy-MM-dd HH:mm");

        NotesText.Text = string.IsNullOrWhiteSpace(_release.Notes) ? Localization.T("detail.nonotes") : _release.Notes.Trim();
        NotesPanel.Visibility = Visibility.Visible;

        var installed = InstalledStore.Load();
        installed.TryGetValue(_id, out var state);
        var installedVersion = state?.Version ?? "";

        if (asset is null)
        {
            InstallButton.Content = Localization.T("action.install");
            InstallButton.IsEnabled = false;
            SetStatus(InfoBarSeverity.Warning, "No Windows build in this release",
                "The release exists but has no .zip for this app yet.");
        }
        else if (string.IsNullOrEmpty(installedVersion))
        {
            InstallButton.Content = Localization.T("action.install") + " " + _release.Version;
            InstallButton.IsEnabled = !_busy;
            SetStatus(InfoBarSeverity.Informational, $"{_release.Version} is ready to install",
                $"{FormatSize(asset.Size)} will be downloaded and checked before it runs.");
        }
        else if (VersionUtil.Compare(_release.Version, installedVersion) > 0)
        {
            InstallButton.Content = Localization.T("action.update") + " " + _release.Version;
            InstallButton.IsEnabled = !_busy;
            SetStatus(InfoBarSeverity.Informational, $"Update available: {installedVersion} to {_release.Version}", "");
        }
        else
        {
            InstallButton.Content = Localization.T("action.install") + " " + _release.Version;
            InstallButton.IsEnabled = !_busy;
            SetStatus(InfoBarSeverity.Success, "Up to date", $"Installed version {installedVersion}.");
        }

        SetBusy(false, "");
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        if (_entry is null || _release is null) return;

        var asset = _release.AppAsset(_entry.Id);
        if (asset is null) return;

        // Read before the install moves the pointer, so a new copy that will not start can
        // still name the version to go back to.
        var pointerBefore = InstallService.CurrentVersion(_entry.Id);

        // Whether the old build is open right now, so an app update can close it and start
        // the new one instead of leaving the old window in front of him.
        var oldFolder = string.IsNullOrEmpty(pointerBefore) ? "" : InstallService.VersionFolder(_entry.Id, pointerBefore);
        var appWasRunning = !string.IsNullOrEmpty(oldFolder) &&
                            !string.Equals(_entry.Id, "appshub", StringComparison.OrdinalIgnoreCase) &&
                            AppRelauncher.IsRunningUnder(oldFolder);

        // In the profile rather than %TEMP%, so a download that stops can resume on the
        // next attempt instead of being cleaned up by Windows.
        var temp = Path.Combine(Log.DataDirectory, "downloads", $"{_entry.Id}-{_release.Version}");
        var progress = new Progress<double>(value =>
        {
            DownloadBar.IsIndeterminate = false;
            DownloadBar.Value = Math.Clamp(value * 100, 0, 100);
            ProgressText.Text = $"{value * 100:0}% of {FormatSize(asset.Size)}";
        });

        SetBusy(true, $"Downloading {asset.Name}...");
        ErrorText.Visibility = Visibility.Collapsed;
        DownloadBar.IsIndeterminate = false;
        DownloadBar.Value = 0;

        var download = await DownloadService.DownloadAndVerifyAsync(_release, asset, temp, progress, CancellationToken.None);
        if (!download.Ok || string.IsNullOrEmpty(download.FilePath))
        {
            SetBusy(false, "");
            SetStatus(InfoBarSeverity.Error, "Download refused", download.Message);
            ShowError(download.Message);
            return;
        }

        ProgressText.Text = "Checksum matched. Asking Windows for permission to write Program Files...";
        var install = await InstallService.RequestInstallAsync(_entry.Id, _release.Version, download.FilePath!, download.Sha256);
        SetBusy(false, "");

        if (install.Cancelled)
        {
            SetStatus(InfoBarSeverity.Warning, "Install cancelled", install.Message);
            return;
        }

        if (!install.Ok)
        {
            SetStatus(InfoBarSeverity.Error, "Install failed", install.Message);
            ShowError(install.Message);
            return;
        }

        // The downloaded zip is no longer deleted here: the elevated install moves it into
        // the archive folder, so a bad release can be put back later.

        var isHub = string.Equals(_entry.Id, "appshub", StringComparison.OrdinalIgnoreCase);
        if (isHub)
        {
            ShortcutService.PointAt(install.ExePath);
        }

        RefreshInstalled();

        if (isHub)
        {
            // The running window is still the old build. A detached step waits for this copy
            // to exit, starts the new build, and puts the previous version back if it will not.
            var runningBefore = InstallService.RunningVersion("appshub");
            if (string.IsNullOrEmpty(runningBefore)) runningBefore = pointerBefore;

            SetStatus(InfoBarSeverity.Success, $"{_entry.Name} {_release.Version} installed",
                "Closing and opening the new version...");

            if (App.StartUpdateHandoff("appshub", install.ExePath, _release.Version, runningBefore))
            {
                App.Shutdown();
                return;
            }

            SetStatus(InfoBarSeverity.Warning, "Installed, but it did not reopen",
                "Close the Hub and open it again to run the new version.");
            return;
        }

        // An app that was open when its update landed is closed and started again, so the
        // window in front of him is the new build and not the old one.
        if (appWasRunning)
        {
            SetStatus(InfoBarSeverity.Success, $"{_entry.Name} {_release.Version} installed",
                "Closing the old copy and opening the new one...");
            AppRelauncher.CloseUnder(oldFolder, TimeSpan.FromSeconds(5));
            AppRelauncher.Start(install.ExePath);
            return;
        }

        SetStatus(InfoBarSeverity.Success, $"{_entry.Name} {_release.Version} installed",
            $"Installed in {install.Folder}");
    }

    private async void Check_Click(object sender, RoutedEventArgs e)
    {
        await CheckAsync();
    }

    /// <summary>
    /// Writes one zip into the user's own reports folder. Nothing is uploaded and nothing is
    /// shared: he can look at it, keep it, or send it wherever he wants.
    /// </summary>
    private async void Report_Click(object sender, RoutedEventArgs e)
    {
        if (_entry is null) return;

        SetBusy(true, "Collecting the log...");
        var result = await Task.Run(() => ProblemReport.Create(_entry.Id, _entry.Name));
        SetBusy(false, "");

        if (!result.Ok)
        {
            SetStatus(InfoBarSeverity.Warning, "The report was not written", result.Message);
            return;
        }

        var dialog = new ContentDialog
        {
            Title = Localization.T("detail.reportsaved"),
            Content = new TextBlock
            {
                Text = string.Format(Localization.T("detail.reportsaved.body"), result.Path),
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true
            },
            PrimaryButtonText = Localization.T("detail.showfile"),
            CloseButtonText = Localization.T("detail.close"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{result.Path}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log.Warn($"Report: Explorer could not be opened ({ex.Message})");
        }
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var installed = InstalledStore.Load();
        if (!installed.TryGetValue(_id, out var state) || string.IsNullOrEmpty(state.Path) || !File.Exists(state.Path))
        {
            SetStatus(InfoBarSeverity.Warning, "Nothing to open", "This app is not installed.");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo { FileName = state.Path, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error("Could not start the installed app", ex);
            ShowError($"Could not start it: {ex.Message}");
        }
    }

    private async void Rollback_Click(object sender, RoutedEventArgs e)
    {
        var result = InstallService.Rollback(_id);
        if (!result.Ok)
        {
            SetStatus(InfoBarSeverity.Error, "Rollback failed", result.Message);
            ShowError(result.Message);
            return;
        }

        RefreshInstalled();

        if (string.Equals(_id, "appshub", StringComparison.OrdinalIgnoreCase))
        {
            var runningBefore = InstallService.RunningVersion("appshub");
            var target = InstallService.CurrentVersion("appshub");
            ShortcutService.PointAt(result.ExePath);
            SetStatus(InfoBarSeverity.Success, "Rolled back", "Opening the earlier version...");

            if (App.StartUpdateHandoff("appshub", result.ExePath, target, runningBefore))
            {
                App.Shutdown();
                return;
            }

            SetStatus(InfoBarSeverity.Warning, "The earlier version did not start",
                "Close the Hub and open it again to run the earlier version.");
            return;
        }

        SetStatus(InfoBarSeverity.Success, "Rolled back", $"Now on the earlier version, in {result.Folder}");
    }

    private void SetBusy(bool busy, string text)
    {
        _busy = busy;
        ProgressPanel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        DownloadBar.IsIndeterminate = true;
        ProgressText.Text = text;

        CheckButton.IsEnabled = !busy;
        InstallButton.IsEnabled = !busy && _release is not null;

        if (!busy) RefreshInstalled();
    }

    private void SetStatus(InfoBarSeverity severity, string title, string message)
    {
        StatusBar.Severity = severity;
        StatusBar.Title = title;
        StatusBar.Message = message ?? "";
        StatusBar.IsOpen = true;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private static string FormatSize(long bytes)
    {
        if (bytes <= 0) return "-";
        string[] units = { "B", "KB", "MB", "GB" };
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return $"{value:0.#} {units[unit]}";
    }
}
