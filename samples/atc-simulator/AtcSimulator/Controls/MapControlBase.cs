using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using AtcSimulator.Simulation;

namespace AtcSimulator.Controls;

/// <summary>
/// Shared pan / zoom surface for the radar and the airport surface view. Holds one world-to-screen
/// transform; zoom eases towards a target while keeping the world point under the cursor fixed.
/// </summary>
public abstract class MapControlBase : Control
{
    public const string FontBase = "avares://AtcSimulator/Assets/Fonts";
    protected static readonly Typeface Mono = new(new FontFamily(FontBase + "#IBM Plex Mono"));
    protected static readonly Typeface MonoMedium = new(new FontFamily(FontBase + "#IBM Plex Mono"), FontStyle.Normal, FontWeight.Medium);
    protected static readonly Typeface Cond = new(new FontFamily(FontBase + "#Barlow Condensed"), FontStyle.Normal, FontWeight.Medium);

    public static readonly Color Ivory = Color.Parse("#EDE6D3");
    public static readonly Color Mint = Color.Parse("#B9F2D4");
    public static readonly Color GeoBlue = Color.Parse("#6F8FA6");
    public static readonly Color Slate = Color.Parse("#8894A0");
    public static readonly Color Amber = Color.Parse("#EDA63A");
    public static readonly Color Red = Color.Parse("#E5533F");

    protected static readonly Cursor CrossCursor = new(StandardCursorType.Cross);
    protected static readonly Cursor HandCursor = new(StandardCursorType.Hand);
    protected static readonly Cursor MoveCursor = new(StandardCursorType.SizeAll);

    protected double CenterX, CenterY, Scale = 2, TargetScale = 2;
    protected double MinScale = 0.6, MaxScale = 60, BoundX = 330, BoundY = 330;
    protected double HomeX, HomeY, HomeSpan = 520;
    protected double Wall;

    private Point _anchorScreen;
    private Vec2 _anchorWorld;
    private bool _hasAnchor;
    private Vec2? _panTarget;
    private bool _sized;
    private bool _atHome = true;
    private Size _lastSize;

    private readonly Dictionary<int, Point> _pointers = new();
    private bool _panning, _custom, _moved;
    private Point _pressPoint, _lastPoint;
    private double _pinchDist;

    private readonly Dictionary<(string, int, int, uint), FormattedText> _textCache = new();
    private readonly Dictionary<uint, ImmutableSolidColorBrush> _brushCache = new();

    protected MapControlBase()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    protected double W => Bounds.Width;
    protected double H => Bounds.Height;
    public double CurrentScale => Scale;
    protected Point CursorPoint { get; private set; } = new(-1000, -1000);
    protected bool CursorInside { get; private set; }

    public Point ToScreen(Vec2 w) => new((w.X - CenterX) * Scale + W / 2, (CenterY - w.Y) * Scale + H / 2);
    public Vec2 ToWorld(Point p) => new((p.X - W / 2) / Scale + CenterX, CenterY - (p.Y - H / 2) / Scale);
    protected Matrix WorldMatrix => new(Scale, 0, 0, -Scale, W / 2 - CenterX * Scale, H / 2 + CenterY * Scale);

    public void ZoomAt(Point screen, double factor)
    {
        TargetScale = Geo.Clamp(TargetScale * factor, MinScale, MaxScale);
        _anchorScreen = screen;
        _anchorWorld = ToWorld(screen);
        _hasAnchor = true;
        _panTarget = null;
        _atHome = false;
    }

    public void ZoomBy(double factor) => ZoomAt(new Point(W / 2, H / 2), factor);

    public void ResetView()
    {
        _panTarget = new Vec2(HomeX, HomeY);
        TargetScale = Geo.Clamp(Math.Min(W, H * 1.25) / HomeSpan, MinScale, MaxScale);
        _hasAnchor = false;
        _atHome = true;
    }

