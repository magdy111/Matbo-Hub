namespace MatboHub.Services;

/// <summary>
/// What this build is and which machine it is running on. One build ships to everyone now, so
/// "is this the owner's machine" is answered at run time from the same identity check the
/// Builder uses, and not by anything a person can change in settings.
/// </summary>
public static class BuildInfo
{
    private static bool? _owner;

    /// <summary>
    /// True on the owner's own machine. One build ships to everyone, so this is decided when
    /// the app runs, from the same identity check the Builder uses: the unlock file, or the
    /// marker matching on two of the three identity parts. His machine updates itself and
    /// reports privately; every other machine checks for updates only when asked.
    /// </summary>
    public static bool IsOwnerMachine
    {
        get
        {
            if (_owner is null)
            {
                try { _owner = BuilderGate.IsUnlocked(); }
                catch { _owner = false; }
            }

            return _owner.Value;
        }
    }

    /// <summary>Every machine that is not the owner's. The update code reads this name.</summary>
    public static bool IsPublic => !IsOwnerMachine;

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
