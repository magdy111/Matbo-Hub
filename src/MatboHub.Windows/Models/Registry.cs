using System.Collections.Generic;

namespace MatboHub.Models;

public sealed class RegistryEntry
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Glyph { get; init; } = "\uE7B8";
    public string Repo { get; init; } = "";
    public string Notes { get; init; } = "";

    /// <summary>
    /// What kind of app this is, in the Store's sense: the word under the name on the app page.
    /// Part of the app's own record here, not something read from anywhere else.
    /// </summary>
    public string Category { get; init; } = "";

    /// <summary>The same word in Arabic.</summary>
    public string CategoryAr { get; init; } = "";

    /// <summary>
    /// The folder this app keeps its own data in, under the user's LocalAppData. Used when the
    /// app is removed and he asks for its data to go too. Empty means the app keeps none.
    /// </summary>
    public string DataFolder { get; init; } = "";

    public bool HasRepo => !string.IsNullOrWhiteSpace(Repo);
}

/// <summary>
/// The app list, compiled into the Hub. Each entry names its GitHub repository and the
/// Hub reads that repository's catalog file, which the release workflows write.
/// </summary>
public static class AppRegistry
{
    public static IReadOnlyList<RegistryEntry> All { get; } = new[]
    {
        new RegistryEntry
        {
            Id = "video-assets",
            Name = "Video Assets",
            Description = "A project folder, scene by scene, with a note and the script beside the frames, favourites, and the shots you already used.",
            Glyph = "\uE714",
            Repo = "magdy111/MatboHub",
            DataFolder = "VideoAssets",
            Category = "Video",
            CategoryAr = "فيديو",
            Notes = "The first real Windows app. Installs to Program Files\\MatboHub\\apps\\video-assets."
        },
        new RegistryEntry
        {
            Id = "project-archiver",
            Name = "Project Archiver",
            Description = "Archive finished projects and the media they use, then restore them later.",
            Glyph = "\uE7B8",
            Repo = "magdy111/MatboHub",
            Category = "Utilities",
            CategoryAr = "أدوات",
            Notes = "Public repository, created by the user on 2026-12-04. No Windows build yet."
        },
        new RegistryEntry
        {
            Id = "transfer",
            Name = "Transfer",
            Description = "Copy files and folders with a queue that resumes, verifies every file, and asks before it fixes anything.",
            Glyph = "\uE8AB",
            Repo = "magdy111/MatboHub",
            Category = "Files",
            CategoryAr = "ملفات",
            Notes = "Installs to Program Files\\MatboHub\\apps\\transfer."
        },
        new RegistryEntry
        {
            Id = "matbo-hub",
            Name = "MatboHub",
            Description = "The hub itself. Keep it current and it keeps everything else current.",
            Glyph = "\uE80F",
            Repo = "magdy111/MatboHub",
            Category = "Utilities",
            CategoryAr = "أدوات",
            Notes = "The Hub releases live in the same repository as Project Archiver, one release per app version."
        }
    };
}