    public void CenterOn(Vec2 world, double? minScale = null)
    {
        _panTarget = world;
        _hasAnchor = false;
        _atHome = false;
        if (minScale is { } s && TargetScale < s) TargetScale = s;
    }

    /// <summary>Advances view easing. Called once per frame by the host.</summary>
    public virtual void Advance(double dt)
    {
        Wall += dt;
        if (W <= 0 || H <= 0) return;
        if (!_sized)
        {
            _sized = true;
            CenterX = HomeX;
            CenterY = HomeY;
            Scale = TargetScale = Geo.Clamp(Math.Min(W, H * 1.25) / HomeSpan, MinScale, MaxScale);
            _lastSize = Bounds.Size;
        }
        if (Bounds.Size != _lastSize)
        {
            // A view that has not been panned or zoomed keeps fitting the airspace as the window changes size.
            _lastSize = Bounds.Size;
            if (_atHome) ResetView();
        }
        var k = Math.Min(1, dt * 11);
        if (Math.Abs(Scale - TargetScale) > TargetScale * 0.0005)
        {
            Scale += (TargetScale - Scale) * k;
            if (_hasAnchor)
            {
                CenterX = _anchorWorld.X - (_anchorScreen.X - W / 2) / Scale;
                CenterY = _anchorWorld.Y + (_anchorScreen.Y - H / 2) / Scale;
            }
        }
        else
        {
            Scale = TargetScale;
            _hasAnchor = false;
        }
        if (_panTarget is { } t)
        {
            CenterX += (t.X - CenterX) * k;
            CenterY += (t.Y - CenterY) * k;
            if (Math.Abs(t.X - CenterX) * Scale < 0.5 && Math.Abs(t.Y - CenterY) * Scale < 0.5) _panTarget = null;
        }
        CenterX = Geo.Clamp(CenterX, -BoundX, BoundX);
        CenterY = Geo.Clamp(CenterY, -BoundY, BoundY);
    }

    // ───────────────────────────── input ─────────────────────────────

