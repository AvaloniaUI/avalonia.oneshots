using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using LinneaDental.Drawing;

namespace LinneaDental.Controls;

/// <summary>
/// A slim adjustment slider that rests at zero in the middle: the bar fills from the centre towards
/// the thumb. Drag or click to set, double click to return to zero; the arrow keys step, Home resets.
/// </summary>
public sealed class ImageSlider : Control
{
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<ImageSlider, double>(nameof(Value), defaultBindingMode: BindingMode.TwoWay,
            coerce: (o, v) => Math.Clamp(v, ((ImageSlider)o).Minimum, ((ImageSlider)o).Maximum));

    public static readonly StyledProperty<double> MinimumProperty =
        AvaloniaProperty.Register<ImageSlider, double>(nameof(Minimum), -1);

    public static readonly StyledProperty<double> MaximumProperty =
        AvaloniaProperty.Register<ImageSlider, double>(nameof(Maximum), 1);

    private static readonly IBrush TrackBrush = Palette.SageBrush;
    private static readonly Pen ThumbPen = new(Palette.CopperBrush, 1.5);
    private static readonly Pen FocusPen = new(Palette.CopperLightBrush, 2);
    private const double Inset = 10;

    private bool _dragging;
    private bool _keyboardFocus;

    static ImageSlider()
    {
        FocusableProperty.OverrideDefaultValue<ImageSlider>(true);
        AffectsRender<ImageSlider>(ValueProperty, MinimumProperty, MaximumProperty, BoundsProperty);
    }

    public ImageSlider()
    {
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

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 120 : Math.Min(availableSize.Width, 180), 34);

    private double XOf(double value)
    {
        var span = Math.Max(1e-9, Maximum - Minimum);
        return Inset + (value - Minimum) / span * Math.Max(1, Bounds.Width - 2 * Inset);
    }

    private double ValueAt(double x)
    {
        var t = Math.Clamp((x - Inset) / Math.Max(1, Bounds.Width - 2 * Inset), 0, 1);
        var v = Minimum + t * (Maximum - Minimum);
        // The middle is slightly sticky, so that zero is easy to find again.
        return Math.Abs(v) < 0.035 * (Maximum - Minimum) / 2 ? 0 : v;
    }

    public override void Render(DrawingContext dc)
    {
        var y = Bounds.Height / 2;
        var x0 = XOf(Minimum);
        var x1 = XOf(Maximum);
        var zero = XOf(Math.Clamp(0, Minimum, Maximum));
        var x = XOf(Value);
        // An invisible full-size rectangle makes the whole control a target, not only the track.
        dc.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        dc.DrawRectangle(TrackBrush, null, new Rect(x0, y - 1.5, x1 - x0, 3), 1.5, 1.5);
        dc.DrawRectangle(Palette.SageDeepBrush, null, new Rect(zero - 0.75, y - 5, 1.5, 10));
        if (Math.Abs(x - zero) > 0.5)
            dc.DrawRectangle(Palette.CopperBrush, null, new Rect(Math.Min(x, zero), y - 1.5, Math.Abs(x - zero), 3), 1.5, 1.5);
        if (_keyboardFocus) dc.DrawEllipse(null, FocusPen, new Point(x, y), 11.5, 11.5);
        dc.DrawEllipse(Palette.WhiteBrush, ThumbPen, new Point(x, y), _dragging ? 8.5 : 7.5, _dragging ? 8.5 : 7.5);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetCurrentPoint(this);
        if (e.Pointer.Type != PointerType.Touch && !point.Properties.IsLeftButtonPressed) return;
        Focus(NavigationMethod.Pointer);
        _keyboardFocus = false;
        if (e.ClickCount == 2)
        {
            Value = Math.Clamp(0, Minimum, Maximum);
            e.Handled = true;
            return;
        }
        _dragging = true;
        Value = ValueAt(point.Position.X);
        e.Pointer.Capture(this);
        e.PreventGestureRecognition();
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging) return;
        Value = ValueAt(e.GetPosition(this).X);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragging) return;
        _dragging = false;
        e.Pointer.Capture(null);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = false;
        InvalidateVisual();
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _keyboardFocus = e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional;
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _keyboardFocus = false;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = (Maximum - Minimum) / 40;
        switch (e.Key)
        {
            case Key.Left:
            case Key.Down:
                Value -= step;
                break;
            case Key.Right:
            case Key.Up:
                Value += step;
                break;
            case Key.Home:
            case Key.Escape when Math.Abs(Value) > 1e-9:
                Value = Math.Clamp(0, Minimum, Maximum);
                break;
            default:
                return;
        }
        _keyboardFocus = true;
        e.Handled = true;
        InvalidateVisual();
    }
}
