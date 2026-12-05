using System;

namespace AppsHub.Services;

/// <summary>
/// The little bit of state the shell and the pages share: what is typed in the search box.
/// </summary>
public static class ShellState
{
    public static string Query { get; set; } = "";

    public static event EventHandler? Changed;

    public static void RaiseChanged() => Changed?.Invoke(null, EventArgs.Empty);

    public static bool Matches(string title, string description)
    {
        if (string.IsNullOrWhiteSpace(Query)) return true;

        var query = Query.Trim();
        return title.Contains(query, StringComparison.OrdinalIgnoreCase)
            || description.Contains(query, StringComparison.OrdinalIgnoreCase);
    }
}
