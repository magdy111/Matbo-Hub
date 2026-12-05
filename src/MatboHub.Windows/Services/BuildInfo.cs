namespace MatboHub.Services;

/// <summary>
/// Which of the two builds this is. One codebase, one switch, decided when the build is made
/// (dotnet publish -p:PublicBuild=true) and not by anything a person can change in settings.
/// The owner's build is the default and behaves exactly as before.
/// </summary>
public static class BuildInfo
{
#if PUBLIC_BUILD
    public const bool IsPublic = true;
#else
    public const bool IsPublic = false;
#endif

    /// <summary>The key this build reads in a catalog entry's downloads map.</summary>
    public const string Platform = "windows-x64";

    public static string FormatSize(long bytes)
    {
        if (bytes <= 0) return "-";
        string[] units = { "B", "KB", "MB", "GB" };
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return $"{value:0.#} {units[unit]}";
    }
}
