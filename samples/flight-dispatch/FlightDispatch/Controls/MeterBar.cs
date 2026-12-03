using System;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace FlightDispatch.Controls;

/// <summary>A slim rounded progress bar that fills to its value when it first appears.</summary>
public class MeterBar : Control
{
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<MeterBar, double>(nameof(Value));

    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<MeterBar, double>(nameof(Progress));

    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<MeterBar, IBrush?>(nameof(Fill));

    public static readonly StyledProperty<IBrush?> TrackProperty =
        AvaloniaProperty.Register<MeterBar, IBrush?>(nameof(Track));

    public static readonly StyledProperty<int> StaggerProperty =
        AvaloniaProperty.Register<MeterBar, int>(nameof(Stagger));

    private bool _started;

    static MeterBar()
    {
        AffectsRender<MeterBar>(ProgressProperty, FillProperty, TrackProperty);
    }

    /// <summary>The target fill, 0 to 1.</summary>
    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>The fill currently drawn, mid-animation.</summary>
    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public IBrush? Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public IBrush? Track
    {
        get => GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    /// <summary>Position in a list; later bars start a little later.</summary>
    public int Stagger
    {
        get => GetValue(StaggerProperty);
        set => SetValue(StaggerProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        var radius = bounds.Height / 2;
        if (Track is { } track)
        {
            context.DrawRectangle(track, null, bounds, radius, radius);
        }

        var width = bounds.Width * Math.Clamp(Progress, 0, 1);
        if (Fill is { } fill && width > 0.5)
        {
            // Never narrower than a full pill end, so small values still read as rounded.
            width = Math.Max(width, bounds.Height);
            context.DrawRectangle(fill, null, new Rect(0, 0, width, bounds.Height), radius, radius);
        }
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 120 : availableSize.Width, double.IsNaN(Height) ? 8 : Height);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        Transitions =
        [
            new DoubleTransition
            {
                Property = ProgressProperty,
                Duration = TimeSpan.FromMilliseconds(1100),
                Easing = new CubicEaseOut()
            }
        ];

        DispatcherTimer.RunOnce(
            () =>
            {
                _started = true;
                Progress = Value;
            },
            TimeSpan.FromMilliseconds(650 + Stagger * 90));
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _started = false;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ValueProperty && _started)
        {
            Progress = Value;
        }
    }
}
