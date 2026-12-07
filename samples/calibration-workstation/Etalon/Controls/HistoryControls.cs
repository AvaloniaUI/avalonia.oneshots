using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Etalon.Core;
using Etalon.ViewModels;

namespace Etalon.Controls;

public static class HistoryInk
{
    /// <summary>Older sessions fade toward steel; the current session is burgundy.</summary>
    public static Color Of(HistoryModel m, HistoryEntry e)
    {
        if (e.IsCurrent) return Palette.Burgundy;
        var i = m.Entries.IndexOf(e);
        var t = m.Entries.Count <= 1 ? 1 : (double)i / (m.Entries.Count - 1);
        return Palette.Mix(Color.Parse("#9AA9B4"), Color.Parse("#22384A"), t);
    }
}

/// <summary>Base for controls that redraw when a <see cref="HistoryModel"/> changes.</summary>
public abstract class HistoryControl : Control
{
    public static readonly StyledProperty<HistoryModel?> ModelProperty =
        AvaloniaProperty.Register<HistoryControl, HistoryModel?>(nameof(Model));

    public HistoryModel? Model { get => GetValue(ModelProperty); set => SetValue(ModelProperty, value); }

    private HistoryModel? _sub;
    private bool _attached;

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
        if (_sub != null) { _sub.Changed -= InvalidateVisual; _sub.PropertyChanged -= OnModelProperty; }
        _sub = t;
        if (_sub != null) { _sub.Changed += InvalidateVisual; _sub.PropertyChanged += OnModelProperty; }
        InvalidateVisual();
    }

    private void OnModelProperty(object? s, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HistoryModel.Focused)) InvalidateVisual();
    }
}

/// <summary>
/// Interactive timeline of calibrations: zero error over the years with the as-found limit and the
/// drift trend since the last adjustment above a rail of session markers. Hover focuses, click toggles.
/// </summary>
public sealed class HistoryTimeline : HistoryControl
{
    private static readonly DateTime T0 = new(2021, 12, 1);
    private static readonly DateTime T1 = new(2027, 6, 30);

    public HistoryTimeline() { Cursor = new Cursor(StandardCursorType.Hand); ClipToBounds = true; }

    private Frame GetFrame(HistoryModel m)
    {
        var lim = m.AsFoundLimit;
        var maxZ = m.Entries.Select(e => Math.Abs(e.ZeroError)).DefaultIfEmpty(0).Max();
        var half = Math.Max(lim * 1.25, maxZ * 1.2);
        return new Frame(new Rect(56, 30, Math.Max(10, Bounds.Width - 72), Math.Max(10, Bounds.Height - 112)), T0.ToOADate(), T1.ToOADate(), -half, half);
    }

    private double RailY => Bounds.Height - 54;

