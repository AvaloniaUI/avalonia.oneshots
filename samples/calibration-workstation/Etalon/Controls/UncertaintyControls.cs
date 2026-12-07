using System;
using System.Linq;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Etalon.Core;
using Etalon.ViewModels;

namespace Etalon.Controls;

/// <summary>Colours that identify each uncertainty contribution across the budget visuals.</summary>
public static class BudgetColors
{
    public static readonly Color[] All =
    [
        Color.Parse("#7A1D2C"), Color.Parse("#4F6A80"), Color.Parse("#3D6B57"),
        Color.Parse("#B07B22"), Color.Parse("#6C5A7A"), Color.Parse("#8A6A4F"),
    ];

    public static Color Of(int i) => All[i % All.Length];

    /// <summary>A small drawing of a distribution's shape, used as an icon beside each contribution.</summary>
    public static void ShapeIcon(DrawingContext dc, Shape shape, Rect r, Color c)
    {
        var geo = new StreamGeometry();
        const int n = 40;
        var u = 1.0;
        var half = shape == Shape.Normal ? 3.2 : Stats.ShapeHalfWidth(shape, u) * 1.25;
        var peak = shape switch
        {
            Shape.Normal => Stats.NormalPdf(0, u),
            Shape.Rectangular => Stats.ShapePdf(shape, 0, u),
            Shape.Triangular => Stats.ShapePdf(shape, 0, u),
            _ => Stats.ShapePdf(shape, u * Math.Sqrt(2) * 0.9, u)
        };
        using (var g = geo.Open())
        {
            g.BeginFigure(new Point(r.Left, r.Bottom), true);
            for (var i = 0; i <= n; i++)
            {
                var x = -half + 2 * half * i / n;
                var y = Math.Min(Stats.ShapePdf(shape, x, u) / peak, 1.1);
                g.LineTo(new Point(r.Left + r.Width * i / n, r.Bottom - y * r.Height * 0.88));
            }
            g.LineTo(new Point(r.Right, r.Bottom));
            g.EndFigure(true);
        }
        dc.DrawGeometry(Palette.B(c, 0.16), Palette.P(c, 1.1), geo);
        dc.DrawLine(Palette.P(Palette.Ink3, 0.6), new Point(r.Left, r.Bottom), new Point(r.Right, r.Bottom));
    }
}

/// <summary>
/// The combined error distribution obtained by convolving every contribution, its normal
/// approximation and the coverage interval. The interval edges can be dragged to change the coverage probability.
/// </summary>
public sealed class DistributionPlot : SessionControl
{
    public static readonly StyledProperty<int> HighlightProperty =
        AvaloniaProperty.Register<DistributionPlot, int>(nameof(Highlight), -1);

    public int Highlight { get => GetValue(HighlightProperty); set => SetValue(HighlightProperty, value); }

    static DistributionPlot() => AffectsRender<DistributionPlot>(HighlightProperty);

    private Budget? _cached;
    private double[] _pdf = [];
    private double _half;
    private bool _drag;
    private double _hoverX = double.NaN;

