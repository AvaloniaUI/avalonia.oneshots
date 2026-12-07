using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Quartermaster.Drawing;

namespace Quartermaster.Controls;

/// <summary>A flat 0 to 100 gauge bar with quarter ticks, drawn like a scale on an instrument plate.</summary>
public class Meter : Control
{
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<Meter, double>(nameof(Value));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<Meter, IBrush?>(nameof(Fill), Ink.Olive);

    static Meter() => AffectsRender<Meter>(ValueProperty, FillProperty);

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 80 : availableSize.Width, 9);

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height;
        dc.DrawRectangle(Ink.B("#30404A2A"), null, new Rect(0, 0, w, h));
        dc.DrawRectangle(Fill ?? Ink.Olive, null, new Rect(0, 0, w * Math.Clamp(Value, 0, 100) / 100, h));
        var tick = Ink.Pen(Ink.B("#90F6F1DF"), 1);
        for (int i = 1; i < 4; i++)
            dc.DrawLine(tick, new Point(Math.Round(w * i / 4) + .5, 0), new Point(Math.Round(w * i / 4) + .5, h));
    }
}
