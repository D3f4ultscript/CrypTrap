using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using CrypTrap.Services;

namespace CrypTrap.Controls;

public static class Anim
{
    public static bool On => !Settings.Current.ReduceMotion;

    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };

    public static void FadeUp(UIElement el, int delayMs = 0, double dy = 16, int durationMs = 380)
    {
        if (!On)
        {
            el.Opacity = 1;
            return;
        }
        var tt = el.RenderTransform as TranslateTransform;
        if (tt == null || tt.IsFrozen)
        {
            tt = new TranslateTransform();
            el.RenderTransform = tt;
        }
        var begin = TimeSpan.FromMilliseconds(delayMs);
        var dur = TimeSpan.FromMilliseconds(durationMs);
        el.Opacity = 0;
        el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, dur) { BeginTime = begin, EasingFunction = Ease });
        tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(dy, 0, dur) { BeginTime = begin, EasingFunction = Ease });
    }

    public static void SlideIn(UIElement el, double dx = 40)
    {
        if (!On) return;
        var tt = new TranslateTransform(dx, 0);
        el.RenderTransform = tt;
        var dur = TimeSpan.FromMilliseconds(420);
        var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
        el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(300)));
        tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(dx, 0, dur) { EasingFunction = ease });
    }

    public static void AnimateWidth(FrameworkElement el, double to, int delayMs = 0)
    {
        if (!On)
        {
            el.Width = to;
            return;
        }
        el.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(0, to, TimeSpan.FromMilliseconds(700))
        {
            BeginTime = TimeSpan.FromMilliseconds(delayMs),
            EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut },
        });
    }

    public static void AnimateHeight(FrameworkElement el, double to, int delayMs = 0)
    {
        if (!On)
        {
            el.Height = to;
            return;
        }
        el.BeginAnimation(FrameworkElement.HeightProperty, new DoubleAnimation(0, to, TimeSpan.FromMilliseconds(700))
        {
            BeginTime = TimeSpan.FromMilliseconds(delayMs),
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.3 },
        });
    }

    // Play: lets an element inside a Button template (the round play icon on a game card) act as its own click target.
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

    // Stagger: animates the children of a panel one after another when it loads.
    public static readonly DependencyProperty StaggerProperty = DependencyProperty.RegisterAttached(
        "Stagger", typeof(bool), typeof(Anim), new PropertyMetadata(false, OnStagger));

    public static void SetStagger(DependencyObject d, bool v) => d.SetValue(StaggerProperty, v);
    public static bool GetStagger(DependencyObject d) => (bool)d.GetValue(StaggerProperty);

    private static void OnStagger(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Panel p || e.NewValue is not true) return;
        p.Loaded += (_, _) =>
        {
            int i = 0;
            foreach (UIElement child in p.Children)
            {
                if (child.Visibility != Visibility.Visible) continue;
                FadeUp(child, Math.Min(i, 14) * 45);
                i++;
            }
        };
    }

    // StaggerItems: animates generated item containers of an ItemsControl.
    public static readonly DependencyProperty StaggerItemsProperty = DependencyProperty.RegisterAttached(
        "StaggerItems", typeof(bool), typeof(Anim), new PropertyMetadata(false, OnStaggerItems));

    public static void SetStaggerItems(DependencyObject d, bool v) => d.SetValue(StaggerItemsProperty, v);
    public static bool GetStaggerItems(DependencyObject d) => (bool)d.GetValue(StaggerItemsProperty);

    private static readonly DependencyProperty DoneProperty = DependencyProperty.RegisterAttached(
        "Done", typeof(bool), typeof(Anim), new PropertyMetadata(false));

    private static void OnStaggerItems(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ItemsControl ic || e.NewValue is not true) return;
        var gen = ic.ItemContainerGenerator;
        gen.StatusChanged += (_, _) =>
        {
            if (gen.Status != GeneratorStatus.ContainersGenerated) return;
            ic.Dispatcher.BeginInvoke(() =>
            {
                int n = 0;
                for (int i = 0; i < ic.Items.Count; i++)
                {
                    if (gen.ContainerFromIndex(i) is not UIElement c || (bool)c.GetValue(DoneProperty)) continue;
                    c.SetValue(DoneProperty, true);
                    FadeUp(c, Math.Min(n, 12) * 35, 12, 320);
                    n++;
                }
            }, System.Windows.Threading.DispatcherPriority.Loaded);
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
