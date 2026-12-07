using System;
using System.Linq;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Etalon.Core;
using Etalon.ViewModels;

namespace Etalon.Controls;

/// <summary>
/// Residuals of every observation from the fitted curve, sharing the calibration plot's x range
/// and cursor. Tolerance limits can be dragged directly on the plot.
/// </summary>
public sealed class ResidualPlot : SessionControl
{
    public static readonly StyledProperty<bool> CompactProperty =
        AvaloniaProperty.Register<ResidualPlot, bool>(nameof(Compact));

    public bool Compact { get => GetValue(CompactProperty); set => SetValue(CompactProperty, value); }

    private bool _dragTol;
    private bool _pan;
    private Point _press;
    private (double, double) _pressX;

    public ResidualPlot()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Cross);
    }

    private Frame GetFrame()
    {
        var s = Session!;
        var m = Compact ? new Thickness(46, 8, 10, 22) : new Thickness(62, 20, 14, 26);
        var r = new Rect(m.Left, m.Top, Math.Max(10, Bounds.Width - m.Left - m.Right), Math.Max(10, Bounds.Height - m.Top - m.Bottom));
        var maxRes = s.Measurements.Where(x => !x.Excluded).Select(x => Math.Abs(x.Residual)).DefaultIfEmpty(0).Max();
        var half = Math.Max(s.Tolerance * 1.45, maxRes * 1.18);
        return new Frame(r, s.View.XMin, s.View.XMax, -half, half);
    }

    public override void Render(DrawingContext dc)
    {
        var s = Session;
        dc.DrawRectangle(Palette.PaperBrush, null, new Rect(Bounds.Size));
        if (s == null || Bounds.Width < 60 || Bounds.Height < 40) return;
        var f = GetFrame();
        var (xs, ys) = PlotKit.DrawPaper(dc, f, Math.Max(4, f.R.Width / 90), 4, !Compact);

        using (dc.PushClip(f.R))
        {
            // Acceptance zone.
            var tol = s.Tolerance;
            var zone = new Rect(new Point(f.R.Left, f.Y(tol)), new Point(f.R.Right, f.Y(-tol)));
            dc.DrawRectangle(Palette.B(Palette.Ok, 0.06), null, zone);
            var warn = Palette.P(Palette.Warn, 0.8, new DashStyle([1, 2.5], 0));
            dc.DrawLine(warn, f.P(f.X0, 0.8 * tol), f.P(f.X1, 0.8 * tol));
            dc.DrawLine(warn, f.P(f.X0, -0.8 * tol), f.P(f.X1, -0.8 * tol));
            var lim = Palette.P(Palette.Burgundy, 1.1, new DashStyle([6, 3], 0));
            dc.DrawLine(lim, f.P(f.X0, tol), f.P(f.X1, tol));
            dc.DrawLine(lim, f.P(f.X0, -tol), f.P(f.X1, -tol));
            dc.DrawLine(Palette.P(Palette.Graphite, 0.9), f.P(f.X0, 0), f.P(f.X1, 0));

            // Fit uncertainty envelope around zero.
            var fit = s.Fit;
            if (fit is { Valid: true })
            {
                var geo = new StreamGeometry();
                const int n = 120;
                using (var g = geo.Open())
                {
                    for (var i = 0; i <= n; i++)
                    {
                        var x = s.Spec.Min + s.Spec.Span * i / n;
                        var p = f.P(x, s.K * fit.MeanStdErr(x));
                        if (i == 0) g.BeginFigure(p, true); else g.LineTo(p);
                    }
                    for (var i = n; i >= 0; i--)
                    {
                        var x = s.Spec.Min + s.Spec.Span * i / n;
                        g.LineTo(f.P(x, -s.K * fit.MeanStdErr(x)));
                    }
                    g.EndFigure(true);
                }
                dc.DrawGeometry(Palette.B(Palette.Burgundy, 0.08), null, geo);
            }

            // Lollipops.
            foreach (var m in s.Measurements.OrderBy(m => m == s.Selected))
            {
                var c = PlotKit.StatusColor(m.Status);
                var p = f.P(m.Reference, Math.Clamp(m.Residual, f.Y0, f.Y1));
                var stem = Palette.P(Palette.WithA(c, m.Excluded ? (byte)90 : (byte)170), 1);
                dc.DrawLine(stem, f.P(m.Reference, 0), p);
                var r = Compact ? 2.4 : 3.3;
                if (m.Excluded) dc.DrawEllipse(Palette.PaperBrush, Palette.P(c, 1), p, r, r);
                else if (m.Dir == Direction.Down) dc.DrawEllipse(Palette.PaperBrush, Palette.P(c, 1.3), p, r, r);
                else dc.DrawEllipse(Palette.B(c), null, p, r, r);
                if (s.View.HoverId == m.Id) dc.DrawEllipse(null, Palette.P(Palette.Burgundy, 1), p, r + 4, r + 4);
                if (m == s.Selected)
                {
                    dc.DrawEllipse(null, Palette.P(Palette.Burgundy, 1.4), p, r + 5, r + 5);
                    dc.DrawLine(Palette.CursorPen, new Point(p.X, f.R.Top), new Point(p.X, f.R.Bottom));
                }
            }
        }

        PlotKit.DrawAxes(dc, f, xs, ys, fontSize: Compact ? 8.5 : 9.5);

        if (!Compact)
        {
            // Tolerance handles.
            foreach (var sign in new[] { 1, -1 })
            {
                var y = f.Y(sign * s.Tolerance);
                var tab = new Rect(f.R.Right - 64, y - 7, 64, 14);
                dc.DrawRectangle(Palette.BurgundyBrush, null, tab);
                Palette.DrawText(dc, (sign > 0 ? "+" : "−") + s.Spec.Format(s.Tolerance), Palette.MonoMedium, 9, Brushes.White, new Point(tab.X + 32, y), 0.5, 0.5);
                dc.DrawLine(Palette.P(Colors.White, 0.8), new Point(tab.X + 4, y - 3), new Point(tab.X + 4, y + 3));
                dc.DrawLine(Palette.P(Colors.White, 0.8), new Point(tab.X + 7, y - 3), new Point(tab.X + 7, y + 3));
            }
            PlotKit.Label(dc, $"RESIDUAL  y − f(x)  [{s.Spec.Unit}]   ·   tolerance ±{s.Spec.Format(s.Tolerance)}, marginal beyond 80 %", new Point(f.R.Left, 4), 0, 0, 9.5);

            if (!double.IsNaN(s.View.CursorX))
            {
                var x = f.X(s.View.CursorX);
                if (x >= f.R.Left && x <= f.R.Right)
                {
                    dc.DrawLine(Palette.CursorPen, new Point(x, f.R.Top), new Point(x, f.R.Bottom));
                    var near = s.Measurements.OrderBy(m => Math.Abs(m.Reference - s.View.CursorX)).FirstOrDefault();
                    if (near != null && Math.Abs(f.X(near.Reference) - x) < 14)
                    {
                        var txt = $"#{near.IdText} r {near.ResidualText}  {near.StatusText}";
                        var ft = Palette.Text(txt, Palette.Mono, 9.5, Palette.B(PlotKit.StatusColor(near.Status)));
                        var bx = x + 8 + ft.Width + 8 > f.R.Right - 66 ? x - 8 - ft.Width - 8 : x + 8;
                        var box = new Rect(bx, f.R.Top + 3, ft.Width + 8, ft.Height + 3);
                        dc.DrawRectangle(Palette.B(Palette.Paper, 0.94), Palette.P(Palette.Rule, 0.8), box);
                        dc.DrawText(ft, new Point(box.X + 4, box.Y + 1.5));
                    }
                }
            }
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var s = Session;
        if (s == null || Compact) return;
        var f = GetFrame();
        var p = e.GetPosition(this);
        if (p.X > f.R.Right - 70 && (Math.Abs(p.Y - f.Y(s.Tolerance)) < 9 || Math.Abs(p.Y - f.Y(-s.Tolerance)) < 9))
        {
            _dragTol = true;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }
        var hit = s.Measurements.Select(m => (m, d: Math.Abs(f.X(m.Reference) - p.X) + Math.Abs(f.Y(Math.Clamp(m.Residual, f.Y0, f.Y1)) - p.Y)))
            .Where(t => t.d < 12).OrderBy(t => t.d).Select(t => t.m).FirstOrDefault();
        if (hit != null) { s.Selected = hit; e.Handled = true; return; }
        _pan = true;
        _press = p;
        _pressX = (s.View.XMin, s.View.XMax);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var s = Session;
        if (s == null || Compact) return;
        var f = GetFrame();
        var p = e.GetPosition(this);
        if (_dragTol)
        {
            var v = Math.Abs(f.InvY(p.Y));
            s.Tolerance = Math.Round(Math.Clamp(v, s.ToleranceMin, s.ToleranceMax), s.Spec.Decimals);
            return;
        }
        if (_pan)
        {
            var dx = (p.X - _press.X) / f.SX;
            s.View.XMin = _pressX.Item1 - dx;
            s.View.XMax = _pressX.Item2 - dx;
        }
        var overTol = p.X > f.R.Right - 70 && (Math.Abs(p.Y - f.Y(s.Tolerance)) < 9 || Math.Abs(p.Y - f.Y(-s.Tolerance)) < 9);
        Cursor = new Cursor(overTol ? StandardCursorType.SizeNorthSouth : StandardCursorType.Cross);
        s.View.CursorX = f.R.Contains(p) ? f.InvX(p.X) : double.NaN;
        var near = s.Measurements.Select(m => (m, d: Math.Abs(f.X(m.Reference) - p.X) + Math.Abs(f.Y(Math.Clamp(m.Residual, f.Y0, f.Y1)) - p.Y)))
            .Where(t => t.d < 12).OrderBy(t => t.d).Select(t => t.m).FirstOrDefault();
        s.View.HoverId = near?.Id ?? -1;
        s.View.Raise();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragTol = false;
        _pan = false;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        var s = Session;
        if (s == null || _dragTol || _pan) return;
        s.View.CursorX = double.NaN;
        s.View.HoverId = -1;
        s.View.Raise();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var s = Session;
        if (s == null || Compact) return;
        var f = GetFrame();
        var p = e.GetPosition(this);
        if (!f.R.Contains(p)) return;
        var factor = Math.Pow(0.86, e.Delta.Y);
        var cx = f.InvX(p.X);
        if ((s.View.XMax - s.View.XMin) * factor > s.Spec.Span * 0.002)
        {
            s.View.XMin = cx + (s.View.XMin - cx) * factor;
            s.View.XMax = cx + (s.View.XMax - cx) * factor;
        }
        s.View.Raise();
        e.Handled = true;
    }
}
