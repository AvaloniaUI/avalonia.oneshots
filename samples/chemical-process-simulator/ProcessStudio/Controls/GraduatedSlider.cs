using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using ProcessStudio.Rendering;

namespace ProcessStudio.Controls;

/// <summary>A drawn instrument scale with a draggable pointer, used for the adjustable process parameters.</summary>
public sealed class GraduatedSlider : Control
{
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<GraduatedSlider, double>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<double> MinimumProperty = AvaloniaProperty.Register<GraduatedSlider, double>(nameof(Minimum));

    public static readonly StyledProperty<double> MaximumProperty = AvaloniaProperty.Register<GraduatedSlider, double>(nameof(Maximum), 100);

    public static readonly StyledProperty<double> MajorStepProperty = AvaloniaProperty.Register<GraduatedSlider, double>(nameof(MajorStep), 20);

    public static readonly StyledProperty<IBrush?> AccentProperty = AvaloniaProperty.Register<GraduatedSlider, IBrush?>(nameof(Accent));

    private bool _dragging;
    private bool _focused;

    static GraduatedSlider()
    {
        AffectsRender<GraduatedSlider>(ValueProperty, MinimumProperty, MaximumProperty, AccentProperty, IsEnabledProperty);
        FocusableProperty.OverrideDefaultValue<GraduatedSlider>(true);
    }

    public GraduatedSlider()
    {
        Height = 36;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Minimum
    {
        get => GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public double MajorStep
    {
        get => GetValue(MajorStepProperty);
        set => SetValue(MajorStepProperty, value);
    }

    public IBrush? Accent
    {
        get => GetValue(AccentProperty);
        set => SetValue(AccentProperty, value);
    }

    private const double Pad = 8;

    private double X(double v) => Pad + (v - Minimum) / Math.Max(1e-9, Maximum - Minimum) * (Bounds.Width - 2 * Pad);

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width;
        if (w < 30) return;
        var accent = (Accent as ISolidColorBrush)?.Color ?? Bp.Turquoise;
        var enabled = IsEffectivelyEnabled;
        if (!enabled) accent = Bp.WithAlpha(Bp.Ink, 0.4);
        var y = 12.0;
        // Hit area so the whole strip is draggable.
        ctx.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        ctx.DrawLine(Bp.P(Bp.Ink, 1, enabled ? 0.55 : 0.25), new Point(Pad, y), new Point(w - Pad, y));
        var vx = X(Math.Clamp(Value, Minimum, Maximum));
        ctx.DrawRectangle(Bp.Brush(accent, 0.85), null, new Rect(Pad, y - 1.5, Math.Max(0, vx - Pad), 3));

        // Graduations: minor every fifth of a major step, figures on the majors.
        var range = Maximum - Minimum;
        var minor = MajorStep / 5;
        var count = (int)Math.Round(range / minor);
        var tick = Bp.P(Bp.Ink, 1, enabled ? 0.6 : 0.3);
        for (var i = 0; i <= count; i++)
        {
            var v = Minimum + i * minor;
            var x = Math.Round(X(v)) + 0.5;
            var major = i % 5 == 0;
            ctx.DrawLine(tick, new Point(x, y + 3), new Point(x, y + (major ? 9 : 6)));
            if (major)
            {
                var t = Bp.Text($"{v:0}", 7.5, Bp.WithAlpha(Bp.Ink, enabled ? 0.65 : 0.3));
                ctx.DrawText(t, new Point(Math.Clamp(x - t.Width / 2, 0, w - t.Width), y + 11));
            }
        }

        // Pointer.
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(vx, y + 2), true);
            c.LineTo(new Point(vx - 6, y - 8));
            c.LineTo(new Point(vx + 6, y - 8));
            c.EndFigure(true);
        }
        ctx.DrawGeometry(Bp.Brush(_dragging || _focused ? Bp.Ink : accent), Bp.P(Bp.PaperDeep, 1), g);
    }

    private void SetFrom(double x)
    {
        var v = Minimum + (x - Pad) / Math.Max(1, Bounds.Width - 2 * Pad) * (Maximum - Minimum);
        Value = Math.Round(Math.Clamp(v, Minimum, Maximum));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsEffectivelyEnabled) return;
        _dragging = true;
        e.Pointer.Capture(this);
        SetFrom(e.GetPosition(this).X);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging) SetFrom(e.GetPosition(this).X);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _focused = true;
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _focused = false;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = (Maximum - Minimum) / 50;
        if (e.Key is Key.Left or Key.Down) Value = Math.Clamp(Math.Round(Value - step), Minimum, Maximum);
        else if (e.Key is Key.Right or Key.Up) Value = Math.Clamp(Math.Round(Value + step), Minimum, Maximum);
        else return;
        e.Handled = true;
    }
}
