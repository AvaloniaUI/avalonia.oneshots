using System;
using System.Windows.Input;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using GlassCockpit.Drawing;

namespace GlassCockpit.Controls;

/// <summary>
/// A recessed rotary encoder. Turn it by dragging, with the mouse wheel or with the arrow keys;
/// press it (click without dragging, Enter or Space) for its push function.
/// It has no value of its own: like a real encoder it only reports detents.
/// </summary>
public sealed class RotaryKnob : Control
{
    public static readonly StyledProperty<ICommand?> StepCommandProperty =
        AvaloniaProperty.Register<RotaryKnob, ICommand?>(nameof(StepCommand));

    public static readonly StyledProperty<ICommand?> PushCommandProperty =
        AvaloniaProperty.Register<RotaryKnob, ICommand?>(nameof(PushCommand));

    public static readonly StyledProperty<bool> IsLitProperty =
        AvaloniaProperty.Register<RotaryKnob, bool>(nameof(IsLit));

    public static readonly StyledProperty<double> AngleProperty =
        AvaloniaProperty.Register<RotaryKnob, double>(nameof(Angle));

    public static readonly StyledProperty<double> PressProperty =
        AvaloniaProperty.Register<RotaryKnob, double>(nameof(Press));

    public ICommand? StepCommand { get => GetValue(StepCommandProperty); set => SetValue(StepCommandProperty, value); }
    public ICommand? PushCommand { get => GetValue(PushCommandProperty); set => SetValue(PushCommandProperty, value); }
    public bool IsLit { get => GetValue(IsLitProperty); set => SetValue(IsLitProperty, value); }
    public double Angle { get => GetValue(AngleProperty); set => SetValue(AngleProperty, value); }
    public double Press { get => GetValue(PressProperty); set => SetValue(PressProperty, value); }

    const double PxPerDetent = 5, DegPerDetent = 15;

    static readonly ImmutableSolidColorBrush Well = Gfx.B(0x1A1816);
    static readonly ImmutableSolidColorBrush Skirt = Gfx.B(0x2C2A27);
    static readonly ImmutableSolidColorBrush Cap = Gfx.B(0x3B3835);
    static readonly ImmutableSolidColorBrush CapDown = Gfx.B(0x302E2B);
    static readonly ImmutablePen WellEdge = Gfx.P(Gfx.B(0x000000, 130), 1.5);
    static readonly ImmutablePen WellLip = Gfx.P(Gfx.B(0xFFFFFF, 70), 1);
    static readonly ImmutablePen Knurl = Gfx.P(Gfx.B(0x57534E), 1.4);
    static readonly ImmutablePen CapEdge = Gfx.P(Gfx.B(0x6A655F), 1);
    static readonly ImmutablePen Mark = Gfx.P(Gfx.B(0xF4F1EA), 2.4, true);
    static readonly ImmutablePen Glow = Gfx.P(Gfx.B(0xFFD08A, 200), 1.6);
    static readonly ImmutablePen FocusRing = Gfx.P(Gfx.Cyan, 1.5);

    bool _dragging, _moved;
    Point _last;
    double _acc;

    static RotaryKnob()
    {
        AffectsRender<RotaryKnob>(AngleProperty, PressProperty, IsLitProperty);
        FocusableProperty.OverrideDefaultValue<RotaryKnob>(true);
    }

    public RotaryKnob()
    {
        Cursor = new Cursor(StandardCursorType.SizeAll);
        Transitions = new Transitions
        {
            new DoubleTransition { Property = AngleProperty, Duration = TimeSpan.FromMilliseconds(90) },
            new DoubleTransition { Property = PressProperty, Duration = TimeSpan.FromMilliseconds(70) },
        };
    }

    void Step(int steps)
    {
        if (steps == 0) return;
        Angle += steps * DegPerDetent;
        var cmd = StepCommand;
        if (cmd != null && cmd.CanExecute(steps)) cmd.Execute(steps);
    }

    void Push()
    {
        var cmd = PushCommand;
        if (cmd != null && cmd.CanExecute(null)) cmd.Execute(null);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        _dragging = true;
        _moved = false;
        _acc = 0;
        _last = e.GetPosition(this);
        Press = 1;
        e.Pointer.Capture(this);
        e.PreventGestureRecognition();
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging) return;
        var p = e.GetPosition(this);
        _acc += (p.X - _last.X) - (p.Y - _last.Y);
        _last = p;
        int steps = (int)(_acc / PxPerDetent);
        if (steps != 0)
        {
            _acc -= steps * PxPerDetent;
            _moved = true;
            Press = 0;
            Step(steps);
        }
        e.PreventGestureRecognition();
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragging) return;
        _dragging = false;
        Press = 0;
        e.Pointer.Capture(null);
        if (!_moved) Push();
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = false;
        Press = 0;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        double d = Math.Abs(e.Delta.Y) >= Math.Abs(e.Delta.X) ? e.Delta.Y : e.Delta.X;
        if (d == 0) return;
        Step(d > 0 ? 1 : -1);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.Key)
        {
            case Key.Up: case Key.Right: Step(1); break;
            case Key.Down: case Key.Left: Step(-1); break;
            case Key.PageUp: Step(10); break;
            case Key.PageDown: Step(-10); break;
            case Key.Enter: case Key.Space: Push(); break;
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
        double s = Math.Min(Bounds.Width, Bounds.Height);
        if (s < 8) return;
        var o = new Point(Bounds.Width / 2, Bounds.Height / 2);
        double well = s * 0.5 - 1, skirt = s * 0.41, cap = s * (0.30 - 0.012 * Press);

        c.DrawEllipse(Well, WellEdge, o, well, well);
        c.DrawEllipse(null, IsLit ? Glow : WellLip, o, well + 0.5, well + 0.5);
        if (IsFocused) c.DrawEllipse(null, FocusRing, o, well - 2.5, well - 2.5);

        c.DrawEllipse(Skirt, null, o, skirt, skirt);
        using (c.PushTransform(Gfx.Rot(Angle) * Matrix.CreateTranslation(o.X, o.Y)))
        {
            for (int i = 0; i < 24; i++)
            {
                double a = i * 15 * Math.PI / 180, sa = Math.Sin(a), ca = Math.Cos(a);
                c.DrawLine(Knurl, new Point(sa * (skirt - s * 0.075), -ca * (skirt - s * 0.075)), new Point(sa * (skirt - 1), -ca * (skirt - 1)));
            }
            c.DrawEllipse(Press > 0.5 ? CapDown : Cap, CapEdge, new Point(0, 0), cap, cap);
            c.DrawLine(Mark, new Point(0, -cap * 0.38), new Point(0, -cap + 2.5));
        }
    }
}
