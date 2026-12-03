using System;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Threading;

namespace FlightDispatch.Controls;

/// <summary>A text block that counts towards its value instead of jumping to it.</summary>
public class AnimatedNumber : TextBlock
{
    public static readonly StyledProperty<int> ValueProperty =
        AvaloniaProperty.Register<AnimatedNumber, int>(nameof(Value));

    public static readonly StyledProperty<double> ShownProperty =
        AvaloniaProperty.Register<AnimatedNumber, double>(nameof(Shown));

    public static readonly StyledProperty<TimeSpan> DurationProperty =
        AvaloniaProperty.Register<AnimatedNumber, TimeSpan>(nameof(Duration), TimeSpan.FromMilliseconds(1100));

    private bool _started;

    public AnimatedNumber()
    {
        Text = "0";
    }

    /// <summary>The number to count to.</summary>
    public int Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>The number currently on screen, mid-count.</summary>
    public double Shown
    {
        get => GetValue(ShownProperty);
        set => SetValue(ShownProperty, value);
    }

    public TimeSpan Duration
    {
        get => GetValue(DurationProperty);
        set => SetValue(DurationProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        Transitions =
        [
            new DoubleTransition { Property = ShownProperty, Duration = Duration, Easing = new CubicEaseOut() }
        ];

        // Start from zero once the first frame is up, so the count is visible on load.
        DispatcherTimer.RunOnce(
            () =>
            {
                _started = true;
                Shown = Value;
            },
            TimeSpan.FromMilliseconds(350));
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
            Shown = Value;
        }
        else if (change.Property == ShownProperty)
        {
            Text = Math.Round(Shown).ToString("N0");
        }
    }
}
