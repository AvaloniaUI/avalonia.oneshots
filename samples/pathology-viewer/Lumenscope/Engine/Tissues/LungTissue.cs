using System;
using static Lumenscope.Engine.Noise;

namespace Lumenscope.Engine.Tissues;

/// <summary>Lung: thin alveolar septa with capillaries, airway bronchioles with their arteries, veins and pleura.</summary>
public sealed class LungTissue : TissueModel
{
    public LungTissue() : base(0x1C46u, 7600f, 5400f)
    {
        var rng = new Random(311);
        var airways = new (float X, float Y, float R)[] { (2300, 2100, 230), (5200, 3300, 190), (4300, 1300, 120) };
        for (int i = 0; i < airways.Length; i++)
        {
            var (x, y, r) = airways[i];
            AddFeature(new Bronchiole(x, y, r, Seed + 100u + (uint)i));
            float a = (float)(rng.NextDouble() * Math.PI * 2);
            float off = r * 1.9f + 90f;
            AddFeature(new Vessel(x + MathF.Cos(a) * off, y + MathF.Sin(a) * off, r * 0.42f, VesselKind.Artery, 1.15f, a, 0.5f, Seed + 120u + (uint)i));
        }
        for (int i = 0; i < 14; i++)
        {
            float x = 700f + (float)rng.NextDouble() * 6200f, y = 700f + (float)rng.NextDouble() * 4000f;
            bool skip = false;
            foreach (var (ax, ay, ar) in airways) if (MathF.Abs(x - ax) < ar * 3 && MathF.Abs(y - ay) < ar * 3) skip = true;
            if (skip) continue;
            float r = 25f + (float)rng.NextDouble() * 70f;
            AddFeature(new Vessel(x, y, r, rng.NextDouble() < 0.3 ? VesselKind.Artery : VesselKind.Vein, 1f + (float)rng.NextDouble() * 0.8f,
                (float)(rng.NextDouble() * 3), 0.7f, Seed + 200u + (uint)i));
        }
    }

    public override void Sample(ref Px p, out Stains s)
    {
        s = Glass();
        float edge = Blob(p.X, p.Y, 3800f, 2700f, 3550f, 2450f, Seed, 1.3f);
        if (edge < 0f) return;
        if (edge < 26f)
        {
            // Visceral pleura with a mesothelial surface.
            Stroma(p, 1f, 0.2f, 0.85f, 2.5f, Seed + 1, ref s, edge < 5f ? 0.9f : 0.35f);
            if (edge < 3.5f) { s.E = 0.45f; s.Pas += 0.2f; }
            return;
        }
        if (Features(ref p, ref s)) return;

        float wx = p.X + 48f * Perlin(p.X * 0.0035f, p.Y * 0.0035f, Seed + 2) + 10f * Perlin(p.X * 0.02f, p.Y * 0.02f, Seed + 4);
        float wy = p.Y + 48f * Perlin(p.X * 0.0035f + 5.1f, p.Y * 0.0035f, Seed + 3) + 10f * Perlin(p.X * 0.02f + 3f, p.Y * 0.02f, Seed + 5);
        Worley.Eval(wx, wy, 205f, Seed + 6, 0.95f, out var c);
        float edgeD = c.Edge;
        float jx = c.C2x - c.Cx, jy = c.C2y - c.Cy;
        // Smaller alveoli subdividing part of the field (alveolar ducts and sacs).
        if (Value(p.X * 0.0012f, p.Y * 0.0012f, Seed + 7) > 0.45f)
        {
            Worley.Eval(wx + 60f, wy - 40f, 118f, Seed + 8, 0.95f, out var c2);
            if (c2.Edge + 1.5f < edgeD) { edgeD = c2.Edge + 1.5f; jx = c2.C2x - c2.Cx; jy = c2.C2y - c2.Cy; c = c2; }
        }
        float junction = Smooth(55f, 0f, c.D3 - c.D1);
        float width = 2.6f + 2.4f * Value(p.X * 0.03f, p.Y * 0.03f, Seed + 9) + 9f * junction * junction;
        float soft = MathF.Max(0.4f, p.Size * 0.6f);

        if (edgeD > width + soft)
        {
            // Alveolar air space with the odd macrophage.
            s.Comp = Compartment.Space;
            float w = Resolve(p, 4f);
            if (w > 0f)
            {
                Worley.Eval(p.X, p.Y, 95f, Seed + 10, 0.8f, out var m);
                if (U3(m.H) < 0.07f && m.D1 < 11f)
                {
                    float body = Smooth(10.5f, 8.5f, m.D1);
                    float foam = Value(p.X * 0.8f, p.Y * 0.8f, Seed + 11);
                    s.E = body * (0.32f + 0.15f * foam);
                    s.H = body * 0.2f * Smooth(0.7f, 0.85f, foam); // pigment granules
                    s.Comp = Compartment.Parenchyma;
                    Nucleus(p, m.Cx + 2.5f, m.Cy - 1.5f, 3.6f, 1.2f, 0.7f, 0.7f, 1.1f * w, m.H, 0f, 0.3f, ref s);
                }
            }
            return;
        }

        float cov = Smooth(width + soft, width - soft, edgeD);
        s.Comp = Compartment.Parenchyma;
        s.E = 0.52f * cov; s.Col = 0.35f; s.Pas = 0.3f * cov; s.Dab = 0.45f * cov; s.H = 0.04f * cov;
        float jl = 1f / MathF.Max(0.001f, MathF.Sqrt(jx * jx + jy * jy));
        float sx = -jy * jl, sy = jx * jl; // along the septum
        float wN = Resolve(p, 2.4f);
        if (wN > 0f)
        {
            // Capillary red cells threaded through the septum.
            Worley.Eval(p.X, p.Y, 8.5f, Seed + 12, 0.9f, out var rc);
            if (U3(rc.H) < 0.33f && edgeD < width) RedCell(p, rc.Cx, rc.Cy, 3.1f, (U4(rc.H) - 0.5f) * 4f, ref s);
            Worley.Eval(p.X, p.Y, 15f, Seed + 13, 0.95f, out var nc);
            if (U3(nc.H) < 0.5f)
            {
                bool type2 = junction > 0.4f && U4(nc.H) < 0.5f;
                Nucleus(p, nc.Cx, nc.Cy, type2 ? 3.4f : 4.2f, type2 ? 1.15f : 2.6f, sx, sy, 1.18f * wN, nc.H, (U4(nc.H) - 0.5f) * 4f, type2 ? 0.3f : 0f, ref s);
            }
        }
        s.H += 0.16f * (1f - wN) * cov;
        s.E += 0.1f * (1f - wN) * cov;
    }

