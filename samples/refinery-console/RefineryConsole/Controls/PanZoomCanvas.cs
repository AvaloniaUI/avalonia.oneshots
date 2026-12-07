using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using RefineryConsole.Simulation;

namespace RefineryConsole.Controls;

/// <summary>A custom-drawn control bound to the console state, redrawn on data ticks and on animation frames.</summary>
public abstract class LiveControl : Control
{
    public static readonly StyledProperty<ConsoleContext?> ContextProperty =
        AvaloniaProperty.Register<LiveControl, ConsoleContext?>(nameof(Context));

    public ConsoleContext? Context
    {
        get => GetValue(ContextProperty);
        set => SetValue(ContextProperty, value);
    }

    /// <summary>When set the control redraws about thirty times a second while visible.</summary>
    protected bool Animate;
    protected double Clock;
    private bool _attached, _dirty = true;
    private TimeSpan _last;
    private double _sinceRender;

    protected void Dirty() => _dirty = true;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ContextProperty)
        {
            if (change.OldValue is ConsoleContext old)
            {
                old.Tick -= Dirty;
                old.SelectionChanged -= Dirty;
            }
            if (change.NewValue is ConsoleContext ctx)
            {
                ctx.Tick += Dirty;
                ctx.SelectionChanged += Dirty;
            }
            OnContextChanged(change.OldValue as ConsoleContext, change.NewValue as ConsoleContext);
            Dirty();
        }
    }

    protected virtual void OnContextChanged(ConsoleContext? old, ConsoleContext? ctx) { }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        _last = default;
        TopLevel.GetTopLevel(this)?.RequestAnimationFrame(Frame);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
    }

    private void Frame(TimeSpan t)
    {
        if (!_attached) return;
        double dt = _last == default ? 0 : Math.Min((t - _last).TotalSeconds, 0.1);
        _last = t;
        if (IsEffectivelyVisible)
        {
            Clock += dt;
            bool moving = OnFrame(dt);
            _sinceRender += dt;
            if (moving || _dirty || (Animate && _sinceRender >= 0.032))
            {
                _dirty = false;
                _sinceRender = 0;
                InvalidateVisual();
            }
        }
        TopLevel.GetTopLevel(this)?.RequestAnimationFrame(Frame);
    }

    /// <summary>Advance animation state; return true when the view itself is still moving.</summary>
    protected virtual bool OnFrame(double dt) => false;
}

/// <summary>Adds a camera with cursor-centred zoom, drag panning and two-finger pinch.</summary>
public abstract class PanZoomCanvas : LiveControl
{
    protected double Scale = 1;
    protected Vector Off;
    private double _tScale = 1;
    private Vector _tOff;
    private bool _fitted = true;

    private readonly Dictionary<int, Point> _pts = new();
    private Point _pressAt;
    private bool _moved;
    private object? _dragItem;
    private double _pinchDist, _pinchScale;

    public event Action? ViewChanged;

    protected PanZoomCanvas()
    {
        ClipToBounds = true;
    }

    public abstract Rect WorldBounds { get; }
    protected virtual double MaxScale => 3.4;

    public double Zoom => Scale;
    public double FitScale => WorldBounds.Width <= 0 || Bounds.Width <= 0
        ? 1
        : Math.Min(Bounds.Width / WorldBounds.Width, Bounds.Height / WorldBounds.Height);
    private double MinScale => FitScale * 0.85;

    public Point ToWorld(Point s) => new((s.X - Off.X) / Scale, (s.Y - Off.Y) / Scale);
    public Point ToScreen(Point w) => new(w.X * Scale + Off.X, w.Y * Scale + Off.Y);
    public Rect VisibleWorld => new(ToWorld(default), ToWorld(new Point(Bounds.Width, Bounds.Height)));

