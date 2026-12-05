namespace MatboHub.Services;

/// <summary>
/// What this build is. One build ships to everyone; the options that depend on the machine are
/// decided when the app runs, from the same check the Builder uses.
/// </summary>
public static class BuildInfo
{
    private static bool? _open;

    /// <summary>
    /// True when the machine check passes: the unlock file exists, or the marker matches on two
    /// of the three identity parts. Background update checks and private reports run only then;
    /// every other machine checks for updates only when asked.
    /// </summary>
    public static bool IsGateOpen
    {
        get
        {
            if (_open is null)
            {
                try { _open = BuilderGate.IsUnlocked(); }
                catch { _open = false; }
            }

            return _open.Value;
        }
    }

    /// <summary>The opposite of the machine check. The update code reads this name.</summary>
    public static bool IsPublic => !IsGateOpen;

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
