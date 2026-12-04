using System.Collections.ObjectModel;
using AppsHub.Models;
using AppsHub.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AppsHub.Pages;

public sealed partial class AppsPage : Page
{
    private readonly ObservableCollection<AppRow> _rows = new();

    public AppsPage()
    {
        InitializeComponent();
        AppsList.ItemsSource = _rows;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        App.Updates.StateChanged += OnStateChanged;
        Refresh();

        // One line, shown once, when an update had to be put back: which version he is on now.
        var notice = HealthWatch.ReadNotice();
        if (!string.IsNullOrEmpty(notice))
        {
            StatusBar.Title = notice;
            StatusBar.Message = "";
            StatusBar.Severity = InfoBarSeverity.Warning;
            StatusBar.IsOpen = true;
            HealthWatch.ClearNotice();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        App.Updates.StateChanged -= OnStateChanged;
    }

    private void AppsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is AppRow row && !string.IsNullOrEmpty(row.Id))
        {
            Frame.Navigate(typeof(AppDetailPage), row.Id);
        }
    }

    private void OnStateChanged(object? sender, System.EventArgs e)
    {
        DispatcherQueue.TryEnqueue(Refresh);
    }

    private void Refresh()
    {
        _rows.Clear();
        foreach (var row in App.Updates.Rows) _rows.Add(row);

        StatusBar.Title = App.Updates.StatusText;
        StatusBar.Severity = App.Updates.State switch
        {
            Services.CheckState.Failed => InfoBarSeverity.Error,
            Services.CheckState.NoSource => InfoBarSeverity.Warning,
            Services.CheckState.Checking => InfoBarSeverity.Informational,
            _ => InfoBarSeverity.Success
        };
    }
}
