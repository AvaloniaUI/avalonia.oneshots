using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;

namespace DeliPos.Controls;

/// <summary>
/// A grid that works out its own column count: as many equal columns as fit at
/// <see cref="MinItemWidth"/>, stretched to fill the row. Children that measure to nothing
/// (hidden by a filter) are skipped, so filtering never leaves holes.
/// </summary>
public class FlowGridPanel : Panel
{
    public static readonly StyledProperty<double> MinItemWidthProperty =
        AvaloniaProperty.Register<FlowGridPanel, double>(nameof(MinItemWidth), 200);
    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<FlowGridPanel, double>(nameof(Spacing), 12);
    public static readonly StyledProperty<int> MaxColumnsProperty =
        AvaloniaProperty.Register<FlowGridPanel, int>(nameof(MaxColumns));

    static FlowGridPanel()
    {
        AffectsMeasure<FlowGridPanel>(MinItemWidthProperty, SpacingProperty, MaxColumnsProperty);
    }

    public double MinItemWidth { get => GetValue(MinItemWidthProperty); set => SetValue(MinItemWidthProperty, value); }
    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }
    public int MaxColumns { get => GetValue(MaxColumnsProperty); set => SetValue(MaxColumnsProperty, value); }

    private readonly List<double> _rowHeights = [];
    private int _columns = 1;
    private double _itemWidth;

    private static bool Counts(Control c) => c.IsVisible && (c.DesiredSize.Width > 0 || c.DesiredSize.Height > 0);

    protected override Size MeasureOverride(Size availableSize)
    {
        var spacing = Spacing;
        var width = double.IsInfinity(availableSize.Width)
            ? Math.Max(1, Children.Count) * (MinItemWidth + spacing) - spacing
            : availableSize.Width;
        _columns = Math.Max(1, (int)Math.Floor((width + spacing) / (MinItemWidth + spacing)));
        if (MaxColumns > 0) _columns = Math.Min(_columns, MaxColumns);
        _itemWidth = Math.Max(0, (width - (_columns - 1) * spacing) / _columns);

        _rowHeights.Clear();
        var col = 0;
        double rowHeight = 0;
        var constraint = new Size(_itemWidth, double.PositiveInfinity);
        foreach (var child in Children)
        {
            child.Measure(constraint);
            if (!Counts(child)) continue;
            rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);
            if (++col == _columns)
            {
                _rowHeights.Add(rowHeight);
                rowHeight = 0;
                col = 0;
            }
        }
        if (col > 0) _rowHeights.Add(rowHeight);

        double total = 0;
        foreach (var h in _rowHeights) total += h;
        if (_rowHeights.Count > 1) total += (_rowHeights.Count - 1) * spacing;
        return new Size(width, total);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var spacing = Spacing;
        var itemWidth = Math.Max(0, (finalSize.Width - (_columns - 1) * spacing) / _columns);
        int col = 0, row = 0;
        double y = 0;
        foreach (var child in Children)
        {
            if (!Counts(child))
            {
                child.Arrange(new Rect(0, 0, 0, 0));
                continue;
            }
            var h = row < _rowHeights.Count ? _rowHeights[row] : child.DesiredSize.Height;
            child.Arrange(new Rect(col * (itemWidth + spacing), y, itemWidth, h));
            if (++col == _columns)
            {
                col = 0;
                y += h + spacing;
                row++;
            }
        }
        return finalSize;
    }
}
