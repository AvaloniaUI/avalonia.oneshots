using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;

namespace InfusionPumpSim.Controls;

/// <summary>
/// A text block that shows a number and glides to each new value instead of jumping.
/// A value of NaN shows a "no signal" placeholder.
/// </summary>
public class RollingNumber : TextBlock
{
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<RollingNumber, double>(nameof(Value));
    public static readonly StyledProperty<string> FormatProperty =
        AvaloniaProperty.Register<RollingNumber, string>(nameof(Format), "0.0");

    private double _shown;
    private double _target;
    private bool _animating;
    private bool _primed;
    private TimeSpan _last;

    public RollingNumber()
    {
        Text = "0";
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public string Format { get => GetValue(FormatProperty); set => SetValue(FormatProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FormatProperty)
        {
            Show();
        }
        else if (change.Property == ValueProperty)
        {
            double v = Value;
            if (double.IsNaN(v) || double.IsInfinity(v))
            {
                _primed = false;
                Text = "- -";
                return;
            }

            _target = v;
            var top = TopLevel.GetTopLevel(this);
            if (!_primed || top == null)
            {
                // The first value, and any value set while off screen, appears at once.
                _primed = true;
                _shown = v;
                Show();
            }
            else if (!_animating)
            {
                _animating = true;
                _last = TimeSpan.MinValue;
                top.RequestAnimationFrame(Step);
            }
        }
    }

    private void Step(TimeSpan now)
    {
        double dt = _last == TimeSpan.MinValue ? 0.016 : Math.Clamp((now - _last).TotalSeconds, 0, 0.1);
        _last = now;
        _shown += (_target - _shown) * (1 - Math.Exp(-dt / 0.085));

        var top = TopLevel.GetTopLevel(this);
        if (Math.Abs(_target - _shown) < 0.004 || top == null || !_primed)
        {
            _shown = _target;
            _animating = false;
        }
        else
        {
            top.RequestAnimationFrame(Step);
        }
        if (_primed) Show();
    }

    private void Show() => Text = _shown.ToString(Format, CultureInfo.InvariantCulture);
}

/// <summary>
/// Lays two children side by side when <see cref="Wide"/> is set and stacks them otherwise.
/// A container query flips <see cref="Wide"/>, so each screen reflows with the device width.
/// </summary>
public class TwoPane : Panel
{
    public static readonly StyledProperty<bool> WideProperty =
        AvaloniaProperty.Register<TwoPane, bool>(nameof(Wide));
    public static readonly StyledProperty<double> RatioProperty =
        AvaloniaProperty.Register<TwoPane, double>(nameof(Ratio), 0.5);
    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<TwoPane, double>(nameof(Spacing), 12);

    static TwoPane()
    {
        AffectsMeasure<TwoPane>(WideProperty, RatioProperty, SpacingProperty);
    }

    public bool Wide { get => GetValue(WideProperty); set => SetValue(WideProperty, value); }
    public double Ratio { get => GetValue(RatioProperty); set => SetValue(RatioProperty, value); }
    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    private bool SideBySide(double width) => Wide && Children.Count >= 2 && !double.IsInfinity(width);

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = availableSize.Width;
        if (SideBySide(width))
        {
            double first = Math.Max(0, (width - Spacing) * Math.Clamp(Ratio, 0.1, 0.9));
            double second = Math.Max(0, width - Spacing - first);
            Children[0].Measure(new Size(first, availableSize.Height));
            Children[1].Measure(new Size(second, availableSize.Height));
            return new Size(width, Math.Max(Children[0].DesiredSize.Height, Children[1].DesiredSize.Height));
        }

        double height = 0, widest = 0;
        for (int i = 0; i < Children.Count; i++)
        {
            Children[i].Measure(new Size(width, double.PositiveInfinity));
            height += Children[i].DesiredSize.Height + (i > 0 ? Spacing : 0);
            widest = Math.Max(widest, Children[i].DesiredSize.Width);
        }
        return new Size(double.IsInfinity(width) ? widest : width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (SideBySide(finalSize.Width))
        {
            double first = Math.Max(0, (finalSize.Width - Spacing) * Math.Clamp(Ratio, 0.1, 0.9));
            double second = Math.Max(0, finalSize.Width - Spacing - first);
            Children[0].Arrange(new Rect(0, 0, first, finalSize.Height));
            Children[1].Arrange(new Rect(first + Spacing, 0, second, finalSize.Height));
            return finalSize;
        }

        double y = 0;
        for (int i = 0; i < Children.Count; i++)
        {
            double h = Children[i].DesiredSize.Height;
            Children[i].Arrange(new Rect(0, y, finalSize.Width, h));
            y += h + Spacing;
        }
        return finalSize;
    }
}
