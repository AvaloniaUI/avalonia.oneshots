using System;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Styling;

namespace BedsideMonitor.Controls;

/// <summary>A TextBlock that briefly dips and recovers whenever its value changes.</summary>
public sealed class TransitionText : TextBlock
{
    private static readonly Animation Settle = new()
    {
        Duration = TimeSpan.FromMilliseconds(280),
        Easing = new CubicEaseOut(),
        Children =
        {
            new KeyFrame { Cue = new Cue(0), Setters = { new Setter(OpacityProperty, 0.5) } },
            new KeyFrame { Cue = new Cue(1), Setters = { new Setter(OpacityProperty, 1.0) } }
        }
    };

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty && IsEffectivelyVisible && change.OldValue is string { Length: > 0 })
            _ = Settle.RunAsync(this);
    }
}
