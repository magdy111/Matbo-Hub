using System;
using Matbo.Design;
using System.Collections.Generic;
using System.Linq;
using MatboHub.Models;
using MatboHub.Services;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace MatboHub.Pages;

/// <summary>
/// The blocks that fill the space under the app list: what is waiting to be installed, or what
/// landed on this machine most recently, and the one first-run line that says how to add an app.
/// Both are built from what the Hub actually knows; when there is nothing true to show, nothing
/// is drawn.
/// </summary>
internal static class HomeSections
{
    public static FrameworkElement? Recent(IReadOnlyList<AppRow> rows, Action<AppRow> open)
    {
        var waiting = rows.Where(r => r.HasUpdate).Take(3).ToList();
        if (waiting.Count > 0)
        {
            var lines = new List<FrameworkElement>();
            foreach (var row in waiting)
            {
                var text = string.Format(Localization.T("home.recent.row"), row.InstalledVersion, row.AvailableVersion);
                var line = Line(row.Title, text, row);
                var captured = row;
                line.PointerPressed += (_, _) => open(captured);
                lines.Add(line);
            }

            return Block(Localization.T("home.recent"), Localization.T("home.recent.sub"), lines);
        }

        var installed = InstalledStore.Load();
        if (installed.Count == 0) return null;

        var recent = new List<FrameworkElement>();
        foreach (var pair in installed.OrderByDescending(p => p.Value.InstalledAt ?? DateTimeOffset.MinValue).Take(3))
        {
            var row = rows.FirstOrDefault(r => string.Equals(r.Id, pair.Key, StringComparison.OrdinalIgnoreCase));
            var when = pair.Value.InstalledAt is { } at
                ? string.Format(Localization.T("home.recent.installedon"), at.LocalDateTime.ToString("yyyy-MM-dd"))
                : pair.Value.Version;

            var line = Line(InstalledAppsService.DisplayName(pair.Key), when, row);
            if (row is not null)
            {
                var captured = row;
                line.PointerPressed += (_, _) => open(captured);
            }

            recent.Add(line);
        }

        if (recent.Count == 0) return null;
        return Block(Localization.T("home.installed"), Localization.T("home.installed.sub"), recent);
    }

    /// <summary>
    /// The one first-run line: shown once, on the first start with no app on the machine, and
    /// never again. It is written as seen the moment it is drawn, so it cannot come back.
    /// </summary>
    public static FrameworkElement? FirstRunHint(Action openApps)
    {
        var settings = SettingsStore.Load();
        if (settings.FirstRunHintSeen) return null;
        if (InstalledStore.Load().Count > 0) return null;

        settings.FirstRunHintSeen = true;
        SettingsStore.Save(settings);

        var border = new Border
        {
            CornerRadius = new CornerRadius(Tokens.RadiusCard),
            BorderThickness = new Thickness(1),
            Padding = Tokens.CardPadding,
            Margin = Tokens.MarginTopL,
            Background = AppCard.Background(),
            BorderBrush = AppCard.Stroke()
        };

        var grid = new Grid { ColumnSpacing = Tokens.SpaceL };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(Tokens.RadiusButton),
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0xED, 0xEF, 0xF2)),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new FontIcon
            {
                Glyph = "\uE896",
                FontSize = Tokens.IconS,
                Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x3C, 0x4A, 0x5A))
            }
        };
        Grid.SetColumn(icon, 0);
        grid.Children.Add(icon);

        var text = new StackPanel { Spacing = Tokens.SpaceXs, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = Localization.T("firstrun.title"),
            FontSize = Tokens.TypeTitleSize,
            FontWeight = Tokens.TypeTitleFontWeight
        });
        text.Children.Add(new TextBlock
        {
            Text = Localization.T("firstrun.body"),
            FontSize = Tokens.TypeCaptionSize,
            Opacity = 0.72,
            TextWrapping = TextWrapping.Wrap
        });
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var button = new Button
        {
            Content = Localization.T("firstrun.open"),
            VerticalAlignment = VerticalAlignment.Center
        };
        button.Click += (_, _) => openApps();
        Grid.SetColumn(button, 2);
        grid.Children.Add(button);

        border.Child = grid;
        return border;
    }

    private static FrameworkElement Line(string title, string detail, AppRow? row)
    {
        var border = new Border
        {
            CornerRadius = new CornerRadius(Tokens.RadiusSmall),
            Padding = Tokens.ControlPadding,
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0))
        };

        var grid = new Grid { ColumnSpacing = Tokens.SpaceM };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var glyph = new FontIcon
        {
            Glyph = row?.HasUpdate == true ? "\uE895" : "\uE73E",
            FontSize = Tokens.IconS,
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0.75
        };
        Grid.SetColumn(glyph, 0);
        grid.Children.Add(glyph);

        var text = new StackPanel { Spacing = Tokens.SpaceXs, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = title, FontSize = Tokens.TypeTitleSize, FontWeight = Tokens.TypeTitleFontWeight });
        text.Children.Add(new TextBlock
        {
            Text = detail,
            FontSize = Tokens.TypeCaptionSize,
            Opacity = 0.7,
            TextWrapping = TextWrapping.Wrap
        });
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        border.Child = grid;
        if (row is not null) Motion.Lift(border, 1.004, 1);
        return border;
    }

    private static FrameworkElement Block(string title, string subtitle, List<FrameworkElement> lines)
    {
        var border = new Border
        {
            CornerRadius = new CornerRadius(Tokens.RadiusCard),
            BorderThickness = new Thickness(1),
            Padding = Tokens.CardPadding,
            Margin = Tokens.MarginTopXl,
            Background = AppCard.Background(),
            BorderBrush = AppCard.Stroke()
        };

        var stack = new StackPanel { Spacing = Tokens.SpaceXs };
        stack.Children.Add(new TextBlock { Text = title, FontSize = Tokens.TypeTitleSize, FontWeight = Tokens.TypeTitleFontWeight });
        stack.Children.Add(new TextBlock
        {
            Text = subtitle,
            FontSize = Tokens.TypeCaptionSize,
            Opacity = 0.7,
            Margin = new Thickness(0, 0, 0, Tokens.SpaceS)
        });

        foreach (var line in lines) stack.Children.Add(line);

        border.Child = stack;
        return border;
    }
}
