using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Windowsill.Controls;

/// <summary>
/// Soil moisture as three droplets: three filled means freshly watered, none means bone dry.
/// A picture, not a number.
/// </summary>
public class DropletMeter : Control
{
    public static readonly StyledProperty<int> LevelProperty =
        AvaloniaProperty.Register<DropletMeter, int>(nameof(Level), 2);

    public static readonly StyledProperty<double> DropHeightProperty =
        AvaloniaProperty.Register<DropletMeter, double>(nameof(DropHeight), 18);

    public static readonly StyledProperty<IBrush> FillProperty =
        AvaloniaProperty.Register<DropletMeter, IBrush>(
            nameof(Fill),
            new ImmutableSolidColorBrush(Color.Parse("#4E8A8B")));

    public static readonly StyledProperty<IBrush> EmptyProperty =
        AvaloniaProperty.Register<DropletMeter, IBrush>(
            nameof(Empty),
            new ImmutableSolidColorBrush(Color.Parse("#D8C2B8")));

    private const int Count = 3;

    // One droplet on a 16 x 20 grid.
    private static readonly Geometry Drop =
        StreamGeometry.Parse("M8,1 C8,1 2,8.5 2,13 A6,6 0 0 0 14,13 C14,8.5 8,1 8,1 Z");

    static DropletMeter()
    {
        AffectsRender<DropletMeter>(LevelProperty, FillProperty, EmptyProperty);
        AffectsMeasure<DropletMeter>(DropHeightProperty);
    }

    public int Level
    {
        get => GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    public double DropHeight
    {
        get => GetValue(DropHeightProperty);
        set => SetValue(DropHeightProperty, value);
    }

    public IBrush Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public IBrush Empty
    {
        get => GetValue(EmptyProperty);
        set => SetValue(EmptyProperty, value);
    }

    private double DropWidth => DropHeight * 0.8;

    private double Gap => DropHeight * 0.2;

    protected override Size MeasureOverride(Size availableSize) =>
        new(Count * DropWidth + (Count - 1) * Gap, DropHeight);

    public override void Render(DrawingContext context)
    {
        var scale = DropHeight / 20;
        var outline = new Pen(Empty, 1.6);

        for (var i = 0; i < Count; i++)
        {
            var matrix = Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(i * (DropWidth + Gap), 0);
            using (context.PushTransform(matrix))
            {
                if (i < Math.Clamp(Level, 0, Count))
                    context.DrawGeometry(Fill, null, Drop);
                else
                    context.DrawGeometry(null, outline, Drop);
            }
        }
    }
}
