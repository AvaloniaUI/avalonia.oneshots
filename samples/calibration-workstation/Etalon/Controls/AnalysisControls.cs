using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Etalon.Core;
using Etalon.ViewModels;

namespace Etalon.Controls;

/// <summary>
/// Ascending and descending error curves with the hysteresis loop shaded between them,
/// inspectable stage pairs, a loop-width strip and an optional animated demonstration.
/// </summary>
public sealed class HysteresisPlot : SessionControl
{
    public static readonly StyledProperty<HysteresisDemo?> DemoProperty =
        AvaloniaProperty.Register<HysteresisPlot, HysteresisDemo?>(nameof(Demo));
    public static readonly StyledProperty<bool> ShowDemoProperty =
        AvaloniaProperty.Register<HysteresisPlot, bool>(nameof(ShowDemo), true);
    public static readonly StyledProperty<bool> ShowPointsProperty =
        AvaloniaProperty.Register<HysteresisPlot, bool>(nameof(ShowPoints), true);

    public HysteresisDemo? Demo { get => GetValue(DemoProperty); set => SetValue(DemoProperty, value); }
    public bool ShowDemo { get => GetValue(ShowDemoProperty); set => SetValue(ShowDemoProperty, value); }
    public bool ShowPoints { get => GetValue(ShowPointsProperty); set => SetValue(ShowPointsProperty, value); }

    static HysteresisPlot() => AffectsRender<HysteresisPlot>(ShowDemoProperty, ShowPointsProperty);

    private HysteresisDemo? _demoSub;
    private bool _attachedDemo;
    private int _selected = 5;
    private int _hover = -1;

