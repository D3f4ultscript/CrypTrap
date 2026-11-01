using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CrypTrap.Controls;

public class RingProgress : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(RingProgress), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
        nameof(Thickness), typeof(double), typeof(RingProgress), new FrameworkPropertyMetadata(6.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsIndeterminateProperty = DependencyProperty.Register(
        nameof(IsIndeterminate), typeof(bool), typeof(RingProgress), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender, OnIndeterminate));

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Thickness
    {
        get => (double)GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    public bool IsIndeterminate
    {
        get => (bool)GetValue(IsIndeterminateProperty);
        set => SetValue(IsIndeterminateProperty, value);
    }

    private readonly RotateTransform _spin = new();

    public RingProgress()
    {
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = _spin;
    }

    public void AnimateTo(double v)
    {
        BeginAnimation(ValueProperty, new DoubleAnimation(v, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    public void Reset()
    {
        BeginAnimation(ValueProperty, null);
        Value = 0;
    }

    private static void OnIndeterminate(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var r = (RingProgress)d;
        if ((bool)e.NewValue)
            r._spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1)) { RepeatBehavior = RepeatBehavior.Forever });
        else
            r._spin.BeginAnimation(RotateTransform.AngleProperty, null);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0) return;
        var t = Thickness;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = (size - t) / 2;

        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)), t), center, radius, radius);

        var c1 = TryFindResource("AccentColor1") is Color a ? a : Colors.Cyan;
        var c2 = TryFindResource("AccentColor2") is Color b ? b : Colors.HotPink;
        var brush = new LinearGradientBrush(c1, c2, 45);
        var pen = new Pen(brush, t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

        var fraction = IsIndeterminate ? 0.28 : Math.Clamp(Value / 100.0, 0, 1);
        if (fraction <= 0) return;
        if (fraction >= 0.999)
        {
            dc.DrawEllipse(null, pen, center, radius, radius);
            return;
        }

        var angle = fraction * 360;
        var start = new Point(center.X, center.Y - radius);
        var rad = (angle - 90) * Math.PI / 180;
        var end = new Point(center.X + radius * Math.Cos(rad), center.Y + radius * Math.Sin(rad));
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(start, false, false);
            ctx.ArcTo(end, new Size(radius, radius), 0, angle > 180, SweepDirection.Clockwise, true, false);
        }
        geo.Freeze();
        dc.DrawGeometry(null, pen, geo);
    }
}
