using System;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Lumenscope.Engine;

namespace Lumenscope.Controls;

/// <summary>Draws analysis layers over the tissue: region, density heatmap, cell territories and nucleus outlines.</summary>
public sealed class AnalysisOverlay : ICanvasOverlay
{
    AnalysisResult? _result;
    WriteableBitmap? _heat;
    bool _cells = true, _nuclei = true, _heatmap, _region = true;
    CellRegion? _selected;

    public event Action? Invalidated;

    public AnalysisResult? Result
    {
        get => _result;
        set { _result = value; _heat = value == null ? null : BuildHeat(value); _selected = null; Invalidated?.Invoke(); }
    }

    public bool ShowCells { get => _cells; set { _cells = value; Invalidated?.Invoke(); } }
    public bool ShowNuclei { get => _nuclei; set { _nuclei = value; Invalidated?.Invoke(); } }
    public bool ShowHeatmap { get => _heatmap; set { _heatmap = value; Invalidated?.Invoke(); } }
    public bool ShowRegion { get => _region; set { _region = value; Invalidated?.Invoke(); } }
    public CellRegion? Selected { get => _selected; set { _selected = value; Invalidated?.Invoke(); } }

    /// <summary>Pending region shown while the analysis is still sampling.</summary>
    public Rect? Pending { get; set; }

    public void Refresh() => Invalidated?.Invoke();

    public CellRegion? CellAt(Point w)
    {
        if (_result == null) return null;
        foreach (var c in _result.Cells)
            if (Inside(c.Polygon, w)) return c;
        return null;
    }

    static bool Inside(Point[] o, Point w)
    {
        bool inside = false;
        for (int i = 0, j = o.Length - 1; i < o.Length; j = i++)
            if ((o[i].Y > w.Y) != (o[j].Y > w.Y) && w.X < (o[j].X - o[i].X) * (w.Y - o[i].Y) / (o[j].Y - o[i].Y) + o[i].X)
                inside = !inside;
        return inside;
    }

    public void Draw(DrawingContext ctx, Viewport vp, Size size)
    {
        if (Pending is { } pr) DrawRegion(ctx, vp, pr, true);
        var r = _result;
        if (r == null) return;
        if (_heatmap && _heat != null)
            using (ctx.PushTransform(vp.WorldMatrix))
                ctx.DrawImage(_heat, new Rect(_heat.Size), r.Region);

        double px = 1 / vp.UmPerPx; // screen pixels per micrometre
        if (_cells && px > 0.35)
        {
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(200, 47, 124, 120)), 1);
            var geo = new StreamGeometry();
            using (var gc = geo.Open())
                foreach (var c in r.Cells)
                {
                    gc.BeginFigure(vp.WorldToScreen(c.Polygon[0]), false);
                    for (int i = 1; i < c.Polygon.Length; i++) gc.LineTo(vp.WorldToScreen(c.Polygon[i]));
                    gc.EndFigure(true);
                }
            ctx.DrawGeometry(null, pen, geo);
        }
        if (_nuclei)
        {
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(230, 194, 154, 58)), px > 1 ? 1.3 : 1);
            var geo = new StreamGeometry();
            using (var gc = geo.Open())
                foreach (var n in r.Nuclei)
                {
                    double a = Math.Max(n.Major, 0.6), b = Math.Max(n.Minor, 0.6);
                    double ca = Math.Cos(n.Angle), sa = Math.Sin(n.Angle);
                    for (int k = 0; k <= 12; k++)
                    {
                        double t = k * Math.PI / 6;
                        double ex = Math.Cos(t) * a, ey = Math.Sin(t) * b;
                        var p = vp.WorldToScreen(new Point(n.X + ex * ca - ey * sa, n.Y + ex * sa + ey * ca));
                        if (k == 0) gc.BeginFigure(p, false); else gc.LineTo(p);
                    }
                    gc.EndFigure(true);
                }
            ctx.DrawGeometry(null, pen, geo);
        }
        if (_selected != null)
        {
            var g = new StreamGeometry();
            using (var gc = g.Open())
            {
                gc.BeginFigure(vp.WorldToScreen(_selected.Polygon[0]), true);
                for (int i = 1; i < _selected.Polygon.Length; i++) gc.LineTo(vp.WorldToScreen(_selected.Polygon[i]));
                gc.EndFigure(true);
            }
            ctx.DrawGeometry(new SolidColorBrush(Color.FromArgb(70, 183, 110, 93)), new Pen(Ink.RoseBrush, 2.4), g);
        }
        if (_region) DrawRegion(ctx, vp, r.Region, false);
    }

    static void DrawRegion(DrawingContext ctx, Viewport vp, Rect region, bool pending)
    {
        var g = new StreamGeometry();
        using (var gc = g.Open())
        {
            gc.BeginFigure(vp.WorldToScreen(region.TopLeft), false);
            gc.LineTo(vp.WorldToScreen(region.TopRight)); gc.LineTo(vp.WorldToScreen(region.BottomRight)); gc.LineTo(vp.WorldToScreen(region.BottomLeft));
            gc.EndFigure(true);
        }
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(220, 59, 31, 58)), 1.4, new DashStyle(new double[] { 6, 4 }, 0)), g);
        var label = Ink.Text(pending ? "sampling region…" : "analysis region", Ink.Serif, 12, Ink.PlumBrush, style: FontStyle.Italic);
        var at = vp.WorldToScreen(region.TopLeft);
        ctx.DrawRectangle(Ink.PaperGlass, null, new Rect(at.X, at.Y - label.Height - 6, label.Width + 12, label.Height + 4), 3, 3);
        ctx.DrawText(label, new Point(at.X + 6, at.Y - label.Height - 4));
    }

    static unsafe WriteableBitmap BuildHeat(AnalysisResult r)
    {
        int w = r.Density.GetLength(0), h = r.Density.GetLength(1);
        var px = new uint[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            double t = r.DensityMax > 0 ? r.Density[x, y] / r.DensityMax : 0;
            px[y * w + x] = Ramp(t);
        }
        return TileEngine.ToBitmap(px, w, h);
    }

    /// <summary>Parchment → rose gold → plum, translucent at the low end. Premultiplied BGRA.</summary>
    public static uint Ramp(double t)
    {
        t = Math.Clamp(t, 0, 1);
        (double r, double g, double b) c0 = (0.95, 0.88, 0.62), c1 = (0.80, 0.43, 0.36), c2 = (0.30, 0.12, 0.33);
        var c = t < 0.5 ? Mix(c0, c1, t * 2) : Mix(c1, c2, (t - 0.5) * 2);
        double a = 0.15 + 0.6 * t;
        return (uint)(a * 255) << 24 | (uint)(c.r * a * 255) << 16 | (uint)(c.g * a * 255) << 8 | (uint)(c.b * a * 255);
    }

    static (double r, double g, double b) Mix((double r, double g, double b) a, (double r, double g, double b) b, double t) =>
        (a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t);
}
