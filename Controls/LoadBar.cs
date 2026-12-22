using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CrypTrap.Controls;

// A flat progress bar. Value goes from 0 to 100, IsIndeterminate slides a block from left to right.
public class LoadBar : FrameworkElement
{
    private static DependencyProperty Register<T>(string name, T value, PropertyChangedCallback? changed = null) => DependencyProperty.Register(
        name, typeof(T), typeof(LoadBar), new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender, changed));

    public static readonly DependencyProperty ValueProperty = Register(nameof(Value), 0.0);
    public static readonly DependencyProperty IsIndeterminateProperty = Register(nameof(IsIndeterminate), false, OnIndeterminate);
    public static readonly DependencyProperty FillProperty = Register<Brush?>(nameof(Fill), null);
    public static readonly DependencyProperty TrackProperty = Register<Brush?>(nameof(Track), null);
    private static readonly DependencyProperty PhaseProperty = Register("Phase", 0.0);

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public bool IsIndeterminate
    {
        get => (bool)GetValue(IsIndeterminateProperty);
        set => SetValue(IsIndeterminateProperty, value);
    }

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public Brush? Track
    {
        get => (Brush?)GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    public LoadBar()
    {
        Height = 4;
        SnapsToDevicePixels = true;
        SetResourceReference(FillProperty, "Accent");
        SetResourceReference(TrackProperty, "RaisedHover");
    }

    public void AnimateTo(double v) =>
        BeginAnimation(ValueProperty, new DoubleAnimation(v, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

    public void Reset()
    {
        BeginAnimation(ValueProperty, null);
        Value = 0;
    }

    private static void OnIndeterminate(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((LoadBar)d).BeginAnimation(PhaseProperty, (bool)e.NewValue
            ? new DoubleAnimation(0, 1, TimeSpan.FromSeconds(1.2)) { RepeatBehavior = RepeatBehavior.Forever }
            : null);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.DrawRectangle(Track, null, new Rect(0, 0, w, h));
        if (IsIndeterminate)
        {
            var block = w * 0.3;
            var x = (double)GetValue(PhaseProperty) * (w + block) - block;
            var from = Math.Max(0, x);
            var to = Math.Min(w, x + block);
            if (to > from) dc.DrawRectangle(Fill, null, new Rect(from, 0, to - from, h));
            return;
        }
        var done = w * Math.Clamp(Value / 100, 0, 1);
        if (done > 0) dc.DrawRectangle(Fill, null, new Rect(0, 0, done, h));
    }
}
