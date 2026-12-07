using System;
using Avalonia;
using Avalonia.Controls;

namespace LinneaDental.Controls;

/// <summary>
/// Two children: a primary area and a side panel. Side by side on a wide view; stacked, primary first,
/// when <see cref="Stacked"/> is set (the shell's container queries set it on narrow views).
/// Put it in a ScrollViewer whose vertical scrolling is enabled only while stacked.
/// </summary>
public sealed class SplitPanel : Panel
{
    public static readonly StyledProperty<bool> StackedProperty =
        AvaloniaProperty.Register<SplitPanel, bool>(nameof(Stacked));

    public static readonly StyledProperty<double> SideWidthProperty =
        AvaloniaProperty.Register<SplitPanel, double>(nameof(SideWidth), 380);

    public static readonly StyledProperty<double> GapProperty =
        AvaloniaProperty.Register<SplitPanel, double>(nameof(Gap));

    public static readonly StyledProperty<double> StackedPrimaryHeightProperty =
        AvaloniaProperty.Register<SplitPanel, double>(nameof(StackedPrimaryHeight), double.NaN);

    private double _sideWidth;

    static SplitPanel()
    {
        AffectsMeasure<SplitPanel>(StackedProperty, SideWidthProperty, GapProperty, StackedPrimaryHeightProperty);
    }

    public bool Stacked
    {
        get => GetValue(StackedProperty);
        set => SetValue(StackedProperty, value);
    }

    /// <summary>Width of the side child when side by side. NaN lets it take its natural width.</summary>
    public double SideWidth
    {
        get => GetValue(SideWidthProperty);
        set => SetValue(SideWidthProperty, value);
    }

    public double Gap
    {
        get => GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    /// <summary>Height given to the primary child while stacked. NaN lets it take its natural height.</summary>
    public double StackedPrimaryHeight
    {
        get => GetValue(StackedPrimaryHeightProperty);
        set => SetValue(StackedPrimaryHeightProperty, value);
    }

    protected override Size MeasureOverride(Size available)
    {
        var primary = Children.Count > 0 ? Children[0] : null;
        var side = Children.Count > 1 ? Children[1] : null;
        var sideVisible = side is { IsVisible: true };
        if (Stacked)
        {
            var w = available.Width;
            var ph = double.IsNaN(StackedPrimaryHeight) ? double.PositiveInfinity : StackedPrimaryHeight;
            primary?.Measure(new Size(w, ph));
            side?.Measure(new Size(w, double.PositiveInfinity));
            var h = (double.IsNaN(StackedPrimaryHeight) ? primary?.DesiredSize.Height ?? 0 : StackedPrimaryHeight)
                    + (sideVisible ? Gap + side!.DesiredSize.Height : 0);
            var width = double.IsInfinity(w) ? Math.Max(primary?.DesiredSize.Width ?? 0, side?.DesiredSize.Width ?? 0) : w;
            return new Size(width, h);
        }
        else
        {
            double sw = 0;
            if (sideVisible)
            {
                if (double.IsNaN(SideWidth))
                {
                    // Natural width: the side child takes what it asks for.
                    side!.Measure(new Size(double.PositiveInfinity, available.Height));
                    sw = Math.Min(side.DesiredSize.Width, double.IsInfinity(available.Width) ? side.DesiredSize.Width : available.Width);
                }
                else
                {
                    sw = Math.Min(SideWidth, double.IsInfinity(available.Width) ? SideWidth : available.Width * 0.66);
                    side!.Measure(new Size(sw, available.Height));
                }
            }
            _sideWidth = sw;
            var gap = sideVisible ? Gap : 0;
            var pw = double.IsInfinity(available.Width) ? double.PositiveInfinity : Math.Max(0, available.Width - sw - gap);
            primary?.Measure(new Size(pw, available.Height));
            var width = double.IsInfinity(available.Width) ? (primary?.DesiredSize.Width ?? 0) + sw + gap : available.Width;
            var height = double.IsInfinity(available.Height)
                ? Math.Max(primary?.DesiredSize.Height ?? 0, side?.DesiredSize.Height ?? 0)
                : available.Height;
            return new Size(width, height);
        }
    }

    protected override Size ArrangeOverride(Size final)
    {
        var primary = Children.Count > 0 ? Children[0] : null;
        var side = Children.Count > 1 ? Children[1] : null;
        var sideVisible = side is { IsVisible: true };
        if (Stacked)
        {
            var ph = double.IsNaN(StackedPrimaryHeight) ? primary?.DesiredSize.Height ?? 0 : StackedPrimaryHeight;
            primary?.Arrange(new Rect(0, 0, final.Width, ph));
            if (sideVisible) side!.Arrange(new Rect(0, ph + Gap, final.Width, Math.Max(side.DesiredSize.Height, final.Height - ph - Gap)));
        }
        else
        {
            var sw = sideVisible ? Math.Min(_sideWidth, final.Width) : 0;
            var gap = sideVisible ? Gap : 0;
            primary?.Arrange(new Rect(0, 0, Math.Max(0, final.Width - sw - gap), final.Height));
            if (sideVisible) side!.Arrange(new Rect(final.Width - sw, 0, sw, final.Height));
        }
        return final;
    }
}
