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
/// The centrepiece plot: reference against sensor reading with observations, the fitted
/// calibration curve, its uncertainty band and the dashed ideal response. Supports wheel zoom,
/// panning, point dragging, a shared crosshair and a magnifying loupe.
/// </summary>
public sealed class CalibrationPlot : SessionControl
{
    public static readonly StyledProperty<bool> DeviationProperty =
        AvaloniaProperty.Register<CalibrationPlot, bool>(nameof(Deviation));
    public static readonly StyledProperty<bool> InteractiveProperty =
        AvaloniaProperty.Register<CalibrationPlot, bool>(nameof(Interactive), true);
    public static readonly StyledProperty<bool> CompactProperty =
        AvaloniaProperty.Register<CalibrationPlot, bool>(nameof(Compact));
    public static readonly StyledProperty<bool> ShowLoupeProperty =
        AvaloniaProperty.Register<CalibrationPlot, bool>(nameof(ShowLoupe), true);

    public bool Deviation { get => GetValue(DeviationProperty); set => SetValue(DeviationProperty, value); }
    public bool Interactive { get => GetValue(InteractiveProperty); set => SetValue(InteractiveProperty, value); }
    public bool Compact { get => GetValue(CompactProperty); set => SetValue(CompactProperty, value); }
    public bool ShowLoupe { get => GetValue(ShowLoupeProperty); set => SetValue(ShowLoupeProperty, value); }

    private const int Ns = 241;
    private readonly double[] _xs = new double[Ns];
    private double[] _yFrom = new double[Ns], _yTo = new double[Ns], _y = new double[Ns];
    private double[] _uFrom = new double[Ns], _uTo = new double[Ns], _u = new double[Ns];
    private double _anim = 1;
    private DateTime _animStart;
    private bool _haveCurve;
    private readonly Dictionary<int, DateTime> _pulses = [];
    private bool _frameRequested;

    private enum Drag { None, Pending, Pan, Point }
    private Drag _drag;
    private Point _pressPx;
    private (double x0, double x1, double y0, double y1) _pressView;
    private Measurement? _dragM;
    private Point? _hoverPx;
    private double _dy0 = double.NaN, _dy1 = double.NaN;

    static CalibrationPlot()
    {
        AffectsRender<CalibrationPlot>(DeviationProperty, CompactProperty, ShowLoupeProperty);
        FocusableProperty.OverrideDefaultValue<CalibrationPlot>(true);
    }

