using System;
using Avalonia;
using Avalonia.Controls;

namespace LinneaDental.Controls;

/// <summary>
/// Text columns for the practice page. Children flow left to right in as many equal columns as fit
/// (each at least <see cref="MinColumnWidth"/> wide, at most <see cref="MaxColumns"/>), and fall back to a
/// single column on a narrow view. Unlike a uniform grid, each row is only as tall as its own tallest child,
/// so a short list stacked above a long one leaves no gap.
/// </summary>
public sealed class PracticeColumns : Panel
{
    public static readonly StyledProperty<double> MinColumnWidthProperty =
        AvaloniaProperty.Register<PracticeColumns, double>(nameof(MinColumnWidth), 340);

    public static readonly StyledProperty<int> MaxColumnsProperty =
        AvaloniaProperty.Register<PracticeColumns, int>(nameof(MaxColumns), 2);

    static PracticeColumns()
    {
        AffectsMeasure<PracticeColumns>(MinColumnWidthProperty, MaxColumnsProperty);
    }

    public double MinColumnWidth
    {
        get => GetValue(MinColumnWidthProperty);
        set => SetValue(MinColumnWidthProperty, value);
    }

    public int MaxColumns
    {
        get => GetValue(MaxColumnsProperty);
        set => SetValue(MaxColumnsProperty, value);
    }

    private int ColumnsFor(double width)
    {
        if (double.IsInfinity(width) || double.IsNaN(width)) return Math.Max(1, MaxColumns);
        var fit = (int)Math.Floor(width / Math.Max(1, MinColumnWidth));
        return Math.Clamp(fit, 1, Math.Max(1, MaxColumns));
    }

    protected override Size MeasureOverride(Size available)
    {
        var columns = ColumnsFor(available.Width);
        var finite = !double.IsInfinity(available.Width);
        var cell = finite ? available.Width / columns : double.PositiveInfinity;
        double height = 0, rowHeight = 0, widest = 0;
        var column = 0;
        foreach (var child in Children)
        {
            if (!child.IsVisible) continue;
            child.Measure(new Size(cell, double.PositiveInfinity));
            rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);
            widest = Math.Max(widest, child.DesiredSize.Width);
            if (++column == columns)
            {
                height += rowHeight;
                rowHeight = 0;
                column = 0;
            }
        }
        height += rowHeight;
        return new Size(finite ? available.Width : widest * columns, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var columns = ColumnsFor(final.Width);
        var cell = final.Width / columns;

        // First pass: the height of each row.
        var visible = 0;
        foreach (var child in Children)
            if (child.IsVisible) visible++;
        var rows = new double[(visible + columns - 1) / columns];
        var i = 0;
        foreach (var child in Children)
        {
            if (!child.IsVisible) continue;
            var row = i / columns;
            rows[row] = Math.Max(rows[row], child.DesiredSize.Height);
            i++;
        }

        // Second pass: place every child at the top of its row.
        double y = 0;
        i = 0;
        foreach (var child in Children)
        {
            if (!child.IsVisible) continue;
            var row = i / columns;
            var column = i % columns;
            if (column == 0 && row > 0) y += rows[row - 1];
            child.Arrange(new Rect(column * cell, y, cell, columns == 1 ? child.DesiredSize.Height : rows[row]));
            i++;
        }
        return final;
    }
}
