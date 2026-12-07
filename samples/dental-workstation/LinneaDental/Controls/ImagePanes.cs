using System;
using Avalonia;
using Avalonia.Controls;

namespace LinneaDental.Controls;

/// <summary>
/// Holds one or two image panes. Given a fixed height, two panes go side by side or one above the
/// other, whichever shows images of the current <see cref="Aspect"/> larger: wide panoramic views
/// stack, upright ones sit together. When the page gives no fixed height (the stacked layouts) they
/// sit together only while each can be <see cref="MinPaneWidth"/> wide, so comparison still works on
/// a phone, and each pane takes the height its width calls for.
/// </summary>
public sealed class ImagePanes : Panel
{
    public static readonly StyledProperty<double> GapProperty =
        AvaloniaProperty.Register<ImagePanes, double>(nameof(Gap), 10);

    public static readonly StyledProperty<double> MinPaneWidthProperty =
        AvaloniaProperty.Register<ImagePanes, double>(nameof(MinPaneWidth), 330);

    /// <summary>Width over height of the images being shown; it steers the arrangement.</summary>
    public static readonly StyledProperty<double> AspectProperty =
        AvaloniaProperty.Register<ImagePanes, double>(nameof(Aspect), 1.5);

    static ImagePanes()
    {
        AffectsMeasure<ImagePanes>(GapProperty, MinPaneWidthProperty, AspectProperty);
    }

    public double Aspect
    {
        get => GetValue(AspectProperty);
        set => SetValue(AspectProperty, value);
    }

    public double Gap
    {
        get => GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    public double MinPaneWidth
    {
        get => GetValue(MinPaneWidthProperty);
        set => SetValue(MinPaneWidthProperty, value);
    }

    private int Shown()
    {
        var n = 0;
        foreach (var child in Children)
            if (child.IsVisible) n++;
        return n;
    }

    private (bool Beside, Size Pane) Plan(Size available, int count)
    {
        var width = double.IsInfinity(available.Width) ? 720 : available.Width;
        var aspect = Math.Clamp(Aspect, 0.5, 4);
        var gaps = Gap * (count - 1);
        var beside = count > 1 && width >= MinPaneWidth * count + gaps;
        if (beside && !double.IsInfinity(available.Height))
        {
            // The width an image would be shown at in each arrangement.
            var together = Math.Min((width - gaps) / count, available.Height * aspect);
            var stacked = Math.Min(width, (available.Height - gaps) / count * aspect);
            beside = together >= stacked;
        }
        var paneWidth = beside ? (width - gaps) / count : width;
        double paneHeight;
        if (double.IsInfinity(available.Height))
            paneHeight = Math.Clamp(paneWidth / aspect, 190, 540);
        else if (beside || count <= 1)
            paneHeight = available.Height;
        else
            paneHeight = Math.Max(0, (available.Height - Gap * (count - 1)) / count);
        return (beside, new Size(Math.Max(0, paneWidth), Math.Max(0, paneHeight)));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var count = Shown();
        if (count == 0) return default;
        var (beside, pane) = Plan(availableSize, count);
        foreach (var child in Children)
            if (child.IsVisible) child.Measure(pane);
        var width = double.IsInfinity(availableSize.Width) ? 720 : availableSize.Width;
        var height = beside ? pane.Height : pane.Height * count + Gap * (count - 1);
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var count = Shown();
        if (count == 0) return finalSize;
        var (beside, _) = Plan(finalSize, count);
        var w = beside ? (finalSize.Width - Gap * (count - 1)) / count : finalSize.Width;
        var h = beside ? finalSize.Height : (finalSize.Height - Gap * (count - 1)) / count;
        var i = 0;
        foreach (var child in Children)
        {
            if (!child.IsVisible) continue;
            child.Arrange(beside ? new Rect(i * (w + Gap), 0, w, finalSize.Height) : new Rect(0, i * (h + Gap), finalSize.Width, h));
            i++;
        }
        return finalSize;
    }
}
