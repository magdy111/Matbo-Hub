using System;
using Matbo.Design;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MatboHub.Models;
using MatboHub.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Windows.ApplicationModel.DataTransfer;

namespace MatboHub.Pages;

public sealed partial class AppDetailPage : Page
{
    private string _id = "";
    private RegistryEntry? _entry;
    private ReleaseInfo? _release;
    private bool _busy;

    public AppDetailPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            Localization.Apply(this);
            Motion.Lift(InstallButton, 1.01, 1);
            Motion.Lift(CheckButton, 1.01, 1);
            Motion.Lift(OpenButton, 1.01, 1);
            Adapt();
        };
        SizeChanged += (_, _) => Adapt();
    }

    private bool _narrow;

    /// <summary>
    /// Below this width the buttons drop under the name and the facts card drops under the text,
    /// so nothing is pushed past the edge. The same numbers apply at any size in between.
    /// </summary>
    private void Adapt()
    {
        var narrow = ActualWidth > 0 && ActualWidth < 860;
        if (narrow == _narrow) return;
        _narrow = narrow;

        if (narrow)
        {
            Grid.SetRow(HeaderButtons, 1);
            Grid.SetColumn(HeaderButtons, 0);
            Grid.SetColumnSpan(HeaderButtons, 3);
            HeaderButtons.HorizontalAlignment = HorizontalAlignment.Left;
            HeaderButtons.Margin = new Thickness(0, Tokens.SpaceM, 0, 0);
            SideColumn.Width = new GridLength(0);
            Grid.SetRow(SideCard, 1);
            Grid.SetColumn(SideCard, 0);
            SideCard.Margin = new Thickness(0, Tokens.SpaceL, 0, 0);
        }
        else
        {
            Grid.SetRow(HeaderButtons, 0);
            Grid.SetColumn(HeaderButtons, 2);
            Grid.SetColumnSpan(HeaderButtons, 1);
            HeaderButtons.HorizontalAlignment = HorizontalAlignment.Stretch;
            HeaderButtons.Margin = new Thickness(0);
            SideColumn.Width = new GridLength(360);
            Grid.SetRow(SideCard, 0);
            Grid.SetColumn(SideCard, 1);
            SideCard.Margin = new Thickness(0);
        }
    }

    /// <summary>The app's own published icon in the big tile; the drawn glyph stays if there is none.</summary>
    private void ShowIcon(string? iconUrl)
    {
        if (_entry is null || string.IsNullOrWhiteSpace(iconUrl)) return;
        AppIcons.Fill(IconHost, new AppRow
        {
            Id = _entry.Id,
            Title = _entry.Name,
            IconUrl = iconUrl
        });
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
            SetStatus(InfoBarSeverity.Error, Localization.T("detail.unknown"), Localization.T("detail.unknown.body"));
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
            SetStatus(InfoBarSeverity.Warning, Localization.T("detail.norepo"),
                Localization.T("detail.norepo.body"));
            return;
        }

        // What the saved catalog already says, painted before the network call so the page
        // opens with the version on it instead of three dashes. The check below replaces it.
        var saved = ReleasesClient.CachedFor(_entry, App.Updates.Channel);
        if (saved?.Release is { } known)
        {
            AvailableText.Text = known.Version + (known.Prerelease ? " (beta)" : "");

            var knownAsset = known.AppAsset(_entry.Id);
            SizeText.Text = knownAsset is null ? "no Windows build in this release" : FormatSize(knownAsset.Size);
            PublishedText.Text = known.PublishedAt is null
                ? "-"
                : known.PublishedAt.Value.LocalDateTime.ToString("yyyy-MM-dd HH:mm");

            var knownNotes = Localization.Pick(known.Notes, known.NotesAr);
            NotesText.Text = string.IsNullOrWhiteSpace(knownNotes) ? Localization.T("detail.nonotes") : knownNotes;
            FillShots(known.Screenshots);
            ShowIcon(known.IconUrl);
            NotesPanel.Visibility = Visibility.Visible;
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

        // Nothing installed, nothing to remove. The Hub itself is never offered.
        RemoveButton.Visibility = state is not null && !_busy &&
                                  !string.Equals(_id, "matbo-hub", StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible
            : Visibility.Collapsed;
        RollbackButton.IsEnabled = InstallService.CanRollback(_id) && !_busy;

        FillPanels();
    }


    /// <summary>
    /// The panel installs for this app: one row for each editor that is on this machine, each
    /// with the button that puts the panel inside it. Pressing the button is the whole consent.
    /// The Windows prompt appears only where the plugin folder is machine-wide (Resolve), and
    /// everything after it is automatic.
    /// </summary>
    private void FillPanels()
    {
        PanelsList.Children.Clear();

        if (!string.Equals(_id, "video-assets", StringComparison.OrdinalIgnoreCase))
        {
            PanelsPanel.Visibility = Visibility.Collapsed;
            return;
        }

        if (PanelInstall.PremiereInstalled(out var premiereVersion))
        {
            PanelsList.Children.Add(PanelRow("premiere", PanelInstall.HostName, premiereVersion,
                PanelInstall.Installed, PanelInstall.State));
        }

        if (ResolvePanelInstall.ResolveInstalled(out var resolveVersion))
        {
            PanelsList.Children.Add(PanelRow("resolve", ResolvePanelInstall.HostName, resolveVersion,
                ResolvePanelInstall.Installed, ResolvePanelInstall.State));
        }

        PanelsPanel.Visibility = PanelsList.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private FrameworkElement PanelRow(string host, string title, string version, bool installed, string state)
    {
        var words = new StackPanel { Spacing = 2 };
        words.Children.Add(new TextBlock
        {
            Text = version.Length > 0 ? title + " " + version : title,
            Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"]
        });

        var status = new TextBlock
        {
            Text = PanelStateText(installed, state),
            Opacity = 0.7,
            TextWrapping = TextWrapping.Wrap,
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"]
        };
        words.Children.Add(status);

        var button = new Button
        {
            Content = installed ? Localization.T("panel.reinstall") : Localization.T("panel.install"),
            MinWidth = 150,
            VerticalAlignment = VerticalAlignment.Center
        };

        button.Click += async (sender, args) =>
        {
            button.IsEnabled = false;
            status.Text = Localization.T("panel.installing");

            var isPremiere = string.Equals(host, "premiere", StringComparison.OrdinalIgnoreCase);
            var result = isPremiere
                ? await PanelInstall.InstallAsync()
                : await ResolvePanelInstall.InstallAsync();

            Log.Info($"Panel button: {host} finished with '{result}'");

            if (result is "installed" or "repaired" or "pending-restart")
            {
                SetStatus(InfoBarSeverity.Success, Localization.T("panel.done"),
                    Localization.T(isPremiere ? "panel.nextsteps.premiere" : "panel.nextsteps.resolve"));
            }
            else if (result == "cancelled")
            {
                SetStatus(InfoBarSeverity.Informational, Localization.T("panel.cancelled"),
                    Localization.T("panel.cancelled.body"));
            }
            else
            {
                SetStatus(InfoBarSeverity.Warning, Localization.T("panel.failed"),
                    Localization.T("panel.failed.body"));
            }

            FillPanels();
        };

        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(words);
        Grid.SetColumn(button, 1);
        grid.Children.Add(button);

        return new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 12, 14, 12),
            Background = BrushFrom("CardBackgroundFillColorDefaultBrush"),
            BorderBrush = BrushFrom("CardStrokeColorDefaultBrush"),
            Child = grid
        };
    }

    /// <summary>The one line under each editor's name: what the last pass found.</summary>
    private static string PanelStateText(bool installed, string state) => state switch
    {
        "installed" or "repaired" => Localization.T("panel.installed"),
        "pending-restart" => Localization.T("panel.restart"),
        "needs-admin" => Localization.T("panel.needsadmin"),
        "needs-bridge" => Localization.T("panel.needsbridge"),
        "no-files" => Localization.T("panel.nofiles"),
        "failed" => Localization.T("panel.failed"),
        "cancelled" => Localization.T("panel.cancelled"),
        "not-installed" => Localization.T("panel.nohost"),
        _ => installed ? Localization.T("panel.installed") : Localization.T("panel.ready")
    };

    private static Brush BrushFrom(string key) =>
        Application.Current.Resources.TryGetValue(key, out var value) && value is Brush brush
            ? brush
            : new SolidColorBrush(Microsoft.UI.Colors.Transparent);

    private async Task CheckAsync()
    {
        if (_entry is null || !_entry.HasRepo) return;

        SetBusy(true, Localization.T("detail.checking"));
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

        // The changelog is a pair in the catalog, and the panel shows the one the switch is on.
        var notes = Localization.Pick(_release.Notes, _release.NotesAr);
        NotesText.Text = string.IsNullOrWhiteSpace(notes) ? Localization.T("detail.nonotes") : notes;
        FillShots(_release.Screenshots);
        ShowIcon(_release.IconUrl);
        NotesPanel.Visibility = Visibility.Visible;

        var installed = InstalledStore.Load();
        installed.TryGetValue(_id, out var state);
        var installedVersion = state?.Version ?? "";

        // An installed app that is already current is not an install. The button goes away
        // and Open is the only action, the same as the row in the list.
        InstallButton.Visibility = Visibility.Visible;

        if (asset is null)
        {
            // Nothing to install: the button does not exist, rather than sitting there dead.
            InstallButton.Visibility = Visibility.Collapsed;
            SetStatus(InfoBarSeverity.Warning, Localization.T("detail.nobuild"),
                Localization.T("detail.nobuild.body"));
        }
        else if (string.IsNullOrEmpty(installedVersion))
        {
            InstallButton.Content = Localization.T("action.install") + " " + _release.Version;
            InstallButton.IsEnabled = !_busy;
            SetStatus(InfoBarSeverity.Informational, string.Format(Localization.T("detail.ready"), _release.Version),
                string.Format(Localization.T("detail.ready.body"), FormatSize(asset.Size)));
        }
        else if (VersionUtil.Compare(_release.Version, installedVersion) > 0)
        {
            InstallButton.Content = Localization.T("action.update") + " " + _release.Version;
            InstallButton.IsEnabled = !_busy;
            SetStatus(InfoBarSeverity.Informational, string.Format(Localization.T("detail.updateavail"), installedVersion, _release.Version), "");
        }
        else
        {
            InstallButton.Visibility = Visibility.Collapsed;
            OpenButton.IsEnabled = !_busy;
            SetStatus(InfoBarSeverity.Success, Localization.T("state.uptodate"), string.Format(Localization.T("detail.uptodate.body"), installedVersion));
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
                            !string.Equals(_entry.Id, "matbo-hub", StringComparison.OrdinalIgnoreCase) &&
                            AppRelauncher.IsRunningUnder(oldFolder);

        // A running app that is in the middle of work is not closed without asking.
        var agreedToClose = false;
        if (appWasRunning)
        {
            var activity = await AppActivity.CheckAsync(_entry.Id, oldFolder);
            if (activity.Busy)
            {
                if (!await AskToCloseBusyAsync(_entry.Name, activity.Reason)) return;
                agreedToClose = true;
            }
        }

        // In the profile rather than %TEMP%, so a download that stops can resume on the
        // next attempt instead of being cleaned up by Windows.
        var temp = Path.Combine(Log.DataDirectory, "downloads", $"{_entry.Id}-{_release.Version}");
        var progress = new Progress<double>(value =>
        {
            DownloadBar.IsIndeterminate = false;
            DownloadBar.Value = Math.Clamp(value * 100, 0, 100);
            ProgressText.Text = string.Format(Localization.T("detail.progress"), $"{value * 100:0}", FormatSize(asset.Size));
        });

        SetBusy(true, string.Format(Localization.T("detail.downloading"), asset.Name));
        ErrorText.Visibility = Visibility.Collapsed;
        DownloadBar.IsIndeterminate = false;
        DownloadBar.Value = 0;

        var download = await DownloadService.DownloadAndVerifyAsync(_release, asset, temp, progress, CancellationToken.None);
        if (!download.Ok || string.IsNullOrEmpty(download.FilePath))
        {
            SetBusy(false, "");
            SetStatus(InfoBarSeverity.Error, Localization.T("detail.downloadrefused"), download.Message);
            ShowError(download.Message);
            return;
        }

        ProgressText.Text = Localization.T("detail.verifying");
        var install = await InstallService.RequestInstallAsync(_entry.Id, _release.Version, download.FilePath!, download.Sha256);
        SetBusy(false, "");

        if (install.Cancelled)
        {
            SetStatus(InfoBarSeverity.Warning, Localization.T("detail.installcancelled"), install.Message);
            return;
        }

        if (!install.Ok)
        {
            // A failed install is one of the things the Hub reports without being asked.
            AutoReport.Failure("install", _entry.Id, $"Install failed: {install.Message}");
            SetStatus(InfoBarSeverity.Error, Localization.T("detail.installfailed"), install.Message);
            ShowError(install.Message);
            return;
        }

        // The downloaded zip is no longer deleted here: the elevated install moves it into
        // the archive folder, so a bad release can be put back later.

        var isHub = string.Equals(_entry.Id, "matbo-hub", StringComparison.OrdinalIgnoreCase);
        if (isHub)
        {
            ShortcutService.PointAt(install.ExePath);
        }
        else
        {
            // An unpackaged app has no Start menu entry of its own, and Windows will not make
            // one, so the install writes it: named from the catalog, pointing at this version's
            // exe, with the app's own icon. An update rewrites it, because the version folder
            // it pointed at is deleted right after.
            ShortcutService.EnsureApp(_entry.Name, install.ExePath);
        }

        // The entry in Settings > Apps, written from this unelevated process so it lands in the
        // hive of the person who asked for the install.
        InstalledAppsService.Sync();

        RefreshInstalled();

        if (isHub)
        {
            // The running window is still the old build. A detached step waits for this copy
            // to exit, starts the new build, and puts the previous version back if it will not.
            var runningBefore = InstallService.RunningVersion("matbo-hub");
            if (string.IsNullOrEmpty(runningBefore)) runningBefore = pointerBefore;

            SetStatus(InfoBarSeverity.Success, string.Format(Localization.T("detail.installed"), _entry.Name, _release.Version),
                Localization.T("detail.installed.reopening"));

            if (App.StartUpdateHandoff("matbo-hub", install.ExePath, _release.Version, runningBefore))
            {
                App.Shutdown();
                return;
            }

            SetStatus(InfoBarSeverity.Warning, Localization.T("detail.notreopened"),
                Localization.T("detail.notreopened.body"));
            return;
        }

        // An app that was open when its update landed is closed and started again, so the
        // window in front of him is the new build and not the old one.
        if (appWasRunning)
        {
            // Looked at again: the download took time, and work may have started since the
            // first look. Only a person who said yes to closing it has closed a busy app.
            var now = agreedToClose ? default : await AppActivity.CheckAsync(_entry.Id, oldFolder);
            if (!agreedToClose && now.Busy)
            {
                SetStatus(InfoBarSeverity.Success, string.Format(Localization.T("detail.installed"), _entry.Name, _release.Version),
                    string.Format(Localization.T("detail.busywarn.waiting"), _entry.Name));
                return;
            }

            SetStatus(InfoBarSeverity.Success, string.Format(Localization.T("detail.installed"), _entry.Name, _release.Version),
                Localization.T("detail.installed.relaunching"));
            AppRelauncher.CloseUnder(oldFolder, TimeSpan.FromSeconds(5));
            AppRelauncher.Start(install.ExePath);
            return;
        }

        SetStatus(InfoBarSeverity.Success, string.Format(Localization.T("detail.installed"), _entry.Name, _release.Version),
            string.Format(Localization.T("detail.installed.at"), install.Folder));
    }

    private async void Check_Click(object sender, RoutedEventArgs e)
    {
        await CheckAsync();
    }

    /// <summary>
    /// One click, and the log is gone: the server takes it and opens an issue in the logs
    /// repository. If the server is not reachable the pre-filled page opens in the browser, and
    /// if the text will not fit in a link it goes to the clipboard with the link shown.
    /// </summary>
    private async void Report_Click(object sender, RoutedEventArgs e)
    {
        if (_entry is null) return;

        SetBusy(true, Localization.T("detail.sendingreport"));
        var result = await LogReport.SendAsync(_entry.Id, _entry.Name);
        SetBusy(false, "");

        // A dialog that cannot open (a window mid-close) must not take the whole Hub down: this is an async void handler.
        try
        {
            switch (result.Outcome)
            {
                case LogReportOutcome.Sent:
                    await ShowReportDialog(
                        Localization.T("detail.reportsent"),
                        string.Format(Localization.T("detail.reportsent.body"), result.Message),
                        Localization.T("detail.openissue"),
                        result.IssueUrl);
                    break;

                case LogReportOutcome.BrowserOpened:
                    SetStatus(InfoBarSeverity.Success, Localization.T("detail.reportsent"),
                        Localization.T("detail.reportbrowser"));
                    break;

                case LogReportOutcome.ClipboardOnly:
                    CopyToClipboard(result.Text);
                    await ShowReportDialog(
                        Localization.T("detail.reporttoolong"),
                        string.Format(Localization.T("detail.reporttoolong.body"), result.Url),
                        Localization.T("detail.openissue"),
                        result.Url);
                    break;

                default:
                    SetStatus(InfoBarSeverity.Warning, Localization.T("detail.reportfailed"), result.Message);
                    break;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Report: the result could not be shown ({ex.GetType().Name}: {ex.Message})");
        }
    }

    /// <summary>True when he chose to close the busy app and update anyway.</summary>
    private async Task<bool> AskToCloseBusyAsync(string appName, string reason)
    {
        var dialog = new ContentDialog
        {
            Title = string.Format(Localization.T("detail.busywarn.title"), appName),
            Content = new TextBlock
            {
                Text = string.Format(Localization.T("detail.busywarn.body"), appName, reason),
                TextWrapping = TextWrapping.Wrap
            },
            PrimaryButtonText = Localization.T("detail.busywarn.update"),
            CloseButtonText = Localization.T("detail.busywarn.wait"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private async Task ShowReportDialog(string title, string body, string? linkText, string linkUrl)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new TextBlock
            {
                Text = body,
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true
            },
            CloseButtonText = Localization.T("detail.close"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        if (!string.IsNullOrEmpty(linkText) && !string.IsNullOrEmpty(linkUrl))
        {
            dialog.PrimaryButtonText = linkText;
            dialog.DefaultButton = ContentDialogButton.Primary;
        }

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        if (!string.IsNullOrEmpty(linkUrl)) OpenUrl(linkUrl);
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn($"Report: {url} could not be opened ({ex.Message})");
        }
    }

    private static void CopyToClipboard(string text)
    {
        try
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);
        }
        catch (Exception ex)
        {
            Log.Warn($"Report: the clipboard refused the text ({ex.Message})");
        }
    }

    /// <summary>
    /// Takes the app away: files, Start menu entry, the Settings > Apps entry, the Hub's own
    /// record, and the app's data only if he ticked the box. The work is the same
    /// UninstallService that Settings > Apps > Uninstall runs, so the two can never drift.
    /// </summary>
    private async void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (_entry is null) return;

        var installed = InstalledStore.Load();
        if (!installed.ContainsKey(_id)) return;

        var check = new CheckBox
        {
            Content = Localization.T("detail.removedata"),
            IsChecked = false,
            Margin = Tokens.MarginTopXs
        };

        var body = new StackPanel { Spacing = Tokens.SpaceS };
        body.Children.Add(new TextBlock
        {
            Text = string.Format(Localization.T("detail.remove.body"), _entry.Name),
            TextWrapping = TextWrapping.Wrap
        });
        body.Children.Add(check);

        var dialog = new ContentDialog
        {
            Title = Localization.T("detail.remove"),
            Content = body,
            PrimaryButtonText = Localization.T("detail.remove"),
            CloseButtonText = Localization.T("detail.close"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        var removeData = check.IsChecked == true;
        SetBusy(true, Localization.T("detail.removing"));

        var result = await Task.Run(() => UninstallService.RemoveApp(_id, removeData));
        SetBusy(false, "");

        if (result.Cancelled)
        {
            SetStatus(InfoBarSeverity.Warning, Localization.T("detail.removed"), result.Message);
            return;
        }

        if (!result.Ok)
        {
            SetStatus(InfoBarSeverity.Error, Localization.T("detail.remove"), result.Message);
            ShowError(result.Message);
            return;
        }

        RefreshInstalled();
        _release = null;
        await CheckAsync();
        SetStatus(InfoBarSeverity.Success, Localization.T("detail.removed"), result.Message);
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var installed = InstalledStore.Load();
        if (!installed.TryGetValue(_id, out var state) || string.IsNullOrEmpty(state.Path) || !File.Exists(state.Path))
        {
            SetStatus(InfoBarSeverity.Warning, Localization.T("detail.nothingtoopen"), Localization.T("detail.nothingtoopen.body"));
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
            SetStatus(InfoBarSeverity.Error, Localization.T("detail.rollbackfailed"), result.Message);
            ShowError(result.Message);
            return;
        }

        RefreshInstalled();

        if (string.Equals(_id, "matbo-hub", StringComparison.OrdinalIgnoreCase))
        {
            var runningBefore = InstallService.RunningVersion("matbo-hub");
            var target = InstallService.CurrentVersion("matbo-hub");
            ShortcutService.PointAt(result.ExePath);
            SetStatus(InfoBarSeverity.Success, Localization.T("detail.rolledback"), Localization.T("detail.rolledback.opening"));

            if (App.StartUpdateHandoff("matbo-hub", result.ExePath, target, runningBefore))
            {
                App.Shutdown();
                return;
            }

            SetStatus(InfoBarSeverity.Warning, Localization.T("detail.rolledback.failed"),
                Localization.T("detail.rolledback.failed.body"));
            return;
        }

        SetStatus(InfoBarSeverity.Success, Localization.T("detail.rolledback"), string.Format(Localization.T("detail.rolledback.at"), result.Folder));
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

    /// <summary>
    /// The screenshots published with the release. They are drawn only on this page and only
    /// for this app, decoded small so a phone-sized screen does not pull a full image for a
    /// thumbnail, and capped at six. An app with none yet gets one quiet line in place of the
    /// strip, never an empty row.
    /// </summary>
    private void FillShots(System.Collections.Generic.IEnumerable<string>? urls)
    {
        ShotsStrip.Children.Clear();

        var list = new System.Collections.Generic.List<string>();
        foreach (var url in urls ?? System.Array.Empty<string>())
        {
            if (string.IsNullOrWhiteSpace(url) || list.Count >= 6) continue;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out _)) continue;
            list.Add(url.Trim());
        }

        if (list.Count == 0)
        {
            ShotsPanel.Visibility = Visibility.Collapsed;
            ShotsEmpty.Visibility = Visibility.Visible;
            return;
        }

        foreach (var url in list)
        {
            var image = new Image
            {
                Width = 320,
                Height = 180,
                Stretch = Microsoft.UI.Xaml.Media.Stretch.UniformToFill,
                Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage
                {
                    UriSource = new Uri(url),
                    DecodePixelWidth = 480
                }
            };

            ShotsStrip.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(Tokens.RadiusButton),
                Child = image
            });
        }

        ShotsEmpty.Visibility = Visibility.Collapsed;
        ShotsPanel.Visibility = Visibility.Visible;
    }
}
