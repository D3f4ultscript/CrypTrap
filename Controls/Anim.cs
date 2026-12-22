using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using CrypTrap.Services;

namespace CrypTrap.Controls;

public static class Anim
{
    public static bool On => !Settings.Current.ReduceMotion;

    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };

    public static void FadeIn(UIElement el)
    {
        if (On) el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130)));
    }

    public static void AnimateHeight(FrameworkElement el, double to, int delayMs = 0)
    {
        if (!On)
        {
            el.Height = to;
            return;
        }
        el.BeginAnimation(FrameworkElement.HeightProperty, new DoubleAnimation(0, to, TimeSpan.FromMilliseconds(400))
        {
            BeginTime = TimeSpan.FromMilliseconds(delayMs),
            EasingFunction = Ease,
        });
    }

    // Play: lets an element inside a Button template (the play square on a game card) act as its own click target.
    // It swallows the click so the card's own Click does not fire and raises Anim.Play instead.
    public static readonly RoutedEvent PlayEvent = EventManager.RegisterRoutedEvent(
        "Play", RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(Anim));

    public static void AddPlayHandler(DependencyObject d, RoutedEventHandler h) => (d as UIElement)?.AddHandler(PlayEvent, h);
    public static void RemovePlayHandler(DependencyObject d, RoutedEventHandler h) => (d as UIElement)?.RemoveHandler(PlayEvent, h);

    public static readonly DependencyProperty IsPlayTargetProperty = DependencyProperty.RegisterAttached(
        "IsPlayTarget", typeof(bool), typeof(Anim), new PropertyMetadata(false, OnIsPlayTarget));

    public static void SetIsPlayTarget(DependencyObject d, bool v) => d.SetValue(IsPlayTargetProperty, v);
    public static bool GetIsPlayTarget(DependencyObject d) => (bool)d.GetValue(IsPlayTargetProperty);

    private static void OnIsPlayTarget(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement el || e.NewValue is not true) return;
        el.PreviewMouseLeftButtonDown += (_, a) => a.Handled = true;
        el.MouseLeftButtonUp += (_, a) =>
        {
            a.Handled = true;
            el.RaiseEvent(new RoutedEventArgs(PlayEvent, el));
        };
    }

    // CountUp: animates a number in a TextBlock.
    public static readonly DependencyProperty NumberProperty = DependencyProperty.RegisterAttached(
        "Number", typeof(double), typeof(Anim), new PropertyMetadata(0.0, OnNumber));

    public static readonly DependencyProperty NumberFormatProperty = DependencyProperty.RegisterAttached(
        "NumberFormat", typeof(Func<double, string>), typeof(Anim), new PropertyMetadata(null));

    private static void OnNumber(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TextBlock tb)
        {
            var f = (Func<double, string>?)tb.GetValue(NumberFormatProperty);
            tb.Text = f != null ? f((double)e.NewValue) : ((double)e.NewValue).ToString("N0");
        }
    }

    public static void CountUp(TextBlock tb, double to, Func<double, string> format, int delayMs = 0)
    {
        tb.SetValue(NumberFormatProperty, format);
        if (!On || to == 0)
        {
            tb.BeginAnimation(NumberProperty, null);
            tb.SetValue(NumberProperty, to);
            tb.Text = format(to);
            return;
        }
        tb.BeginAnimation(NumberProperty, new DoubleAnimation(0, to, TimeSpan.FromMilliseconds(900))
        {
            BeginTime = TimeSpan.FromMilliseconds(delayMs),
            EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut },
        });
    }
}
