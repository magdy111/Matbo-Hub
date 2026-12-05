using System;
using System.Text.Json.Nodes;

namespace MatboHub.Services;

/// <summary>
/// library.json carries an "updatedAt" stamp. Compared as plain text it differed on every pass,
/// so the file was rewritten (and logged as changed) each time. The stamp is left out of the comparison.
/// </summary>
public static class LibraryText
{
    public static bool SameContent(string existing, string fresh)
    {
        try
        {
            var a = JsonNode.Parse(existing)?.AsObject();
            var b = JsonNode.Parse(fresh)?.AsObject();
            if (a is null || b is null) return false;
            a.Remove("updatedAt"); b.Remove("updatedAt");
            return a.ToJsonString() == b.ToJsonString();
        }
        catch (Exception)
        {
            return false;
        }
    }
}