    public HysteresisPlot()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DemoProperty) ResubDemo();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); _attachedDemo = true; ResubDemo(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); _attachedDemo = false; ResubDemo(); }

    private void ResubDemo()
    {
        var t = _attachedDemo ? Demo : null;
        if (t == _demoSub) return;
        if (_demoSub != null) _demoSub.Ticked -= OnDemoTick;
        _demoSub = t;
        if (_demoSub != null) _demoSub.Ticked += OnDemoTick;
    }

    private void OnDemoTick() { if (ShowDemo) InvalidateVisual(); }

    private List<HysteresisPair> Pairs => Session?.Pairs.OrderBy(p => p.Reference).ToList() ?? [];

    private (Frame main, Frame strip) GetFrames()
    {
        var s = Session!;
        var stripH = Bounds.Height > 360 ? 78 : 0;
        var r = new Rect(64, 30, Math.Max(10, Bounds.Width - 80), Math.Max(10, Bounds.Height - 30 - 28 - (stripH > 0 ? stripH + 26 : 0)));
        var devs = s.Measurements.Where(m => !m.Excluded).Select(m => m.Reading - m.Reference).ToList();
        if (ShowDemo && Demo is { } d && d.Spec == s.Spec) devs.AddRange(d.Trail.Select(t => t.E));
        var lo = devs.DefaultIfEmpty(-1).Min();
        var hi = devs.DefaultIfEmpty(1).Max();
        var pad = Math.Max((hi - lo) * 0.12, s.Spec.Span * 1e-4);
        var main = new Frame(r, s.Spec.Min, s.Spec.Max, lo - pad, hi + pad);
        var maxW = Pairs.Select(p => Math.Abs(p.Width)).DefaultIfEmpty(0).Max();
        var strip = new Frame(new Rect(r.X, r.Bottom + 34, r.Width, stripH), s.Spec.Min, s.Spec.Max, 0, Math.Max(maxW * 1.25, s.Spec.Span * 1e-5));
        return (main, strip);
    }

    public override void Render(DrawingContext dc)
    {
        var s = Session;
        dc.DrawRectangle(Palette.PaperBrush, null, new Rect(Bounds.Size));
        if (s == null || Bounds.Width < 120 || Bounds.Height < 120) return;
        var (f, strip) = GetFrames();
        var pairs = Pairs;
        _selected = Math.Clamp(_selected, -1, pairs.Count - 1);
        var (xs, ys) = PlotKit.DrawPaper(dc, f, Math.Max(4, f.R.Width / 80), 5);

        var asc = Palette.Burgundy;
        var desc = Color.Parse("#2F4F66");
        using (dc.PushClip(f.R))
        {
            dc.DrawLine(Palette.P(Palette.Graphite, 0.9), f.P(f.X0, 0), f.P(f.X1, 0));

            if (pairs.Count >= 2)
            {
                // Translucent loop area.
                var loop = new StreamGeometry();
                using (var g = loop.Open())
                {
                    g.BeginFigure(f.P(pairs[0].Reference, pairs[0].Ascending), true);
                    foreach (var p in pairs.Skip(1)) g.LineTo(f.P(p.Reference, p.Ascending));
                    foreach (var p in Enumerable.Reverse(pairs)) g.LineTo(f.P(p.Reference, p.Descending));
                    g.EndFigure(true);
                }
                dc.DrawGeometry(Palette.B(Palette.Burgundy, 0.11), null, loop);
                // Fine vertical hatching inside the loop.
                var hatch = Palette.P(Palette.WithA(Palette.Burgundy, 60), 0.5);
                for (var px = f.R.Left; px < f.R.Right; px += 4)
                {
                    var x = f.InvX(px);
                    var k = pairs.FindIndex(p => p.Reference >= x);
                    if (k <= 0) continue;
                    var a = pairs[k - 1];
                    var b = pairs[k];
                    var t = (x - a.Reference) / (b.Reference - a.Reference);
                    var ya = a.Ascending + t * (b.Ascending - a.Ascending);
                    var yd = a.Descending + t * (b.Descending - a.Descending);
                    dc.DrawLine(hatch, f.P(x, ya), f.P(x, yd));
                }

                Curve(dc, f, pairs.Select(p => (p.Reference, p.Ascending)).ToList(), asc, true);
                Curve(dc, f, pairs.Select(p => (p.Reference, p.Descending)).ToList(), desc, false);
            }

            if (ShowPoints)
                foreach (var m in s.Measurements.Where(m => !m.Excluded))
                {
                    var p = f.P(m.Reference, m.Reading - m.Reference);
                    if (m.Dir == Direction.Up) dc.DrawEllipse(Palette.B(Palette.WithA(asc, 150)), null, p, 2.2, 2.2);
                    else dc.DrawEllipse(null, Palette.P(Palette.WithA(desc, 170), 0.9), p, 2.4, 2.4);
                }

            for (var i = 0; i < pairs.Count; i++)
            {
                var p = pairs[i];
                var a = f.P(p.Reference, p.Ascending);
                var d = f.P(p.Reference, p.Descending);
                dc.DrawEllipse(Palette.B(asc), Palette.P(Colors.White, 0.8), a, 3.8, 3.8);
                dc.DrawEllipse(Palette.PaperBrush, Palette.P(desc, 1.4), d, 3.6, 3.6);
                if (i == _selected || i == _hover)
                {
                    var sel = i == _selected;
                    dc.DrawLine(Palette.CursorPen, new Point(a.X, f.R.Top), new Point(a.X, f.R.Bottom));
                    // Measuring bracket.
                    var bx = a.X + 10;
                    var pen = Palette.P(sel ? Palette.Graphite : Palette.Ink3, 1);
                    dc.DrawLine(pen, new Point(bx, a.Y), new Point(bx, d.Y));
                    dc.DrawLine(pen, new Point(bx - 4, a.Y), new Point(bx + 4, a.Y));
                    dc.DrawLine(pen, new Point(bx - 4, d.Y), new Point(bx + 4, d.Y));
                    dc.DrawLine(Palette.P(Palette.Ink3, 0.6, new DashStyle([2, 2], 0)), a, new Point(bx, a.Y));
                    dc.DrawLine(Palette.P(Palette.Ink3, 0.6, new DashStyle([2, 2], 0)), d, new Point(bx, d.Y));
                    if (sel)
                    {
                        dc.DrawEllipse(null, Palette.P(Palette.Burgundy, 1.3), a, 8, 8);
                        dc.DrawEllipse(null, Palette.P(Palette.Burgundy, 1.3), d, 8, 8);
                    }
                }
            }

            // Demonstration trail.
            if (ShowDemo && Demo is { } demo && demo.Spec == s.Spec && demo.Trail.Count > 1)
            {
                var n = demo.Trail.Count;
                for (var i = 1; i < n; i++)
                {
                    var (x0, e0, _) = demo.Trail[i - 1];
                    var (x1, e1, up) = demo.Trail[i];
                    var age = (double)(n - i) / n;
                    var a = (byte)(230 * (1 - age) + 25);
                    dc.DrawLine(Palette.P(Palette.WithA(up ? asc : desc, a), 2.2 - 1.4 * age, null, PenLineCap.Round), f.P(x0, e0), f.P(x1, e1));
                }
                var cur = f.P(demo.Input, demo.Output - demo.Input);
                var c = demo.Rising ? asc : desc;
                dc.DrawEllipse(Palette.B(c, 0.18), null, cur, 13, 13);
                dc.DrawEllipse(Palette.B(c), Palette.P(Colors.White, 1.2), cur, 5, 5);
                dc.DrawLine(Palette.P(Palette.WithA(c, 120), 0.8, new DashStyle([2, 2], 0)), new Point(cur.X, f.R.Bottom), cur);
            }
        }
        PlotKit.DrawAxes(dc, f, xs, ys, fontSize: 9.5);
        PlotKit.Label(dc, $"ERROR  y − x  [{s.Spec.Unit}]  against reference x [{s.Spec.Unit}]", new Point(f.R.Left, 5));

        // Key.
        var kx = f.R.Right - 280;
        if (kx > f.R.Left + 300)
        {
            dc.DrawLine(Palette.P(asc, 1.8), new Point(kx, 12), new Point(kx + 20, 12));
            dc.DrawEllipse(Palette.B(asc), null, new Point(kx + 10, 12), 3.5, 3.5);
            Palette.DrawText(dc, "ascending", Palette.Sans, 9.5, Palette.Ink2, new Point(kx + 26, 5));
            dc.DrawLine(Palette.P(desc, 1.6, new DashStyle([5, 2.5], 0)), new Point(kx + 90, 12), new Point(kx + 110, 12));
            dc.DrawEllipse(Palette.PaperBrush, Palette.P(desc, 1.4), new Point(kx + 100, 12), 3.3, 3.3);
            Palette.DrawText(dc, "descending", Palette.Sans, 9.5, Palette.Ink2, new Point(kx + 116, 5));
            dc.DrawRectangle(Palette.B(Palette.Burgundy, 0.18), null, new Rect(kx + 190, 7, 18, 10));
            Palette.DrawText(dc, "loop area", Palette.Sans, 9.5, Palette.Ink2, new Point(kx + 214, 5));
        }

        // Inspector.
        if (_selected >= 0 && _selected < pairs.Count)
        {
            var p = pairs[_selected];
            var lines = new[]
            {
                ($"STAGE PAIR  x = {s.Spec.Format(p.Reference)} {s.Spec.Unit}", Palette.Graphite, Palette.SansSemi),
                ($"ascending   {Palette.Signed(p.Ascending, s.Spec.Decimals)}", asc, Palette.Mono),
                ($"descending  {Palette.Signed(p.Descending, s.Spec.Decimals)}", desc, Palette.Mono),
                ($"width Δh    {s.Spec.Format(Math.Abs(p.Width))} {s.Spec.Unit}", Palette.Burgundy, Palette.MonoMedium),
                ($"            {(Math.Abs(p.Width) / s.Spec.Span * 100).ToString("F4", Palette.Inv)} % FS", Palette.Ink3, Palette.Mono),
            };
            var w = lines.Max(l => Palette.Text(l.Item1, l.Item3, 9.5, l.Item2).Width) + 16;
            var px = f.X(p.Reference);
            var bx = px + 26 + w < f.R.Right ? px + 26 : px - 26 - w;
            var box = new Rect(Math.Max(f.R.Left + 4, bx), f.R.Top + 8, w, lines.Length * 14 + 10);
            dc.DrawRectangle(Palette.B(Palette.Paper, 0.95), Palette.P(Palette.Graphite, 0.8), box);
            for (var i = 0; i < lines.Length; i++)
                Palette.DrawText(dc, lines[i].Item1, lines[i].Item3, 9.5, lines[i].Item2, new Point(box.X + 8, box.Y + 6 + i * 14));
        }

        // Loop-width strip.
        if (strip.R.Height > 10)
        {
            dc.DrawRectangle(Palette.PaperBrush, null, strip.R);
            var (_, sy) = PlotKit.DrawPaper(dc, strip, 8, 2, false);
            var bw = Math.Max(4, strip.R.Width / Math.Max(1, pairs.Count) * 0.42);
            for (var i = 0; i < pairs.Count; i++)
            {
                var p = pairs[i];
                var x = strip.X(p.Reference);
                var top = strip.Y(Math.Abs(p.Width));
                var r = new Rect(x - bw / 2, top, bw, strip.R.Bottom - top);
                var c = i == _selected ? Palette.Burgundy : i == _hover ? Palette.Mix(Palette.Burgundy, Palette.Paper, 0.3) : Palette.Mix(Palette.Burgundy, Palette.Paper, 0.55);
                dc.DrawRectangle(Palette.B(c), null, r);
            }
            var maxIdx = pairs.Count == 0 ? -1 : pairs.IndexOf(pairs.OrderByDescending(p => Math.Abs(p.Width)).First());
            if (maxIdx >= 0)
            {
                var p = pairs[maxIdx];
                Palette.DrawText(dc, "max " + s.Spec.Format(Math.Abs(p.Width)), Palette.MonoMedium, 8.5, Palette.Burgundy, new Point(strip.X(p.Reference), strip.Y(Math.Abs(p.Width)) - 2), 0.5, 1);
            }
            PlotKit.DrawAxes(dc, strip, 1, sy, xLabels: false, fontSize: 8.5);
            PlotKit.Label(dc, "LOOP WIDTH BY STAGE  |y↓ − y↑|", new Point(strip.R.Left, strip.R.Top - 15), 0, 0, 9);
        }
    }

    private static void Curve(DrawingContext dc, Frame f, List<(double X, double Y)> pts, Color c, bool solid)
    {
        if (pts.Count < 2) return;
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            // Catmull-Rom through the stage means for a smooth but faithful trace.
            g.BeginFigure(f.P(pts[0].X, pts[0].Y), false);
            for (var i = 0; i < pts.Count - 1; i++)
            {
                var p0 = f.P(pts[Math.Max(0, i - 1)].X, pts[Math.Max(0, i - 1)].Y);
                var p1 = f.P(pts[i].X, pts[i].Y);
                var p2 = f.P(pts[i + 1].X, pts[i + 1].Y);
                var p3 = f.P(pts[Math.Min(pts.Count - 1, i + 2)].X, pts[Math.Min(pts.Count - 1, i + 2)].Y);
                var c1 = p1 + (p2 - p0) / 6;
                var c2 = p2 - (p3 - p1) / 6;
                g.CubicBezierTo(c1, c2, p2);
            }
            g.EndFigure(false);
        }
        dc.DrawGeometry(null, Palette.P(c, 1.8, solid ? null : new DashStyle([5, 2.5], 0)), geo);

        // Direction arrows at a few segment midpoints.
        for (var i = 1; i < pts.Count - 1; i += 3)
        {
            var a = f.P(pts[i].X, pts[i].Y);
            var b = f.P(pts[i + 1].X, pts[i + 1].Y);
            var m = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            var d = b - a;
            var len = Math.Sqrt(d.X * d.X + d.Y * d.Y);
            if (len < 20) continue;
            var u = new Vector(d.X / len, d.Y / len);
            if (!solid) u = -u;
            var nrm = new Vector(-u.Y, u.X);
            var tip = m + u * 5;
            var arrow = new StreamGeometry();
            using (var g = arrow.Open())
            {
                g.BeginFigure(tip, true);
                g.LineTo(m - u * 4 + nrm * 4);
                g.LineTo(m - u * 4 - nrm * 4);
                g.EndFigure(true);
            }
            dc.DrawGeometry(Palette.B(c), null, arrow);
        }
    }

    private int HitPair(Point p)
    {
        if (Session == null) return -1;
        var (f, strip) = GetFrames();
        if (!f.R.Contains(p) && !strip.R.Contains(p)) return -1;
        var pairs = Pairs;
        var best = -1;
        var bd = 22.0;
        for (var i = 0; i < pairs.Count; i++)
        {
            var d = Math.Abs(f.X(pairs[i].Reference) - p.X);
            if (d < bd) { bd = d; best = i; }
        }
        return best;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var h = HitPair(e.GetPosition(this));
        if (h >= 0) { _selected = h; InvalidateVisual(); e.Handled = true; }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var h = HitPair(e.GetPosition(this));
        if (h != _hover) { _hover = h; InvalidateVisual(); }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = -1;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var n = Pairs.Count;
        if (e.Key == Key.Left) { _selected = Math.Max(0, _selected - 1); InvalidateVisual(); e.Handled = true; }
        if (e.Key == Key.Right) { _selected = Math.Min(n - 1, _selected + 1); InvalidateVisual(); e.Handled = true; }
    }
}