    public override void Render(DrawingContext dc)
    {
        var m = Model;
        dc.DrawRectangle(Palette.PaperBrush, null, new Rect(Bounds.Size));
        if (m == null || Bounds.Width < 200 || Bounds.Height < 150) return;
        var spec = m.Spec;
        var f = GetFrame(m);
        var (_, ys) = PlotKit.DrawPaper(dc, f, 100, 4, false);

        // Year rules.
        for (var y = T0.Year + 1; y <= T1.Year; y++)
        {
            var x = f.X(new DateTime(y, 1, 1).ToOADate());
            dc.DrawLine(Palette.MajorPen, new Point(x, f.R.Top), new Point(x, RailY + 8));
            Palette.DrawText(dc, y.ToString(Palette.Inv), Palette.SerifMedium, 11, Palette.Graphite, new Point(x + 4, RailY + 10));
            for (var q = 1; q < 4; q++)
            {
                var qx = f.X(new DateTime(y, 1 + q * 3, 1).ToOADate());
                if (qx < f.R.Right) dc.DrawLine(Palette.P(Palette.Ink3, 0.6), new Point(qx, RailY - 3), new Point(qx, RailY + 3));
            }
        }

        using (dc.PushClip(f.R))
        {
            var lim = m.AsFoundLimit;
            dc.DrawRectangle(Palette.B(Palette.Ok, 0.06), null, new Rect(new Point(f.R.Left, f.Y(lim)), new Point(f.R.Right, f.Y(-lim))));
            var dash = Palette.P(Palette.Burgundy, 1, new DashStyle([6, 3], 0));
            dc.DrawLine(dash, f.P(f.X0, lim), f.P(f.X1, lim));
            dc.DrawLine(dash, f.P(f.X0, -lim), f.P(f.X1, -lim));
            dc.DrawLine(Palette.P(Palette.Graphite, 0.8), f.P(f.X0, 0), f.P(f.X1, 0));

            // Adjustment marker.
            var ax = f.X(m.LastAdjust.ToOADate());
            dc.DrawLine(Palette.P(Palette.Warn, 1, new DashStyle([2, 2], 0)), new Point(ax, f.R.Top), new Point(ax, f.R.Bottom));

            // Zero-error polyline.
            var pts = m.Entries.Select(e => f.P(e.Date.ToOADate(), e.ZeroError)).ToList();
            for (var i = 1; i < pts.Count; i++)
            {
                var adj = m.Entries[i].Adjusted;
                dc.DrawLine(Palette.P(adj ? Palette.Ink4 : Palette.Graphite, 1.1, adj ? new DashStyle([2, 2], 0) : null), pts[i - 1], pts[i]);
            }

            // Drift regression since the last adjustment, projected to the next due date.
            var since = m.Entries.Where(e => e.Date >= m.LastAdjust).ToList();
            if (since.Count >= 2)
            {
                var y0 = since.Average(e => e.ZeroError) - m.DriftPerYear * since.Average(e => (e.Date - m.LastAdjust).TotalDays / 365.25);
                var tEnd = T1;
                var p0 = f.P(m.LastAdjust.ToOADate(), y0);
                var pNow = f.P(new DateTime(2026, 12, 7).ToOADate(), y0 + m.DriftPerYear * (new DateTime(2026, 12, 7) - m.LastAdjust).TotalDays / 365.25);
                var pEnd = f.P(tEnd.ToOADate(), y0 + m.DriftPerYear * (tEnd - m.LastAdjust).TotalDays / 365.25);
                dc.DrawLine(Palette.P(Palette.Burgundy, 1.4), p0, pNow);
                dc.DrawLine(Palette.P(Palette.Burgundy, 1.2, new DashStyle([4, 3], 0)), pNow, pEnd);
                Palette.DrawText(dc, "projected", Palette.SerifItalic, 9.5, Palette.Burgundy, pEnd + new Point(-4, -14), 1, 0);
            }

            foreach (var (e, p) in m.Entries.Zip(pts))
            {
                var c = e.Result == "OUT OF LIMIT" ? Palette.Fail : e.Adjusted ? Palette.Warn : Palette.Ok;
                dc.DrawEllipse(Palette.B(c), Palette.P(Colors.White, 0.8), p, 3.2, 3.2);
            }
        }
        PlotKit.DrawAxes(dc, f, 1e9, ys, xLabels: false, fontSize: 8.5);
        PlotKit.Label(dc, $"ZERO ERROR AT {spec.Format(spec.Min)} {spec.Unit}  ·  as-found limit {m.LimitText.Replace(" as-found limit", "")}  ·  drift {m.DriftText}", new Point(f.R.Left, 6), 0, 0, 9);
        var ax2 = f.X(m.LastAdjust.ToOADate());
        Palette.DrawText(dc, "adjusted", Palette.SerifItalic, 9.5, Palette.Warn, new Point(ax2 + 4, f.R.Top + 4));

        // Rail.
        var ry = RailY;
        dc.DrawLine(Palette.P(Palette.Graphite, 1.4), new Point(f.R.Left, ry), new Point(f.R.Right, ry));
        var today = f.X(new DateTime(2026, 12, 7).ToOADate());
        dc.DrawLine(Palette.P(Palette.Burgundy, 1), new Point(today, f.R.Top), new Point(today, ry + 8));
        Palette.DrawText(dc, "today", Palette.SansSemi, 8.5, Palette.Burgundy, new Point(today - 4, f.R.Top + 4), 1, 0);

        for (var i = 0; i < m.Entries.Count; i++)
        {
            var e = m.Entries[i];
            var x = f.X(e.Date.ToOADate());
            var c = HistoryInk.Of(m, e);
            var focused = m.Focused == e;
            var r = focused ? 8 : 6;
            dc.DrawLine(Palette.P(Palette.WithA(Palette.Ink3, 90), 0.6, new DashStyle([1, 2], 0)), new Point(x, f.R.Bottom), new Point(x, ry - r));
            if (e.Adjusted)
            {
                var geo = new StreamGeometry();
                using (var g = geo.Open())
                {
                    g.BeginFigure(new Point(x, ry - r - 1), true);
                    g.LineTo(new Point(x + r + 1, ry));
                    g.LineTo(new Point(x, ry + r + 1));
                    g.LineTo(new Point(x - r - 1, ry));
                    g.EndFigure(true);
                }
                dc.DrawGeometry(e.Selected ? Palette.B(c) : Palette.PaperBrush, Palette.P(c, 1.6), geo);
            }
            else dc.DrawEllipse(e.Selected ? Palette.B(c) : Palette.PaperBrush, Palette.P(c, 1.6), new Point(x, ry), r, r);
            if (focused) dc.DrawEllipse(null, Palette.P(Palette.Burgundy, 1.2), new Point(x, ry), r + 4, r + 4);
            var label = e.IsCurrent ? "current" : e.ShortDate;
            Palette.DrawText(dc, label, e.IsCurrent ? Palette.MonoMedium : Palette.Mono, 8.5, focused ? Palette.Burgundy : Palette.Ink3, new Point(x, ry + (i % 2 == 0 ? 26 : 38)), 0.5, 0);
        }
    }

