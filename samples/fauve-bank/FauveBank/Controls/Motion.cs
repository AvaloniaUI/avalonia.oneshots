using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using FauveBank.Models;

namespace FauveBank.Controls;

/// <summary>
/// A savings goal drawn as an object that completes itself as money arrives:
/// a sun rising over a route, a house being built, an umbrella opening, a lens focusing.
/// </summary>
public class GoalArt : Control
{
    public static readonly StyledProperty<GoalKind> KindProperty = AvaloniaProperty.Register<GoalArt, GoalKind>(nameof(Kind));
    public static readonly StyledProperty<double> ProgressProperty = AvaloniaProperty.Register<GoalArt, double>(nameof(Progress));

    static GoalArt() => AffectsRender<GoalArt>(KindProperty, ProgressProperty);

    public GoalKind Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public double Progress { get => GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        var p = Math.Clamp(Progress, 0, 1);
        var rect = new Rect(0, 0, w, h);
        using var clip = ctx.PushClip(rect);
        var ink = Ink.B(Ink.Aubergine);
        var line = new Pen(ink, 1.2);

        switch (Kind)
        {
            case GoalKind.Travel:
            {
                ctx.FillRectangle(Ink.B(Ink.Lilac), rect);
                var horizon = h * 0.7;
                var sunY = horizon + h * 0.2 - p * h * 0.62;
                ctx.DrawEllipse(Ink.B(Ink.Chartreuse), null, new Point(w * 0.68, sunY), h * 0.2, h * 0.2);
                ctx.FillRectangle(Ink.B(Ink.Violet), new Rect(0, horizon, w, h - horizon));
                ctx.DrawGeometry(ink, null, Ink.Poly(true, new Point(w * 0.02, horizon), new Point(w * 0.26, h * 0.34), new Point(w * 0.5, horizon)));
                ctx.DrawGeometry(Ink.B(Ink.Paper), null, Ink.Poly(true, new Point(w * 0.26, h * 0.34), new Point(w * 0.33, h * 0.44), new Point(w * 0.19, h * 0.44)));
                for (var i = 0; i < 3; i++)
                    ctx.DrawLine(new Pen(Ink.B(Ink.Lilac), 1), new Point(0, horizon + h * (0.08 + i * 0.08)), new Point(w, horizon + h * (0.08 + i * 0.08)));
                // dotted route with a marker that travels with the balance
                var dash = new Pen(Ink.B(Ink.Paper), 1.4, new DashStyle(new double[] { 2, 4 }, 0));
                var y0 = h * 0.2;
                ctx.DrawLine(dash, new Point(w * 0.08, y0), new Point(w * 0.92, y0));
                var px = w * (0.08 + 0.84 * p);
                ctx.DrawGeometry(ink, null, Ink.Poly(true, new Point(px + 11, y0), new Point(px - 8, y0 - 7), new Point(px - 3, y0), new Point(px - 8, y0 + 7)));
                break;
            }
            case GoalKind.Home:
            {
                ctx.FillRectangle(Ink.B(Ink.Paper), rect);
                var ground = h * 0.88;
                ctx.FillRectangle(Ink.B(Ink.Chartreuse), new Rect(0, ground, w, h - ground));
                var left = w * 0.24;
                var bw = w * 0.52;
                const int rows = 7;
                const int cols = 5;
                var rowH = h * 0.5 / rows;
                var built = Math.Min(1, p / 0.82) * rows * cols;
                for (var r = 0; r < rows; r++)
                for (var c = 0; c < cols; c++)
                {
                    var index = r * cols + c;
                    var brick = new Rect(left + c * bw / cols + 1, ground - (r + 1) * rowH + 1, bw / cols - 2, rowH - 2);
                    if (index < built) ctx.FillRectangle(Ink.B((r + c) % 4 == 0 ? Ink.Lilac : Ink.Violet), brick);
                    else ctx.DrawRectangle(null, new Pen(Ink.A(Ink.Aubergine, 0.22), 1, new DashStyle(new double[] { 2, 3 }, 0)), brick);
                }
                ctx.FillRectangle(ink, new Rect(left + bw * 0.42, ground - rowH * 2.6, bw * 0.16, rowH * 2.6));
                var roof = Math.Clamp((p - 0.82) / 0.18, 0, 1);
                var top = ground - rows * rowH;
                var roofGeo = Ink.Poly(true, new Point(left - w * 0.06, top), new Point(left + bw / 2, top - h * 0.24), new Point(left + bw + w * 0.06, top));
                if (roof > 0) ctx.DrawGeometry(Ink.A(Ink.Aubergine, roof), null, roofGeo);
                else ctx.DrawGeometry(null, new Pen(Ink.A(Ink.Aubergine, 0.3), 1, new DashStyle(new double[] { 2, 3 }, 0)), roofGeo);
                break;
            }
            case GoalKind.Emergency:
            {
                ctx.FillRectangle(Ink.B(Ink.Aubergine), rect);
                var cx = w * 0.5;
                var cy = h * 0.56;
                var radius = Math.Min(w, h) * 0.36;
                // rain, held off by however much umbrella there is
                var span = radius * (0.25 + 0.75 * p);
                var rain = new Pen(Ink.A(Ink.Lilac, 0.8), 1.2, lineCap: PenLineCap.Round);
                for (var i = 0; i < 16; i++)
                {
                    var x = w * (0.04 + i * 0.062);
                    var covered = Math.Abs(x - cx) < span;
                    var stop = covered ? cy - Math.Sqrt(Math.Max(0, span * span - (x - cx) * (x - cx))) * (radius / span) - 6 : h;
                    for (var y = (i * 37 % 26) - 10.0; y < stop - 10; y += 26)
                        ctx.DrawLine(rain, new Point(x, y), new Point(x - 3, y + 10));
                }
                using (ctx.PushTransform(Matrix.CreateScale(span / radius, 1) * Matrix.CreateTranslation(cx - cx * span / radius, 0)))
                {
                    ctx.DrawGeometry(Ink.B(Ink.Chartreuse), null, Ink.Arc(new Point(cx, cy), radius, 270, 180, true));
                    ctx.DrawGeometry(Ink.B(Ink.Violet), null, Ink.Arc(new Point(cx, cy), radius, 315, 90, true));
                }
                ctx.DrawLine(new Pen(Ink.B(Ink.Paper), 2.4), new Point(cx, cy), new Point(cx, cy + radius * 0.74));
                ctx.DrawGeometry(null, new Pen(Ink.B(Ink.Paper), 2.4), Ink.Arc(new Point(cx - radius * 0.14, cy + radius * 0.74), radius * 0.14, 90, 180, false));
                break;
            }
            default:
            {
                ctx.FillRectangle(Ink.B(Ink.Chartreuse), rect);
                var c = new Point(w * 0.5, h * 0.52);
                var r = Math.Min(w, h) * 0.34;
                ctx.FillRectangle(ink, new Rect(c.X - r * 1.35, c.Y - r * 0.92, r * 2.7, r * 1.84));
                ctx.FillRectangle(ink, new Rect(c.X - r * 0.95, c.Y - r * 1.18, r * 0.6, r * 0.3));
                ctx.DrawEllipse(Ink.B(Ink.Paper), null, c, r * 0.82, r * 0.82);
                // aperture: blades close in until the picture is paid for
                const int blades = 8;
                var open = r * 0.78 * (1 - p * 0.86);
                for (var i = 0; i < blades; i++)
                {
                    var a0 = i * 360.0 / blades;
                    ctx.DrawGeometry(Ink.B(i % 2 == 0 ? Ink.Violet : Ink.Lilac), null, Ink.Arc(c, r * 0.78, a0, 360.0 / blades, true));
                }
                ctx.DrawEllipse(Ink.B(Ink.Aubergine), null, c, open, open);
                ctx.DrawEllipse(Ink.B(Ink.Chartreuse), null, new Point(c.X - open * 0.3, c.Y - open * 0.3), open * 0.2, open * 0.2);
                ctx.DrawEllipse(Ink.B(Ink.Coral), null, new Point(c.X + r * 1.08, c.Y - r * 0.64), r * 0.1, r * 0.1);
                break;
            }
        }
    }
}

