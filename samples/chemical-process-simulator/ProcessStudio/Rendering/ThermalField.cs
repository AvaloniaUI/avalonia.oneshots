using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using ProcessStudio.Model;
using ProcessStudio.Simulation;

namespace ProcessStudio.Rendering;

/// <summary>
/// A continuous temperature field over the drawing sheet. Vessels and pipes splat Gaussian
/// contributions onto a coarse grid, blended with ambient air; the grid is coloured into a small
/// bitmap that is smoothed when scaled up, and contoured into isotherms.
/// </summary>
public sealed class ThermalField
{
    public const double Cell = 16;
    public const double Ambient = Simulator.Ambient;

    private static readonly float[] ExpTable = BuildExp();

    public int Cols { get; private set; }
    public int Rows { get; private set; }
    public float[] T { get; private set; } = Array.Empty<float>();
    public WriteableBitmap? Bitmap { get; private set; }
    public Geometry? Isotherms { get; private set; }
    public Rect Area { get; private set; }

    private float[] _ws = Array.Empty<float>();
    private float[] _wt = Array.Empty<float>();
    private int[] _pixels = Array.Empty<int>();

    private static float[] BuildExp()
    {
        var t = new float[257];
        for (var i = 0; i <= 256; i++) t[i] = (float)Math.Exp(-i / 256.0 * 3.2);
        return t;
    }

