using System;
using System.Collections.ObjectModel;
using AppsHub.Models;
using AppsHub.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AppsHub.Pages;

public sealed partial class UpdatesPage : Page
{
    private readonly ObservableCollection<AppRow> _rows = new();

    public UpdatesPage()
    {
        InitializeComponent();
        UpdatesList.ItemsSource = _rows;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Localization.Apply(this);

        SourceBar.Title = Localization.T("updates.nosource");
        SourceBar.Message = Localization.T("updates.nosource.body");
        CheckBar.Title = Localization.T("updates.failed");
        OfflineBar.Title = Localization.T("updates.offline");
        OfflineBar.Message = Localization.T("updates.offline.body");

        App.Updates.StateChanged += OnStateChanged;
        Refresh();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        App.Updates.StateChanged -= OnStateChanged;
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        DispatcherQueue.TryEnqueue(Refresh);
    }

    private void Refresh()
    {
        _rows.Clear();
        foreach (var row in App.Updates.Rows) _rows.Add(row);

        var state = App.Updates.State;
        StatusText.Text = state == Services.CheckState.Checking
            ? Localization.T("updates.checking")
            : Localization.IsArabic
                ? App.Updates.UpdateCount > 0
                    ? string.Format(Localization.T("updates.count"), App.Updates.UpdateCount)
                    : state switch
                    {
                        Services.CheckState.Failed => Localization.T("updates.failedline"),
                        Services.CheckState.NoSource => Localization.T("updates.nosourceline"),
                        _ => Localization.T("updates.noupdates")
                    }
                : App.Updates.StatusText;

        var last = App.Updates.LastChecked;
        LastCheckedText.Text = last is null
            ? Localization.T("updates.never")
            : string.Format(Localization.T("updates.lastchecked"), last.Value.ToString("HH:mm:ss"));

        // Offline is not an error and never worded as one: it is the last good check, shown
        // with the time it happened, and it clears itself when a live answer comes back.
        var offline = App.Updates.IsOffline && state != Services.CheckState.Checking;
        OfflineBar.IsOpen = offline;

        if (offline)
        {
            SourceBar.IsOpen = false;
            CheckBar.IsOpen = false;

            var good = App.Updates.LastGoodCheck;
            OfflineBar.Title = good is null
                ? "Offline"
                : $"Offline, showing what was checked at {good.Value:HH:mm}";
            OfflineBar.Message = "Everything here comes from the last check that worked. The Hub tries again by itself.";
        }
        else if (state == Services.CheckState.NoSource)
        {
            CheckBar.IsOpen = false;
            SourceBar.IsOpen = true;
            SourceBar.Severity = InfoBarSeverity.Warning;
            SourceBar.Title = "Nothing to check yet";
            SourceBar.Message = "No app in the list has a repository configured yet.";
            SourceAction.Visibility = Visibility.Collapsed;
        }
        else if (state == Services.CheckState.Failed)
        {
            // Never a dead end: what happened, when we last knew something, and when the
            // Hub tries again. No mention of rate limits, because the Hub no longer asks
            // the API anything.
            SourceBar.IsOpen = false;
            CheckBar.IsOpen = true;
            CheckBar.Severity = InfoBarSeverity.Warning;

            var sentence = new System.Text.StringBuilder();
            if (last is not null)
            {
                sentence.Append($"Last checked at {last.Value:HH:mm}. ");
            }

            sentence.Append("Nothing is wrong with your install.");
            var next = App.Updates.NextCheckAt;
            if (next is not null)
            {
                sentence.Append($" Trying again at {next.Value:HH:mm}.");
            }

            CheckBar.Message = sentence.ToString();
        }
        else
        {
            SourceBar.IsOpen = false;
            CheckBar.IsOpen = false;
        }

        EmptyText.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Busy.Visibility = state == Services.CheckState.Checking ? Visibility.Visible : Visibility.Collapsed;
        CheckButton.IsEnabled = state != Services.CheckState.Checking;
    }

    private async void CheckButton_Click(object sender, RoutedEventArgs e)
    {
        await App.Updates.CheckAsync(force: true);
    }

    private void UpdatesList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is AppRow row && !string.IsNullOrEmpty(row.Id))
        {
            Frame.Navigate(typeof(AppDetailPage), row.Id);
        }
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        App.Main?.ShowSettings();
    }

    private async void OpenReleasePage_Click(object sender, RoutedEventArgs e)
    {
        var repo = FirstRepo();
        if (string.IsNullOrEmpty(repo)) return;

        var url = Services.ReleasesClient.LatestPageUrl(repo);

        try
        {
            await Windows.System.Launcher.LaunchUriAsync(new Uri(url));
        }
        catch (Exception ex)
        {
            Services.Log.Warn($"Could not open {url}: {ex.Message}");
        }
    }

    private static string FirstRepo()
    {
        foreach (var entry in AppRegistry.All)
        {
            if (entry.HasRepo) return entry.Repo;
        }

        return "";
    }
}
