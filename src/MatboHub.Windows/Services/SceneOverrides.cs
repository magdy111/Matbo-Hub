using System;
using System.Collections.Generic;

namespace MatboHub.Services;

/// <summary>
/// A scene's "favourite" and "used" flags can be changed in two places: in the Video Assets app
/// and in the Premiere panel. The panel's changes are kept here as overrides on top of what the
/// app says, and an override is dropped the moment the app changes its own value, so whichever
/// side changed last wins, in both directions.
///
/// Before this, the two were joined with "or", so a flag set on either side could never be
/// cleared from the other.
/// </summary>
public static class SceneOverrides
{
    public sealed class Override
    {
        public string Kind { get; set; } = "";
        public string Scene { get; set; } = "";
        public bool Value { get; set; }

        /// <summary>
        /// What the app said the last time the Hub looked. Empty until the first look after the
        /// panel's change. When the app's value moves away from it, the app changed it later.
        /// </summary>
        public bool? AppValueSeen { get; set; }
    }

    /// <summary>The panel changed a flag. Replaces an earlier override for the same scene.</summary>
    public static void Set(List<Override> overrides, string kind, string scene, bool value)
    {
        overrides.RemoveAll(o => Same(o, kind, scene));
        overrides.Add(new Override { Kind = kind, Scene = scene, Value = value, AppValueSeen = null });
    }

    /// <summary>The value to show, given what the app says now. May drop an override.</summary>
    public static bool Resolve(List<Override> overrides, string kind, string scene, bool appValue)
    {
        var found = overrides.Find(o => Same(o, kind, scene));
        if (found is null) return appValue;

        if (found.AppValueSeen is null)
        {
            found.AppValueSeen = appValue;
            return found.Value;
        }

        if (found.AppValueSeen.Value != appValue)
        {
            overrides.Remove(found);
            return appValue;
        }

        return found.Value;
    }

    private static bool Same(Override o, string kind, string scene) =>
        string.Equals(o.Kind, kind, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(o.Scene, scene, StringComparison.OrdinalIgnoreCase);
}
