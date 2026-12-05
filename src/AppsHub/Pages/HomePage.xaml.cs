using System;
using AppsHub.Models;
using AppsHub.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Text;

namespace AppsHub.Pages;

public sealed partial class HomePage : Page
{
    public HomePage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private bool _pointerInside;
    private bool _rebuildPending;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Localization.Apply(this);
        App.Updates.StateChanged += OnStateChanged;

        // The rows are rebuilt when a check lands. Doing that while the pointer is over the
        // list swaps the card under the cursor mid-hover and can move a click onto another
        // app, so the rebuild waits here until the pointer leaves.
        PointerEntered += (_, _) => _pointerInside = true;
        PointerExited += (_, _) =>
        {
            _pointerInside = false;
            if (!_rebuildPending) return;
            _rebuildPending = false;
            Build();
        };

        Build();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        App.Updates.StateChanged -= OnStateChanged;
    }

    private void OnStateChanged(object? sender, EventArgs e) => DispatcherQueue.TryEnqueue(() =>
    {
        if (_pointerInside)
        {
            _rebuildPending = true;
            return;
        }

        Build();
    });

    private void Build()
    {
        Body.Children.Clear();

        AppRow? featured = null;
        foreach (var row in App.Updates.Rows)
        {
            if (featured is null) featured = row;
        }

        if (featured is not null)
        {
            Body.Children.Add(Hero(featured));
        }

        Body.Children.Add(SectionHead(Localization.T("home.yourapps"), Localization.T("home.seeall"), () => Open("apps")));
        Body.Children.Add(Cards());

        Body.Children.Add(Strip());

        if (BuilderGate.IsUnlocked())
        {
            Body.Children.Add(SectionHead(Localization.T("home.buildtitle"), Localization.T("home.openbuilder"),
                () => App.Main?.ShowBuilder()));
            Body.Children.Add(BuilderCard());
        }
    }

    private void Open(string tag)
    {
        if (tag == "apps") App.Main?.ShowApps();
    }

    private void OpenApp(AppRow row)
    {
        if (!string.IsNullOrEmpty(row.Id)) Frame.Navigate(typeof(AppDetailPage), row.Id);
    }

    private FrameworkElement Hero(AppRow row)
    {
        var gradient = new LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0, 0),
            EndPoint = new Windows.Foundation.Point(1, 0.6)
        };
        gradient.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(255, 0xB8, 0x4A, 0x1B), Offset = 0 });
        gradient.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(255, 0xD8, 0x62, 0x2A), Offset = 0.5 });
        gradient.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(255, 0xE8, 0x8B, 0x4E), Offset = 1 });

        var border = new Border
        {
            CornerRadius = new CornerRadius(8),
            Height = 190,
            Background = gradient,
            Padding = new Thickness(30, 0, 30, 0)
        };

        var grid = new Grid { ColumnSpacing = 24 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 6 };
        text.Children.Add(new TextBlock
        {
            Text = Localization.T("home.featured").ToUpperInvariant(),
            FontSize = 10.5,
            CharacterSpacing = 120,
            Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
            Opacity = 0.85
        });
        text.Children.Add(new TextBlock
        {
            Text = row.Title,
            FontSize = 25,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
            TextWrapping = TextWrapping.Wrap
        });
        text.Children.Add(new TextBlock
        {
            Text = row.Description,
            FontSize = 12.5,
            MaxWidth = 470,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
            Opacity = 0.93
        });

        var action = new Button
        {
            Content = AppCard.ActionLabel(row),
            Background = new SolidColorBrush(Microsoft.UI.Colors.White),
            Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0xA8, 0x40, 0x1A)),
            BorderThickness = new Thickness(0),
            Margin = new Thickness(0, 8, 0, 0),
            MinWidth = 96
        };
        action.Click += (_, _) => OpenApp(row);
        text.Children.Add(action);

        Grid.SetColumn(text, 0);
        grid.Children.Add(text);

        var icon = new Border
        {
            Width = 92,
            Height = 92,
            CornerRadius = new CornerRadius(20),
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(40, 255, 255, 255)),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new FontIcon
            {
                Glyph = "\uE7B8",
                FontSize = 40,
                Foreground = new SolidColorBrush(Microsoft.UI.Colors.White)
            }
        };
        Grid.SetColumn(icon, 1);
        grid.Children.Add(icon);

        border.Child = grid;
        return border;
    }

    private FrameworkElement SectionHead(string title, string link, Action onClick)
    {
        var grid = new Grid { Margin = new Thickness(0, 20, 0, 10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var heading = new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold };
        Grid.SetColumn(heading, 0);
        grid.Children.Add(heading);

        var button = new HyperlinkButton { Content = link, Padding = new Thickness(0) };
        button.Click += (_, _) => onClick();
        Grid.SetColumn(button, 1);
        grid.Children.Add(button);

        return grid;
    }

    private FrameworkElement Cards()
    {
        var grid = new Grid { ColumnSpacing = 14 };

        var index = 0;
        foreach (var row in App.Updates.Rows)
        {
            if (index >= 3) break;

            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var card = AppCard.Build(row, OpenApp);
            Grid.SetColumn(card, index);
            grid.Children.Add(card);
            Motion.Reveal(card, index);
            index++;
        }

        if (index == 0)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.Children.Add(new TextBlock
            {
                Text = Localization.T("shell.never"),
                Opacity = 0.7,
                FontSize = 12
            });
        }

        return grid;
    }

    private FrameworkElement Strip()
    {
        var border = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16, 12, 16, 12),
            Margin = new Thickness(0, 16, 0, 0),
            Background = AppCard.Background(),
            BorderBrush = AppCard.Stroke()
        };

        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var tick = new FontIcon
        {
            Glyph = App.Updates.UpdateCount > 0 ? "\uE895" : "\uE73E",
            FontSize = 15,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(tick, 0);
        grid.Children.Add(tick);

        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = App.Updates.UpdateCount > 0
                ? string.Format(Localization.T("updates.title")) + $" · {App.Updates.UpdateCount}"
                : Localization.T("home.uptodate"),
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold
        });
        text.Children.Add(new TextBlock
        {
            Text = CheckedLine(),
            FontSize = 11,
            Opacity = 0.7
        });
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var check = new Button { Content = Localization.T("action.checknow"), VerticalAlignment = VerticalAlignment.Center };
        check.Click += async (_, _) => await App.Updates.CheckAsync(force: true);
        Grid.SetColumn(check, 2);
        grid.Children.Add(check);

        border.Child = grid;
        return border;
    }

    private static string CheckedLine()
    {
        if (App.Updates.IsOffline) return Localization.T("updates.offline.body");

        return App.Updates.LastGoodCheck is { } when
            ? string.Format(Localization.T("shell.checked"), when.ToString("HH:mm"))
            : Localization.T("updates.never");
    }

    private FrameworkElement BuilderCard()
    {
        var border = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16, 14, 16, 14),
            Background = AppCard.Background(),
            BorderBrush = AppCard.Stroke()
        };

        var grid = new Grid { ColumnSpacing = 14 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0xED, 0xEF, 0xF2)),
            Child = new FontIcon { Glyph = "\uE7B8", FontSize = 15, Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x3C, 0x4A, 0x5A)) }
        };
        Grid.SetColumn(icon, 0);
        grid.Children.Add(icon);

        var text = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = Localization.T("home.buildcard"),
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold
        });
        text.Children.Add(new TextBlock
        {
            Text = Localization.T("home.buildcard.sub"),
            FontSize = 11,
            Opacity = 0.72,
            TextWrapping = TextWrapping.Wrap
        });
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var open = new Button { Content = Localization.T("home.openbuilder"), VerticalAlignment = VerticalAlignment.Center };
        open.Click += (_, _) => App.Main?.ShowBuilder();
        Grid.SetColumn(open, 2);
        grid.Children.Add(open);

        border.Child = grid;
        return border;
    }
}