/// <summary>The completion moment after a transfer: shapes expand from the centre and a tick is drawn.</summary>
public class BurstView : Control
{
    private readonly DispatcherTimer _timer;
    public static readonly StyledProperty<bool> IsStackedProperty = AvaloniaProperty.Register<BurstView, bool>(nameof(IsStacked));

    private DateTime _start;
    private double _t = 1;

    static BurstView() => AffectsRender<BurstView>(IsStackedProperty);

    /// <summary>True when the copy sits below the shapes instead of beside them.</summary>
    public bool IsStacked { get => GetValue(IsStackedProperty); set => SetValue(IsStackedProperty, value); }

    public BurstView()
    {
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) =>
        {
            _t = Math.Min(1, (DateTime.UtcNow - _start).TotalMilliseconds / 1500.0);
            InvalidateVisual();
            if (_t >= 1) _timer!.Stop();
        });
    }

    public void Play()
    {
        _start = DateTime.UtcNow;
        _t = 0;
        _timer.Start();
        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _timer.Stop();
    }

    private static double Ease(double t) => 1 - Math.Pow(1 - Math.Clamp(t, 0, 1), 3);

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        var rect = new Rect(0, 0, w, h);
        using var clip = ctx.PushClip(rect);
        // Wide stages keep the shapes to the right of the copy; narrow ones stack them above it.
        var stacked = IsStacked;
        var c = stacked ? new Point(w * 0.5, h * 0.25) : new Point(w * 0.79, h * 0.5);
        var unit = stacked ? Math.Min(w * 0.8, h * 0.36) : Math.Min(w * 0.36, h * 0.8);
        var reach = Math.Sqrt(Math.Pow(Math.Max(c.X, w - c.X), 2) + Math.Pow(Math.Max(c.Y, h - c.Y), 2));

        ctx.FillRectangle(Ink.B(Ink.Violet), rect);
        var a = Ease(_t / 0.45);
        ctx.DrawEllipse(Ink.B(Ink.Chartreuse), null, c, reach * a, reach * a);

        var b = Ease((_t - 0.15) / 0.5);
        if (b > 0)
        {
            var side = unit * 0.62 * b;
            using (ctx.PushTransform(Matrix.CreateTranslation(-c.X, -c.Y) * Matrix.CreateRotation((1 - b) * 1.2) * Matrix.CreateTranslation(c.X, c.Y)))
                ctx.FillRectangle(Ink.B(Ink.Violet), new Rect(c.X - side / 2, c.Y - side / 2, side, side));
        }

        var r = Ease((_t - 0.3) / 0.5);
        if (r > 0)
        {
            ctx.DrawEllipse(Ink.B(Ink.Aubergine), null, c, unit * 0.2 * r, unit * 0.2 * r);
            ctx.DrawEllipse(null, new Pen(Ink.A(Ink.Aubergine, 1 - r), 2), c, unit * (0.2 + 0.34 * r), unit * (0.2 + 0.34 * r));
            for (var i = 0; i < 8; i++)
            {
                var ang = i * Math.PI / 4 + 0.39;
                var d = unit * (0.24 + 0.36 * r);
                var s = unit * 0.035 * (1 - r * 0.4);
                var q = new Point(c.X + Math.Cos(ang) * d, c.Y + Math.Sin(ang) * d);
                if (i % 2 == 0) ctx.FillRectangle(Ink.B(Ink.Aubergine), new Rect(q.X - s, q.Y - s, s * 2, s * 2));
                else ctx.DrawEllipse(Ink.B(Ink.Paper), null, q, s, s);
            }
        }

        var k = Ease((_t - 0.62) / 0.38);
        if (k > 0)
        {
            var pen = new Pen(Ink.B(Ink.Chartreuse), unit * 0.035, lineCap: PenLineCap.Square);
            var p0 = new Point(c.X - unit * 0.085, c.Y + unit * 0.005);
            var p1 = new Point(c.X - unit * 0.02, c.Y + unit * 0.07);
            var p2 = new Point(c.X + unit * 0.1, c.Y - unit * 0.065);
            var first = Math.Min(1, k / 0.4);
            ctx.DrawLine(pen, p0, p0 + (p1 - p0) * first);
            if (k > 0.4)
            {
                var second = (k - 0.4) / 0.6;
                ctx.DrawLine(pen, p1, p1 + (p2 - p1) * second);
            }
        }
    }
}