    private HistoryEntry? Hit(Point p)
    {
        var m = Model;
        if (m == null) return null;
        var f = GetFrame(m);
        HistoryEntry? best = null;
        var bd = 14.0;
        foreach (var e in m.Entries)
        {
            var d = Math.Abs(f.X(e.Date.ToOADate()) - p.X);
            if (d < bd) { bd = d; best = e; }
        }
        return best;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var h = Hit(e.GetPosition(this));
        if (h != null && Model!.Focused != h) Model.Focused = h;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var h = Hit(e.GetPosition(this));
        if (h == null) return;
        h.Selected = !h.Selected;
        Model!.Focused = h;
        e.Handled = true;
    }
}

/// <summary>Error curves of the selected sessions overlaid against the as-found limits.</summary>
public sealed class HistoryOverlay : HistoryControl
{
    public HistoryOverlay() { ClipToBounds = true; Cursor = new Cursor(StandardCursorType.Cross); }

    private Frame GetFrame(HistoryModel m)
    {
        var sel = m.Entries.Where(e => e.Selected).ToList();
        var max = sel.SelectMany(e => e.Devs.Select(Math.Abs)).DefaultIfEmpty(m.AsFoundLimit).Max();
        var half = Math.Max(max * 1.2, m.AsFoundLimit * 1.2);
        return new Frame(new Rect(64, 30, Math.Max(10, Bounds.Width - 80), Math.Max(10, Bounds.Height - 58)), m.Spec.Min, m.Spec.Max, -half, half);
    }

