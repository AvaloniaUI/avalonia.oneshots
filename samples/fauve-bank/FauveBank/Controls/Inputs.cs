using System;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using FauveBank.Services;

namespace FauveBank.Controls;

/// <summary>A drawn slider: hairline track, chartreuse fill, square aubergine thumb. Works with mouse, touch and arrow keys.</summary>
public class FSlider : Control
{
    public static readonly StyledProperty<double> MinimumProperty = AvaloniaProperty.Register<FSlider, double>(nameof(Minimum));
    public static readonly StyledProperty<double> MaximumProperty = AvaloniaProperty.Register<FSlider, double>(nameof(Maximum), 100);
    public static readonly StyledProperty<double> StepProperty = AvaloniaProperty.Register<FSlider, double>(nameof(Step), 1);
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<FSlider, double>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<FSlider, IBrush?>(nameof(Fill));

    private const double Thumb = 16;
    private bool _dragging;

    static FSlider()
    {
        AffectsRender<FSlider>(MinimumProperty, MaximumProperty, ValueProperty, FillProperty);
        FocusableProperty.OverrideDefaultValue<FSlider>(true);
    }

    public FSlider()
    {
        MinHeight = 40;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public double Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public double Step { get => GetValue(StepProperty); set => SetValue(StepProperty, value); }
    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 200 : availableSize.Width, 40);

    private double Fraction => Maximum <= Minimum ? 0 : Math.Clamp((Value - Minimum) / (Maximum - Minimum), 0, 1);

    private void Set(double raw)
    {
        var step = Step <= 0 ? 1 : Step;
        var v = Math.Round(raw / step) * step;
        Value = Math.Clamp(v, Minimum, Maximum);
    }

    private void Move(PointerEventArgs e)
    {
        var usable = Bounds.Width - Thumb;
        if (usable <= 0) return;
        var f = Math.Clamp((e.GetPosition(this).X - Thumb / 2) / usable, 0, 1);
        Set(Minimum + f * (Maximum - Minimum));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _dragging = true;
        e.Pointer.Capture(this);
        Focus();
        Move(e);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging) Move(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = Step <= 0 ? 1 : Step;
        if (e.Key is Key.Left or Key.Down) { Set(Value - step); e.Handled = true; }
        else if (e.Key is Key.Right or Key.Up) { Set(Value + step); e.Handled = true; }
    }

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0) return;
        ctx.FillRectangle(Brushes.Transparent, new Rect(0, 0, w, h));
        var y = h / 2;
        var x = Thumb / 2 + Fraction * (w - Thumb);
        ctx.FillRectangle(Ink.A(Ink.Aubergine, 0.22), new Rect(0, y - 1, w, 2));
        ctx.FillRectangle(Fill ?? Ink.B(Ink.Chartreuse), new Rect(0, y - 4, x, 8));
        ctx.DrawRectangle(null, new Pen(Ink.B(Ink.Aubergine), 1), new Rect(0.5, y - 3.5, Math.Max(0, x - 1), 7));
        ctx.FillRectangle(Ink.B(Ink.Aubergine), new Rect(x - Thumb / 2, y - 14, Thumb, 28));
        ctx.FillRectangle(Ink.B(Ink.Chartreuse), new Rect(x - 1, y - 7, 2, 14));
    }
}

/// <summary>A proportion bar whose fill glides to its new value.</summary>
public class Meter : Control
{
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<Meter, double>(nameof(Value));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<Meter, IBrush?>(nameof(Fill));
    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<Meter, IBrush?>(nameof(Track));
    public static readonly StyledProperty<bool> VerticalProperty = AvaloniaProperty.Register<Meter, bool>(nameof(Vertical));

    static Meter() => AffectsRender<Meter>(ValueProperty, FillProperty, TrackProperty, VerticalProperty);

    public Meter()
    {
        Transitions = new Transitions
        {
            new DoubleTransition { Property = ValueProperty, Duration = TimeSpan.FromMilliseconds(520), Easing = new CubicEaseOut() }
        };
    }

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public IBrush? Track { get => GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public bool Vertical { get => GetValue(VerticalProperty); set => SetValue(VerticalProperty, value); }

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        if (Track is { } track) ctx.FillRectangle(track, new Rect(0, 0, w, h));
        var v = Math.Clamp(Value, 0, 1);
        var fill = Fill ?? Ink.B(Ink.Aubergine);
        if (Vertical) ctx.FillRectangle(fill, new Rect(0, h * (1 - v), w, h * v));
        else ctx.FillRectangle(fill, new Rect(0, 0, w * v, h));
    }
}

/// <summary>Keeps chart tooltips and value-axis labels in step with the privacy switch.</summary>
public static class ChartPrivacy
{
    public static readonly AttachedProperty<bool> MaskProperty =
        AvaloniaProperty.RegisterAttached<ChartBase, bool>("Mask", typeof(ChartPrivacy));

    static ChartPrivacy()
    {
        MaskProperty.Changed.AddClassHandler<ChartBase>((chart, e) =>
        {
            if (e.NewValue is not true) return;
            Action handler = () => Apply(chart);
            chart.AttachedToVisualTree += (_, _) =>
            {
                Privacy.Changed += handler;
                Apply(chart);
            };
            chart.DetachedFromVisualTree += (_, _) => Privacy.Changed -= handler;
        });
    }

    public static bool GetMask(ChartBase chart) => chart.GetValue(MaskProperty);
    public static void SetMask(ChartBase chart, bool value) => chart.SetValue(MaskProperty, value);

    private static void Apply(ChartBase chart)
    {
        var show = !Privacy.Hidden;
        chart.IsTooltipEnabled = show;
        if (chart is CartesianChart { VerticalAxis: { } axis }) axis.ShowLabels = show;
    }
}
