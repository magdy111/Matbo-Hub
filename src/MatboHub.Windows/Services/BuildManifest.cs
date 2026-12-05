using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using MatboHub.Models;

namespace MatboHub.Services;

/// <summary>
/// Reads a project's hubbuild.json, and when there is none, offers the .NET default instead
/// of guessing at anything else. The manifest is the whole contract: it says how to build
/// and what to take, so nothing here has to recognise a project type.
/// </summary>
public static class BuildManifest
{
    public const string FileName = "hubbuild.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly Regex IdPattern = new("^[a-z0-9][a-z0-9-]{0,40}$", RegexOptions.Compiled);

    private sealed class ManifestDto
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? Description { get; set; }
        public string? Icon { get; set; }
        public string? Version { get; set; }
        public string? Build { get; set; }
        public string? WorkingDirectory { get; set; }
        public string? Output { get; set; }
        public string? Exe { get; set; }
        public bool? LaunchAfterInstall { get; set; }
    }

    public static (BuildProject? Project, string Error) Read(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            return (null, "That folder is not there");
        }

        var root = Path.GetFullPath(folder);
        var manifest = Path.Combine(root, FileName);

        return File.Exists(manifest) ? ReadManifest(root, manifest) : ReadDotNetDefault(root);
    }

    private static (BuildProject?, string) ReadManifest(string root, string manifestPath)
    {
        ManifestDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<ManifestDto>(File.ReadAllText(manifestPath), Options);
        }
        catch (Exception ex)
        {
            return (null, $"{FileName} could not be read: {ex.Message}");
        }

        if (dto is null) return (null, $"{FileName} is empty");

        var id = (dto.Id ?? "").Trim().ToLowerInvariant();
        if (!IdPattern.IsMatch(id))
        {
            return (null, "The id in hubbuild.json must be lowercase letters, digits and dashes, up to 41 characters");
        }

        var refused = BuilderRules.CheckBuildableId(id);
        if (refused is not null) return (null, refused);

        var versionText = (dto.Version ?? "").Trim();
        if (versionText.Length > 0 && !string.Equals(versionText, "exe", StringComparison.OrdinalIgnoreCase))
        {
            var badVersion = BuilderRules.CheckVersion(versionText);
            if (badVersion is not null) return (null, "The version in hubbuild.json is not usable. " + badVersion);
        }

        var build = (dto.Build ?? "").Trim();
        if (build.Length == 0) return (null, "hubbuild.json does not say how to build the project (\"build\")");

        var output = (dto.Output ?? "").Trim();
        if (output.Length == 0) return (null, "hubbuild.json does not say what to take from the build (\"output\")");

        var project = new BuildProject
        {
            Folder = root,
            Id = id,
            Name = string.IsNullOrWhiteSpace(dto.Name) ? id : dto.Name!.Trim(),
            Description = (dto.Description ?? "").Trim(),
            IconPath = Resolve(root, dto.Icon),
            Version = (dto.Version ?? "").Trim(),
            BuildCommand = build,
            WorkingDirectory = Resolve(root, dto.WorkingDirectory) is { Length: > 0 } work ? work : root,
            OutputDirectory = Resolve(root, output),
            ExeName = (dto.Exe ?? "").Trim(),
            LaunchAfterInstall = dto.LaunchAfterInstall ?? true,
            AddedAt = DateTimeOffset.Now.ToString("o")
        };

        if (!Directory.Exists(project.OutputDirectory))
        {
            // Not an error: the folder is created by the build itself.
            Log.Info($"Builder: {id} output folder does not exist yet, the build is expected to make it");
        }

        return (project, "");
    }

    /// <summary>
    /// A .NET project needs no manifest: dotnet publish with the right arguments is the whole
    /// recipe, and it covers WinUI 3, WPF, console and web apps with the same command.
    /// </summary>
    private static (BuildProject?, string) ReadDotNetDefault(string root)
    {
        var candidates = Directory.EnumerateFiles(root, "*.csproj", SearchOption.TopDirectoryOnly).ToList();
        if (candidates.Count == 0)
        {
            candidates = Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories)
                .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") &&
                            !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
                .Take(2)
                .ToList();
        }

        if (candidates.Count == 0)
        {
            return (null, $"This folder has no {FileName} and no .NET project (.csproj) in it");
        }

        if (candidates.Count > 1)
        {
            return (null, $"This folder has more than one .csproj, so it needs a {FileName} that says which one to build");
        }

        var csproj = candidates[0];
        var projectRoot = Path.GetDirectoryName(csproj) ?? root;
        var stem = Path.GetFileNameWithoutExtension(csproj);
        var slug = Slug(stem);
        var refusedId = BuilderRules.CheckBuildableId(slug);
        if (refusedId is not null)
        {
            return (null, refusedId.Replace($"in {FileName}", $"in a {FileName} next to the project"));
        }

        var projectVersion = ReadVersionFromProject(csproj);
        var badProjectVersion = BuilderRules.CheckVersion(projectVersion);
        if (badProjectVersion is not null)
        {
            return (null, $"The version in {Path.GetFileName(csproj)} is not usable. " + badProjectVersion);
        }
        var output = Path.Combine(projectRoot, ".hubbuild", "publish");

        var project = new BuildProject
        {
            Folder = projectRoot,
            Id = slug,
            Name = stem,
            Description = "",
            Version = projectVersion,
            BuildCommand = $"dotnet publish \"{csproj}\" -c Release -o \"{output}\"",
            WorkingDirectory = projectRoot,
            OutputDirectory = output,
            ExeName = ReadAssemblyName(csproj, stem) + ".exe",
            Framework = ReadFramework(csproj),
            LaunchAfterInstall = true,
            UsedDotNetDefault = true,
            AddedAt = DateTimeOffset.Now.ToString("o")
        };

        return (project, "");
    }

    private static string Resolve(string root, string? value)
    {
        var text = (value ?? "").Trim();
        if (text.Length == 0) return "";
        return Path.IsPathRooted(text) ? Path.GetFullPath(text) : Path.GetFullPath(Path.Combine(root, text));
    }

    private static string Slug(string text)
    {
        var lower = text.ToLowerInvariant();
        var chars = lower.Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        var slug = new string(chars).Trim('-');
        while (slug.Contains("--")) slug = slug.Replace("--", "-");
        if (slug.Length == 0) slug = "app";
        return slug.Length > 41 ? slug[..41].Trim('-') : slug;
    }

    private static string ReadVersionFromProject(string csproj)
    {
        try
        {
            var text = File.ReadAllText(csproj);
            var match = Regex.Match(text, @"<Version>\s*([^<\s]+)\s*</Version>");
            if (match.Success) return match.Groups[1].Value;

            var prefix = Regex.Match(text, @"<VersionPrefix>\s*([^<\s]+)\s*</VersionPrefix>");
            if (prefix.Success) return prefix.Groups[1].Value;

            return "0.1.0";
        }
        catch (Exception ex)
        {
            Log.Warn($"Builder: could not read the version from {csproj} ({ex.Message})");
            return "0.1.0";
        }
    }

    /// <summary>net8.0-windows10.0.22621.0 becomes "8", which is all the row needs to show.</summary>
    private static string ReadFramework(string csproj)
    {
        try
        {
            var text = File.ReadAllText(csproj);
            var match = Regex.Match(text, @"<TargetFramework[s]?>\s*([^<\s]+)\s*</TargetFramework");
            if (!match.Success) return "";

            var framework = match.Groups[1].Value;
            var number = Regex.Match(framework, @"net(\d+(?:\.\d+)?)");
            return number.Success ? number.Groups[1].Value : framework;
        }
        catch (Exception)
        {
            return "";
        }
    }

    private static string ReadAssemblyName(string csproj, string fallback)
    {
        try
        {
            var text = File.ReadAllText(csproj);
            var match = Regex.Match(text, @"<AssemblyName>\s*([^<\s]+)\s*</AssemblyName>");
            return match.Success ? match.Groups[1].Value : fallback;
        }
        catch (Exception)
        {
            return fallback;
        }
    }
}
