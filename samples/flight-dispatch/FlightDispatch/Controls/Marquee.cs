using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace FlightDispatch.Controls;

/// <summary>
/// Scrolls its child sideways in a loop. The child must hold its content twice over, so the
/// strip can wrap by half its width without a visible seam. Hovering pauses it.
/// </summary>
public class Marquee : Decorator
{
    public static readonly StyledProperty<double> SpeedProperty =
        AvaloniaProperty.Register<Marquee, double>(nameof(Speed), 42);

    private readonly TranslateTransform _shift = new();
    private TopLevel? _topLevel;
    private TimeSpan? _last;
    private double _offset;
    private bool _paused;

    public Marquee()
    {
        ClipToBounds = true;
    }

    /// <summary>Pixels per second.</summary>
    public double Speed
    {
        get => GetValue(SpeedProperty);
        set => SetValue(SpeedProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Child is not { } child)
        {
            return default;
        }

        child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
        var width = double.IsInfinity(availableSize.Width) ? child.DesiredSize.Width : availableSize.Width;
        return new Size(width, child.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Child is { } child)
        {
            child.RenderTransform = _shift;
            child.Arrange(new Rect(0, 0, child.DesiredSize.Width, finalSize.Height));
        }

        return finalSize;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _last = null;
        _topLevel?.RequestAnimationFrame(OnFrame);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _topLevel = null;
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        _paused = true;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _paused = false;
    }

    private void OnFrame(TimeSpan time)
    {
        if (_topLevel is null)
        {
            return;
        }

        var elapsed = _last is { } last ? (time - last).TotalSeconds : 0;
        _last = time;

        var loop = (Child?.Bounds.Width ?? 0) / 2;
        if (!_paused && loop > 0 && elapsed is > 0 and < 0.5)
        {
            _offset = (_offset + Speed * elapsed) % loop;
            _shift.X = -_offset;
        }

        _topLevel.RequestAnimationFrame(OnFrame);
    }
}