    public DistributionPlot()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Cross);
    }

    private const int N = 321;

    private void EnsurePdf()
    {
        var b = Session?.Budget;
        if (b == null || ReferenceEquals(b, _cached)) return;
        _cached = b;
        var maxHalf = b.Items.Where(i => i.U > 0).Select(i => Stats.ShapeHalfWidth(i.Shape, i.U)).DefaultIfEmpty(0).Max();
        _half = Math.Max(4.3 * b.Uc, maxHalf * 1.08);
        if (_half <= 0) _half = 1;
        _pdf = Stats.Convolve(b.Items.Select(i => (i.Shape, i.U)), _half, N);
    }

    private Frame GetFrame()
    {
        var peak = _pdf.Length == 0 ? 1 : _pdf.Max();
        var b = Session!.Budget!;
        peak = Math.Max(peak, Stats.NormalPdf(0, b.Uc));
        return new Frame(new Rect(54, 34, Math.Max(10, Bounds.Width - 70), Math.Max(10, Bounds.Height - 66)), -_half, _half, 0, peak * 1.18);
    }

    private double Containment(double a)
    {
        if (_pdf.Length == 0) return 0;
        var dx = 2 * _half / (N - 1);
        double inside = 0, total = 0;
        for (var i = 0; i < N; i++)
        {
            var x = -_half + i * dx;
            total += _pdf[i];
            if (Math.Abs(x) <= a) inside += _pdf[i];
        }
        return total > 0 ? inside / total : 0;
    }

    public override void Render(DrawingContext dc)
    {
        var s = Session;
        dc.DrawRectangle(Palette.PaperBrush, null, new Rect(Bounds.Size));
        if (s?.Budget == null || Bounds.Width < 120 || Bounds.Height < 120) return;
        EnsurePdf();
        var b = s.Budget;
        var f = GetFrame();
        var (xs, ys) = PlotKit.DrawPaper(dc, f, Math.Max(4, f.R.Width / 80), 4);
        var U = b.K * b.Uc;
        var dx = 2 * _half / (N - 1);

        using (dc.PushClip(f.R))
        {
            // Coverage region under the convolved distribution.
            var region = new StreamGeometry();
            using (var g = region.Open())
            {
                g.BeginFigure(f.P(-U, 0), true);
                for (var i = 0; i < N; i++)
                {
                    var x = -_half + i * dx;
                    if (x < -U || x > U) continue;
                    g.LineTo(f.P(x, _pdf[i]));
                }
                g.LineTo(f.P(U, 0));
                g.EndFigure(true);
            }
            dc.DrawGeometry(Palette.B(Palette.Burgundy, 0.13), null, region);
            // Hatching of the tails outside the interval.
            var hatch = Palette.P(Palette.WithA(Palette.Ink3, 70), 0.6);
            for (var px = f.R.Left; px < f.R.Right; px += 5)
            {
                var x = f.InvX(px);
                if (Math.Abs(x) <= U) continue;
                var i = (int)Math.Round((x + _half) / dx);
                if ((uint)i >= N) continue;
                dc.DrawLine(hatch, new Point(px, f.Y(0)), new Point(px, f.Y(_pdf[i])));
            }

            // Individual contributions, each scaled to a common height to show its shape.
            for (var k = 0; k < b.Items.Count; k++)
            {
                var it = b.Items[k];
                if (it.U <= 0) continue;
                var hl = Highlight == k;
                var c = BudgetColors.Of(k);
                var geo = new StreamGeometry();
                var peak = it.Shape == Shape.UShaped ? Stats.ShapePdf(it.Shape, it.U * Math.Sqrt(2) * 0.9, it.U) : Stats.ShapePdf(it.Shape, 0, it.U);
                var height = f.Y1 * (hl ? 0.62 : 0.34);
                using (var g = geo.Open())
                {
                    var first = true;
                    for (var i = 0; i < N; i++)
                    {
                        var x = -_half + i * dx;
                        var y = Math.Min(Stats.ShapePdf(it.Shape, x, it.U) / peak, 1.15) * height;
                        if (first) { g.BeginFigure(f.P(x, y), hl); first = false; } else g.LineTo(f.P(x, y));
                    }
                    if (hl) { g.LineTo(f.P(_half, 0)); g.LineTo(f.P(-_half, 0)); }
                    g.EndFigure(hl);
                }
                dc.DrawGeometry(hl ? Palette.B(c, 0.12) : null, Palette.P(Palette.WithA(c, hl ? (byte)255 : (byte)120), hl ? 1.4 : 0.8, hl ? null : new DashStyle([3, 2], 0)), geo);
            }

            // Normal approximation.
            var normal = new StreamGeometry();
            using (var g = normal.Open())
            {
                for (var i = 0; i < N; i++)
                {
                    var x = -_half + i * dx;
                    var p = f.P(x, Stats.NormalPdf(x, b.Uc));
                    if (i == 0) g.BeginFigure(p, false); else g.LineTo(p);
                }
                g.EndFigure(false);
            }
            dc.DrawGeometry(null, Palette.P(Palette.Burgundy, 1, new DashStyle([6, 3], 0)), normal);

            // Convolved distribution.
            var conv = new StreamGeometry();
            using (var g = conv.Open())
            {
                for (var i = 0; i < N; i++)
                {
                    var p = f.P(-_half + i * dx, _pdf[i]);
                    if (i == 0) g.BeginFigure(p, false); else g.LineTo(p);
                }
                g.EndFigure(false);
            }
            dc.DrawGeometry(null, Palette.P(Palette.Graphite, 1.7), conv);

            // ±1 standard uncertainty marks.
            var tick = Palette.P(Palette.Ink3, 0.8, new DashStyle([1, 2], 0));
            dc.DrawLine(tick, f.P(-b.Uc, 0), f.P(-b.Uc, f.Y1));
            dc.DrawLine(tick, f.P(b.Uc, 0), f.P(b.Uc, f.Y1));
            dc.DrawLine(Palette.P(Palette.Graphite, 0.8), f.P(0, 0), f.P(0, f.Y1));

            // Interval edges.
            foreach (var sign in new[] { -1, 1 })
            {
                var px = f.X(sign * U);
                dc.DrawLine(Palette.P(Palette.Burgundy, 1.6), new Point(px, f.R.Top), new Point(px, f.R.Bottom));
            }
            if (!double.IsNaN(_hoverX))
            {
                var hx = f.X(_hoverX);
                dc.DrawLine(Palette.CursorPen, new Point(hx, f.R.Top), new Point(hx, f.R.Bottom));
            }
        }

        PlotKit.DrawAxes(dc, f, xs, ys, yLabels: false, xf: v => PlotKit.FormatTick(v, Ticks.Decimals(xs)), fontSize: 9.5);

        // Handles.
        foreach (var sign in new[] { -1, 1 })
        {
            var px = f.X(sign * U);
            var tab = new Rect(px - 30, f.R.Top - 20, 60, 16);
            dc.DrawRectangle(Palette.BurgundyBrush, null, tab);
            Palette.DrawText(dc, (sign < 0 ? "−U " : "+U ") + s.Spec.Format(U), Palette.MonoMedium, 9, Brushes.White, tab.Center, 0.5, 0.5);
        }

        // Legend and readouts.
        var lx = f.R.Left + 8;
        var ly = f.R.Top + 8;
        var actual = Containment(U);
        var lines = new (string, Color)[]
        {
            ($"Coverage interval  p = {(b.Coverage * 100).ToString("F2", Palette.Inv)} %  ·  k = {b.K.ToString("F3", Palette.Inv)}", Palette.Burgundy),
            ($"Convolved distribution contains {(actual * 100).ToString("F2", Palette.Inv)} %", Palette.Graphite),
            ($"u(y) = {s.Spec.Format(b.Uc)} {s.Spec.Unit}   ·   U = ±{s.Spec.Format(U)} {s.Spec.Unit}", Palette.Ink2),
        };
        var lw = lines.Max(l => Palette.Text(l.Item1, Palette.Mono, 9.5, l.Item2).Width) + 16;
        dc.DrawRectangle(Palette.B(Palette.Paper, 0.92), Palette.P(Palette.Rule, 0.8), new Rect(lx - 6, ly - 4, Math.Min(lw, f.R.Width - 4), 50));
        for (var i = 0; i < lines.Length; i++)
            Palette.DrawText(dc, lines[i].Item1, Palette.Mono, 9.5, lines[i].Item2, new Point(lx, ly + i * 14));

        // Key.
        var kx = f.R.Right - 170;
        var ky = f.R.Top + 10;
        if (kx > lx + lw)
        {
            dc.DrawLine(Palette.P(Palette.Graphite, 1.7), new Point(kx, ky + 6), new Point(kx + 20, ky + 6));
            Palette.DrawText(dc, "convolution of all terms", Palette.Sans, 9.5, Palette.Ink2, new Point(kx + 26, ky));
            dc.DrawLine(Palette.P(Palette.Burgundy, 1, new DashStyle([6, 3], 0)), new Point(kx, ky + 22), new Point(kx + 20, ky + 22));
            Palette.DrawText(dc, "normal, σ = u(y)", Palette.Sans, 9.5, Palette.Ink2, new Point(kx + 26, ky + 16));
            dc.DrawLine(Palette.P(Palette.Ink3, 0.8, new DashStyle([3, 2], 0)), new Point(kx, ky + 38), new Point(kx + 20, ky + 38));
            Palette.DrawText(dc, "contributions (shape)", Palette.Sans, 9.5, Palette.Ink2, new Point(kx + 26, ky + 32));
        }

        if (!double.IsNaN(_hoverX))
        {
            var c = Containment(Math.Abs(_hoverX));
            var t = $"|e| ≤ {s.Spec.Format(Math.Abs(_hoverX))}  →  P = {(c * 100).ToString("F1", Palette.Inv)} %";
            var ft = Palette.Text(t, Palette.MonoMedium, 9.5, Palette.BurgundyBrush);
            var hx = f.X(_hoverX);
            var bx = hx + 8 + ft.Width + 8 > f.R.Right ? hx - ft.Width - 16 : hx + 8;
            var box = new Rect(bx, f.R.Bottom - 26, ft.Width + 8, ft.Height + 4);
            dc.DrawRectangle(Palette.B(Palette.Paper, 0.95), Palette.P(Palette.Burgundy, 0.8), box);
            dc.DrawText(ft, new Point(box.X + 4, box.Y + 2));
        }
        PlotKit.Label(dc, $"ERROR OF THE CORRECTED READING  [{s.Spec.Unit}]  ·  VERTICAL: DENSITY", new Point(f.R.Left, 4));
    }

    protected override void OnChanged(ChangeKind kind)
    {
        _cached = null;
        base.OnChanged(kind);
    }

    private bool NearEdge(Point p)
    {
        var s = Session;
        if (s?.Budget == null) return false;
        var f = GetFrame();
        var U = s.Budget.K * s.Budget.Uc;
        return Math.Abs(p.X - f.X(U)) < 10 || Math.Abs(p.X - f.X(-U)) < 10;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetPosition(this);
        if (!NearEdge(p)) return;
        _drag = true;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var s = Session;
        if (s?.Budget == null) return;
        var f = GetFrame();
        var p = e.GetPosition(this);
        if (_drag)
        {
            var k = Math.Clamp(Math.Abs(f.InvX(p.X)) / s.Budget.Uc, 0.67, 3.3);
            s.Coverage = Math.Round(Stats.CoverageForK(k), 4);
            _hoverX = double.NaN;
            return;
        }
        Cursor = new Cursor(NearEdge(p) ? StandardCursorType.SizeWestEast : StandardCursorType.Cross);
        _hoverX = f.R.Contains(p) ? f.InvX(p.X) : double.NaN;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _drag = false;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hoverX = double.NaN;
        InvalidateVisual();
    }
}