    /// <summary>A bronchiole: folded ciliated epithelium, smooth muscle and adventitia.</summary>
    sealed class Bronchiole : Feature
    {
        readonly float _cx, _cy, _r; readonly uint _seed;
        public Bronchiole(float cx, float cy, float r, uint seed)
        {
            _cx = cx; _cy = cy; _r = r; _seed = seed;
            float ext = r + 140f;
            MinX = cx - ext; MaxX = cx + ext; MinY = cy - ext; MaxY = cy + ext;
        }

        public override bool Shade(ref Px p, ref Stains s)
        {
            float dx = p.X - _cx, dy = p.Y - _cy;
            float d = MathF.Sqrt(dx * dx + dy * dy * 1.12f);
            if (d > _r + 125f) return false;
            float th = MathF.Atan2(dy, dx);
            float fold = 0.11f * MathF.Sin(th * 9f + 2f * Loop(th, 1.4f, 0f, _seed)) + 0.07f * (Loop(th, 3f, 1f, _seed + 1) - 0.5f);
            float rl = _r * (1f + fold);
            float epi = 30f, lp = 14f, muscle = 24f, adv = 55f;
            s = default;
            if (d < rl)
            {
                s.Comp = Compartment.Space;
                // A few strands of mucus.
                float m = Smooth(0.82f, 0.9f, Value(p.X * 0.02f, p.Y * 0.02f, _seed + 2));
                s.Pas = m * 0.5f; s.E = m * 0.08f; s.H = m * 0.06f;
                return true;
            }
            float t = d - rl;
            float rx = dx / d, ry = dy / d;
            if (t < epi)
            {
                s.Comp = Compartment.Epithelium;
                s.E = 0.5f; s.Dab = 0.7f; s.H = 0.05f;
                if (t < 4.5f)
                {
                    // Ciliated border.
                    float cil = Value(th * 260f, t * 0.4f, _seed + 3);
                    s.E = Lerp(0.3f, 0.2f + 0.45f * cil, p.Detail) * Smooth(0f, 1.5f, t);
                    s.Dab = 0.3f;
                    return true;
                }
                float w = TissueModel.Resolve(p, 2.6f);
                Worley.Eval(p.X, p.Y, 6.4f, _seed + 4, 0.95f, out var c);
                // Goblet cells
                if (U4(c.H) < 0.08f && t < 18f && c.D1 < 4f) { s.Pas = 1.1f; s.E = 0.08f; s.H = 0.05f; return true; }
                if (w > 0f && t > 9f && U3(c.H) < 0.82f)
                    TissueModel.Nucleus(p, c.Cx, c.Cy, 3.4f, 2.1f, rx, ry, 1.25f * w, c.H, (U(c.H * 5u) - 0.5f) * 4f, 0.1f, ref s);
                s.H += 0.35f * (1f - w);
                if (t > epi - 1.2f) s.Pas += 0.9f;
                return true;
            }
            if (t < epi + lp)
            {
                TissueModel.Stroma(p, 0.8f, 0.6f, 0.55f, 2.5f, _seed + 5, ref s, 0.3f);
                TissueModel.Inflammatory(p, 13f, 0.25f, _seed + 6, ref s);
                return true;
            }
            if (t < epi + lp + muscle)
            {
                s.Comp = Compartment.Muscle;
                s.E = 0.72f + 0.1f * (Value(p.X * 0.3f, p.Y * 0.3f, _seed + 7) - 0.5f) * p.Detail; s.Col = 0.08f;
                float w = TissueModel.Resolve(p, 2f);
                if (w > 0f)
                {
                    Worley.Eval(p.X, p.Y, 9f, _seed + 8, 0.9f, out var c);
                    if (U3(c.H) < 0.5f) TissueModel.Nucleus(p, c.Cx, c.Cy, 5.2f, 5f, -ry, rx, 1.15f * w, c.H, 0f, 0f, ref s);
                }
                s.H += 0.12f * (1f - w);
                return true;
            }
            float tt = t - (epi + lp + muscle);
            if (tt < adv)
            {
                TissueModel.Stroma(p, 0.8f, 0.6f, 0.8f * Smooth(adv, adv * 0.4f, tt) + 0.15f, 2f, _seed + 9, ref s, 0.4f);
                return tt < adv * 0.8f;
            }
            return false;
        }
    }
}
