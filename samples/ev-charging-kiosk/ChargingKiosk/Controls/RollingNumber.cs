using System;
using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;

namespace ChargingKiosk.Controls;

/// <summary>
/// A numeric readout that rolls to each new value instead of jumping: the value itself is
/// transitioned, and the text is re-formatted on every animated step.
/// </summary>
public class RollingNumber : TextBlock
{
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<RollingNumber, double>(nameof(Value));

    public static readonly StyledProperty<string> FormatProperty =
        AvaloniaProperty.Register<RollingNumber, string>(nameof(Format), "0");

    public RollingNumber()
    {
        Transitions =
        [
            new DoubleTransition
            {
                Property = ValueProperty,
                Duration = TimeSpan.FromMilliseconds(420),
                Easing = new CubicEaseOut()
            }
        ];
        Text = Value.ToString(Format, CultureInfo.InvariantCulture);
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public string Format
    {
        get => GetValue(FormatProperty);
        set => SetValue(FormatProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty || change.Property == FormatProperty)
            Text = Value.ToString(Format, CultureInfo.InvariantCulture);
    }
}
