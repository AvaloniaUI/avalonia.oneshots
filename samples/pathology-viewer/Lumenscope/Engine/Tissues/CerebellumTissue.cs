using System;
using System.Collections.Generic;
using static Lumenscope.Engine.Noise;

namespace Lumenscope.Engine.Tissues;

/// <summary>
/// Cerebellar cortex. Folia grow from a branching white-matter skeleton; each point is layered by its distance
/// to the nearest branch: white matter, granular layer, the Purkinje cell row, molecular layer and pia.
/// Sulci open where the molecular layers of two unrelated branches meet.
/// </summary>
public sealed class CerebellumTissue : TissueModel
{
    const float Granular = 105f, Molecular = 185f, Cell = 250f;

    struct Seg { public float Ax, Ay, Bx, By, R0, R1; public int Parent; }

    readonly List<Seg> _segs = new();
    readonly int[][] _grid;
    readonly int _gw, _gh;

    public CerebellumTissue() : base(0xCE7Eu, 7200f, 5600f)
    {
        var rng = new Random(1873);
        Grow(-1, 3600f, 5400f, -MathF.PI / 2f, 1000f, 120f, 0, rng);
        _gw = (int)MathF.Ceiling(Width / Cell); _gh = (int)MathF.Ceiling(Height / Cell);
        _grid = new int[_gw * _gh][];
        float reach = Granular + Molecular + 160f + Cell;
        var tmp = new List<int>();
        for (int gy = 0; gy < _gh; gy++)
        for (int gx = 0; gx < _gw; gx++)
        {
            tmp.Clear();
            float cx = (gx + 0.5f) * Cell, cy = (gy + 0.5f) * Cell;
            for (int i = 0; i < _segs.Count; i++)
            {
                var sg = _segs[i];
                if (SegDist(sg, cx, cy, out _) - MathF.Max(sg.R0, sg.R1) < reach) tmp.Add(i);
            }
            _grid[gy * _gw + gx] = tmp.ToArray();
        }
        var r2 = new Random(77);
        for (int i = 0; i < 10; i++)
        {
            float x = 600f + (float)r2.NextDouble() * 6000f, y = 600f + (float)r2.NextDouble() * 4200f;
            AddFeature(new Vessel(x, y, 9f + (float)r2.NextDouble() * 10f, VesselKind.Vein, 1.2f, (float)r2.NextDouble() * 3f, 0.8f, Seed + 40u + (uint)i));
        }
    }

    void Grow(int parent, float x, float y, float angle, float len, float r, int depth, Random rng)
    {
        float bend = (float)(rng.NextDouble() - 0.5) * 0.3f;
        float ex = x + MathF.Cos(angle + bend) * len, ey = y + MathF.Sin(angle + bend) * len;
        float r1 = MathF.Max(18f, r * 0.7f);
        int idx = _segs.Count;
        _segs.Add(new Seg { Ax = x, Ay = y, Bx = ex, By = ey, R0 = r, R1 = r1, Parent = parent });
        if (depth >= 5) return;
        int kids = depth == 0 ? 3 : depth < 3 ? 2 + (rng.NextDouble() < 0.35 ? 1 : 0) : 2;
        float spread = depth == 0 ? 1.2f : 0.5f;
        for (int k = 0; k < kids; k++)
        {
            float t = kids == 1 ? 0f : k / (float)(kids - 1) - 0.5f;
            float a = angle + bend + t * spread * 2f + (float)(rng.NextDouble() - 0.5) * 0.25f;
            float l = len * (0.72f + 0.12f * (float)rng.NextDouble());
            Grow(idx, ex, ey, a, l, r1, depth + 1, rng);
        }
    }

