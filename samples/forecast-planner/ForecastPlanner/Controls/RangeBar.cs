using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace ForecastPlanner.Controls;

/// <summary>A rounded track with a filled segment between two fractions, used for low-to-high ranges.</summary>
public class RangeBar : Control
{
    public static readonly StyledProperty<double> StartProperty =
        AvaloniaProperty.Register<RangeBar, double>(nameof(Start));

    public static readonly StyledProperty<double> EndProperty =
        AvaloniaProperty.Register<RangeBar, double>(nameof(End), 1);

    public static readonly StyledProperty<IBrush?> TrackProperty =
        AvaloniaProperty.Register<RangeBar, IBrush?>(nameof(Track));

    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<RangeBar, IBrush?>(nameof(Fill));

    static RangeBar()
    {
        AffectsRender<RangeBar>(StartProperty, EndProperty, TrackProperty, FillProperty);
        HeightProperty.OverrideDefaultValue<RangeBar>(6);
    }

    public double Start
    {
        get => GetValue(StartProperty);
        set => SetValue(StartProperty, value);
    }

    public double End
    {
        get => GetValue(EndProperty);
        set => SetValue(EndProperty, value);
    }

    public IBrush? Track
    {
        get => GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    public IBrush? Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 0 || height <= 0)
            return;

        var radius = height / 2;
        context.DrawRectangle(Track, null, new Rect(0, 0, width, height), radius, radius);

        var start = Math.Clamp(Start, 0, 1) * width;
        var end = Math.Clamp(End, 0, 1) * width;
        var span = Math.Max(height, end - start);
        start = Math.Min(start, width - span);
        context.DrawRectangle(Fill, null, new Rect(start, 0, span, height), radius, radius);
    }
}