/// <summary>Draws the six instruments normalised to percent of span on one sheet.</summary>
public sealed class ComparePlot : Control
{
    public static readonly StyledProperty<CompareModel?> ModelProperty =
        AvaloniaProperty.Register<ComparePlot, CompareModel?>(nameof(Model));
    public static readonly StyledProperty<bool> DeviationProperty =
        AvaloniaProperty.Register<ComparePlot, bool>(nameof(Deviation));

    public CompareModel? Model { get => GetValue(ModelProperty); set => SetValue(ModelProperty, value); }
    public bool Deviation { get => GetValue(DeviationProperty); set => SetValue(DeviationProperty, value); }

    static ComparePlot() => AffectsRender<ComparePlot>(DeviationProperty);

    private CompareModel? _sub;
    private bool _attached;
    private double _hoverX = double.NaN;

    public ComparePlot()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Cross);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ModelProperty) Resub();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); _attached = true; Resub(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); _attached = false; Resub(); }

    private void Resub()
    {
        var t = _attached ? Model : null;
        if (t == _sub) return;
        if (_sub != null) _sub.Changed -= InvalidateVisual;
        _sub = t;
        if (_sub != null) _sub.Changed += InvalidateVisual;
        InvalidateVisual();
    }

    private double Value(CompareEntry e, double x) => e.NormFit is { Valid: true } f ? (Deviation ? f.Eval(x) - x : f.Eval(x)) : x;

    private Frame GetFrame()
    {
        var m = Model!;
        var r = new Rect(56, 30, Math.Max(10, Bounds.Width - 70), Math.Max(10, Bounds.Height - 58));
        if (!Deviation) return new Frame(r, 0, 100, -2, 102);
        var max = m.Entries.Where(e => e.Included).SelectMany(e => e.DevPct.Select(Math.Abs)).DefaultIfEmpty(0.1).Max();
        max = Math.Max(max * 1.2, 0.05);
        return new Frame(r, 0, 100, -max, max);
    }

    public override void Render(DrawingContext dc)
    {
        var m = Model;
        dc.DrawRectangle(Palette.PaperBrush, null, new Rect(Bounds.Size));
        if (m == null || Bounds.Width < 100 || Bounds.Height < 100) return;
        var f = GetFrame();
        var (xs, ys) = PlotKit.DrawPaper(dc, f, Math.Max(4, f.R.Width / 70), 5);
        var limit = (m.Revealed - 1) * 10.0;

        using (dc.PushClip(f.R))
        {
            if (Deviation) dc.DrawLine(Palette.P(Palette.Graphite, 0.9), f.P(0, 0), f.P(100, 0));
            else dc.DrawLine(Palette.IdealPen, f.P(0, 0), f.P(100, 100));

            foreach (var e in m.Entries.Where(e => e.Included).OrderBy(e => e == m.Highlight))
            {
                var faded = m.Highlight != null && m.Highlight != e;
                var c = faded ? Palette.Mix(e.Spec.Color, Palette.Paper, 0.65) : e.Spec.Color;
                var w = m.Highlight == e ? 2.6 : 1.5;
                if (limit >= 0)
                {
                    var geo = new StreamGeometry();
                    using (var g = geo.Open())
                    {
                        var n = Math.Max(2, (int)(limit * 2));
                        for (var i = 0; i <= n; i++)
                        {
                            var x = limit * i / n;
                            var p = f.P(x, Value(e, x));
                            if (i == 0) g.BeginFigure(p, false); else g.LineTo(p);
                        }
                        g.EndFigure(false);
                    }
                    dc.DrawGeometry(null, Palette.P(c, w), geo);
                }
                for (var i = 0; i < Math.Min(m.Revealed, 11); i++)
                {
                    var p = f.P(e.RefPct[i], Deviation ? e.DevPct[i] : e.RespPct[i]);
                    dc.DrawEllipse(Palette.B(c), Palette.P(Colors.White, 0.7), p, faded ? 2.4 : 3.2, faded ? 2.4 : 3.2);
                }
            }

            // Shared reference marker sweeping across the range.
            var shared = !double.IsNaN(m.SharedPct) ? m.SharedPct : _hoverX;
            if (!double.IsNaN(shared))
            {
                var px = f.X(shared);
                dc.DrawLine(Palette.P(Palette.Burgundy, 1.2), new Point(px, f.R.Top), new Point(px, f.R.Bottom));
                foreach (var e in m.Entries.Where(e => e.Included))
                {
                    if (!double.IsNaN(m.SharedPct) && shared > limit + 10) continue;
                    var p = f.P(shared, Value(e, shared));
                    dc.DrawEllipse(Palette.PaperBrush, Palette.P(e.Spec.Color, 1.6), p, 4.5, 4.5);
                }
            }
        }

        PlotKit.DrawAxes(dc, f, xs, ys, xf: v => PlotKit.FormatTick(v, 0) + "%", yf: v => PlotKit.FormatTick(v, Deviation ? Math.Max(2, Ticks.Decimals(ys)) : 0), fontSize: 9);
        PlotKit.Label(dc, Deviation ? "DEVIATION  [% of span]  vs reference [% of span]" : "NORMALISED RESPONSE  [% of span]", new Point(f.R.Left, 5));

        var shownX = !double.IsNaN(m.SharedPct) ? m.SharedPct : _hoverX;
        if (!double.IsNaN(shownX))
        {
            var lines = m.Entries.Where(e => e.Included).Select(e => (e, v: Value(e, shownX))).ToList();
            var w = 150.0;
            var px = f.X(shownX);
            var bx = px + 12 + w < f.R.Right ? px + 12 : px - 12 - w;
            var box = new Rect(bx, f.R.Top + 6, w, 20 + lines.Count * 14);
            dc.DrawRectangle(Palette.B(Palette.Paper, 0.95), Palette.P(Palette.Burgundy, 0.8), box);
            Palette.DrawText(dc, "REF " + shownX.ToString("F1", Palette.Inv) + " % span", Palette.MonoMedium, 9, Palette.Burgundy, new Point(box.X + 6, box.Y + 4));
            for (var i = 0; i < lines.Count; i++)
            {
                var (e, v) = lines[i];
                dc.DrawRectangle(Palette.B(e.Spec.Color), null, new Rect(box.X + 6, box.Y + 22 + i * 14, 8, 8));
                Palette.DrawText(dc, e.Code, Palette.Mono, 9, Palette.Ink2, new Point(box.X + 18, box.Y + 19 + i * 14));
                Palette.DrawText(dc, Palette.Signed(v, Deviation ? 4 : 2) + (Deviation ? "" : " %"), Palette.Mono, 9, Palette.Graphite, new Point(box.Right - 6, box.Y + 19 + i * 14), 1, 0);
            }
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var m = Model;
        if (m == null) return;
        var f = GetFrame();
        var p = e.GetPosition(this);
        _hoverX = f.R.Contains(p) ? Math.Clamp(f.InvX(p.X), 0, 100) : double.NaN;
        CompareEntry? best = null;
        var bd = 12.0;
        if (!double.IsNaN(_hoverX))
            foreach (var en in m.Entries.Where(x => x.Included))
            {
                var d = Math.Abs(f.Y(Value(en, _hoverX)) - p.Y);
                if (d < bd) { bd = d; best = en; }
            }
        if (m.Highlight != best) m.Highlight = best;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hoverX = double.NaN;
        if (Model != null) Model.Highlight = null;
        InvalidateVisual();
    }
}

