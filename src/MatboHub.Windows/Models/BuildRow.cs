using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace MatboHub.Models;

/// <summary>
/// One row on the Builder page, with everything the template binds already decided, so the
/// page never needs a converter.
/// </summary>
public sealed class BuildRow
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Detail { get; set; } = "";

    public string IconGlyph { get; set; } = "\uE7B8";
    public Brush IconBackground { get; set; } = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0, 95, 184));

    public string StatusText { get; set; } = "";
    public string StatusGlyph { get; set; } = "";
    public Visibility StatusGlyphVisibility { get; set; } = Visibility.Collapsed;
    public Brush StatusBrush { get; set; } = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 96, 96, 96));

    public string TimeText { get; set; } = "";
    public string SubText { get; set; } = "";

    public string LogButtonText { get; set; } = "View log";
    public string RebuildText { get; set; } = "Rebuild";
    public string BuildText { get; set; } = "Build";
    public Visibility LogButtonVisibility { get; set; } = Visibility.Visible;
    public Visibility RebuildVisibility { get; set; } = Visibility.Visible;
    public Visibility BuildVisibility { get; set; } = Visibility.Collapsed;
    public bool ButtonsEnabled { get; set; } = true;
}
