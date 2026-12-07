using System;
using System.Collections.Generic;
using Avalonia;

namespace Lumenscope.Engine;

public sealed class Nucleus
{
    public double X, Y;          // centroid, µm
    public double Area;          // µm²
    public double Major, Minor;  // ellipse semi-axes, µm
    public double Angle;         // radians
    public double Eccentricity;
    public double Intensity;     // mean chromatin density
    public double Perimeter;     // µm
}

public sealed class CellRegion
{
    public required Nucleus Nucleus { get; init; }
    public required Point[] Polygon { get; init; }
    public double Area { get; init; }
    public int Neighbours { get; init; }
    public double Ratio => Area > 0 ? Nucleus.Area / Area : 0;
}

/// <summary>The measurements derived from one region of interest.</summary>
public sealed class AnalysisResult
{
    public required Rect Region { get; init; }
    public required double Spacing { get; init; }
    public List<Nucleus> Nuclei { get; } = new();
    public List<CellRegion> Cells { get; } = new();
    public int[] CompartmentCounts { get; } = new int[(int)Compartment.Count];
    public int TissueSamples { get; set; }
    public double[,] Density { get; set; } = new double[1, 1];   // nuclei per mm² per bin
    public double DensityMax { get; set; }
    public double TissueAreaUm2 => TissueSamples * Spacing * Spacing;
    public double NucleiPerMm2 => TissueAreaUm2 > 0 ? Nuclei.Count / (TissueAreaUm2 / 1e6) : 0;
}

/// <summary>
/// Quantitative analysis of the simulated section. It samples the model at fine resolution, thresholds chromatin to find
/// nuclei, measures each one by image moments, grows Voronoi cell territories and bins the nuclei into a density map.
/// It reports geometry only and makes no diagnostic classification.
/// </summary>
public static class Analyzer
{
    const int MaxSamples = 150_000;
    const double Threshold = 0.42;

    /// <summary>Runs over several frames; reports progress 0..1 and calls back with the result.</summary>
    public static void Run(Specimen specimen, Rect region, double focus, Func<Point, bool>? mask, Action<double> progress,
        Action<AnalysisResult> done)
    {
        double spacing = Math.Max(0.5, Math.Sqrt(region.Width * region.Height / MaxSamples));
        int w = Math.Max(8, (int)(region.Width / spacing)), h = Math.Max(8, (int)(region.Height / spacing));
        var hmap = new float[w * h];
        var comp = new byte[w * h];
        var model = specimen.Model;
        var result = new AnalysisResult { Region = region, Spacing = spacing };
        int row = 0, stage = 0;
        float detail = TileEngine.DetailFor(0.25f, (float)focus);

        FrameLoop.Enqueue((clock, budget) =>
        {
            if (stage == 0)
            {
                while (row < h && clock.Elapsed.TotalMilliseconds < budget)
                {
                    for (int x = 0; x < w; x++)
                    {
                        double wx = region.X + (x + 0.5) * spacing, wy = region.Y + (row + 0.5) * spacing;
                        int i = row * w + x;
                        if (mask != null && !mask(new Point(wx, wy))) { comp[i] = (byte)Compartment.Glass; continue; }
                        var p = new Px { X = (float)wx, Y = (float)wy, Size = (float)Math.Min(spacing, 0.6), Focus = (float)focus, Detail = detail };
                        model.Sample(ref p, out var s);
                        hmap[i] = s.H; comp[i] = (byte)s.Comp;
                    }
                    row++;
                }
                progress(0.8 * row / h);
                if (row < h) return false;
                stage = 1;
                return false;
            }
            Segment(result, hmap, comp, w, h, spacing);
            progress(0.9);
            BuildCells(result);
            BuildDensity(result);
            progress(1);
            done(result);
            return true;
        }, urgent: true);
    }