public sealed class ChartMarker
{
    public double X { get; init; }
    public double Y { get; init; }
    public bool Positive { get; init; }
}

/// <summary>
/// Sits in the chart's plot area. Dragging (or hovering) moves an inspection line; the view model
/// turns the horizontal fraction back into a date, a balance and any event on that day.
/// </summary>
public class ChartCursor : Control
{
    public static readonly StyledProperty<double> FractionProperty =
        AvaloniaProperty.Register<ChartCursor, double>(nameof(Fraction), 1, defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<double> LevelProperty =
        AvaloniaProperty.Register<ChartCursor, double>(nameof(Level), 0.5);

    public static readonly StyledProperty<IReadOnlyList<ChartMarker>?> MarkersProperty =
        AvaloniaProperty.Register<ChartCursor, IReadOnlyList<ChartMarker>?>(nameof(Markers));

    private bool _dragging;

    static ChartCursor() => AffectsRender<ChartCursor>(FractionProperty, LevelProperty, MarkersProperty);

    public ChartCursor()
    {
        Cursor = new Cursor(StandardCursorType.SizeWestEast);
    }

    public double Fraction { get => GetValue(FractionProperty); set => SetValue(FractionProperty, value); }
    public double Level { get => GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public IReadOnlyList<ChartMarker>? Markers { get => GetValue(MarkersProperty); set => SetValue(MarkersProperty, value); }

    private void Move(PointerEventArgs e)
    {
        if (Bounds.Width <= 0) return;
        Fraction = Math.Clamp(e.GetPosition(this).X / Bounds.Width, 0, 1);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _dragging = true;
        e.Pointer.Capture(this);
        Move(e);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging || e.Pointer.Type == PointerType.Mouse) Move(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
    }

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        ctx.FillRectangle(Brushes.Transparent, new Rect(0, 0, w, h));

        if (Markers is { } markers)
        {
            foreach (var m in markers)
            {
                var p = new Point(m.X * w, (1 - m.Y) * h);
                ctx.DrawLine(new Pen(Ink.A(Ink.Aubergine, 0.28), 1, new DashStyle(new double[] { 2, 3 }, 0)), p, new Point(p.X, h));
                var fill = Ink.B(m.Positive ? Ink.Chartreuse : Ink.Coral);
                ctx.DrawGeometry(fill, new Pen(Ink.B(Ink.Aubergine), 1.2),
                    Ink.Poly(true, new Point(p.X, p.Y - 6), new Point(p.X + 6, p.Y), new Point(p.X, p.Y + 6), new Point(p.X - 6, p.Y)));
            }
        }

        var x = Math.Clamp(Fraction, 0, 1) * w;
        var y = (1 - Math.Clamp(Level, 0, 1)) * h;
        ctx.DrawLine(new Pen(Ink.B(Ink.Aubergine), 1), new Point(x, 0), new Point(x, h));
        ctx.DrawEllipse(Ink.B(Ink.Chartreuse), new Pen(Ink.B(Ink.Aubergine), 2), new Point(x, y), 6, 6);
        // grip
        var grip = new Rect(x - 9, h - 26, 18, 26);
        ctx.FillRectangle(Ink.B(Ink.Aubergine), grip);
        var tick = new Pen(Ink.B(Ink.Lavender), 1);
        ctx.DrawLine(tick, new Point(x - 3, h - 19), new Point(x - 3, h - 7));
        ctx.DrawLine(tick, new Point(x + 3, h - 19), new Point(x + 3, h - 7));
    }
}
