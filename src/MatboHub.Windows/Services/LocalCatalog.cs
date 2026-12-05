using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace MatboHub.Services;

/// <summary>An app the Builder made on this machine. It has no repository, so no update check.</summary>
public sealed class LocalApp
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string IconPath { get; set; } = "";
    public string Version { get; set; } = "";
    public string Folder { get; set; } = "";
    public string BuiltAt { get; set; } = "";
    public string Duration { get; set; } = "";

    /// <summary>Its own data folder under LocalAppData, if it keeps one.</summary>
    public string DataFolder { get; set; } = "";
}

/// <summary>
/// Built apps, kept next to the compiled-in registry rather than inside it, so a build never
/// touches anything that ships with the Hub.
/// </summary>
public static class LocalCatalog
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private static string File_ => Path.Combine(Log.DataDirectory, "local-catalog.json");

    public static List<LocalApp> All()
    {
        try
        {
            if (!System.IO.File.Exists(File_)) return new List<LocalApp>();
            var json = System.IO.File.ReadAllText(File_);
            return JsonSerializer.Deserialize<List<LocalApp>>(json, Options) ?? new List<LocalApp>();
        }
        catch (Exception ex)
        {
            Log.Warn($"Builder: the local catalog could not be read ({ex.Message})");
            return new List<LocalApp>();
        }
    }

    public static void Upsert(LocalApp app)
    {
        var all = All();
        var index = all.FindIndex(a => string.Equals(a.Id, app.Id, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            all[index] = app;
        }
        else
        {
            all.Add(app);
        }

        Save(all);
    }

    public static void Remove(string id)
    {
        var all = All();
        all.RemoveAll(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
        Save(all);
    }

    private static void Save(IEnumerable<LocalApp> apps)
    {
        try
        {
            Directory.CreateDirectory(Log.DataDirectory);
            System.IO.File.WriteAllText(File_, JsonSerializer.Serialize(apps.ToList(), Options));
        }
        catch (Exception ex)
        {
            Log.Error("Builder: the local catalog could not be saved", ex);
        }
    }
}