    static void Segment(AnalysisResult r, float[] hmap, byte[] comp, int w, int h, double sp)
    {
        foreach (var c in comp)
        {
            var cc = (Compartment)c;
            if (cc != Compartment.Glass && cc != Compartment.Space) { r.CompartmentCounts[c]++; r.TissueSamples++; }
        }
        var label = new int[w * h];
        var stack = new Stack<int>();
        double minArea = 5;
        int next = 0;
        for (int start = 0; start < label.Length; start++)
        {
            if (label[start] != 0 || hmap[start] < Threshold) continue;
            next++;
            double sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0, si = 0; int n = 0, edge = 0;
            bool touches = false;
            stack.Push(start); label[start] = next;
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                int x = i % w, y = i / w;
                n++; sx += x; sy += y; sxx += x * x; syy += y * y; sxy += x * y; si += hmap[i];
                if (x == 0 || y == 0 || x == w - 1 || y == h - 1) touches = true;
                int border = 0;
                for (int k = 0; k < 4; k++)
                {
                    int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) { border = 1; continue; }
                    int j = ny * w + nx;
                    if (hmap[j] < Threshold) { border = 1; continue; }
                    if (label[j] == 0) { label[j] = next; stack.Push(j); }
                }
                edge += border;
            }
            double area = n * sp * sp;
            if (touches || area < minArea || area > 400) continue;
            double mx = sx / n, my = sy / n;
            double cxx = sxx / n - mx * mx + 1.0 / 12, cyy = syy / n - my * my + 1.0 / 12, cxy = sxy / n - mx * my;
            double tr = cxx + cyy, det = cxx * cyy - cxy * cxy;
            double disc = Math.Sqrt(Math.Max(0, tr * tr / 4 - det));
            double l1 = tr / 2 + disc, l2 = Math.Max(1e-6, tr / 2 - disc);
            var nuc = new Nucleus
            {
                X = r.Region.X + (mx + 0.5) * sp, Y = r.Region.Y + (my + 0.5) * sp, Area = area,
                Major = 2 * Math.Sqrt(l1) * sp, Minor = 2 * Math.Sqrt(l2) * sp,
                Angle = 0.5 * Math.Atan2(2 * cxy, cxx - cyy),
                Eccentricity = Math.Sqrt(1 - l2 / l1), Intensity = si / n, Perimeter = edge * sp * 0.89
            };
            r.Nuclei.Add(nuc);
        }
    }

    /// <summary>Voronoi territories by half-plane clipping, capped at a maximum cell radius.</summary>
    static void BuildCells(AnalysisResult r)
    {
        const double maxR = 14;
        var nuclei = r.Nuclei;
        double cell = maxR * 2;
        var grid = new Dictionary<(int, int), List<int>>();
        for (int i = 0; i < nuclei.Count; i++)
        {
            var k = ((int)Math.Floor(nuclei[i].X / cell), (int)Math.Floor(nuclei[i].Y / cell));
            if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>();
            l.Add(i);
        }
        var circle = new List<Point>(20);
        for (int i = 0; i < nuclei.Count; i++)
        {
            var n = nuclei[i];
            circle.Clear();
            for (int a = 0; a < 20; a++) circle.Add(new Point(n.X + Math.Cos(a * Math.PI / 10) * maxR, n.Y + Math.Sin(a * Math.PI / 10) * maxR));
            var poly = new List<Point>(circle);
            int neighbours = 0;
            int gx = (int)Math.Floor(n.X / cell), gy = (int)Math.Floor(n.Y / cell);
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (!grid.TryGetValue((gx + dx, gy + dy), out var list)) continue;
                foreach (int j in list)
                {
                    if (j == i) continue;
                    var m = nuclei[j];
                    double ddx = m.X - n.X, ddy = m.Y - n.Y, d2 = ddx * ddx + ddy * ddy;
                    if (d2 > 4 * maxR * maxR) continue;
                    // Keep the half-plane nearer to n than to m.
                    var mid = new Point((n.X + m.X) / 2, (n.Y + m.Y) / 2);
                    int before = poly.Count;
                    poly = Clip(poly, mid, new Vector(ddx, ddy));
                    if (poly.Count != before || d2 < maxR * maxR * 3) neighbours++;
                    if (poly.Count < 3) break;
                }
            }
            if (poly.Count < 3) continue;
            double area = 0;
            for (int k = 0; k < poly.Count; k++) { var p = poly[k]; var q = poly[(k + 1) % poly.Count]; area += p.X * q.Y - q.X * p.Y; }
            r.Cells.Add(new CellRegion { Nucleus = n, Polygon = poly.ToArray(), Area = Math.Abs(area) / 2, Neighbours = neighbours });
        }
    }

    static List<Point> Clip(List<Point> poly, Point mid, Vector normal)
    {
        var res = new List<Point>(poly.Count + 2);
        for (int k = 0; k < poly.Count; k++)
        {
            var a = poly[k]; var b = poly[(k + 1) % poly.Count];
            double da = (a.X - mid.X) * normal.X + (a.Y - mid.Y) * normal.Y;
            double db = (b.X - mid.X) * normal.X + (b.Y - mid.Y) * normal.Y;
            if (da <= 0) res.Add(a);
            if ((da < 0 && db > 0) || (da > 0 && db < 0))
            {
                double t = da / (da - db);
                res.Add(new Point(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t));
            }
        }
        return res;
    }

    static void BuildDensity(AnalysisResult r)
    {
        int bw = 28, bh = Math.Max(6, (int)Math.Round(28 * r.Region.Height / Math.Max(1, r.Region.Width)));
        var d = new double[bw, bh];
        double cw = r.Region.Width / bw, ch = r.Region.Height / bh;
        // Gaussian splat of each centroid keeps the map smooth.
        double sigma = Math.Max(cw, ch) * 1.2;
        foreach (var n in r.Nuclei)
        {
            double fx = (n.X - r.Region.X) / cw, fy = (n.Y - r.Region.Y) / ch;
            int x0 = (int)fx, y0 = (int)fy;
            for (int y = Math.Max(0, y0 - 3); y <= Math.Min(bh - 1, y0 + 3); y++)
            for (int x = Math.Max(0, x0 - 3); x <= Math.Min(bw - 1, x0 + 3); x++)
            {
                double ddx = (x + 0.5 - fx) * cw, ddy = (y + 0.5 - fy) * ch;
                d[x, y] += Math.Exp(-(ddx * ddx + ddy * ddy) / (2 * sigma * sigma));
            }
        }
        double norm = 1e6 / (2 * Math.PI * sigma * sigma); // per mm²
        double max = 0;
        for (int y = 0; y < bh; y++) for (int x = 0; x < bw; x++) { d[x, y] *= norm; max = Math.Max(max, d[x, y]); }
        r.Density = d; r.DensityMax = max;
    }
}
