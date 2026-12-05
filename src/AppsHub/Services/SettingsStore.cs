using System;
using System.IO;
using System.Text.Json;

namespace AppsHub.Services;

public sealed class HubSettings
{
    public string PrimarySource { get; set; } = "";
    public string FallbackSource { get; set; } = "";
    public string Channel { get; set; } = "stable";
    public int CheckIntervalHours { get; set; } = 6;

    /// <summary>"en" or "ar". The interface switches in place and remembers the choice.</summary>
    public string Language { get; set; } = "en";

    /// <summary>The window comes back the size it was left, on the screen it opens on.</summary>
    public int WindowWidth { get; set; } = 1120;
    public int WindowHeight { get; set; } = 740;
    public bool WindowMaximized { get; set; }
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private static string FilePath => Path.Combine(Log.DataDirectory, "settings.json");

    public static HubSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var json = File.ReadAllText(FilePath);
                var loaded = JsonSerializer.Deserialize<HubSettings>(json, Options);
                if (loaded is not null)
                {
                    if (loaded.CheckIntervalHours < 1) loaded.CheckIntervalHours = 6;
                    if (string.IsNullOrWhiteSpace(loaded.Channel)) loaded.Channel = "stable";
                    return loaded;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Could not read settings, using defaults", ex);
        }
        return new HubSettings();
    }

    public static void Save(HubSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Log.DataDirectory);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, Options));
            Log.Info("Settings saved");
        }
        catch (Exception ex)
        {
            Log.Error("Could not save settings", ex);
        }
    }
}
