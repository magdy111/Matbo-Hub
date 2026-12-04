using System.Collections.Generic;

namespace AppsHub.Models;

public sealed class RegistryEntry
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Glyph { get; init; } = "\uE7B8";
    public string Repo { get; init; } = "";
    public string Notes { get; init; } = "";

    public bool HasRepo => !string.IsNullOrWhiteSpace(Repo);
}

/// <summary>
/// The app list, compiled into the Hub. Each entry names its GitHub repository and the
/// Hub reads that repository's releases directly, so there is no catalog file to host.
/// The first entry has no Windows build yet; the second is the Hub updating itself.
/// </summary>
public static class AppRegistry
{
    public static IReadOnlyList<RegistryEntry> All { get; } = new[]
    {
        new RegistryEntry
        {
            Id = "project-archiver",
            Name = "Project Archiver",
            Description = "Archive finished projects and the media they use, then restore them later.",
            Glyph = "\uE7B8",
            Repo = "magdy111/project-archiver",
            Notes = "Public repository, created by the user on 2026-12-04. No Windows build yet."
        },
        new RegistryEntry
        {
            Id = "appshub",
            Name = "Apps Hub",
            Description = "The hub itself. Keep it current and it keeps everything else current.",
            Glyph = "\uE80F",
            Repo = "magdy111/project-archiver",
            Notes = "The Hub releases live in the same repository as Project Archiver, one release per app version."
        }
    };
}
