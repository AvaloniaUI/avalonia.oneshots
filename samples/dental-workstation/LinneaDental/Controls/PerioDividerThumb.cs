using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using LinneaDental.Drawing;

namespace LinneaDental.Controls;

/// <summary>
/// The grip on the before-and-after divider of the periodontal chart. A real focus stop: drag it with a
/// mouse or a finger, or focus it and use the arrow keys (Shift for larger steps, Home and End for the ends).
/// The chart owns it, places it on the divider and listens to <see cref="Dragged"/> and <see cref="Nudged"/>.
/// </summary>
public sealed class PerioDividerThumb : Control
{
    public const double Extent = 46;

    private bool _dragging;
    private bool _hover;
    private bool _keyboardFocus;
    private double _grab;

    static PerioDividerThumb()
    {
        FocusableProperty.OverrideDefaultValue<PerioDividerThumb>(true);
    }

    public PerioDividerThumb()
    {
        Width = Extent;
        Height = Extent;
        FocusAdorner = null;
        Cursor = new Cursor(StandardCursorType.SizeWestEast);
        AutomationProperties.SetName(this, "Before and after divider");
        ToolTip.SetTip(this, "Drag to wipe between the two examinations. Arrow keys move it when it has the focus.");
    }

    /// <summary>The pointer is dragging the grip: the wanted divider position, in the chart's coordinates.</summary>
    public event Action<double>? Dragged;

    /// <summary>A key asked for a step: the change to the divider position as a fraction; infinity means all the way.</summary>
    public event Action<double>? Nudged;

    public override void Render(DrawingContext dc)
    {
        base.Render(dc);
        var c = new Point(Bounds.Width / 2, Bounds.Height / 2);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        var active = _dragging || _hover || IsFocused;
        var r = _dragging ? 18.5 : 17.0;
        dc.DrawEllipse(Palette.Brush(Palette.Forest, 0.07), null, c + new Vector(0, 1.5), r + 1.5, r + 1.5);
        dc.DrawEllipse(Palette.WhiteBrush, new Pen(active ? Palette.CopperBrush : Palette.CopperLightBrush, active ? 2 : 1.4), c, r, r);
        var pen = new Pen(active ? Palette.CopperBrush : Palette.ForestSoftBrush, 1.7, null, PenLineCap.Round, PenLineJoin.Round);
        dc.DrawGeometry(null, pen, ToothArt.Polyline(new[] { c + new Vector(-5, -5), c + new Vector(-10, 0), c + new Vector(-5, 5) }));
        dc.DrawGeometry(null, pen, ToothArt.Polyline(new[] { c + new Vector(5, -5), c + new Vector(10, 0), c + new Vector(5, 5) }));
        dc.DrawLine(new Pen(Palette.FaintBrush, 1.2, null, PenLineCap.Round), c + new Vector(0, -6), c + new Vector(0, 6));
        if (_keyboardFocus)
            dc.DrawEllipse(null, new Pen(Palette.ForestBrush, 1.2, new DashStyle(new[] { 1.0, 2.6 }, 0), PenLineCap.Round), c, r + 4, r + 4);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (this.GetVisualParent() is not { } parent) return;
        Focus(NavigationMethod.Pointer);
        _keyboardFocus = false;
        _dragging = true;
        // Keep the divider under the same part of the grip that was taken hold of.
        _grab = e.GetPosition(this).X - Bounds.Width / 2;
        e.Pointer.Capture(this);
        e.Handled = true;
        Dragged?.Invoke(e.GetPosition(parent).X - _grab);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging || this.GetVisualParent() is not { } parent) return;
        Dragged?.Invoke(e.GetPosition(parent).X - _grab);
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

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        _hover = e.Pointer.Type != PointerType.Touch;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = false;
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
        var step = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? 0.1 : 0.02;
        switch (e.Key)
        {
            case Key.Left: Nudged?.Invoke(-step); break;
            case Key.Right: Nudged?.Invoke(step); break;
            case Key.Home: Nudged?.Invoke(double.NegativeInfinity); break;
            case Key.End: Nudged?.Invoke(double.PositiveInfinity); break;
            default: return;
        }
        _keyboardFocus = true;
        e.Handled = true;
        InvalidateVisual();
    }
}