    public void Compute(Flowsheet fs, Frame f)
    {
        var area = new Rect(0, 0, fs.Sheet.Width, fs.Sheet.Height);
        var cols = (int)Math.Ceiling(area.Width / Cell) + 1;
        var rows = (int)Math.Ceiling(area.Height / Cell) + 1;
        if (cols != Cols || rows != Rows)
        {
            Cols = cols;
            Rows = rows;
            T = new float[cols * rows];
            _ws = new float[cols * rows];
            _wt = new float[cols * rows];
            _pixels = new int[cols * rows];
            Bitmap = new WriteableBitmap(new PixelSize(cols, rows), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        }
        Area = area;
        Array.Clear(_ws);
        Array.Clear(_wt);

        foreach (var n in fs.Nodes)
        {
            if (!f.TryNode(n.Id, out var s)) continue;
            var info = n.Info;
            if (info.IsVessel)
            {
                for (var y = n.Y + 10; y < n.Y + n.H; y += 20)
                {
                    var u = (y - n.Y) / n.H;
                    var temp = s.TempTop + (s.TempBottom - s.TempTop) * u;
                    for (var x = n.X + 10; x < n.X + n.W; x += 20) Splat(x, y, temp, 1.0, 22);
                }
            }
            else if (n.Type == EqType.Exchanger)
            {
                for (var x = n.X + 10; x < n.X + n.W; x += 20)
                {
                    var u = (x - n.X) / n.W;
                    Splat(x, n.Y + 30, s.TIn + (s.TOut - s.TIn) * u, 1.0, 20);
                }
            }
            else Splat(n.X + n.W / 2, n.Y + n.H / 2, s.TOut, 0.9, 16);
        }

        foreach (var p in fs.Pipes)
        {
            if (p.Route.Count < 2 || !f.TryPipe(p.Id, out var ps)) continue;
            var len = Router.Length(p.Route);
            var w = ps.Flow > 0.05 ? 0.8 : 0.35;
            for (var d = 0.0; d <= len; d += 20)
            {
                var (pt, _) = Router.At(p.Route, d);
                var temp = ps.Temp + (ps.TempEnd - ps.Temp) * (len <= 0 ? 0 : d / len);
                Splat(pt.X, pt.Y, temp, w, 18);
            }
        }

        const float w0 = 0.32f;
        for (var i = 0; i < T.Length; i++)
        {
            T[i] = (_wt[i] + w0 * (float)Ambient) / (_ws[i] + w0);
        }
    }

    private void Splat(double x, double y, double temp, double weight, double sigma)
    {
        var r = sigma * 2.5;
        var c0 = Math.Max(0, (int)Math.Floor((x - r) / Cell));
        var c1 = Math.Min(Cols - 1, (int)Math.Ceiling((x + r) / Cell));
        var r0 = Math.Max(0, (int)Math.Floor((y - r) / Cell));
        var r1 = Math.Min(Rows - 1, (int)Math.Ceiling((y + r) / Cell));
        var inv = 1.0 / (2 * sigma * sigma);
        var tf = (float)temp;
        for (var row = r0; row <= r1; row++)
        {
            var dy = row * Cell - y;
            var dy2 = dy * dy;
            var idx = row * Cols;
            for (var col = c0; col <= c1; col++)
            {
                var dx = col * Cell - x;
                var u = (dx * dx + dy2) * inv;
                if (u >= 3.2) continue;
                var g = (float)weight * ExpTable[(int)(u * 80)];
                _ws[idx + col] += g;
                _wt[idx + col] += g * tf;
            }
        }
    }

    /// <summary>Colours the grid into the bitmap and contours the isotherms.</summary>
    public void Paint(ThermalScale scale, double alpha)
    {
        if (Bitmap == null) return;
        var a = (byte)Math.Clamp(alpha * 255, 0, 255);
        for (var i = 0; i < T.Length; i++)
        {
            var c = scale.Color(T[i]);
            var r = c.R * a / 255;
            var g = c.G * a / 255;
            var b = c.B * a / 255;
            _pixels[i] = (a << 24) | (r << 16) | (g << 8) | b;
        }
        using (var fb = Bitmap.Lock())
        {
            if (fb.RowBytes == Cols * 4) Marshal.Copy(_pixels, 0, fb.Address, _pixels.Length);
            else
            {
                for (var row = 0; row < Rows; row++) Marshal.Copy(_pixels, row * Cols, fb.Address + row * fb.RowBytes, Cols);
            }
        }
        Isotherms = Contour(scale);
    }

    /// <summary>Bilinear sample of the field at a world point.</summary>
    public double Sample(Point p)
    {
        if (T.Length == 0) return Ambient;
        var fx = Math.Clamp(p.X / Cell, 0, Cols - 1.001);
        var fy = Math.Clamp(p.Y / Cell, 0, Rows - 1.001);
        var x0 = (int)fx;
        var y0 = (int)fy;
        var tx = fx - x0;
        var ty = fy - y0;
        var a = T[y0 * Cols + x0];
        var b = T[y0 * Cols + x0 + 1];
        var c = T[(y0 + 1) * Cols + x0];
        var d = T[(y0 + 1) * Cols + x0 + 1];
        return a + (b - a) * tx + (c - a) * ty + (a - b - c + d) * tx * ty;
    }

    /// <summary>The temperature a probe reads: exact inside equipment and on pipes, the field elsewhere.</summary>
    public double Probe(Flowsheet fs, Frame f, Point p, out string where)
    {
        for (var i = fs.Nodes.Count - 1; i >= 0; i--)
        {
            var n = fs.Nodes[i];
            if (!n.Bounds.Contains(p) || !f.TryNode(n.Id, out var s)) continue;
            where = n.Tag;
            if (n.Info.IsVessel) return s.TempTop + (s.TempBottom - s.TempTop) * ((p.Y - n.Y) / n.H);
            if (n.Type == EqType.Exchanger) return s.TIn + (s.TOut - s.TIn) * ((p.X - n.X) / n.W);
            return s.TOut;
        }
        foreach (var pipe in fs.Pipes)
        {
            if (pipe.Route.Count < 2 || Router.DistanceTo(pipe.Route, p) > 7 || !f.TryPipe(pipe.Id, out var ps)) continue;
            where = pipe.LineNo;
            var len = Router.Length(pipe.Route);
            var best = double.MaxValue;
            var bestD = 0.0;
            for (var d = 0.0; d <= len; d += 4)
            {
                var dist = ((Vector)(Router.At(pipe.Route, d).P - p)).Length;
                if (dist < best)
                {
                    best = dist;
                    bestD = d;
                }
            }
            return ps.Temp + (ps.TempEnd - ps.Temp) * (len <= 0 ? 0 : bestD / len);
        }
        where = "AIR";
        return Sample(p);
    }

    private Geometry? Contour(ThermalScale scale)
    {
        if (T.Length == 0) return null;
        var range = Math.Max(1, scale.Max - scale.Min);
        var step = range <= 20 ? 2.5 : range <= 50 ? 5 : range <= 100 ? 10 : 20;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            var first = Math.Ceiling(scale.Min / step) * step;
            for (var level = first; level < scale.Max; level += step)
            {
                var L = (float)level;
                for (var row = 0; row < Rows - 1; row++)
                {
                    for (var col = 0; col < Cols - 1; col++)
                    {
                        var tl = T[row * Cols + col];
                        var tr = T[row * Cols + col + 1];
                        var br = T[(row + 1) * Cols + col + 1];
                        var bl = T[(row + 1) * Cols + col];
                        var idx = (tl > L ? 8 : 0) | (tr > L ? 4 : 0) | (br > L ? 2 : 0) | (bl > L ? 1 : 0);
                        if (idx == 0 || idx == 15) continue;
                        var x = col * Cell;
                        var y = row * Cell;
                        Point Top() => new(x + Cell * Frac(tl, tr, L), y);
                        Point Right() => new(x + Cell, y + Cell * Frac(tr, br, L));
                        Point Bottom() => new(x + Cell * Frac(bl, br, L), y + Cell);
                        Point Left() => new(x, y + Cell * Frac(tl, bl, L));
                        switch (idx)
                        {
                            case 1: case 14: Line(c, Left(), Bottom()); break;
                            case 2: case 13: Line(c, Bottom(), Right()); break;
                            case 3: case 12: Line(c, Left(), Right()); break;
                            case 4: case 11: Line(c, Top(), Right()); break;
                            case 6: case 9: Line(c, Top(), Bottom()); break;
                            case 7: case 8: Line(c, Left(), Top()); break;
                            case 5:
                                Line(c, Left(), Top());
                                Line(c, Bottom(), Right());
                                break;
                            case 10:
                                Line(c, Top(), Right());
                                Line(c, Left(), Bottom());
                                break;
                        }
                    }
                }
            }
        }
        return g;
    }

    private static double Frac(float a, float b, float level)
    {
        var d = b - a;
        return Math.Abs(d) < 1e-6 ? 0.5 : Math.Clamp((level - a) / d, 0, 1);
    }

    private static void Line(StreamGeometryContext c, Point a, Point b)
    {
        c.BeginFigure(a, false);
        c.LineTo(b);
        c.EndFigure(false);
    }
}
