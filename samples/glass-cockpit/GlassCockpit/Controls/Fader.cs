using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using GlassCockpit.Drawing;

namespace GlassCockpit.Controls;

/// <summary>A slotted linear control with a machined cap, used on the simulation panel.</summary>
public sealed class Fader : Control
{
    public static readonly StyledProperty<double> MinimumProperty =
        AvaloniaProperty.Register<Fader, double>(nameof(Minimum));

    public static readonly StyledProperty<double> MaximumProperty =
        AvaloniaProperty.Register<Fader, double>(nameof(Maximum), 1);

    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<Fader, double>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    public double Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    const double CapW = 16, Pad = CapW / 2 + 2;

    static readonly ImmutableSolidColorBrush Slot = Gfx.B(0x141210);
    static readonly ImmutablePen SlotEdge = Gfx.P(Gfx.B(0x000000, 150), 1);
    static readonly ImmutablePen SlotLip = Gfx.P(Gfx.B(0xFFFFFF, 60), 1);
    static readonly ImmutablePen Tick = Gfx.P(Gfx.B(0x3B362F, 170), 1);
    static readonly ImmutableSolidColorBrush Cap = Gfx.B(0x35322F);
    static readonly ImmutableSolidColorBrush CapDown = Gfx.B(0x2A2826);
    static readonly ImmutablePen CapEdge = Gfx.P(Gfx.B(0x6A655F), 1);
    static readonly ImmutablePen CapMark = Gfx.P(Gfx.B(0xF4F1EA), 2);
    static readonly ImmutablePen FocusRing = Gfx.P(Gfx.Cyan, 1.2);

    bool _dragging;

    static Fader()
    {
        AffectsRender<Fader>(ValueProperty, MinimumProperty, MaximumProperty);
        FocusableProperty.OverrideDefaultValue<Fader>(true);
    }

    public Fader()
    {
        Height = 30;
        Cursor = new Cursor(StandardCursorType.SizeWestEast);
    }

    double Range => Math.Max(1e-9, Maximum - Minimum);

    void SetFrom(Point p)
    {
        double f = Math.Clamp((p.X - Pad) / Math.Max(1, Bounds.Width - Pad * 2), 0, 1);
        SetCurrentValue(ValueProperty, Minimum + f * Range);
    }

    void Nudge(double fraction)
        => SetCurrentValue(ValueProperty, Math.Clamp(Value + fraction * Range, Minimum, Maximum));

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        _dragging = true;
        e.Pointer.Capture(this);
        e.PreventGestureRecognition();
        SetFrom(e.GetPosition(this));
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging) return;
        SetFrom(e.GetPosition(this));
        e.PreventGestureRecognition();
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragging) return;
        _dragging = false;
        e.Pointer.Capture(null);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = false;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (!IsFocused) return;
        Nudge(e.Delta.Y > 0 ? 0.04 : -0.04);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.Key)
        {
            case Key.Right: case Key.Up: Nudge(0.02); break;
            case Key.Left: case Key.Down: Nudge(-0.02); break;
            case Key.PageUp: Nudge(0.1); break;
            case Key.PageDown: Nudge(-0.1); break;
            case Key.Home: Nudge(-1); break;
            case Key.End: Nudge(1); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        InvalidateVisual();
    }

    public override void Render(DrawingContext c)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 30) return;
        // Transparent fill so the whole strip takes pointer input.
        c.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        double cy = h / 2 - 3, x0 = Pad, x1 = w - Pad;
        var slot = new Rect(x0 - 3, cy - 3, x1 - x0 + 6, 6);
        c.DrawRectangle(Slot, SlotEdge, slot, 3, 3);
        Gfx.Line(c, SlotLip, slot.X + 3, slot.Bottom + 1, slot.Right - 3, slot.Bottom + 1);
        for (int i = 0; i <= 10; i++)
        {
            double x = x0 + (x1 - x0) * i / 10;
            Gfx.Line(c, Tick, x, cy + 8, x, cy + (i % 5 == 0 ? 14 : 11));
        }
        double f = Math.Clamp((Value - Minimum) / Range, 0, 1);
        double cx = x0 + (x1 - x0) * f;
        var cap = new Rect(cx - CapW / 2, cy - 11, CapW, 22);
        c.DrawRectangle(_dragging ? CapDown : Cap, CapEdge, cap, 3, 3);
        Gfx.Line(c, CapMark, cx, cap.Y + 4, cx, cap.Bottom - 4);
        if (IsFocused) c.DrawRectangle(null, FocusRing, cap.Inflate(2), 4, 4);
    }
}
