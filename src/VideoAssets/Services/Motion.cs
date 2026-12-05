using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace VideoAssets.Services;

/// <summary>
/// The Hub's motion, short and light: a small lift under the pointer, a press that gives,
/// a reveal when a list or a grid lands, and a slide when a panel swaps its contents.
/// Everything here is off when Windows says animations are off, and nothing waits on it:
/// the click does its work first, the movement follows.
/// </summary>
public static class Motion
{
    private static bool? _enabled;

    /// <summary>Windows' own reduced-motion setting. Read once.</summary>
    public static bool Enabled
    {
        get
        {
            if (_enabled is { } known) return known;
            try
            {
                var settings = new Windows.UI.ViewManagement.UISettings();
                _enabled = settings.AnimationsEnabled;
            }
            catch (Exception ex)
            {
                Log.Warn($"Motion: could not read the system animation setting ({ex.Message})");
                _enabled = true;
            }

            return _enabled.Value;
        }
    }

    public const int Fast = 110;
    public const int Normal = 150;

    /// <summary>Hover lift and press on anything clickable. Returns the element for chaining.</summary>
    public static T Lift<T>(T element, double scale = 1.012, double rise = 2) where T : FrameworkElement
    {
        if (!Enabled) return element;

        try
        {
            var grow = new ScaleTransform { ScaleX = 1, ScaleY = 1 };
            var move = new TranslateTransform { X = 0, Y = 0 };
            var group = new TransformGroup();
            group.Children.Add(grow);
            group.Children.Add(move);
            element.RenderTransform = group;
            element.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);

            element.PointerEntered += (_, _) => Animate(element, grow, move, scale, -rise, Fast);
            element.PointerExited += (_, _) => Animate(element, grow, move, 1, 0, Fast);
            element.PointerCaptureLost += (_, _) => Animate(element, grow, move, 1, 0, Fast);
            element.PointerPressed += (_, _) => Animate(element, grow, move, scale - 0.02, 0, 80);
            element.PointerReleased += (_, _) => Animate(element, grow, move, scale, -rise, Fast);
        }
        catch (Exception ex)
        {
            Log.Warn($"Motion: lift could not be attached ({ex.Message})");
        }

        return element;
    }

    private static void Animate(UIElement element, ScaleTransform grow, TranslateTransform move,
        double scale, double rise, int ms)
    {
        if (!Enabled) return;

        try
        {
            var story = new Storyboard();
            story.Children.Add(Tween(grow, "ScaleX", scale, ms));
            story.Children.Add(Tween(grow, "ScaleY", scale, ms));
            story.Children.Add(Tween(move, "Y", rise, ms));
            story.Begin();
        }
        catch (Exception ex)
        {
            Log.Warn($"Motion: animation failed ({ex.Message})");
        }
    }

    private static DoubleAnimation Tween(DependencyObject target, string property, double to, int ms)
    {
        var animation = new DoubleAnimation
        {
            To = to,
            Duration = new Duration(TimeSpan.FromMilliseconds(ms)),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            EnableDependentAnimation = true
        };
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, property);
        return animation;
    }

    /// <summary>A short fade and rise, staggered down a list so it reads as one movement.</summary>
    public static void Reveal(FrameworkElement element, int index = 0)
    {
        if (!Enabled) return;

        try
        {
            var move = new TranslateTransform { Y = 10 };
            element.RenderTransform = move;
            element.Opacity = 0;

            var story = new Storyboard();
            var fade = new DoubleAnimation
            {
                To = 1,
                Duration = new Duration(TimeSpan.FromMilliseconds(Normal)),
                BeginTime = TimeSpan.FromMilliseconds(Math.Min(index, 10) * 24),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(fade, element);
            Storyboard.SetTargetProperty(fade, "Opacity");

            var slide = new DoubleAnimation
            {
                To = 0,
                Duration = new Duration(TimeSpan.FromMilliseconds(Normal)),
                BeginTime = TimeSpan.FromMilliseconds(Math.Min(index, 10) * 24),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                EnableDependentAnimation = true
            };
            Storyboard.SetTarget(slide, move);
            Storyboard.SetTargetProperty(slide, "Y");

            story.Children.Add(fade);
            story.Children.Add(slide);
            story.Begin();
        }
        catch (Exception ex)
        {
            element.Opacity = 1;
            Log.Warn($"Motion: reveal failed ({ex.Message})");
        }
    }

    /// <summary>The panel on the right slides its contents in when the scene changes.</summary>
    public static void SwapIn(FrameworkElement element, bool fromRight = false)
    {
        if (!Enabled)
        {
            element.Opacity = 1;
            return;
        }

        try
        {
            var move = new TranslateTransform { X = fromRight ? 14 : 0, Y = fromRight ? 0 : 8 };
            element.RenderTransform = move;
            element.Opacity = 0;

            var story = new Storyboard();
            var fade = new DoubleAnimation
            {
                To = 1,
                Duration = new Duration(TimeSpan.FromMilliseconds(Normal)),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(fade, element);
            Storyboard.SetTargetProperty(fade, "Opacity");

            var slide = new DoubleAnimation
            {
                To = 0,
                Duration = new Duration(TimeSpan.FromMilliseconds(Normal)),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                EnableDependentAnimation = true
            };
            Storyboard.SetTarget(slide, move);
            Storyboard.SetTargetProperty(slide, fromRight ? "X" : "Y");

            story.Children.Add(fade);
            story.Children.Add(slide);
            story.Begin();
        }
        catch (Exception ex)
        {
            element.Opacity = 1;
            Log.Warn($"Motion: swap failed ({ex.Message})");
        }
    }
}
