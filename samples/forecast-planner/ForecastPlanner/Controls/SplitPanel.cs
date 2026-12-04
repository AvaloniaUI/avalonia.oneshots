using System;
using Avalonia;
using Avalonia.Controls;

namespace ForecastPlanner.Controls;

/// <summary>
/// Lays out a main child and a side child. Stacked, the side sits under the main content; otherwise the
/// side takes a fixed width on the right. <see cref="IsStacked"/> is a styled property so that a container
/// query can switch between the two, which a Grid's column definitions do not allow.
/// </summary>
public class SplitPanel : Panel
{
    public static readonly StyledProperty<bool> IsStackedProperty =
        AvaloniaProperty.Register<SplitPanel, bool>(nameof(IsStacked), true);

    public static readonly StyledProperty<double> SideWidthProperty =
        AvaloniaProperty.Register<SplitPanel, double>(nameof(SideWidth), 340);

    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<SplitPanel, double>(nameof(Spacing), 16);

    static SplitPanel()
    {
        AffectsMeasure<SplitPanel>(IsStackedProperty, SideWidthProperty, SpacingProperty);
    }

    public bool IsStacked
    {
        get => GetValue(IsStackedProperty);
        set => SetValue(IsStackedProperty, value);
    }

    public double SideWidth
    {
        get => GetValue(SideWidthProperty);
        set => SetValue(SideWidthProperty, value);
    }

    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    private bool SideBySide(double width) =>
        !IsStacked && Children.Count == 2 && !double.IsInfinity(width) && width > SideWidth * 2;

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = availableSize.Width;
        if (SideBySide(width))
        {
            var mainWidth = Math.Max(0, width - SideWidth - Spacing);
            Children[0].Measure(new Size(mainWidth, double.PositiveInfinity));
            Children[1].Measure(new Size(SideWidth, double.PositiveInfinity));
            return new Size(width, Math.Max(Children[0].DesiredSize.Height, Children[1].DesiredSize.Height));
        }

        double height = 0, widest = 0;
        var visible = 0;
        foreach (var child in Children)
        {
            child.Measure(new Size(width, double.PositiveInfinity));
            if (!child.IsVisible)
                continue;
            height += child.DesiredSize.Height;
            widest = Math.Max(widest, child.DesiredSize.Width);
            visible++;
        }

        height += Math.Max(0, visible - 1) * Spacing;
        return new Size(double.IsInfinity(width) ? widest : width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (SideBySide(finalSize.Width))
        {
            var mainWidth = Math.Max(0, finalSize.Width - SideWidth - Spacing);
            Children[0].Arrange(new Rect(0, 0, mainWidth, finalSize.Height));
            // The main card fills the row; the side card stays as tall as its content unless it is the taller.
            var sideHeight = Math.Min(finalSize.Height, Children[1].DesiredSize.Height);
            if (Children[1].DesiredSize.Height >= Children[0].DesiredSize.Height)
                sideHeight = finalSize.Height;
            Children[1].Arrange(new Rect(mainWidth + Spacing, 0, SideWidth, sideHeight));
            return finalSize;
        }

        double y = 0;
        foreach (var child in Children)
        {
            if (!child.IsVisible)
                continue;
            child.Arrange(new Rect(0, y, finalSize.Width, child.DesiredSize.Height));
            y += child.DesiredSize.Height + Spacing;
        }

        return finalSize;
    }
}
