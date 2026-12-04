using System;
using Avalonia;
using Avalonia.Controls;

namespace FlightDispatch.Controls;

/// <summary>
/// Two independent columns: a flexible main one and a fixed-width side one. When
/// <see cref="IsStacked"/> is set (by a container query, on a narrow view) the children fold
/// into one full-width column in the order they are declared.
/// </summary>
/// <remarks>
/// A Grid can't do this. Its rows tie the two columns together, so a tall card on the left
/// would open a gap between two short ones on the right.
/// </remarks>
public class SplitPanel : Panel
{
    public static readonly StyledProperty<bool> IsStackedProperty =
        AvaloniaProperty.Register<SplitPanel, bool>(nameof(IsStacked));

    public static readonly StyledProperty<double> SideWidthProperty =
        AvaloniaProperty.Register<SplitPanel, double>(nameof(SideWidth), 360);

    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<SplitPanel, double>(nameof(Spacing));

    /// <summary>Marks a child as belonging to the side column.</summary>
    public static readonly AttachedProperty<bool> SideProperty =
        AvaloniaProperty.RegisterAttached<SplitPanel, Control, bool>("Side");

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

    public static bool GetSide(Control control) => control.GetValue(SideProperty);

    public static void SetSide(Control control, bool value) => control.SetValue(SideProperty, value);

    protected override Size MeasureOverride(Size availableSize)
    {
        var stacked = IsStacked || double.IsInfinity(availableSize.Width);
        var mainWidth = stacked ? availableSize.Width : Math.Max(0, availableSize.Width - SideWidth - Spacing);
        double mainHeight = 0, sideHeight = 0, widest = 0;

        foreach (var child in Children)
        {
            if (!child.IsVisible)
            {
                continue;
            }

            var side = !stacked && GetSide(child);
            child.Measure(new Size(side ? SideWidth : mainWidth, double.PositiveInfinity));
            widest = Math.Max(widest, child.DesiredSize.Width);

            if (side)
            {
                sideHeight += child.DesiredSize.Height + Spacing;
            }
            else
            {
                mainHeight += child.DesiredSize.Height + Spacing;
            }
        }

        var height = Math.Max(0, Math.Max(mainHeight, sideHeight) - Spacing);
        return new Size(double.IsInfinity(availableSize.Width) ? widest : availableSize.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var stacked = IsStacked;
        var mainWidth = stacked ? finalSize.Width : Math.Max(0, finalSize.Width - SideWidth - Spacing);
        double mainY = 0, sideY = 0;

        foreach (var child in Children)
        {
            if (!child.IsVisible)
            {
                continue;
            }

            var height = child.DesiredSize.Height;

            if (!stacked && GetSide(child))
            {
                child.Arrange(new Rect(mainWidth + Spacing, sideY, SideWidth, height));
                sideY += height + Spacing;
            }
            else
            {
                child.Arrange(new Rect(0, mainY, mainWidth, height));
                mainY += height + Spacing;
            }
        }

        return finalSize;
    }
}
