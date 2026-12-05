using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MatboHub.Models;

namespace MatboHub.Services;

/// <summary>
/// The Builder's own state, all of it in the user's profile: the list of projects, the
/// staging folder per build, the log of each build, and the last failure.
/// </summary>
public static class BuildStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static string Root => Path.Combine(Log.DataDirectory, "builds");

    private static string ProjectsFile => Path.Combine(Root, "projects.json");

    private static string FailureFile => Path.Combine(Root, "last-failure.json");

    public static string StagingFolder(string id, string version) => Path.Combine(Root, id, version);

    public static string LogPathFor(string id, string version) =>
        Path.Combine(StagingFolder(id, version), "build.log");

    public static List<BuildProject> Projects() => ReadProjects(out _);

    private static List<BuildProject> ReadProjects(out bool ok)
    {
        ok = StateFile.TryReadList<BuildProject>(ProjectsFile, Options, "the project list", out var list);
        return list;
    }

    public static void SaveProjects(IEnumerable<BuildProject> projects)
    {
        try
        {
            Directory.CreateDirectory(Root);
            var list = projects.ToList();
            SafeFile.WriteAll(ProjectsFile, JsonSerializer.Serialize(list, Options));
        }
        catch (Exception ex)
        {
            Log.Error("Builder: the project list could not be saved", ex);
        }
    }

    /// <summary>Adds a project, or replaces the one with the same id.</summary>
    public static void AddOrUpdate(BuildProject project)
    {
        var all = ReadProjects(out var ok);
        if (!ok) return;

        var index = all.FindIndex(p => string.Equals(p.Id, project.Id, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            all[index] = project;
        }
        else
        {
            all.Add(project);
        }

        SaveProjects(all);
    }

    public static void Remove(string id)
    {
        var all = ReadProjects(out var ok);
        if (!ok) return;

        all.RemoveAll(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        SaveProjects(all);
    }

    /// <summary>
    /// After a good build: older builds of the same app lose their zip and log (the newest three
    /// stay), and unpacked dropped projects that no project in the list uses are removed.
    /// </summary>
    public static void Prune(string id, string currentVersion)
    {
        try
        {
            var appFolder = Path.Combine(Root, id);
            if (Directory.Exists(appFolder))
            {
                var names = Directory.GetDirectories(appFolder).Select(d => Path.GetFileName(d)).Where(n => n is not null).Select(n => n!).ToList();
                foreach (var name in BuilderRules.VersionsToPrune(names, new[] { currentVersion }, 3))
                {
                    try { Directory.Delete(Path.Combine(appFolder, name), true); }
                    catch (Exception ex) { Log.Warn($"Builder: could not remove the old build {id} {name} ({ex.Message})"); }
                }
            }

            var staging = Path.Combine(Root, "_staging");
            if (Directory.Exists(staging))
            {
                var ok = StateFile.TryReadList<BuildProject>(ProjectsFile, Options, "the project list", out var projects);
                if (!ok) return;

                foreach (var folder in BuilderRules.StagingToPrune(Directory.GetDirectories(staging), projects.Select(p => p.Folder)))
                {
                    try { Directory.Delete(folder, true); }
                    catch (Exception ex) { Log.Warn($"Builder: could not remove {folder} ({ex.Message})"); }
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Builder: the old builds could not be tidied ({ex.Message})");
        }
    }

    public static BuildFailure? LastFailure()
    {
        try
        {
            if (!File.Exists(FailureFile)) return null;
            return JsonSerializer.Deserialize<BuildFailure>(File.ReadAllText(FailureFile), Options);
        }
        catch (Exception ex)
        {
            Log.Warn($"Builder: the last failure could not be read ({ex.Message})");
            return null;
        }
    }

    public static void SaveFailure(BuildFailure failure)
    {
        try
        {
            Directory.CreateDirectory(Root);
            SafeFile.WriteAll(FailureFile, JsonSerializer.Serialize(failure, Options));
        }
        catch (Exception ex)
        {
            Log.Warn($"Builder: the failure could not be written ({ex.Message})");
        }
    }

    public static void ClearFailure()
    {
        try
        {
            if (File.Exists(FailureFile)) File.Delete(FailureFile);
        }
        catch (Exception ex)
        {
            Log.Warn($"Builder: the failure record could not be cleared ({ex.Message})");
        }
    }
}