    public override void Render(DrawingContext dc)
    {
        var m = Model;
        dc.DrawRectangle(Palette.PaperBrush, null, new Rect(Bounds.Size));
        if (m == null || Bounds.Width < 150 || Bounds.Height < 120) return;
        var f = GetFrame(m);
        var (xs, ys) = PlotKit.DrawPaper(dc, f, Math.Max(4, f.R.Width / 80), 5);
        using (dc.PushClip(f.R))
        {
            var lim = m.AsFoundLimit;
            dc.DrawRectangle(Palette.B(Palette.Ok, 0.05), null, new Rect(new Point(f.R.Left, f.Y(lim)), new Point(f.R.Right, f.Y(-lim))));
            var dash = Palette.P(Palette.Burgundy, 1, new DashStyle([6, 3], 0));
            dc.DrawLine(dash, f.P(f.X0, lim), f.P(f.X1, lim));
            dc.DrawLine(dash, f.P(f.X0, -lim), f.P(f.X1, -lim));
            dc.DrawLine(Palette.P(Palette.Graphite, 0.9), f.P(f.X0, 0), f.P(f.X1, 0));

            foreach (var e in m.Entries.Where(e => e.Selected).OrderBy(e => e == m.Focused))
            {
                var c = HistoryInk.Of(m, e);
                var focused = e == m.Focused;
                var geo = new StreamGeometry();
                using (var g = geo.Open())
                {
                    for (var i = 0; i < e.Refs.Length; i++)
                    {
                        var p = f.P(e.Refs[i], e.Devs[i]);
                        if (i == 0) g.BeginFigure(p, false); else g.LineTo(p);
                    }
                    g.EndFigure(false);
                }
                dc.DrawGeometry(null, Palette.P(c, focused ? 2.4 : e.IsCurrent ? 1.8 : 1.1, e.Adjusted ? new DashStyle([4, 2], 0) : null), geo);
                for (var i = 0; i < e.Refs.Length; i++)
                    dc.DrawEllipse(focused || e.IsCurrent ? Palette.B(c) : Palette.PaperBrush, Palette.P(c, 1), f.P(e.Refs[i], e.Devs[i]), focused ? 3.4 : 2.4, focused ? 3.4 : 2.4);
                var end = f.P(e.Refs[^1], e.Devs[^1]);
                if (focused || e.IsCurrent)
                    Palette.DrawText(dc, e.IsCurrent ? "current" : e.ShortDate, Palette.MonoMedium, 9, c, end + new Point(-6, -4), 1, 1);
            }
        }
        PlotKit.DrawAxes(dc, f, xs, ys, fontSize: 9);
        PlotKit.Label(dc, $"AS-FOUND ERROR  [{m.Spec.Unit}]  ·  {m.Entries.Count(e => e.Selected)} sessions overlaid", new Point(f.R.Left, 6));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var m = Model;
        if (m == null) return;
        var f = GetFrame(m);
        var p = e.GetPosition(this);
        if (!f.R.Contains(p)) return;
        HistoryEntry? best = null;
        var bd = 10.0;
        foreach (var en in m.Entries.Where(x => x.Selected))
            for (var i = 0; i < en.Refs.Length; i++)
            {
                var d = Math.Abs(f.X(en.Refs[i]) - p.X) + Math.Abs(f.Y(en.Devs[i]) - p.Y);
                if (d < bd) { bd = d; best = en; }
            }
        if (best != null && m.Focused != best) m.Focused = best;
    }
}

