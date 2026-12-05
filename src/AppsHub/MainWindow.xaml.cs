using System;
using System.IO;
using AppsHub.Pages;
using AppsHub.Services;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;
using Microsoft.UI.Text;

namespace AppsHub;

public sealed partial class MainWindow : Window
{
    private bool _started;

    public MainWindow()
    {
        InitializeComponent();
        Log.Info("MainWindow: XAML loaded");

        TrySetBackdrop();
        TryExtendTitleBar();
        ResizeAndIcon();
        SetTitleBarLogo();

        Activated += OnFirstActivated;
        Closed += OnClosed;

        // The Builder is his own tool. On a machine that never carried Hub history before
        // this version the row is absent rather than greyed out. See Services/BuilderGate.cs.
        BuilderNav.Visibility = BuilderGate.IsUnlocked() ? Visibility.Visible : Visibility.Collapsed;

        ContentFrame.Navigated += (_, _) => UpdateRail();
        Localization.Changed += (_, _) => OnLanguageChanged();
        App.Updates.StateChanged += (_, _) => DispatcherQueue.TryEnqueue(UpdateCheckState);
        ApplyLanguage();
        Log.Info("MainWindow: ready");
    }

    private void OnFirstActivated(object sender, WindowActivatedEventArgs args)
    {
        if (_started) return;
        _started = true;

        try
        {
            Log.Info("MainWindow: activated, showing the first page");
            Navigate("home");
            if (ContentFrame.CurrentSourcePageType is null)
            {
                ContentFrame.Navigate(typeof(AppsPage));
            }
            Log.Info("MainWindow: first page shown");
        }
        catch (Exception ex)
        {
            Log.Fatal("The first page could not be shown", ex);
        }
    }

    public void ShowSettings() => Navigate("settings");

    private void OnClosed(object sender, WindowEventArgs args)
    {
        SaveWindowSize();
        Log.Info("MainWindow: closed");
        App.Shutdown();
    }

    /// <summary>The size is remembered on close, and only when it is a real window size.</summary>
    private void SaveWindowSize()
    {
        try
        {
            var settings = SettingsStore.Load();
            if (AppWindow.Presenter is OverlappedPresenter presenter)
            {
                settings.WindowMaximized = presenter.State == OverlappedPresenterState.Maximized;

                if (presenter.State == OverlappedPresenterState.Restored)
                {
                    settings.WindowWidth = AppWindow.Size.Width;
                    settings.WindowHeight = AppWindow.Size.Height;
                }
            }

            SettingsStore.Save(settings);
            Log.Info($"Window: remembered {settings.WindowWidth}x{settings.WindowHeight}, maximized={settings.WindowMaximized}");
        }
        catch (Exception ex)
        {
            Log.Warn($"Window: the size could not be saved ({ex.Message})");
        }
    }

    private void TrySetBackdrop()
    {
        try
        {
            if (MicaController.IsSupported())
            {
                SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
                Log.Info("Backdrop: Mica");
                return;
            }
            Log.Warn("Backdrop: Mica is not supported on this machine, using a solid background");
        }
        catch (Exception ex)
        {
            Log.Warn($"Backdrop: Mica failed ({ex.Message}), using a solid background");
        }

        try
        {
            if (Application.Current.Resources.TryGetValue("ApplicationPageBackgroundThemeBrush", out var value)
                && value is Brush brush)
            {
                RootGrid.Background = brush;
            }
            else
            {
                var dark = Application.Current.RequestedTheme == ApplicationTheme.Dark;
                RootGrid.Background = new SolidColorBrush(dark ? Microsoft.UI.Colors.Black : Microsoft.UI.Colors.White);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Backdrop: solid background failed: {ex.Message}");
        }
    }

    private void TryExtendTitleBar()
    {
        try
        {
            ExtendsContentIntoTitleBar = true;
            SetTitleBar(AppTitleBar);
            Log.Info("Title bar: extended");
        }
        catch (Exception ex)
        {
            Log.Warn($"Title bar: could not extend ({ex.Message})");
        }
    }

    /// <summary>
    /// The title bar carries the real logo when the icon files are there, and the Segoe
    /// glyph when they are not, so a build missing an asset still looks deliberate rather
    /// than empty.
    /// </summary>
    private void SetTitleBarLogo()
    {
        try
        {
            var scale = Content?.XamlRoot?.RasterizationScale ?? 1.0;
            var file = scale >= 1.5 ? "hub-48.png" : "hub-32.png";
            var path = Path.Combine(AppContext.BaseDirectory, "Assets", file);

            if (!File.Exists(path))
            {
                path = Path.Combine(AppContext.BaseDirectory, "Assets", "hub-32.png");
                if (!File.Exists(path))
                {
                    Log.Info("Title bar: no logo file, keeping the glyph");
                    return;
                }
            }

            AppLogo.Source = new BitmapImage(new Uri(path));
            AppLogo.Visibility = Visibility.Visible;
            AppLogoGlyph.Visibility = Visibility.Collapsed;
            Log.Info($"Title bar: logo from {Path.GetFileName(path)}");
        }
        catch (Exception ex)
        {
            Log.Warn($"Title bar: the logo could not be set, keeping the glyph ({ex.Message})");
        }
    }

    /// <summary>Out of sight during an update hand-off, with the tray left running.</summary>
    public void HideForUpdate()
    {
        try
        {
            AppWindow.Hide();
            Log.Info("Window: hidden while the new version starts");
        }
        catch (Exception ex)
        {
            Log.Warn($"Window: could not hide for the update ({ex.Message})");
        }
    }

    /// <summary>Back on screen when the new version did not make it.</summary>
    public void ShowAfterFailedUpdate()
    {
        try
        {
            AppWindow.Show();
            Activate();
            Log.Info("Window: shown again after a failed update");
        }
        catch (Exception ex)
        {
            Log.Warn($"Window: could not show itself again ({ex.Message})");
        }
    }

    private void ResizeAndIcon()
    {
        try
        {
            var settings = SettingsStore.Load();
            var width = Math.Clamp(settings.WindowWidth, 900, 6000);
            var height = Math.Clamp(settings.WindowHeight, 600, 4000);

            // Never wider than the screen this window opens on, so a size saved on a big
            // monitor does not come back half off the edge of a laptop.
            try
            {
                var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
                var work = area.WorkArea;
                width = Math.Min(width, Math.Max(900, work.Width - 80));
                height = Math.Min(height, Math.Max(600, work.Height - 80));
            }
            catch (Exception ex)
            {
                Log.Warn($"Window: could not read the screen size ({ex.Message})");
            }

            AppWindow.Resize(new SizeInt32(width, height));

            if (settings.WindowMaximized && AppWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.Maximize();
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Window: could not resize ({ex.Message})");
        }

        try
        {
            var icon = Path.Combine(AppContext.BaseDirectory, "Assets", "hub.ico");
            if (File.Exists(icon)) AppWindow.SetIcon(icon);
        }
        catch (Exception ex)
        {
            Log.Warn($"Window: could not set the icon ({ex.Message})");
        }
    }

    private string _current = "home";

    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element && element.Tag is string tag)
        {
            Navigate(tag);
        }
    }

