using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using MatboHub.Models;

namespace MatboHub.Services;

public static class InstalledStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private static string FilePath => Path.Combine(Log.DataDirectory, "installed.json");

    public static Dictionary<string, InstalledApp> Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var json = File.ReadAllText(FilePath);
                var data = JsonSerializer.Deserialize<Dictionary<string, InstalledApp>>(json, Options);
                if (data is not null) return SafeFile.IgnoreCase(data);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Could not read installed.json", ex);
        }
        return new Dictionary<string, InstalledApp>(StringComparer.OrdinalIgnoreCase);
    }

    public static void Save(Dictionary<string, InstalledApp> data)
    {
        try
        {
            Directory.CreateDirectory(Log.DataDirectory);
            SafeFile.WriteAll(FilePath, JsonSerializer.Serialize(data, Options));
        }
        catch (Exception ex)
        {
            Log.Error("Could not write installed.json", ex);
        }
    }
}
