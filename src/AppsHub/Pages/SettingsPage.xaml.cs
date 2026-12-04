using System;
using System.Diagnostics;
using System.IO;
using AppsHub.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AppsHub.Pages;

public sealed partial class SettingsPage : Page
{
    public SettingsPage()
    {
        InitializeComponent();
        Load();
        VersionText.Text = "AppsHub 0.1.10 (M1 preview) · data folder: " + Log.DataDirectory;
    }

    private void Load()
    {
        var settings = SettingsStore.Load();
        PrimaryBox.Text = settings.PrimarySource;
        FallbackBox.Text = settings.FallbackSource;
        ChannelBox.SelectedIndex = string.Equals(settings.Channel, "beta", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        IntervalBox.Value = settings.CheckIntervalHours;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var settings = new HubSettings
        {
            PrimarySource = PrimaryBox.Text.Trim(),
            FallbackSource = FallbackBox.Text.Trim(),
            Channel = ChannelBox.SelectedIndex == 1 ? "beta" : "stable",
            CheckIntervalHours = double.IsNaN(IntervalBox.Value) ? 6 : (int)Math.Clamp(IntervalBox.Value, 1, 24)
        };

        SettingsStore.Save(settings);
        SavedBar.IsOpen = true;
    }

    private async void Check_Click(object sender, RoutedEventArgs e)
    {
        await App.Updates.CheckAsync();
    }

    private void OpenData_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(Log.DataDirectory);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{Log.DataDirectory}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log.Error("Could not open the data folder", ex);
        }
    }
}