    private void Navigate(string tag)
    {
        _current = tag;

        var page = tag switch
        {
            "home" => typeof(HomePage),
            "updates" => typeof(UpdatesPage),
            "settings" => typeof(SettingsPage),
            "builder" => BuilderGate.IsUnlocked() ? typeof(BuilderPage) : typeof(AppsPage),
            _ => typeof(AppsPage)
        };

        if (ContentFrame.CurrentSourcePageType != page)
        {
            ContentFrame.Navigate(page);
        }

        ContentFrame.BackStack.Clear();
        UpdateRail();
    }

    /// <summary>Open the Builder page. On a machine that is not his there is nothing to open.</summary>
    public void ShowBuilder()
    {
        if (!BuilderGate.IsUnlocked())
        {
            Navigate("apps");
            return;
        }

        Navigate("builder");
    }

    /// <summary>Open the apps page from anywhere.</summary>
    public void ShowApps() => Navigate("apps");

    private void UpdateRail()
    {
        Paint(HomeNav, HomeIcon, HomeLabel, _current == "home");
        Paint(AppsNav, AppsIcon, AppsLabel, _current == "apps");
        Paint(UpdatesNav, UpdatesIcon, UpdatesLabel, _current == "updates");
        Paint(BuilderNav, BuilderIcon, BuilderLabel, _current == "builder");
        Paint(SettingsNav, SettingsIcon, SettingsLabel, _current == "settings");
    }

    private static void Paint(Button button, FontIcon icon, TextBlock label, bool active)
    {
        var brush = active
            ? Resource("AccentTextFillColorPrimaryBrush", "TextFillColorPrimaryBrush")
            : Resource("TextFillColorSecondaryBrush", "TextFillColorPrimaryBrush");

        icon.Foreground = brush;
        label.Foreground = brush;
        label.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
        button.Background = active
            ? Resource("SubtleFillColorSecondaryBrush", "TextFillColorPrimaryBrush")
            : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
    }

    private static Brush Resource(string key, string fallbackKey)
    {
        if (Application.Current.Resources.TryGetValue(key, out var value) && value is Brush brush) return brush;
        if (Application.Current.Resources.TryGetValue(fallbackKey, out var other) && other is Brush fallback) return fallback;
        return new SolidColorBrush(Microsoft.UI.Colors.Gray);
    }

    private void Lang_Click(object sender, RoutedEventArgs e) => Localization.Toggle();

    /// <summary>
    /// The language changes in place: the shell mirrors, every page is rebuilt with the
    /// other words, and the window never closes. Nothing here needs a restart.
    /// </summary>
    private void OnLanguageChanged()
    {
        ApplyLanguage();

        if (ContentFrame.CurrentSourcePageType == typeof(AppDetailPage) && !string.IsNullOrEmpty(App.LastDetailId))
        {
            ContentFrame.Navigate(typeof(AppDetailPage), App.LastDetailId);
            return;
        }

        var current = ContentFrame.CurrentSourcePageType;
        if (current is not null)
        {
            ContentFrame.Navigate(current);
        }
    }

    private void ApplyLanguage()
    {
        try
        {
            RootGrid.FlowDirection = Localization.Direction;

            // The caption buttons stay on the right in Arabic, so the title steps aside
            // rather than the buttons moving.
            AppTitleBar.Padding = Localization.IsArabic
                ? new Thickness(0, 0, 150, 0)
                : new Thickness(16, 0, 0, 0);

            Localization.Apply(RootGrid);
            LangLabel.Text = Localization.T("lang.switch");
            UpdateCheckState();
        }
        catch (Exception ex)
        {
            Log.Warn($"Language: the shell could not be updated ({ex.Message})");
        }
    }

    private void UpdateCheckState()
    {
        try
        {
            CheckStateText.Text = App.Updates.IsOffline
                ? Localization.T("updates.offline")
                : App.Updates.LastGoodCheck is { } when
                    ? string.Format(Localization.T("shell.checked"), when.ToString("HH:mm"))
                    : Localization.T("shell.never");
        }
        catch
        {
            CheckStateText.Text = "";
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ShellState.Query = SearchBox.Text ?? "";

        if (_current != "apps" && !string.IsNullOrEmpty(ShellState.Query))
        {
            Navigate("apps");
        }

        ShellState.RaiseChanged();
    }
}
