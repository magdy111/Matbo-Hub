using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Matbo.Design;
using MatboHub.Services;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace MatboHub.Pages;

/// <summary>
/// The licences of what this build actually carries. The list is licenses.json, written at
/// build time from the packages MatboHub.deps.json references and each package's own nuspec
/// (tools/licenses/build.mjs), so it cannot drift from what ships. The page is built in code,
/// with the same tokens and styles as the other pages, and holds no list of its own.
/// </summary>
public sealed class LicensesPage : Page
{
    private sealed class Entry
    {
        public string Id { get; set; } = "";
        public string Version { get; set; } = "";
        public string Authors { get; set; } = "";
        public string Copyright { get; set; } = "";
        public string ProjectUrl { get; set; } = "";
        public string License { get; set; } = "";
        public string Text { get; set; } = "";
    }

    private sealed class FileShape
    {
        public List<Entry> Packages { get; set; } = new();
    }

    public LicensesPage()
    {
        FlowDirection = Localization.Direction;

        var stack = new StackPanel
        {
            Spacing = Tokens.SpaceM,
            MaxWidth = 1000,
            HorizontalAlignment = HorizontalAlignment.Left
        };

        var back = new Button
        {
            Content = Localization.T("licenses.back"),
            Background = null,
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        back.Click += (_, _) => App.Main?.ShowSettings();
        stack.Children.Add(back);

        stack.Children.Add(new TextBlock
        {
            Text = Localization.T("licenses.title"),
            FontSize = Tokens.TypeHeadlineSize,
            FontWeight = Tokens.TypeHeadlineFontWeight,
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(Paragraph(Localization.T("licenses.own")));
        stack.Children.Add(Paragraph(Localization.T("licenses.intro")));
        stack.Children.Add(Paragraph(Localization.T("licenses.runtime")));

        var entries = Read(out var problem);
        if (entries.Count == 0)
        {
            stack.Children.Add(Paragraph(Localization.T("licenses.missing") + (problem.Length > 0 ? " (" + problem + ")" : "")));
        }

        foreach (var entry in entries)
        {
            stack.Children.Add(Row(entry));
        }

        Content = new ScrollViewer
        {
            Padding = new Thickness(24, 20, 24, 24),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Disabled,
            Content = stack
        };
    }

    private static TextBlock Paragraph(string text) => new()
    {
        Text = text,
        FontSize = Tokens.TypeBodySize,
        TextWrapping = TextWrapping.Wrap,
        Opacity = 0.85,
        IsTextSelectionEnabled = true
    };

    private static FrameworkElement Row(Entry entry)
    {
        var header = new StackPanel { Spacing = Tokens.SpaceXs };
        header.Children.Add(new TextBlock
        {
            Text = entry.Id + " " + entry.Version,
            FontSize = Tokens.TypeTitleSize,
            FontWeight = Tokens.TypeTitleFontWeight,
            TextWrapping = TextWrapping.Wrap
        });

        var line = entry.License;
        if (!string.IsNullOrWhiteSpace(entry.Copyright)) line += "  ·  " + entry.Copyright.Trim();
        header.Children.Add(new TextBlock
        {
            Text = line,
            FontSize = Tokens.TypeCaptionSize,
            Opacity = 0.7,
            TextWrapping = TextWrapping.Wrap
        });

        var body = new StackPanel { Spacing = Tokens.SpaceS };
        if (!string.IsNullOrWhiteSpace(entry.ProjectUrl))
        {
            body.Children.Add(new TextBlock
            {
                Text = entry.ProjectUrl,
                FontSize = Tokens.TypeCaptionSize,
                Opacity = 0.7,
                IsTextSelectionEnabled = true,
                TextWrapping = TextWrapping.Wrap
            });
        }

        // The text is long, so it is put on the page only when the row is opened.
        var expander = new Expander
        {
            Header = header,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = body
        };
        var filled = false;
        expander.Expanding += (_, _) =>
        {
            if (filled) return;
            filled = true;
            body.Children.Add(new TextBlock
            {
                Text = entry.Text,
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
                FontSize = Tokens.TypeCaptionSize,
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true,
                FlowDirection = FlowDirection.LeftToRight
            });
        };
        return expander;
    }

    private static List<Entry> Read(out string problem)
    {
        problem = "";
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "licenses.json");
            if (!File.Exists(path))
            {
                problem = "licenses.json";
                return new List<Entry>();
            }

            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var file = JsonSerializer.Deserialize<FileShape>(File.ReadAllText(path), options);
            return file?.Packages ?? new List<Entry>();
        }
        catch (Exception ex)
        {
            Log.Warn($"Licenses: the list could not be read ({ex.Message})");
            problem = "read error";
            return new List<Entry>();
        }
    }
}
