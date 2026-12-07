using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace AtcSimulator.Controls;

/// <summary>
/// A square-edged slider drawn as a hairline track with a thin thumb. Also used read-only as a progress bar.
/// </summary>
public sealed class ScrubBar : Control
{
    public static readonly StyledProperty<double> MinimumProperty =
        AvaloniaProperty.Register<ScrubBar, double>(nameof(Minimum));

    public static readonly StyledProperty<double> MaximumProperty =
        AvaloniaProperty.Register<ScrubBar, double>(nameof(Maximum), 1);

    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<ScrubBar, double>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Where the filled part of the track starts. NaN means the minimum.</summary>
    public static readonly StyledProperty<double> OriginProperty =
        AvaloniaProperty.Register<ScrubBar, double>(nameof(Origin), double.NaN);

    public static readonly StyledProperty<double> StepProperty =
        AvaloniaProperty.Register<ScrubBar, double>(nameof(Step));

    public static readonly StyledProperty<int> TickCountProperty =
        AvaloniaProperty.Register<ScrubBar, int>(nameof(TickCount));

    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<ScrubBar, bool>(nameof(IsReadOnly));

    private static readonly ImmutableSolidColorBrush Track = new ImmutableSolidColorBrush(Color.Parse("#59636C"));
    private static readonly ImmutableSolidColorBrush Fill = new ImmutableSolidColorBrush(Color.Parse("#B9F2D4"));
    private static readonly ImmutableSolidColorBrush Thumb = new ImmutableSolidColorBrush(Color.Parse("#EDE6D3"));
    private static readonly ImmutablePen TrackPen = new ImmutablePen(Track, 1);
    private static readonly Cursor Hand = new(StandardCursorType.SizeWestEast);
    private const double Pad = 4;

    private bool _dragging;

    static ScrubBar()
    {
        AffectsRender<ScrubBar>(MinimumProperty, MaximumProperty, ValueProperty, OriginProperty, TickCountProperty, IsReadOnlyProperty);
    }

    public double Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Origin { get => GetValue(OriginProperty); set => SetValue(OriginProperty, value); }
    public double Step { get => GetValue(StepProperty); set => SetValue(StepProperty, value); }
    public int TickCount { get => GetValue(TickCountProperty); set => SetValue(TickCountProperty, value); }
    public bool IsReadOnly { get => GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 120 : 0, IsReadOnly ? 8 : 20);

    private double XOf(double v)
    {
        var span = Maximum - Minimum;
        var u = span <= 0 ? 0 : Math.Clamp((v - Minimum) / span, 0, 1);
        return Pad + u * Math.Max(0, Bounds.Width - 2 * Pad);
    }

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        ctx.FillRectangle(Brushes.Transparent, new Rect(0, 0, w, h));
        var y = Math.Round(h / 2) + 0.5;

        if (IsReadOnly)
        {
            ctx.FillRectangle(Track, new Rect(Pad, y - 1.5, Math.Max(0, w - 2 * Pad), 3));
            ctx.FillRectangle(Fill, new Rect(Pad, y - 1.5, Math.Max(0, XOf(Value) - Pad), 3));
            return;
        }

        ctx.DrawLine(TrackPen, new Point(Pad, y), new Point(w - Pad, y));
        for (var i = 0; i < TickCount; i++)
        {
            var x = Math.Round(Pad + (w - 2 * Pad) * i / Math.Max(1, TickCount - 1)) + 0.5;
            ctx.DrawLine(TrackPen, new Point(x, y - 4), new Point(x, y + 4));
        }
        var from = XOf(double.IsNaN(Origin) ? Minimum : Origin);
        var to = XOf(Value);
        ctx.FillRectangle(Fill, new Rect(Math.Min(from, to), y - 1, Math.Abs(to - from), 2));
        ctx.FillRectangle(Thumb, new Rect(Math.Round(to) - 2, y - 7.5, 4, 15));
    }

    private void SetFrom(Point p)
    {
        var span = Maximum - Minimum;
        var u = Math.Clamp((p.X - Pad) / Math.Max(1, Bounds.Width - 2 * Pad), 0, 1);
        var v = Minimum + u * span;
        if (Step > 0) v = Math.Round(v / Step) * Step;
        SetCurrentValue(ValueProperty, Math.Clamp(v, Minimum, Maximum));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (IsReadOnly) return;
        _dragging = true;
        e.Pointer.Capture(this);
        e.Handled = true;
        SetFrom(e.GetPosition(this));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!IsReadOnly) Cursor = Hand;
        if (_dragging) SetFrom(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragging) return;
        _dragging = false;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = false;
    }
}
