using System;

namespace MatboHub.Services;

/// <summary>
/// The little bit of state the shell and the pages share: what is typed in the search box.
/// </summary>
public static class ShellState
{
    public static string Query { get; set; } = "";

    public static event EventHandler? Changed;

    public static void RaiseChanged() => Changed?.Invoke(null, EventArgs.Empty);

    /// <summary>
    /// A word from the box finds an app by its name, by what it does, and by what its last
    /// release says changed. Every field after the title is optional and an empty one is skipped.
    /// </summary>
    public static bool Matches(string title, params string?[] fields)
    {
        if (string.IsNullOrWhiteSpace(Query)) return true;

        var query = Query.Trim();
        if (title.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;

        foreach (var field in fields)
        {
            if (!string.IsNullOrEmpty(field) && field.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
