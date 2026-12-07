using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;

namespace FauveBank.Controls;

/// <summary>
/// Lays children out in weighted columns, or stacks them when <see cref="IsStacked"/> is set.
/// A container query flips that one property, which is how the two-column compositions collapse on a phone.
/// </summary>
public class SplitPanel : Panel
{
    public static readonly StyledProperty<bool> IsStackedProperty =
        AvaloniaProperty.Register<SplitPanel, bool>(nameof(IsStacked));

    public static readonly StyledProperty<string> WeightsProperty =
        AvaloniaProperty.Register<SplitPanel, string>(nameof(Weights), "1,1");

    public static readonly StyledProperty<double> GapProperty =
        AvaloniaProperty.Register<SplitPanel, double>(nameof(Gap), 48);

    public static readonly StyledProperty<double> StackGapProperty =
        AvaloniaProperty.Register<SplitPanel, double>(nameof(StackGap), 32);

    static SplitPanel()
    {
        AffectsMeasure<SplitPanel>(IsStackedProperty, WeightsProperty, GapProperty, StackGapProperty);
    }

    public bool IsStacked { get => GetValue(IsStackedProperty); set => SetValue(IsStackedProperty, value); }
    public string Weights { get => GetValue(WeightsProperty); set => SetValue(WeightsProperty, value); }
    public double Gap { get => GetValue(GapProperty); set => SetValue(GapProperty, value); }
    public double StackGap { get => GetValue(StackGapProperty); set => SetValue(StackGapProperty, value); }

    private double[] ColumnWidths(double width)
    {
        var count = Children.Count;
        var weights = new double[count];
        var parts = Weights.Split(',');
        double total = 0;
        for (var i = 0; i < count; i++)
        {
            weights[i] = i < parts.Length && double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var w) ? w : 1;
            if (!Children[i].IsVisible) weights[i] = 0;
            total += weights[i];
        }

        var visible = 0;
        foreach (var w in weights)
            if (w > 0) visible++;
        var usable = Math.Max(0, width - Gap * Math.Max(0, visible - 1));
        for (var i = 0; i < count; i++) weights[i] = total > 0 ? usable * weights[i] / total : 0;
        return weights;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 1200 : availableSize.Width;
        if (IsStacked)
        {
            double h = 0;
            var any = false;
            foreach (var c in Children)
            {
                if (!c.IsVisible) continue;
                c.Measure(new Size(width, double.PositiveInfinity));
                if (any) h += StackGap;
                h += c.DesiredSize.Height;
                any = true;
            }
            return new Size(width, h);
        }

        var widths = ColumnWidths(width);
        double max = 0;
        for (var i = 0; i < Children.Count; i++)
        {
            if (!Children[i].IsVisible) continue;
            Children[i].Measure(new Size(widths[i], availableSize.Height));
            max = Math.Max(max, Children[i].DesiredSize.Height);
        }
        return new Size(width, max);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (IsStacked)
        {
            double y = 0;
            foreach (var c in Children)
            {
                if (!c.IsVisible) continue;
                c.Arrange(new Rect(0, y, finalSize.Width, c.DesiredSize.Height));
                y += c.DesiredSize.Height + StackGap;
            }
            return finalSize;
        }

        var widths = ColumnWidths(finalSize.Width);
        double x = 0;
        for (var i = 0; i < Children.Count; i++)
        {
            if (!Children[i].IsVisible) continue;
            Children[i].Arrange(new Rect(x, 0, widths[i], finalSize.Height));
            x += widths[i] + Gap;
        }
        return finalSize;
    }
}