    static float SegDist(in Seg s, float px, float py, out float t)
    {
        float vx = s.Bx - s.Ax, vy = s.By - s.Ay;
        float wx = px - s.Ax, wy = py - s.Ay;
        t = Clamp01((wx * vx + wy * vy) / (vx * vx + vy * vy));
        float dx = wx - vx * t, dy = wy - vy * t;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    public override void Sample(ref Px p, out Stains s)
    {
        s = Glass();
        int gx = (int)(p.X / Cell), gy = (int)(p.Y / Cell);
        if ((uint)gx >= (uint)_gw || (uint)gy >= (uint)_gh) return;
        var cand = _grid[gy * _gw + gx];
        if (cand.Length == 0) return;

        // Warp the lookup a little so layer boundaries undulate.
        float qx = p.X + 26f * Perlin(p.X * 0.004f, p.Y * 0.004f, Seed + 1);
        float qy = p.Y + 26f * Perlin(p.X * 0.004f + 7f, p.Y * 0.004f, Seed + 2);
        int n = cand.Length;
        Span<float> es = n <= 64 ? stackalloc float[n] : new float[n];
        int best = -1; float e1 = 1e9f, e2 = 1e9f, bt = 0f;
        for (int i = 0; i < n; i++)
        {
            var sg = _segs[cand[i]];
            float d = SegDist(sg, qx, qy, out float t);
            es[i] = d - Lerp(sg.R0, sg.R1, t);
            if (es[i] < e1) { e1 = es[i]; best = cand[i]; bt = t; }
        }
        for (int i = 0; i < n; i++)
            if (cand[i] != best && es[i] < e2 && !Related(best, cand[i])) e2 = es[i];
        var bs = _segs[best];
        float ccx = Lerp(bs.Ax, bs.Bx, bt), ccy = Lerp(bs.Ay, bs.By, bt);
        float dl = MathF.Max(0.001f, MathF.Sqrt((qx - ccx) * (qx - ccx) + (qy - ccy) * (qy - ccy)));
        float nx = (qx - ccx) / dl, ny = (qy - ccy) / dl;
        float gran = Granular + 22f * Perlin(qx * 0.006f, qy * 0.006f, Seed + 3);
        float outer = gran + Molecular + 18f * Perlin(qx * 0.003f, qy * 0.003f, Seed + 4);
        float soft = MathF.Max(0.4f, p.Size * 0.6f);
        if (e1 > outer + 8f) return;
        if (Features(ref p, ref s)) return;

        // Sulcus between unrelated folia: a cleft lined by pia on both sides.
        float gap = (e2 - e1) * 0.5f;
        if (e1 > gran + 30f && gap < 14f)
        {
            if (gap < 9f - 4f * Smooth(gran + 60f, gran + 30f, e1)) { s.Comp = Compartment.Space; s.Col = 0.05f; return; }
            Pia(ref p, ref s);
            return;
        }
        if (e1 > outer) { Pia(ref p, ref s); return; }

        if (e1 < 0f) { WhiteMatter(ref p, ref s); return; }
        if (e1 < gran - 4f) { GranularLayer(ref p, e1, gran, ref s); return; }
        MolecularLayer(ref p, e1 - gran, nx, ny, ref s);
    }

    bool Related(int a, int b)
    {
        if (a < 0 || b < 0) return false;
        return _segs[a].Parent == b || _segs[b].Parent == a;
    }

    void Pia(ref Px p, ref Stains s)
    {
        Stroma(p, 1f, 0.2f, 0.7f, 2.2f, Seed + 5, ref s, 0.5f);
        s.Dab = 0.2f;
    }

    void WhiteMatter(ref Px p, ref Stains s)
    {
        s.Comp = Compartment.WhiteMatter;
        float det = p.Detail;
        float fib = Value(p.X * 0.25f, p.Y * 0.06f, Seed + 6) * 0.5f + Value(p.X * 0.6f, p.Y * 0.6f, Seed + 7) * 0.5f;
        s.E = 0.5f + 0.12f * (fib - 0.5f) * det;
        s.Pas = 0.1f; s.Dab = 0.55f + 0.25f * fib * det;
        // Myelin vacuolation.
        Worley.Eval(p.X, p.Y, 5f, Seed + 8, 1f, out var vc);
        float vac = U(vc.H) < 0.35f ? Smooth(1.6f, 0.9f, vc.D1) : 0f;
        s.E *= 1f - 0.5f * vac * det;
        float w = Resolve(p, 2.2f);
        if (w > 0f)
        {
            Worley.Eval(p.X, p.Y, 16f, Seed + 9, 0.95f, out var c);
            if (U3(c.H) < 0.4f)
            {
                if (c.D1 < 4.2f) s.E *= 0.55f; // perinuclear halo
                Nucleus(p, c.Cx, c.Cy, 2.6f, 1.1f, 1f, 0f, 1.25f * w, c.H, (U4(c.H) - 0.5f) * 4f, 0f, ref s);
            }
        }
        s.H += 0.12f * (1f - w);
    }

    void GranularLayer(ref Px p, float e, float gran, ref Stains s)
    {
        s.Comp = Compartment.Neural;
        s.E = 0.2f; s.Dab = 0.25f; s.Pas = 0.05f;
        float wB = Smooth(0f, 8f, e);
        // Glomeruli: pale eosinophilic islands among the granule cells.
        Worley.Eval(p.X + 3f * Perlin(p.X * 0.2f, p.Y * 0.2f, Seed + 15), p.Y, 19f, Seed + 10, 1f, out var gc);
        float glom = U(gc.H) < 0.4f ? Smooth(5.5f, 4f, gc.D1) : 0f;
        float w = Resolve(p, 2f);
        if (w > 0f)
        {
            if (glom > 0f) { s.E = 0.35f + 0.1f * glom; s.Dab = 0.6f * glom; }
            Worley.Eval(p.X, p.Y, 5.4f, Seed + 11, 0.95f, out var c);
            if (U3(c.H) < 0.9f * (1f - glom) * wB)
                Nucleus(p, c.Cx, c.Cy, 2.3f, 1.05f, 1f, 0f, 1.55f * w, c.H, (U4(c.H) - 0.5f) * 4f, 0f, ref s);
        }
        s.H += (1f - w) * 1.05f * (1f - 0.55f * glom) * wB;
        s.E += (1f - w) * 0.05f;
    }

    void MolecularLayer(ref Px p, float m, float nx, float ny, ref Stains s)
    {
        s.Comp = Compartment.Neural;
        float det = p.Detail;
        float fib = Value(p.X * 0.35f, p.Y * 0.35f, Seed + 12);
        s.E = 0.36f + 0.08f * (fib - 0.5f) * det;
        s.Dab = 0.75f + 0.3f * fib * det; s.Pas = 0.05f;
        // Purkinje cells: a single row of large somata at the inner edge, dendrites reaching outwards.
        if (m < 70f)
        {
            Worley.Eval(p.X, p.Y, 36f, Seed + 13, 0.9f, out var c);
            float eC = m + nx * (c.Cx - p.X) + ny * (c.Cy - p.Y); // layer depth at the cell centre
            if (U3(c.H) < 0.85f && MathF.Abs(eC - 4f) < 12f)
            {
                float ox = p.X - c.Cx, oy = p.Y - c.Cy;
                float along = ox * nx + oy * ny, across = -ox * ny + oy * nx;
                // Flask-shaped soma: wider towards the granular side.
                float rr = 11f - 2.5f * Clamp01(along / 11f);
                float body = MathF.Sqrt(along * along * 0.85f + across * across);
                float soft = MathF.Max(0.5f, p.Size * 0.6f);
                float cov = Smooth(rr + soft, rr - soft, body);
                // Primary dendrite.
                float den = along > 0f && along < 55f ? Smooth(2.6f + soft, 1.2f, MathF.Abs(across + 3f * Perlin(along * 0.05f, 0, c.H))) * Smooth(55f, 20f, along) : 0f;
                float k = MathF.Max(cov, den * 0.7f);
                if (k > 0f)
                {
                    s.E = Lerp(s.E, 0.82f, k); s.H = Lerp(s.H, 0.14f, cov); s.Dab = Lerp(s.Dab, 1.8f, k); s.Pas += 0.1f * k;
                    float w = Resolve(p, 5f);
                    if (w > 0f && cov > 0f)
                        Nucleus(p, c.Cx + nx * 1.5f, c.Cy + ny * 1.5f, 4.6f, 1.05f, 1f, 0f, 0.55f * w, c.H, 0f, 1.1f, ref s);
                    return;
                }
            }
        }
        float wN = Resolve(p, 2.2f);
        if (wN > 0f)
        {
            Worley.Eval(p.X, p.Y, 24f, Seed + 14, 0.95f, out var c);
            if (U3(c.H) < 0.33f)
                Nucleus(p, c.Cx, c.Cy, 2.5f, 1.25f, 0.7f, 0.7f, 1.3f * wN, c.H, (U4(c.H) - 0.5f) * 4f, 0f, ref s);
        }
        s.H += 0.05f * (1f - wN);
    }
}