    public void Frame(Rect world, bool animate = true, double pad = 0.1)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0 || world.Width <= 0) return;
        double s = Math.Min(Bounds.Width / (world.Width * (1 + pad * 2)), Bounds.Height / (world.Height * (1 + pad * 2)));
        s = Math.Clamp(s, MinScale, MaxScale);
        _tScale = s;
        _tOff = new Vector(Bounds.Width / 2 - world.Center.X * s, Bounds.Height / 2 - world.Center.Y * s);
        _fitted = false;
        if (!animate) Snap();
        Dirty();
    }

    public void FitAll(bool animate = true)
    {
        Frame(WorldBounds, animate, 0.015);
        _fitted = true;
    }

    public void CenterOn(Point world)
    {
        _tOff = new Vector(Bounds.Width / 2 - world.X * _tScale, Bounds.Height / 2 - world.Y * _tScale);
        _fitted = false;
        ClampTarget();
        Dirty();
    }

    public void ZoomBy(double factor) => ZoomAt(new Point(Bounds.Width / 2, Bounds.Height / 2), factor);

    public void ZoomAt(Point screen, double factor)
    {
        double s = Math.Clamp(_tScale * factor, MinScale, MaxScale);
        // keep the world point under the cursor fixed
        var w = new Point((screen.X - _tOff.X) / _tScale, (screen.Y - _tOff.Y) / _tScale);
        _tScale = s;
        _tOff = new Vector(screen.X - w.X * s, screen.Y - w.Y * s);
        _fitted = false;
        ClampTarget();
        Dirty();
    }

    private void PanBy(Vector d)
    {
        _tOff += d;
        ClampTarget();
        Off = _tOff;
        Scale = _tScale;
        _fitted = false;
        Dirty();
        ViewChanged?.Invoke();
    }

    private void ClampTarget()
    {
        var wb = WorldBounds;
        // the centre of the view stays inside the world
        double cx = Math.Clamp((Bounds.Width / 2 - _tOff.X) / _tScale, wb.X, wb.Right);
        double cy = Math.Clamp((Bounds.Height / 2 - _tOff.Y) / _tScale, wb.Y, wb.Bottom);
        _tOff = new Vector(Bounds.Width / 2 - cx * _tScale, Bounds.Height / 2 - cy * _tScale);
    }

    private void Snap()
    {
        Scale = _tScale;
        Off = _tOff;
        ViewChanged?.Invoke();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (_fitted) { FitAll(false); _fitted = true; }
        else
        {
            // keep the same world point in the middle of the view
            var c = new Point((e.PreviousSize.Width / 2 - _tOff.X) / _tScale, (e.PreviousSize.Height / 2 - _tOff.Y) / _tScale);
            _tScale = Math.Clamp(_tScale, MinScale, MaxScale);
            _tOff = new Vector(Bounds.Width / 2 - c.X * _tScale, Bounds.Height / 2 - c.Y * _tScale);
            Snap();
        }
        Dirty();
    }

    protected override bool OnFrame(double dt)
    {
        double ds = _tScale - Scale;
        var dv = _tOff - Off;
        if (Math.Abs(ds) < 1e-5 && Math.Abs(dv.X) < 0.05 && Math.Abs(dv.Y) < 0.05)
        {
            if (ds != 0 || dv.X != 0 || dv.Y != 0) { Snap(); return true; }
            return false;
        }
        double f = 1 - Math.Exp(-dt * 11);
        Scale += ds * f;
        Off += dv * f;
        ViewChanged?.Invoke();
        return true;
    }

    // ------------------------------------------------------------------ pointer input

    protected virtual void OnTap(Point screen) { }
    protected virtual void OnHover(Point screen) { }
    /// <summary>Return something to start an item drag instead of a pan.</summary>
    protected virtual object? HitDraggable(Point screen) => null;
    /// <summary>Phase 0 start, 1 move, 2 drop.</summary>
    protected virtual void OnItemDrag(object item, PointerEventArgs e, int phase) { }
    protected virtual void OnItemDragCancel() { }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetPosition(this);
        _pts[e.Pointer.Id] = p;
        e.Pointer.Capture(this);
        if (_pts.Count == 1)
        {
            _pressAt = p;
            _moved = false;
            _dragItem = HitDraggable(p);
        }
        else if (_pts.Count == 2)
        {
            if (_dragItem != null && _moved) OnItemDragCancel();
            _dragItem = null;
            _moved = true;
            var a = _pts.Values.ToArray();
            _pinchDist = Math.Max(1, Dist(a[0], a[1]));
            _pinchScale = _tScale;
        }
        e.Handled = true;
    }

    private static double Dist(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (!_pts.TryGetValue(e.Pointer.Id, out var prev))
        {
            OnHover(p);
            return;
        }
        if (_pts.Count >= 2)
        {
            var before = _pts.Values.ToArray();
            var midBefore = new Point((before[0].X + before[1].X) / 2, (before[0].Y + before[1].Y) / 2);
            _pts[e.Pointer.Id] = p;
            var after = _pts.Values.ToArray();
            var mid = new Point((after[0].X + after[1].X) / 2, (after[0].Y + after[1].Y) / 2);
            double want = _pinchScale * Dist(after[0], after[1]) / _pinchDist;
            ZoomAt(mid, want / _tScale);
            PanBy(mid - midBefore);
            return;
        }
        _pts[e.Pointer.Id] = p;
        if (!_moved && Dist(p, _pressAt) > 5)
        {
            _moved = true;
            if (_dragItem != null) OnItemDrag(_dragItem, e, 0);
        }
        if (!_moved) return;
        if (_dragItem != null) OnItemDrag(_dragItem, e, 1);
        else PanBy(p - prev);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_pts.Remove(e.Pointer.Id)) return;
        if (_pts.Count == 0)
        {
            var item = _dragItem;
            _dragItem = null;
            if (!_moved) OnTap(e.GetPosition(this));
            else if (item != null) OnItemDrag(item, e, 2);
        }
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _pts.Remove(e.Pointer.Id);
        if (_pts.Count == 0)
        {
            if (_dragItem != null && _moved) OnItemDragCancel();
            _dragItem = null;
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        ZoomAt(e.GetPosition(this), Math.Pow(1.22, Math.Clamp(e.Delta.Y, -3, 3)));
        e.Handled = true;
    }
}
