using System;
using System.Diagnostics;
using System.IO;
using MatboHub.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace MatboHub.Pages;

public sealed partial class SentPage : Page
{
    public SentPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Localization.Apply(this);
        LogPathText.Text = $"Log file: {Path.Combine(Log.LogDirectory, "hub.log")}";
    }

    private void OpenLogs_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(Log.LogDirectory);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{Log.LogDirectory}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log.Error("Could not open the logs folder", ex);
        }
    }
}
