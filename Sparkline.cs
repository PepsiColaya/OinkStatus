using System;
using System.Windows;
using System.Windows.Media;

namespace OinkStatus;

/// <summary>60 秒延迟迷你曲线：值为 0 表示该秒探测失败，画在底部。</summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(double[]), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(Brushes.Green, FrameworkPropertyMetadataOptions.AffectsRender));

    public double[]? Values
    {
        get => (double[]?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var vals = Values;
        if (vals == null || vals.Length < 2) return;
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        double max = 0;
        foreach (var v in vals)
            if (v > max) max = v;
        if (max <= 0) max = 1;

        const double pad = 2.0;
        double stepX = w / (vals.Length - 1);
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            for (int i = 0; i < vals.Length; i++)
            {
                double v = vals[i];
                double y = v <= 0 ? h - pad : h - pad - (v / max) * (h - 2 * pad);
                double x = i * stepX;
                if (i == 0) ctx.BeginFigure(new Point(x, y), false, false);
                else ctx.LineTo(new Point(x, y), true, true);
            }
        }
        geo.Freeze();
        var pen = new Pen(Stroke, 1.4)
        {
            LineJoin = PenLineJoin.Round,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        dc.DrawGeometry(null, pen, geo);
    }
}
