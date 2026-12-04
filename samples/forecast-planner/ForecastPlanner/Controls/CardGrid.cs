using System;
using Avalonia;
using Avalonia.Controls;

namespace ForecastPlanner.Controls;

/// <summary>
/// A grid of equal-width cards in a set number of columns, where each row is only as tall as its tallest
/// card. <see cref="Columns"/> is a styled property, so container queries decide how many columns fit.
/// </summary>
public class CardGrid : Panel
{
    public static readonly StyledProperty<int> ColumnsProperty =
        AvaloniaProperty.Register<CardGrid, int>(nameof(Columns), 1);

    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<CardGrid, double>(nameof(Spacing), 12);

    static CardGrid()
    {
        AffectsMeasure<CardGrid>(ColumnsProperty, SpacingProperty);
    }

    public int Columns
    {
        get => GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    private double CellWidth(double width, int columns) =>
        double.IsInfinity(width) ? double.PositiveInfinity : Math.Max(0, (width - (columns - 1) * Spacing) / columns);

    protected override Size MeasureOverride(Size availableSize)
    {
        var columns = Math.Max(1, Columns);
        var cell = CellWidth(availableSize.Width, columns);
        double total = 0, rowHeight = 0, widest = 0;
        var index = 0;

        foreach (var child in Children)
        {
            child.Measure(new Size(cell, double.PositiveInfinity));
            if (!child.IsVisible)
                continue;

            widest = Math.Max(widest, child.DesiredSize.Width);
            rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);
            if (++index % columns == 0)
            {
                total += rowHeight + Spacing;
                rowHeight = 0;
            }
        }

        if (index % columns != 0)
            total += rowHeight + Spacing;

        var width = double.IsInfinity(availableSize.Width)
            ? widest * columns + (columns - 1) * Spacing
            : availableSize.Width;
        return new Size(width, Math.Max(0, total - Spacing));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var columns = Math.Max(1, Columns);
        var cell = CellWidth(finalSize.Width, columns);
        var visible = new System.Collections.Generic.List<Control>(Children.Count);
        foreach (var child in Children)
        {
            if (child.IsVisible)
                visible.Add(child);
        }

        double y = 0;
        for (var start = 0; start < visible.Count; start += columns)
        {
            var end = Math.Min(start + columns, visible.Count);
            double rowHeight = 0;
            for (var i = start; i < end; i++)
                rowHeight = Math.Max(rowHeight, visible[i].DesiredSize.Height);

            for (var i = start; i < end; i++)
                visible[i].Arrange(new Rect((i - start) * (cell + Spacing), y, cell, rowHeight));

            y += rowHeight + Spacing;
        }

        return finalSize;
    }
}