    protected virtual bool BeginInteraction(Point p, PointerPressedEventArgs e) => false;
    protected virtual void ContinueInteraction(Point p) { }
    protected virtual void EndInteraction(Point p, bool moved) { }
    protected virtual void OnClick(Point p) { }
    protected virtual void OnHover(Point p) { }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetPosition(this);
        _pointers[e.Pointer.Id] = p;
        e.Pointer.Capture(this);
        e.Handled = true;
        if (_pointers.Count == 2)
        {
            _panning = false;
            _custom = false;
            _moved = true;
            _pinchDist = PinchDistance();
            return;
        }
        _pressPoint = _lastPoint = p;
        _moved = false;
        _custom = BeginInteraction(p, e);
        _panning = !_custom;
        _panTarget = null;
    }

    private double PinchDistance()
    {
        Point? a = null;
        foreach (var v in _pointers.Values)
        {
            if (a == null) a = v;
            else return Math.Max(1, Math.Sqrt(Math.Pow(v.X - a.Value.X, 2) + Math.Pow(v.Y - a.Value.Y, 2)));
        }
        return 1;
    }

    private Point PinchCentre()
    {
        double x = 0, y = 0;
        foreach (var v in _pointers.Values) { x += v.X; y += v.Y; }
        return new Point(x / _pointers.Count, y / _pointers.Count);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        CursorPoint = p;
        CursorInside = true;
        if (_pointers.ContainsKey(e.Pointer.Id))
        {
            _pointers[e.Pointer.Id] = p;
            if (_pointers.Count == 2)
            {
                var d = PinchDistance();
                var c = PinchCentre();
                var world = ToWorld(c);
                Scale = TargetScale = Geo.Clamp(Scale * d / _pinchDist, MinScale, MaxScale);
                _atHome = false;
                CenterX = world.X - (c.X - W / 2) / Scale;
                CenterY = world.Y + (c.Y - H / 2) / Scale;
                _pinchDist = d;
                return;
            }
            if (!_moved && (Math.Abs(p.X - _pressPoint.X) > 4 || Math.Abs(p.Y - _pressPoint.Y) > 4)) _moved = true;
            if (_custom) ContinueInteraction(p);
            else if (_panning && _moved)
            {
                CenterX -= (p.X - _lastPoint.X) / Scale;
                CenterY += (p.Y - _lastPoint.Y) / Scale;
                _hasAnchor = false;
                _atHome = false;
                TargetScale = Scale;
                Cursor = MoveCursor;
            }
            _lastPoint = p;
            return;
        }
        OnHover(p);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var p = e.GetPosition(this);
        var had = _pointers.Remove(e.Pointer.Id);
        e.Pointer.Capture(null);
        if (!had || _pointers.Count > 0) return;
        if (_custom) EndInteraction(p, _moved);
        if (!_moved) OnClick(p);
        _custom = _panning = false;
        OnHover(p);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _pointers.Remove(e.Pointer.Id);
        if (_pointers.Count == 0) _custom = _panning = false;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        CursorInside = false;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        ZoomAt(e.GetPosition(this), Math.Pow(1.2, e.Delta.Y));
        e.Handled = true;
    }

    // ───────────────────────────── drawing helpers ─────────────────────────────

    protected ImmutableSolidColorBrush B(Color c, double alpha = 1)
    {
        var a = (byte)Geo.Clamp(c.A * alpha, 0, 255);
        var key = ((uint)a << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
        if (!_brushCache.TryGetValue(key, out var b))
        {
            if (_brushCache.Count > 2000) _brushCache.Clear();
            b = new ImmutableSolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
            _brushCache[key] = b;
        }
        return b;
    }

    /// <summary>A pen whose thickness is given in screen pixels.</summary>
    protected ImmutablePen P(Color c, double alpha, double px, ImmutableDashStyle? dash = null) =>
        new(B(c, alpha), px, dash);

    /// <summary>A pen for use inside the world transform, where one unit is <see cref="Scale"/> pixels.</summary>
    protected ImmutablePen WP(Color c, double alpha, double px, ImmutableDashStyle? dash = null) =>
        new(B(c, alpha), px / Scale, dash);

    protected static readonly ImmutableDashStyle Dash = new(new double[] { 6, 5 }, 0);
    protected static readonly ImmutableDashStyle DashFine = new(new double[] { 2, 4 }, 0);
    protected static readonly ImmutableDashStyle DashLong = new(new double[] { 12, 6 }, 0);

    protected FormattedText Text(string s, Typeface tf, double size, Color c, double alpha = 1)
    {
        var a = (byte)Geo.Clamp(c.A * alpha, 0, 255);
        var colorKey = ((uint)a << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
        var key = (s, tf.GetHashCode(), (int)(size * 10), colorKey);
        if (_textCache.TryGetValue(key, out var ft)) return ft;
        if (_textCache.Count > 5000) _textCache.Clear();
        ft = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, size, B(c, alpha));
        _textCache[key] = ft;
        return ft;
    }

    protected void DrawTextAt(DrawingContext ctx, string s, Typeface tf, double size, Color c, Point p, double alpha = 1, double ax = 0, double ay = 0)
    {
        var ft = Text(s, tf, size, c, alpha);
        ctx.DrawText(ft, new Point(Math.Round(p.X - ft.Width * ax), Math.Round(p.Y - ft.Height * ay)));
    }

    protected static StreamGeometry Poly(IReadOnlyList<Vec2> pts, bool closed, StreamGeometry? into = null)
    {
        var g = into ?? new StreamGeometry();
        using var c = g.Open();
        AddFigure(c, pts, closed);
        return g;
    }

    protected static void AddFigure(StreamGeometryContext c, IReadOnlyList<Vec2> pts, bool closed)
    {
        if (pts.Count < 2) return;
        c.BeginFigure(new Point(pts[0].X, pts[0].Y), closed);
        for (var i = 1; i < pts.Count; i++) c.LineTo(new Point(pts[i].X, pts[i].Y));
        c.EndFigure(closed);
    }
}
