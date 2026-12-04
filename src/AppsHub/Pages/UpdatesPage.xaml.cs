using System;
using System.Collections.ObjectModel;
using AppsHub.Models;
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
        StatusText.Text = state == Services.CheckState.Checking ? "Checking..." : App.Updates.StatusText;

        var last = App.Updates.LastChecked;
        LastCheckedText.Text = last is null
            ? "Never checked"
            : $"Last checked {last.Value:HH:mm:ss}";

        if (state == Services.CheckState.NoSource)
        {
            SourceBar.IsOpen = true;
            SourceBar.Severity = InfoBarSeverity.Warning;
            SourceBar.Title = "Nothing to check yet";
            SourceBar.Message = "No app in the list has a repository configured yet.";
            SourceAction.Visibility = Visibility.Collapsed;
        }
        else if (state == Services.CheckState.Failed)
        {
            SourceBar.IsOpen = true;
            SourceBar.Severity = InfoBarSeverity.Error;
            SourceBar.Title = "Could not reach the update source";
            SourceBar.Message = "Check the repository name in the app list, then try again.";
            SourceAction.Visibility = Visibility.Collapsed;
        }
        else
        {
            SourceBar.IsOpen = false;
        }

        EmptyText.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Busy.Visibility = state == Services.CheckState.Checking ? Visibility.Visible : Visibility.Collapsed;
        CheckButton.IsEnabled = state != Services.CheckState.Checking;
    }

    private async void CheckButton_Click(object sender, RoutedEventArgs e)
    {
        await App.Updates.CheckAsync();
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
}