/// <summary>Characteristics matrix: one row per instrument, one column per property, with scaled bars.</summary>
public sealed class CharacteristicMatrix : Control
{
    public static readonly StyledProperty<CompareModel?> ModelProperty =
        AvaloniaProperty.Register<CharacteristicMatrix, CompareModel?>(nameof(Model));

    public CompareModel? Model { get => GetValue(ModelProperty); set => SetValue(ModelProperty, value); }

    private CompareModel? _sub;
    private bool _attached;
    private const double Head = 46, RowH = 46, NameW = 190, MinCol = 92;

    public CharacteristicMatrix() { Cursor = new Cursor(StandardCursorType.Hand); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ModelProperty) Resub();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); _attached = true; Resub(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); _attached = false; Resub(); }

    private void Resub()
    {
        var t = _attached ? Model : null;
        if (t == _sub) return;
        if (_sub != null) _sub.Changed -= InvalidateVisual;
        _sub = t;
        if (_sub != null) _sub.Changed += InvalidateVisual;
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var m = Model;
        var cols = m?.Characteristics.Count ?? 7;
        var rows = m?.Entries.Count ?? 6;
        var minW = NameW + cols * MinCol + 16;
        var w = double.IsInfinity(availableSize.Width) ? minW : Math.Max(minW, availableSize.Width);
        return new Size(w, Head + rows * RowH + 8);
    }

    public override void Render(DrawingContext dc)
    {
        var m = Model;
        dc.DrawRectangle(Palette.PaperBrush, null, new Rect(Bounds.Size));
        if (m == null) return;
        var cols = m.Characteristics;
        var cw = (Bounds.Width - NameW - 16) / cols.Count;
        var x0 = 8 + NameW;

        dc.DrawLine(Palette.P(Palette.Graphite, 0.9), new Point(8, Head - 2), new Point(Bounds.Width - 8, Head - 2));
        Palette.DrawText(dc, "INSTRUMENT", Palette.SansSemi, 8.5, Palette.Ink3, new Point(14, Head - 18));
        for (var c = 0; c < cols.Count; c++)
        {
            var cx = x0 + c * cw;
            Palette.DrawText(dc, cols[c].Name, Palette.SerifMedium, 11, Palette.Graphite, new Point(cx + 8, 8));
            Palette.DrawText(dc, $"{cols[c].Unit} · {cols[c].Note}", Palette.Sans, 8.5, Palette.Ink3, new Point(cx + 8, 24));
            dc.DrawLine(Palette.HairPen, new Point(cx, 6), new Point(cx, Bounds.Height - 6));
        }

        var maxes = cols.Select(ch => m.Entries.Max(e => Math.Abs(ch.Of(e)))).ToArray();
        var mins = cols.Select(ch => m.Entries.Where(e => e.Included).Select(e => Math.Abs(ch.Of(e))).DefaultIfEmpty(0).Min()).ToArray();
        for (var r = 0; r < m.Entries.Count; r++)
        {
            var e = m.Entries[r];
            var y = Head + r * RowH;
            var hl = m.Highlight == e;
            if (hl) dc.DrawRectangle(Palette.B(e.Spec.Color, 0.08), null, new Rect(8, y, Bounds.Width - 16, RowH));
            var ink = e.Included ? Palette.Graphite : Palette.Ink4;
            dc.DrawRectangle(Palette.B(e.Included ? e.Spec.Color : Palette.Ink4), null, new Rect(8, y + 6, 3, RowH - 12));
            SensorGlyph.Draw(dc, e.Spec.Kind, new Rect(16, y + 5, 36, 36), e.Included ? e.Spec.Color : Palette.Ink4, false);
            Palette.DrawText(dc, e.Name, Palette.SerifMedium, 11.5, ink, new Point(58, y + 8));
            Palette.DrawText(dc, e.Code + (e.Included ? "" : " · excluded"), Palette.Mono, 9, Palette.Ink3, new Point(58, y + 25));

            for (var c = 0; c < cols.Count; c++)
            {
                var v = cols[c].Of(e);
                var cx = x0 + c * cw;
                var frac = maxes[c] > 0 ? Math.Abs(v) / maxes[c] : 0;
                var bw = (cw - 18) * frac;
                var best = e.Included && Math.Abs(Math.Abs(v) - mins[c]) < 1e-12;
                var col = e.Included ? Palette.Mix(e.Spec.Color, Palette.Paper, best ? 0 : 0.35) : Palette.Mix(Palette.Ink4, Palette.Paper, 0.5);
                dc.DrawRectangle(Palette.B(col, 0.9), null, new Rect(cx + 8, y + 28, Math.Max(1, bw), 5));
                for (var t = 0; t <= 4; t++)
                    dc.DrawLine(Palette.P(Palette.WithA(Palette.Ink3, 100), 0.5), new Point(cx + 8 + (cw - 18) * t / 4, y + 34), new Point(cx + 8 + (cw - 18) * t / 4, y + 37));
                var txt = Math.Abs(v) >= 100 ? v.ToString("F0", Palette.Inv) : Math.Abs(v) >= 1 ? v.ToString("F2", Palette.Inv) : Math.Abs(v) >= 0.01 ? v.ToString("F3", Palette.Inv) : v.ToString("0.0e0", Palette.Inv);
                Palette.DrawText(dc, txt, best ? Palette.MonoMedium : Palette.Mono, 10, best ? Palette.Burgundy : ink, new Point(cx + 8, y + 9));
                if (best) Palette.DrawText(dc, "best", Palette.SansSemi, 8, Palette.Burgundy, new Point(cx + cw - 8, y + 10), 1, 0);
            }
            dc.DrawLine(Palette.HairPen, new Point(8, y + RowH), new Point(Bounds.Width - 8, y + RowH));
        }
    }

    private CompareEntry? Hit(Point p)
    {
        var m = Model;
        if (m == null) return null;
        var i = (int)Math.Floor((p.Y - Head) / RowH);
        return p.Y >= Head && i < m.Entries.Count ? m.Entries[i] : null;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Model == null) return;
        var h = Hit(e.GetPosition(this));
        if (Model.Highlight != h) Model.Highlight = h;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (Model != null) Model.Highlight = null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var h = Hit(e.GetPosition(this));
        if (h != null) { h.Included = !h.Included; e.Handled = true; }
    }
}