/// <summary>
/// Illustrated ledger of the uncertainty budget: each contribution with its distribution shape,
/// standard uncertainty and share of the combined variance, closed by the root-sum-square total.
/// </summary>
public sealed class BudgetLedger : SessionControl
{
    public static readonly StyledProperty<int> HighlightProperty =
        AvaloniaProperty.Register<BudgetLedger, int>(nameof(Highlight), -1, defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public int Highlight { get => GetValue(HighlightProperty); set => SetValue(HighlightProperty, value); }

    static BudgetLedger() => AffectsRender<BudgetLedger>(HighlightProperty);

    private const double Head = 64, RowH = 44, Foot = 62;

    protected override Size MeasureOverride(Size availableSize)
    {
        var n = Session?.Budget?.Items.Count ?? 6;
        var w = double.IsInfinity(availableSize.Width) ? 520 : availableSize.Width;
        return new Size(w, Head + n * RowH + Foot);
    }

    protected override void OnChanged(ChangeKind kind)
    {
        InvalidateMeasure();
        base.OnChanged(kind);
    }

    public override void Render(DrawingContext dc)
    {
        var s = Session;
        var b = s?.Budget;
        dc.DrawRectangle(Palette.PaperBrush, null, new Rect(Bounds.Size));
        if (s == null || b == null) return;
        var w = Bounds.Width;
        var narrow = w < 560;
        var spec = s.Spec;

        // Variance composition bar.
        var bar = new Rect(14, 26, w - 28, 14);
        PlotKit.Label(dc, "SHARE OF COMBINED VARIANCE  u(y)² = Σ uᵢ²", new Point(14, 8));
        var x = bar.X;
        for (var i = 0; i < b.Items.Count; i++)
        {
            var it = b.Items[i];
            var wd = bar.Width * it.Share;
            var seg = new Rect(x, bar.Y, wd, bar.Height);
            dc.DrawRectangle(Palette.B(BudgetColors.Of(i), Highlight == i ? 1 : 0.82), null, seg);
            if (wd > 34) Palette.DrawText(dc, (it.Share * 100).ToString("F0", Palette.Inv) + "%", Palette.MonoMedium, 8.5, Colors.White, seg.Center, 0.5, 0.5);
            x += wd;
        }
        dc.DrawRectangle(null, Palette.P(Palette.Graphite, 0.8), bar);
        for (var t = 0; t <= 10; t++)
        {
            var tx = bar.X + bar.Width * t / 10;
            dc.DrawLine(Palette.P(Palette.Ink3, 0.6), new Point(tx, bar.Bottom), new Point(tx, bar.Bottom + (t % 5 == 0 ? 5 : 3)));
        }

        // Column positions.
        double cSym = 14, cIcon = narrow ? w - 150 : 210, cSrc = 70, cU = narrow ? w - 14 : w * 0.62, cBar = w * 0.64, cShare = w - 14;
        var top = Head - 6;
        var hdr = Palette.P(Palette.Graphite, 0.8);
        dc.DrawLine(hdr, new Point(14, top), new Point(w - 14, top));
        Palette.DrawText(dc, "SYMBOL", Palette.SansSemi, 8, Palette.Ink3, new Point(cSym, top - 12));
        Palette.DrawText(dc, "SOURCE · BASIS", Palette.SansSemi, 8, Palette.Ink3, new Point(cSrc, top - 12));
        if (!narrow)
        {
            Palette.DrawText(dc, "DISTRIBUTION", Palette.SansSemi, 8, Palette.Ink3, new Point(cIcon + 70, top - 12), 0, 0);
            Palette.DrawText(dc, "uᵢ  [" + spec.Unit + "]", Palette.SansSemi, 8, Palette.Ink3, new Point(cU, top - 12), 1, 0);
            Palette.DrawText(dc, "CONTRIBUTION", Palette.SansSemi, 8, Palette.Ink3, new Point(cBar, top - 12));
        }
        else Palette.DrawText(dc, "uᵢ  [" + spec.Unit + "]", Palette.SansSemi, 8, Palette.Ink3, new Point(cU, top - 12), 1, 0);

        var maxU = b.Items.Max(i => i.U);
        for (var i = 0; i < b.Items.Count; i++)
        {
            var it = b.Items[i];
            var y = Head + i * RowH;
            var row = new Rect(8, y, w - 16, RowH);
            var c = BudgetColors.Of(i);
            if (Highlight == i) dc.DrawRectangle(Palette.B(c, 0.07), null, row);
            dc.DrawRectangle(Palette.B(c), null, new Rect(8, y + 6, 3, RowH - 12));
            Palette.DrawText(dc, it.Symbol, Palette.MonoMedium, 10, c, new Point(cSym + 2, y + 8));
            Palette.DrawText(dc, "Type " + it.Type, Palette.Sans, 8.5, Palette.Ink3, new Point(cSym + 2, y + 24));
            Palette.DrawText(dc, it.Source, Palette.SerifMedium, 12, Palette.Graphite, new Point(cSrc, y + 6));
            var basis = it.Basis;
            var maxBasis = (narrow ? cIcon - 8 : cIcon + 60) - cSrc;
            var ft = Palette.Text(basis, Palette.Sans, 9, Palette.Ink3);
            while (ft.Width > maxBasis && basis.Length > 8) { basis = basis[..^2]; ft = Palette.Text(basis + "…", Palette.Sans, 9, Palette.Ink3); }
            dc.DrawText(ft, new Point(cSrc, y + 24));

            var icon = narrow ? new Rect(cIcon, y + 8, 40, 22) : new Rect(cIcon + 70, y + 8, 44, 24);
            BudgetColors.ShapeIcon(dc, it.Shape, icon, c);
            if (!narrow)
                Palette.DrawText(dc, $"{it.ShapeName} ÷ {it.DivisorText}", Palette.Sans, 8.5, Palette.Ink3, new Point(icon.Right + 8, y + 14));

            Palette.DrawText(dc, spec.Format(it.U), Palette.MonoMedium, 10.5, Palette.Graphite, new Point(cU, y + 8), 1, 0);
            if (it.Sensitivity != 1)
                Palette.DrawText(dc, "c = " + it.Sensitivity.ToString("G3", Palette.Inv), Palette.Mono, 8.5, Palette.Ink3, new Point(cU, y + 25), 1, 0);

            if (!narrow)
            {
                var bw = (cShare - 50 - cBar) * (maxU > 0 ? it.U / maxU : 0);
                var br = new Rect(cBar, y + 12, Math.Max(1, bw), 8);
                dc.DrawRectangle(Palette.B(c, 0.85), null, br);
                // Fine scale beneath the bar.
                for (var t = 0; t <= 10; t++)
                {
                    var tx = cBar + (cShare - 50 - cBar) * t / 10;
                    dc.DrawLine(Palette.P(Palette.WithA(Palette.Ink3, 120), 0.5), new Point(tx, y + 24), new Point(tx, y + (t % 5 == 0 ? 30 : 27)));
                }
                Palette.DrawText(dc, (it.Share * 100).ToString("F1", Palette.Inv) + " %", Palette.Mono, 9.5, Palette.Ink2, new Point(cShare, y + 10), 1, 0);
            }
            dc.DrawLine(Palette.HairPen, new Point(14, y + RowH), new Point(w - 14, y + RowH));
        }

        // Totals.
        var fy = Head + b.Items.Count * RowH;
        dc.DrawLine(Palette.P(Palette.Graphite, 0.8), new Point(14, fy + 1), new Point(w - 14, fy + 1));
        dc.DrawLine(Palette.P(Palette.Graphite, 0.8), new Point(14, fy + 3.5), new Point(w - 14, fy + 3.5));
        Palette.DrawText(dc, narrow ? "Combined u(y)" : "Combined standard uncertainty  u(y) = √Σ(cᵢuᵢ)²", Palette.Serif, 11.5, Palette.Graphite, new Point(cSrc - 56, fy + 10));
        Palette.DrawText(dc, spec.Format(b.Uc) + " " + spec.Unit, Palette.MonoMedium, 11, Palette.Graphite, new Point(w - 14, fy + 10), 1, 0);
        Palette.DrawText(dc, narrow
            ? $"Expanded U,  k = {b.K.ToString("F2", Palette.Inv)}"
            : $"Expanded uncertainty  U = k·u(y),  k = {b.K.ToString("F2", Palette.Inv)}  (p ≈ {(b.Coverage * 100).ToString("F2", Palette.Inv)} %)", Palette.SerifSemi, 11.5, Palette.Burgundy, new Point(cSrc - 56, fy + 32));
        Palette.DrawText(dc, "±" + spec.Format(b.Expanded) + " " + spec.Unit, Palette.MonoMedium, 11.5, Palette.Burgundy, new Point(w - 14, fy + 32), 1, 0);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var n = Session?.Budget?.Items.Count ?? 0;
        var y = e.GetPosition(this).Y;
        var i = (int)Math.Floor((y - Head) / RowH);
        var hit = y >= Head && i < n ? i : -1;
        if (hit != Highlight) Highlight = hit;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Highlight = -1;
    }
}