    public CalibrationPlot()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Cross);
        DoubleTapped += (_, _) => OnDoubleTap();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DeviationProperty) { _dy0 = _dy1 = double.NaN; }
    }

    protected override void OnSessionSwapped()
    {
        _haveCurve = false;
        _dy0 = _dy1 = double.NaN;
        _pulses.Clear();
        Rebuild(false);
    }

    protected override void OnChanged(ChangeKind kind)
    {
        if (kind != ChangeKind.Selection) Rebuild(kind is ChangeKind.Model or ChangeKind.Capture or ChangeKind.Params);
        InvalidateVisual();
    }

    protected override void OnCaptured(int id)
    {
        _pulses[id] = DateTime.UtcNow;
        RequestFrame();
    }

    // ----- Curve animation -----

    private void Rebuild(bool animate)
    {
        var s = Session;
        if (s == null) return;
        for (var i = 0; i < Ns; i++) _xs[i] = s.Spec.Min + s.Spec.Span * i / (Ns - 1);
        var to = new double[Ns];
        var uto = new double[Ns];
        var fit = s.Fit;
        var k = s.K;
        var ucn = s.Budget?.UcNoFit ?? 0;
        for (var i = 0; i < Ns; i++)
        {
            to[i] = fit is { Valid: true } ? fit.Eval(_xs[i]) : _xs[i];
            var um = fit is { Valid: true } ? fit.MeanStdErr(_xs[i]) : 0;
            uto[i] = k * Math.Sqrt(ucn * ucn + um * um);
        }
        if (!_haveCurve || !animate)
        {
            _y = to; _u = uto; _yTo = to; _uTo = uto;
            _anim = 1;
            _haveCurve = true;
            return;
        }
        _yFrom = (double[])_y.Clone();
        _uFrom = (double[])_u.Clone();
        _yTo = to;
        _uTo = uto;
        _anim = 0;
        _animStart = DateTime.UtcNow;
        RequestFrame();
    }

    private void RequestFrame()
    {
        if (_frameRequested) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) { _anim = 1; _y = _yTo; _u = _uTo; return; }
        _frameRequested = true;
        top.RequestAnimationFrame(_ => OnFrame());
    }

    private void OnFrame()
    {
        _frameRequested = false;
        if (_anim < 1)
        {
            var t = Math.Clamp((DateTime.UtcNow - _animStart).TotalMilliseconds / 460, 0, 1);
            _anim = t;
            var e = PlotKit.Ease(t);
            var y = new double[Ns];
            var u = new double[Ns];
            for (var i = 0; i < Ns; i++)
            {
                y[i] = _yFrom[i] + (_yTo[i] - _yFrom[i]) * e;
                u[i] = _uFrom[i] + (_uTo[i] - _uFrom[i]) * e;
            }
            _y = y; _u = u;
        }
        var now = DateTime.UtcNow;
        foreach (var id in _pulses.Where(p => (now - p.Value).TotalMilliseconds > 1100).Select(p => p.Key).ToList()) _pulses.Remove(id);
        InvalidateVisual();
        if (_anim < 1 || _pulses.Count > 0) RequestFrame();
    }

    private double CurveAt(double x, double[] arr)
    {
        var s = Session!;
        var t = (x - s.Spec.Min) / s.Spec.Span * (Ns - 1);
        if (t <= 0) return arr[0] + (x - _xs[0]) * (Ns > 1 ? (arr[1] - arr[0]) / (_xs[1] - _xs[0]) : 0);
        if (t >= Ns - 1) return arr[Ns - 1] + (x - _xs[Ns - 1]) * (arr[Ns - 1] - arr[Ns - 2]) / (_xs[Ns - 1] - _xs[Ns - 2]);
        var i = (int)t;
        var f = t - i;
        return arr[i] + (arr[i + 1] - arr[i]) * f;
    }

    // ----- Geometry -----

    private Thickness Margins => Compact ? new Thickness(46, 10, 10, 26) : new Thickness(62, 30, 14, 38);

    private Frame GetFrame()
    {
        var s = Session!;
        var m = Margins;
        var r = new Rect(m.Left, m.Top, Math.Max(10, Bounds.Width - m.Left - m.Right), Math.Max(10, Bounds.Height - m.Top - m.Bottom));
        if (!Deviation) return new Frame(r, s.View.XMin, s.View.XMax, s.View.YMin, s.View.YMax);
        if (double.IsNaN(_dy0)) AutoDeviationRange();
        return new Frame(r, s.View.XMin, s.View.XMax, _dy0, _dy1);
    }

    private void AutoDeviationRange()
    {
        var s = Session!;
        var vals = s.Measurements.Select(m => m.Reading - m.Reference).Concat(_xs.Select((x, i) => _yTo[i] - x + _uTo[i])).Concat(_xs.Select((x, i) => _yTo[i] - x - _uTo[i])).ToList();
        var lo = Math.Min(0, vals.Count > 0 ? vals.Min() : -1);
        var hi = Math.Max(0, vals.Count > 0 ? vals.Max() : 1);
        var pad = Math.Max((hi - lo) * 0.12, s.Spec.Resolution * 4);
        _dy0 = lo - pad;
        _dy1 = hi + pad;
    }

    private double PlotY(Measurement m) => Deviation ? m.Reading - m.Reference : m.Reading;
    private double CurveY(int i) => Deviation ? _y[i] - _xs[i] : _y[i];

    // ----- Rendering -----

    public override void Render(DrawingContext dc)
    {
        var s = Session;
        dc.DrawRectangle(Palette.PaperBrush, null, new Rect(Bounds.Size));
        if (s == null || Bounds.Width < 60 || Bounds.Height < 60) return;
        var f = GetFrame();
        var fs = Compact ? 8.5 : 10;
        var (xs, ys) = PlotKit.DrawPaper(dc, f, Compact ? 6 : Math.Max(4, f.R.Width / 90), Compact ? 5 : Math.Max(3, f.R.Height / 60), !Compact);

        using (dc.PushClip(f.R))
        {
            DrawBand(dc, f);
            DrawIdeal(dc, f);
            DrawKnots(dc, f);
            DrawCurve(dc, f, Compact ? 1.3 : 1.7);
            DrawPoints(dc, f, Compact ? 2.4 : 3.4);
        }

        PlotKit.DrawAxes(dc, f, xs, ys, fontSize: fs);

        // Axis titles.
        var unit = s.Spec.Unit;
        PlotKit.Label(dc, $"REFERENCE  ·  {s.Spec.Quantity.ToUpperInvariant()}  [{unit}]", new Point(f.R.Right, f.R.Bottom + (Compact ? 14 : 20)), 1, 0, Compact ? 8 : 9.5);
        var yTitle = Deviation ? $"DEVIATION  READING − REFERENCE  [{unit}]" : $"SENSOR READING  [{unit}]";
        using (dc.PushTransform(Matrix.CreateRotation(-Math.PI / 2) * Matrix.CreateTranslation(Compact ? 2 : 6, f.R.Top)))
            PlotKit.Label(dc, yTitle, new Point(0, 0), 1, 0, Compact ? 8 : 9.5);

        if (!Compact)
        {
            DrawLegend(dc, f);
            DrawSelection(dc, f);
            DrawCrosshair(dc, f);
            if (ShowLoupe && !Deviation) DrawLoupe(dc, f);
        }
    }

    private void DrawBand(DrawingContext dc, Frame f)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            for (var i = 0; i < Ns; i++)
            {
                var p = f.P(_xs[i], CurveY(i) + _u[i]);
                if (i == 0) g.BeginFigure(p, true); else g.LineTo(p);
            }
            for (var i = Ns - 1; i >= 0; i--) g.LineTo(f.P(_xs[i], CurveY(i) - _u[i]));
            g.EndFigure(true);
        }
        dc.DrawGeometry(Palette.B(Palette.Burgundy, 0.12), null, geo);
        var edge = Palette.P(Palette.WithA(Palette.Burgundy, 110), 0.6);
        DrawPolyline(dc, f, i => CurveY(i) + _u[i], edge);
        DrawPolyline(dc, f, i => CurveY(i) - _u[i], edge);
    }

    private void DrawPolyline(DrawingContext dc, Frame f, Func<int, double> y, IPen pen)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(f.P(_xs[0], y(0)), false);
            for (var i = 1; i < Ns; i++) g.LineTo(f.P(_xs[i], y(i)));
            g.EndFigure(false);
        }
        dc.DrawGeometry(null, pen, geo);
    }

    private void DrawIdeal(DrawingContext dc, Frame f)
    {
        if (Deviation)
            dc.DrawLine(Palette.IdealPen, f.P(f.X0, 0), f.P(f.X1, 0));
        else
        {
            var a = Math.Max(f.X0, f.Y0);
            var b = Math.Min(f.X1, f.Y1);
            dc.DrawLine(Palette.IdealPen, f.P(f.X0, f.X0), f.P(f.X1, f.X1));
            _ = a + b;
        }
    }

    private void DrawKnots(DrawingContext dc, Frame f)
    {
        var fit = Session?.Fit;
        if (fit is not { Valid: true } || fit.KnotsX.Length == 0) return;
        var pen = Palette.P(Palette.WithA(Palette.Burgundy, 120), 0.8, new DashStyle([1, 3], 0));
        foreach (var k in fit.KnotsX)
        {
            var x = f.X(k);
            dc.DrawLine(pen, new Point(x, f.R.Top), new Point(x, f.R.Bottom));
            var y = f.Y(Deviation ? CurveAt(k, _y) - k : CurveAt(k, _y));
            var d = new StreamGeometry();
            using (var g = d.Open())
            {
                g.BeginFigure(new Point(x, y - 4), true);
                g.LineTo(new Point(x + 4, y)); g.LineTo(new Point(x, y + 4)); g.LineTo(new Point(x - 4, y));
                g.EndFigure(true);
            }
            dc.DrawGeometry(Palette.PaperBrush, Palette.P(Palette.Burgundy, 1), d);
        }
    }

    private void DrawCurve(DrawingContext dc, Frame f, double w)
        => DrawPolyline(dc, f, CurveY, Palette.P(Palette.Burgundy, w, null, PenLineCap.Round));

    private void DrawPoints(DrawingContext dc, Frame f, double r)
    {
        var s = Session!;
        var ink = Palette.P(Palette.Graphite, 1);
        var now = DateTime.UtcNow;
        foreach (var m in s.Measurements)
        {
            var p = f.P(m.Reference, PlotY(m));
            if (m.Excluded)
            {
                var c = Palette.P(Palette.Ink4, 1);
                dc.DrawEllipse(Palette.PaperBrush, c, p, r, r);
                dc.DrawLine(c, p + new Point(-r - 2, -r - 2), p + new Point(r + 2, r + 2));
                continue;
            }
            if (m.Dir == Direction.Down)
                dc.DrawEllipse(Palette.PaperBrush, ink, p, r, r);
            else if (m.Dir == Direction.Up)
                dc.DrawEllipse(Palette.GraphiteBrush, null, p, r, r);
            else
            {
                var sq = new Rect(p.X - r, p.Y - r, 2 * r, 2 * r);
                dc.DrawRectangle(Palette.PaperBrush, ink, sq);
            }
            if (m.Status == MeasureStatus.Fail)
                dc.DrawEllipse(null, Palette.P(Palette.Fail, 1), p, r + 2.5, r + 2.5);
            if (_pulses.TryGetValue(m.Id, out var t0))
            {
                var t = Math.Clamp((now - t0).TotalMilliseconds / 1100, 0, 1);
                var rr = r + 4 + 22 * PlotKit.Ease(t);
                dc.DrawEllipse(null, Palette.P(Palette.WithA(Palette.Burgundy, (byte)(220 * (1 - t))), 1.4), p, rr, rr);
            }
            if (s.View.HoverId == m.Id)
                dc.DrawEllipse(null, Palette.P(Palette.Burgundy, 1), p, r + 4, r + 4);
        }
    }

    private void DrawSelection(DrawingContext dc, Frame f)
    {
        var m = Session?.Selected;
        if (m == null) return;
        var p = f.P(m.Reference, PlotY(m));
        if (!f.R.Inflate(4).Contains(p)) return;
        var pen = Palette.P(Palette.Burgundy, 1.4);
        dc.DrawEllipse(null, pen, p, 8, 8);
        foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            dc.DrawLine(pen, p + new Point(dx * 10, dy * 10), p + new Point(dx * 15, dy * 15));
        var spec = Session!.Spec;
        var label = $"#{m.IdText}  {spec.Format(m.Reference)} → {spec.Format(m.Reading)}  r {m.ResidualText}";
        var ft = Palette.Text(label, Palette.Mono, 9.5, Palette.GraphiteBrush);
        var lx = p.X + 14;
        if (lx + ft.Width + 8 > f.R.Right) lx = p.X - 14 - ft.Width - 8;
        var ly = Math.Clamp(p.Y - 26, f.R.Top + 2, f.R.Bottom - 18);
        var box = new Rect(lx, ly, ft.Width + 8, ft.Height + 4);
        dc.DrawRectangle(Palette.B(Palette.Paper, 0.95), Palette.P(Palette.Burgundy, 0.8), box);
        dc.DrawText(ft, new Point(box.X + 4, box.Y + 2));
    }

    private void DrawLegend(DrawingContext dc, Frame f)
    {
        var s = Session!;
        var items = new (string, Action<Point>)[]
        {
            ($"Fitted curve · {s.ModelText.ToLowerInvariant()}", p => dc.DrawLine(Palette.P(Palette.Burgundy, 1.7), p, p + new Point(18, 0))),
            ($"Uncertainty band · U, {s.KText}", p => dc.DrawRectangle(Palette.B(Palette.Burgundy, 0.18), Palette.P(Palette.WithA(Palette.Burgundy, 110), 0.6), new Rect(p.X, p.Y - 4, 18, 8))),
            ("Ideal response", p => dc.DrawLine(Palette.IdealPen, p, p + new Point(18, 0))),
            ("Ascending  ●   descending  ○   bench  □", _ => { }),
        };
        var x = f.R.X + 10;
        var y = f.R.Y - 18;
        foreach (var (text, glyph) in items)
        {
            glyph(new Point(x, y + 6));
            var hasGlyph = !text.StartsWith("Asc");
            var size = Palette.DrawText(dc, text, Palette.Sans, 9.5, Palette.Ink2Brush, new Point(x + (hasGlyph ? 24 : 0), y));
            x += size.Width + (hasGlyph ? 24 : 0) + 18;
            if (x > f.R.Right - 120) break;
        }
    }

    private void DrawCrosshair(DrawingContext dc, Frame f)
    {
        var s = Session!;
        if (double.IsNaN(s.View.CursorX)) return;
        var x = f.X(s.View.CursorX);
        if (x < f.R.Left || x > f.R.Right) return;
        dc.DrawLine(Palette.CursorPen, new Point(x, f.R.Top), new Point(x, f.R.Bottom));
        PlotKit.AxisTag(dc, s.Spec.Format(s.View.CursorX), new Point(x, f.R.Bottom + 1), false);
        if (_hoverPx is { } hp && f.R.Contains(hp))
        {
            dc.DrawLine(Palette.CursorPen, new Point(f.R.Left, hp.Y), new Point(f.R.Right, hp.Y));
            PlotKit.AxisTag(dc, s.Spec.Format(f.InvY(hp.Y)), new Point(f.R.Left - 1, hp.Y), true);
        }
        // Readout of the fitted curve at the cursor.
        var fx = CurveAt(s.View.CursorX, _y);
        var ux = CurveAt(s.View.CursorX, _u);
        var cy = f.Y(Deviation ? fx - s.View.CursorX : fx);
        dc.DrawEllipse(Palette.PaperBrush, Palette.P(Palette.Burgundy, 1.2), new Point(x, cy), 3, 3);
        var lines = new[]
        {
            $"x   {s.Spec.Format(s.View.CursorX)} {s.Spec.Unit}",
            $"f(x) {s.Spec.Format(fx)}",
            $"Δ   {Palette.Signed(fx - s.View.CursorX, s.Spec.Decimals)}",
            $"U   ±{s.Spec.Format(ux)}",
        };
        var w = 0.0;
        var fts = lines.Select(l => Palette.Text(l, Palette.Mono, 9.5, Palette.GraphiteBrush)).ToList();
        foreach (var t in fts) w = Math.Max(w, t.Width);
        var bx = x + 10 + w + 12 > f.R.Right ? x - 10 - w - 12 : x + 10;
        var by = f.R.Bottom - 4 - fts.Count * 13 - 6;
        var box = new Rect(bx, by, w + 12, fts.Count * 13 + 6);
        dc.DrawRectangle(Palette.B(Palette.Paper, 0.92), Palette.P(Palette.Rule, 0.8), box);
        for (var i = 0; i < fts.Count; i++) dc.DrawText(fts[i], new Point(bx + 6, by + 3 + i * 13));
    }

    private void DrawLoupe(DrawingContext dc, Frame f)
    {
        var s = Session!;
        Point target;
        double cx;
        if (_hoverPx is { } hp && f.R.Contains(hp)) { cx = f.InvX(hp.X); target = new Point(hp.X, f.Y(CurveAt(cx, _y))); }
        else if (s.Selected is { } sel) { cx = sel.Reference; target = f.P(sel.Reference, sel.Reading); }
        else return;
        if (!f.R.Inflate(2).Contains(target)) return;

        const double R = 66;
        var cyData = CurveAt(cx, _y);
        var uAt = CurveAt(cx, _u);
        var yHalf = Math.Max(Math.Max(uAt * 3.2, s.Tolerance * 2.2), s.Spec.Resolution * 6);
        var xHalf = yHalf * 3.5 * (f.X1 - f.X0) / (f.Y1 - f.Y0) * f.R.Height / f.R.Width;
        xHalf = Math.Clamp(xHalf, s.Spec.Span * 0.004, s.Spec.Span * 0.08);

        var centre = new Point(target.X - R - 26, target.Y - R - 26);
        if (centre.X - R < f.R.Left + 4) centre = centre.WithX(target.X + R + 26);
        if (centre.Y - R < f.R.Top + 4) centre = centre.WithY(target.Y + R + 26);
        centre = new Point(Math.Clamp(centre.X, f.R.Left + R + 4, f.R.Right - R - 4), Math.Clamp(centre.Y, f.R.Top + R + 4, f.R.Bottom - R - 4));

        var lf = new Frame(new Rect(centre.X - R, centre.Y - R, 2 * R, 2 * R), cx - xHalf, cx + xHalf, cyData - yHalf, cyData + yHalf);
        var dir = centre - target;
        var len = Math.Sqrt(dir.X * dir.X + dir.Y * dir.Y);
        if (len > R)
        {
            var edge = target + dir * ((len - R) / len);
            dc.DrawLine(Palette.P(Palette.Graphite, 0.8), target, edge);
        }
        dc.DrawEllipse(null, Palette.P(Palette.Graphite, 0.9), target, 4, 4);

        var circle = new EllipseGeometry(lf.R);
        dc.DrawEllipse(Palette.B(Colors.Black, 0.08), null, centre + new Point(1.5, 2.5), R + 1, R + 1);
        using (dc.PushGeometryClip(circle))
        {
            PlotKit.DrawPaper(dc, lf, 4, 4, true);
            // Band.
            var geo = new StreamGeometry();
            const int n = 48;
            using (var g = geo.Open())
            {
                for (var i = 0; i <= n; i++)
                {
                    var x = lf.X0 + (lf.X1 - lf.X0) * i / n;
                    var p = lf.P(x, CurveAt(x, _y) + CurveAt(x, _u));
                    if (i == 0) g.BeginFigure(p, true); else g.LineTo(p);
                }
                for (var i = n; i >= 0; i--)
                {
                    var x = lf.X0 + (lf.X1 - lf.X0) * i / n;
                    g.LineTo(lf.P(x, CurveAt(x, _y) - CurveAt(x, _u)));
                }
                g.EndFigure(true);
            }
            dc.DrawGeometry(Palette.B(Palette.Burgundy, 0.14), Palette.P(Palette.WithA(Palette.Burgundy, 110), 0.6), geo);
            dc.DrawLine(Palette.IdealPen, lf.P(lf.X0, lf.X0), lf.P(lf.X1, lf.X1));
            var cg = new StreamGeometry();
            using (var g = cg.Open())
            {
                for (var i = 0; i <= n; i++)
                {
                    var x = lf.X0 + (lf.X1 - lf.X0) * i / n;
                    var p = lf.P(x, CurveAt(x, _y));
                    if (i == 0) g.BeginFigure(p, false); else g.LineTo(p);
                }
                g.EndFigure(false);
            }
            dc.DrawGeometry(null, Palette.P(Palette.Burgundy, 1.8), cg);
            foreach (var m in s.Measurements.Where(m => m.Reference >= lf.X0 && m.Reference <= lf.X1))
            {
                var p = lf.P(m.Reference, m.Reading);
                var ink = Palette.P(m.Excluded ? Palette.Ink4 : Palette.Graphite, 1);
                dc.DrawEllipse(m.Dir == Direction.Up && !m.Excluded ? Palette.GraphiteBrush : Palette.PaperBrush, ink, p, 3.2, 3.2);
                if (m == s.Selected) dc.DrawEllipse(null, Palette.P(Palette.Burgundy, 1.3), p, 6.5, 6.5);
            }
        }
        dc.DrawEllipse(null, Palette.P(Palette.Graphite, 1.4), centre, R, R);
        dc.DrawEllipse(null, Palette.P(Palette.Rule, 0.6), centre, R - 3, R - 3);
        var mag = (yHalf > 0 ? (f.Y1 - f.Y0) / (2 * yHalf) : 1);
        var magText = "×" + (mag >= 100 ? mag.ToString("F0", Palette.Inv) : mag.ToString("F1", Palette.Inv));
        var tag = Palette.Text(magText, Palette.MonoMedium, 9, Brushes.White);
        var tagRect = new Rect(centre.X - tag.Width / 2 - 4, centre.Y + R - 8, tag.Width + 8, tag.Height + 1);
        dc.DrawRectangle(Palette.GraphiteBrush, null, tagRect);
        dc.DrawText(tag, new Point(tagRect.X + 4, tagRect.Y + 0.5));
        Palette.DrawText(dc, "±" + s.Spec.Format(yHalf), Palette.Mono, 8.5, Palette.Ink3Brush, new Point(centre.X, centre.Y - R + 6), 0.5, 0);
    }

    // ----- Interaction -----

    private Measurement? HitPoint(Point px, Frame f)
    {
        Measurement? best = null;
        var bd = 10.0;
        foreach (var m in Session!.Measurements)
        {
            var p = f.P(m.Reference, PlotY(m));
            var d = Math.Sqrt((p.X - px.X) * (p.X - px.X) + (p.Y - px.Y) * (p.Y - px.Y));
            if (d < bd) { bd = d; best = m; }
        }
        return best;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var s = Session;
        if (s == null || !Interactive || Compact) return;
        var f = GetFrame();
        var px = e.GetPosition(this);
        _hoverPx = px;

        switch (_drag)
        {
            case Drag.Pending when Distance(px, _pressPx) > 4:
                _drag = _dragM != null ? Drag.Point : Drag.Pan;
                break;
        }

        if (_drag == Drag.Pan)
        {
            var dx = (px.X - _pressPx.X) / f.SX;
            var dy = (px.Y - _pressPx.Y) / f.SY;
            s.View.XMin = _pressView.x0 - dx;
            s.View.XMax = _pressView.x1 - dx;
            if (Deviation) { _dy0 = _pressView.y0 + dy; _dy1 = _pressView.y1 + dy; }
            else { s.View.YMin = _pressView.y0 + dy; s.View.YMax = _pressView.y1 + dy; }
        }
        else if (_drag == Drag.Point && _dragM != null)
        {
            var y = f.InvY(px.Y);
            var reading = Deviation ? y + _dragM.Reference : y;
            _dragM.Reading = Math.Round(reading, s.Spec.Decimals);
        }

        s.View.CursorX = f.R.Contains(px) ? f.InvX(px.X) : double.NaN;
        var hit = _drag == Drag.None ? HitPoint(px, f) : _dragM;
        s.View.HoverId = hit?.Id ?? -1;
        Cursor = new Cursor(_drag == Drag.Pan ? StandardCursorType.SizeAll : hit != null ? StandardCursorType.SizeNorthSouth : StandardCursorType.Cross);
        s.View.Raise();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var s = Session;
        if (s == null || !Interactive || Compact) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var f = GetFrame();
        _pressPx = e.GetPosition(this);
        _pressView = (s.View.XMin, s.View.XMax, Deviation ? _dy0 : s.View.YMin, Deviation ? _dy1 : s.View.YMax);
        _dragM = HitPoint(_pressPx, f);
        _drag = Drag.Pending;
        e.Pointer.Capture(this);
        Focus();
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var s = Session;
        if (s == null) return;
        if (_drag == Drag.Pending && _dragM != null) s.Selected = _dragM;
        else if (_drag == Drag.Point && _dragM != null) s.Selected = _dragM;
        _drag = Drag.None;
        _dragM = null;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        var s = Session;
        _hoverPx = null;
        if (s == null || _drag != Drag.None) return;
        s.View.CursorX = double.NaN;
        s.View.HoverId = -1;
        s.View.Raise();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var s = Session;
        if (s == null || !Interactive || Compact) return;
        var f = GetFrame();
        var px = e.GetPosition(this);
        if (!f.R.Contains(px)) return;
        var factor = Math.Pow(0.86, e.Delta.Y);
        var zoomX = !e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var zoomY = !e.KeyModifiers.HasFlag(KeyModifiers.Control) && !e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        var cx = f.InvX(px.X);
        var cy = f.InvY(px.Y);
        var minSpan = s.Spec.Span * 0.002;
        if (zoomX && (s.View.XMax - s.View.XMin) * factor > minSpan)
        {
            s.View.XMin = cx + (s.View.XMin - cx) * factor;
            s.View.XMax = cx + (s.View.XMax - cx) * factor;
        }
        if (zoomY)
        {
            if (Deviation) { _dy0 = cy + (_dy0 - cy) * factor; _dy1 = cy + (_dy1 - cy) * factor; }
            else if ((s.View.YMax - s.View.YMin) * factor > minSpan * 0.01)
            {
                s.View.YMin = cy + (s.View.YMin - cy) * factor;
                s.View.YMax = cy + (s.View.YMax - cy) * factor;
            }
        }
        s.View.Raise();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var s = Session;
        if (s == null) return;
        if (e.Key == Key.Escape) { s.Selected = null; e.Handled = true; }
        if (e.Key is Key.Left or Key.Right && s.Measurements.Count > 0)
        {
            var ordered = s.Measurements.OrderBy(m => m.Reference).ThenBy(m => m.Id).ToList();
            var i = s.Selected == null ? -1 : ordered.IndexOf(s.Selected);
            i = Math.Clamp(i + (e.Key == Key.Right ? 1 : -1), 0, ordered.Count - 1);
            s.Selected = ordered[i];
            e.Handled = true;
        }
    }

    private void OnDoubleTap()
    {
        if (Session == null || Compact) return;
        _dy0 = _dy1 = double.NaN;
        Session.ResetView();
    }

    public void ResetDeviationRange()
    {
        _dy0 = _dy1 = double.NaN;
        InvalidateVisual();
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