/// <summary>Embossed laboratory seal for the certificate, marked as a specimen.</summary>
public sealed class Seal : Control
{
    public override void Render(DrawingContext dc)
    {
        var c = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var r = Math.Min(Bounds.Width, Bounds.Height) / 2 - 2;
        if (r < 20) return;
        var ink = Palette.Burgundy;
        // Scalloped rim.
        var rim = new StreamGeometry();
        using (var g = rim.Open())
        {
            const int n = 72;
            for (var i = 0; i <= n; i++)
            {
                var a = i * 2 * Math.PI / n;
                var rr = r * (i % 2 == 0 ? 1 : 0.955);
                var p = c + new Point(Math.Cos(a) * rr, Math.Sin(a) * rr);
                if (i == 0) g.BeginFigure(p, true); else g.LineTo(p);
            }
            g.EndFigure(true);
        }
        dc.DrawGeometry(Palette.B(ink, 0.06), Palette.P(ink, 1), rim);
        dc.DrawEllipse(null, Palette.P(ink, 1.2), c, r * 0.86, r * 0.86);
        dc.DrawEllipse(null, Palette.P(ink, 0.6), c, r * 0.82, r * 0.82);
        dc.DrawEllipse(null, Palette.P(ink, 0.8), c, r * 0.56, r * 0.56);

        // Circular legend.
        Circular(dc, "HALDENWYL METROLOGY LABORATORY · HML-0417 ·", c, r * 0.69, -Math.PI / 2 - 2.7, r * 0.105, ink);

        // Centre: graduated arc and monogram.
        for (var i = 0; i <= 20; i++)
        {
            var a = Math.PI * (0.8 + 1.4 * i / 20.0);
            var len = i % 5 == 0 ? r * 0.1 : r * 0.05;
            dc.DrawLine(Palette.P(ink, 0.7), c + new Point(Math.Cos(a) * r * 0.5, Math.Sin(a) * r * 0.5), c + new Point(Math.Cos(a) * (r * 0.5 - len), Math.Sin(a) * (r * 0.5 - len)));
        }
        Palette.DrawText(dc, "E", Palette.SerifSemi, r * 0.42, ink, c + new Point(0, -r * 0.02), 0.5, 0.5);
        Palette.DrawText(dc, "SPECIMEN", Palette.SansSemi, r * 0.11, ink, c + new Point(0, r * 0.3), 0.5, 0.5);
    }

    private static void Circular(DrawingContext dc, string text, Point c, double radius, double start, double size, Color ink)
    {
        var total = 2 * Math.PI * 0.97;
        var step = total / text.Length;
        for (var i = 0; i < text.Length; i++)
        {
            var a = start + i * step;
            var p = c + new Point(Math.Cos(a) * radius, Math.Sin(a) * radius);
            using (dc.PushTransform(Matrix.CreateRotation(a + Math.PI / 2) * Matrix.CreateTranslation(p.X, p.Y)))
                Palette.DrawText(dc, text[i].ToString(), Palette.SansSemi, size, ink, new Point(0, 0), 0.5, 0.5);
        }
    }
}

/// <summary>A pen signature drawn as a single calligraphic stroke, for the fictional approver.</summary>
public sealed class Signature : Control
{
    public override void Render(DrawingContext dc)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 40) return;
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            Point P(double x, double y) => new(x * w, y * h);
            g.BeginFigure(P(0.04, 0.70), false);
            g.CubicBezierTo(P(0.10, 0.10), P(0.16, 0.05), P(0.17, 0.55));
            g.CubicBezierTo(P(0.18, 0.90), P(0.22, 0.85), P(0.26, 0.45));
            g.CubicBezierTo(P(0.29, 0.20), P(0.31, 0.75), P(0.35, 0.62));
            g.CubicBezierTo(P(0.40, 0.45), P(0.42, 0.30), P(0.45, 0.60));
            g.CubicBezierTo(P(0.47, 0.82), P(0.52, 0.30), P(0.56, 0.48));
            g.CubicBezierTo(P(0.60, 0.68), P(0.63, 0.20), P(0.67, 0.50));
            g.CubicBezierTo(P(0.70, 0.75), P(0.76, 0.42), P(0.80, 0.52));
            g.CubicBezierTo(P(0.86, 0.66), P(0.92, 0.40), P(0.97, 0.36));
            g.EndFigure(false);
            g.BeginFigure(P(0.12, 0.80), false);
            g.CubicBezierTo(P(0.40, 0.74), P(0.70, 0.86), P(0.94, 0.72));
            g.EndFigure(false);
        }
        dc.DrawGeometry(null, Palette.P(Color.Parse("#1F2E4A"), 1.4, null, PenLineCap.Round), geo);
    }
}
