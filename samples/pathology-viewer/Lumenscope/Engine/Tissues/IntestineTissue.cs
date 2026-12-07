using System;
using static Lumenscope.Engine.Noise;

namespace Lumenscope.Engine.Tissues;

/// <summary>Small intestine (jejunum): villi and crypts, muscularis mucosae, submucosa, two muscle coats and serosa.</summary>
public sealed class IntestineTissue : TissueModel
{
    const float Period = 150f;
    const float CryptPeriod = 56f;

    public IntestineTissue() : base(0x1A7Eu, 8000f, 2300f)
    {
        var rng = new Random(2468);
        for (int i = 0; i < 26; i++)
        {
            float x = 400f + (float)rng.NextDouble() * 7200f;
            float y = MuscMucosae(x) + 60f + (float)rng.NextDouble() * 350f;
            bool art = rng.NextDouble() < 0.4;
            AddFeature(new Vessel(x, y, art ? 14f + (float)rng.NextDouble() * 12f : 20f + (float)rng.NextDouble() * 40f,
                art ? VesselKind.Artery : VesselKind.Vein, 1f + (float)rng.NextDouble(), (float)rng.NextDouble() * 3f, 0.65f, Seed + 100u + (uint)i));
        }
        AddFeature(new Aggregate(2700f, MuscMucosae(2700f) + 80f, 330f, 240f, Seed + 200u));
        AddFeature(new Aggregate(6100f, MuscMucosae(6100f) + 60f, 260f, 200f, Seed + 201u));
        for (int i = 0; i < 13; i++)
        {
            float x = 500f + i * 560f + (float)rng.NextDouble() * 200f;
            AddFeature(new Ganglion(x, Plexus(x), 30f + (float)rng.NextDouble() * 20f, Seed + 300u + (uint)i));
        }
    }

    float CryptTop(float x) => 830f + 30f * Perlin(x * 0.002f, 0.3f, Seed + 1);
    float MuscMucosae(float x) => 1090f + 28f * Perlin(x * 0.0018f, 1.3f, Seed + 2);
    float MuscProp(float x) => 1600f + 70f * Fbm(x * 0.001f, 2.3f, 2, Seed + 3);
    float Plexus(float x) => MuscProp(x) + 330f + 25f * Perlin(x * 0.002f, 3.3f, Seed + 4);
    float Serosa(float x) => Plexus(x) + 240f + 30f * Perlin(x * 0.0025f, 4.3f, Seed + 5);

    public override void Sample(ref Px p, out Stains s)
    {
        s = Glass();
        float left = 300f + 60f * Perlin(p.Y * 0.004f, 1f, Seed + 6), right = 7700f + 60f * Perlin(p.Y * 0.004f, 2f, Seed + 7);
        if (p.X < left || p.X > right) return;
        float serosa = Serosa(p.X);
        if (p.Y > serosa + 22f) return;
        if (p.Y > serosa)
        {
            Stroma(p, 1f, 0.02f, 0.75f, 2.5f, Seed + 8, ref s, p.Y > serosa + 17f ? 0.9f : 0.3f);
            return;
        }
        if (Features(ref p, ref s)) return;

        float mm = MuscMucosae(p.X);
        float cryptTop = CryptTop(p.X);
        if (p.Y < cryptTop) { Villi(ref p, cryptTop, ref s); return; }
        if (p.Y < mm) { Crypts(ref p, cryptTop, mm, ref s); return; }
        if (p.Y < mm + 30f) { SmoothMuscle(ref p, true, ref s); return; }
        float mp = MuscProp(p.X);
        if (p.Y < mp)
        {
            Stroma(p, 0.98f, 0.18f, 0.6f, 1.6f, Seed + 9, ref s, 0.45f);
            return;
        }
        float plex = Plexus(p.X);
        if (p.Y < plex - 10f) { SmoothMuscle(ref p, true, ref s); return; }
        if (p.Y < plex + 10f)
        {
            s.Comp = Compartment.Neural; s.E = 0.32f + 0.1f * Value(p.X * 0.4f, p.Y * 0.4f, Seed + 10) * p.Detail; s.Col = 0.2f; s.Dab = 0.3f;
            Inflammatory(p, 22f, 0.2f, Seed + 11, ref s);
            return;
        }
        SmoothMuscle(ref p, false, ref s);
    }

    void Villi(ref Px p, float cryptTop, ref Stains s)
    {
        float xw = p.X + 22f * Perlin(p.X * 0.004f, 0.7f, Seed + 12);
        int k0 = (int)MathF.Round(xw / Period);
        float bestE = -1e9f, bestU = 0, bestTop = 0, bestHw = 0; int bestK = 0;
        for (int k = k0 - 1; k <= k0 + 1; k++)
        {
            uint h = Hash(k, 1, Seed + 13);
            float top = 300f + 110f * U2(h);
            float hw = 44f * (0.85f + 0.3f * U4(h));
            float lean = (U3(h) - 0.5f) * 0.28f;
            float xc = k * Period + (U(h) - 0.5f) * 40f + lean * (cryptTop - p.Y) + 10f * Perlin(p.Y * 0.01f, k * 1.7f, Seed + 14);
            float hwy = hw * (0.82f + 0.18f * Smooth(top, cryptTop, p.Y));
            float u = p.X - xc;
            float e;
            float tipY = top + hwy;
            if (p.Y < tipY)
            {
                float dy = p.Y - tipY;
                e = hwy - MathF.Sqrt(u * u + dy * dy);
            }
            else e = hwy - MathF.Abs(u);
            // Villi widen and fuse at their base.
            e += 30f * Smooth(cryptTop - 70f, cryptTop, p.Y);
            if (e > bestE) { bestE = e; bestU = u; bestTop = top; bestHw = hwy; bestK = k; }
        }
        float e0 = bestE;
        if (e0 < 0f)
        {
            s.Comp = Compartment.Space;
            float mucus = Smooth(0.78f, 0.9f, Value(p.X * 0.01f, p.Y * 0.03f, Seed + 15)) * Smooth(-60f, -5f, e0);
            s.Pas = mucus * 0.4f; s.E = mucus * 0.06f; s.H = mucus * 0.05f;
            return;
        }
        const float epi = 27f;
        if (e0 < epi) { Enterocytes(ref p, e0, bestU < 0 ? -1f : 1f, bestK, false, ref s); return; }

        // Lamina propria core with a central lacteal.
        Stroma(p, 0.05f, 1f, 0.4f, 2.6f, Seed + 16, ref s, 0.25f);
        s.Col = 0.75f;
        Inflammatory(p, 10.5f, 0.5f, Seed + 17, ref s);
        s.Comp = Compartment.Stroma;
        if (MathF.Abs(bestU) < 4.5f + 2f * Perlin(p.Y * 0.03f, 0.1f, Seed + 18) && p.Y > bestTop + 60f)
        { s.E = 0.05f; s.H *= 0.2f; s.Comp = Compartment.Vascular; }
        if (e0 < epi + 6f)
        {
            float w = Resolve(p, 3f);
            if (w > 0f)
            {
                Worley.Eval(p.X, p.Y, 9f, Seed + 19, 0.9f, out var rc);
                if (U3(rc.H) < 0.35f) RedCell(p, rc.Cx, rc.Cy, 3.2f, 0f, ref s);
            }
        }
    }

    /// <summary>Columnar enterocytes with goblet cells. e is depth from the luminal surface; side is the outward normal sign.</summary>
    void Enterocytes(ref Px p, float e, float side, int villus, bool crypt, ref Stains s)
    {
        s.Comp = Compartment.Epithelium;
        if (e < 1.7f && !crypt)
        {
            s.Pas = 0.85f; s.E = 0.62f + 0.15f * Value(p.Y * 2f, p.X * 0.2f, Seed + 20) * p.Detail; s.Dab = 0.05f;
            return;
        }
        const float cw = 4.9f;
        float along = p.Y + 1.2f * Perlin(p.X * 0.05f, p.Y * 0.02f, Seed + 21);
        int ci = (int)MathF.Floor(along / cw);
        float fr = along / cw - ci;
        uint h = Hash(ci, villus * 2 + (side > 0 ? 1 : 0), Seed + (crypt ? 22u : 23u));
        bool goblet = U(h) < (crypt ? 0.2f : 0.15f);
        float det = p.Detail;
        s.E = 0.55f + 0.08f * (Value(p.X * 1.4f, p.Y * 1.4f, Seed + 24) - 0.5f) * det;
        s.H = 0.05f; s.Pas = 0.05f;
        if (MathF.Abs(fr - 0.5f) > 0.43f) s.E += 0.09f * det;
        if (goblet)
        {
            float cup = 2.4f + e * 0.08f;
            float lateral = MathF.Abs(fr - 0.5f) * cw;
            if (e > 1.5f && e < 15f && lateral < cup)
            {
                s.Pas = 1.25f; s.E = 0.06f; s.H = 0.09f; s.Dab = 0f;
                return;
            }
        }
        float w = Resolve(p, 2.4f);
        if (w > 0f)
        {
            float ncy = (ci + 0.5f) * cw;
            float depth = crypt ? 13f : 17f;
            float ncx = p.X + side * (e - depth); // nucleus lies at a fixed depth from the surface
            float r = goblet ? 2.4f : 5.2f;
            float cov = Nucleus(p, ncx, ncy, r, goblet ? 1.4f : 2.7f, 1f, 0f, 1.2f * w, h, (U3(h) - 0.5f) * 4f, 0.15f, ref s);
            if (crypt && cov > 0f && U2(h) < 0.6f) s.Dab += 1.3f * cov;
        }
        s.H += 0.3f * (1f - w);
    }

    void Crypts(ref Px p, float cryptTop, float mm, ref Stains s)
    {
        float xw = p.X + 12f * Perlin(p.X * 0.006f, p.Y * 0.004f, Seed + 25);
        int j0 = (int)MathF.Round(xw / CryptPeriod);
        float best = -1e9f, bu = 0; int bj = 0; float bBottom = 0;
        for (int j = j0 - 1; j <= j0 + 1; j++)
        {
            uint h = Hash(j, 7, Seed + 26);
            float xc = j * CryptPeriod + (U(h) - 0.5f) * 16f + 5f * Perlin(p.Y * 0.02f, j, Seed + 27);
            float bottom = mm - 10f - 30f * U2(h);
            float hw = 19f + 3f * U3(h);
            float u = p.X - xc;
            float e;
            if (p.Y > bottom - hw) { float dy = p.Y - (bottom - hw); e = hw - MathF.Sqrt(u * u + dy * dy); }
            else e = hw - MathF.Abs(u);
            if (e > best) { best = e; bu = u; bj = j; bBottom = bottom; }
        }
        if (best > 0f)
        {
            float lumenHalf = 2.2f;
            float fromAxis = 19f - best;
            if (fromAxis < lumenHalf) { s.Comp = Compartment.Space; s.Pas = 0.2f; return; }
            float eSurf = fromAxis - lumenHalf;
            // Paneth cells at the crypt base: bright eosinophilic apical granules.
            if (p.Y > bBottom - 45f && eSurf < 9f && Value(p.X * 0.18f, p.Y * 0.18f, Seed + 28) > 0.45f)
            {
                s.Comp = Compartment.Epithelium;
                float g = Smooth(0.45f, 0.7f, Value(p.X * 1.6f, p.Y * 1.6f, Seed + 29));
                s.E = 0.9f + 0.4f * g * p.Detail; s.H = 0.06f; s.Pas = 0.15f;
                return;
            }
            Enterocytes(ref p, eSurf + 1.8f, bu < 0 ? -1f : 1f, bj + 10000, true, ref s);
            return;
        }
        // Lamina propria between crypts.
        Stroma(p, 0.05f, 1f, 0.38f, 2.6f, Seed + 30, ref s, 0.25f);
        s.Col = 0.7f;
        Inflammatory(p, 10.5f, 0.5f, Seed + 31, ref s);
    }

    void SmoothMuscle(ref Px p, bool longCut, ref Stains s)
    {
        s.Comp = Compartment.Muscle;
        float det = p.Detail;
        if (longCut)
        {
            // Fibres running in the plane of the section: long spindle cells.
            float wy = p.Y + 6f * Perlin(p.X * 0.006f, p.Y * 0.01f, Seed + 32);
            s.E = 0.7f + 0.14f * (Value(p.X * 0.02f, wy * 0.35f, Seed + 33) - 0.5f) * det + 0.06f * (Value(p.X * 0.004f, wy * 0.03f, Seed + 34) - 0.5f);
            s.Col = 0.08f;
            float cleft = Smooth(0.06f, 0f, MathF.Abs(Perlin(p.X * 0.003f, wy * 0.03f, Seed + 35)));
            s.E *= 1f - 0.7f * cleft;
            if (cleft > 0.3f) s.Col = 0.9f;
            float w = Resolve(p, 2f);
            if (w > 0f)
            {
                Worley.Eval(p.X, wy, 12f, Seed + 36, 0.9f, out var c, 1.6f);
                if (U3(c.H) < 0.45f)
                {
                    Px q = p; q.Y = wy;
                    Nucleus(q, c.Cx, c.Cy, 7.5f, 6.5f, 1f, 0f, 1.2f * w, c.H, (U4(c.H) - 0.5f) * 4f, 0f, ref s);
                }
            }
            s.H += 0.14f * (1f - w);
            return;
        }
        // Fibres cut across: small rounded profiles with central nuclei and perinuclear halos.
        Worley.Eval(p.X, p.Y, 6.8f, Seed + 37, 0.9f, out var cc);
        s.E = 0.68f + 0.06f * (U(cc.H) - 0.5f);
        if (cc.Edge < 0.45f) s.E *= 1f - 0.4f * det;
        s.Col = 0.1f;
        float bundle = MathF.Abs(Perlin(p.X * 0.008f, p.Y * 0.01f, Seed + 38));
        if (bundle < 0.03f) { s.E *= 0.4f; s.Col = 0.9f; }
        float w2 = Resolve(p, 2f);
        if (w2 > 0f && U3(cc.H) < 0.3f)
        {
            if (cc.D1 < 3.4f) s.E *= 1f - 0.5f * det;
            Nucleus(p, cc.Cx, cc.Cy, 2.3f, 1.1f, 1f, 0f, 1.2f * w2, cc.H, 0f, 0f, ref s);
        }
        s.H += 0.08f * (1f - w2);
    }

    /// <summary>Lymphoid aggregate in the submucosa with a paler germinal centre.</summary>
    sealed class Aggregate : Feature
    {
        readonly float _cx, _cy, _rx, _ry; readonly uint _seed;
        public Aggregate(float cx, float cy, float rx, float ry, uint seed)
        {
            _cx = cx; _cy = cy; _rx = rx; _ry = ry; _seed = seed;
            MinX = cx - rx * 1.2f; MaxX = cx + rx * 1.2f; MinY = cy - ry * 1.2f; MaxY = cy + ry * 1.2f;
        }
        public override bool Shade(ref Px p, ref Stains s)
        {
            float nx = (p.X - _cx) / _rx, ny = (p.Y - _cy) / _ry;
            float r = MathF.Sqrt(nx * nx + ny * ny) * (1f + 0.15f * (Value(p.X * 0.01f, p.Y * 0.01f, _seed) - 0.5f));
            if (r > 1f) return false;
            s = default;
            s.Comp = Compartment.Lymphoid;
            s.E = 0.24f; s.Col = 0.3f;
            bool centre = r < 0.5f;
            float w = TissueModel.Resolve(p, 2.4f);
            if (w > 0f)
            {
                Worley.Eval(p.X, p.Y, centre ? 9f : 6.6f, _seed + 1, 0.95f, out var c);
                if (U3(c.H) < (centre ? 0.65f : 0.92f))
                {
                    float rad = centre ? 3.6f : 2.5f;
                    TissueModel.Nucleus(p, c.Cx, c.Cy, rad, 1.12f, 0.8f, 0.6f, (centre ? 0.95f : 1.45f) * w, c.H, (U4(c.H) - 0.5f) * 4f, centre ? 0.4f : 0f, ref s);
                }
                if (centre) s.E += 0.12f;
            }
            s.H += (centre ? 0.45f : 0.85f) * (1f - w);
            return true;
        }
    }

    /// <summary>A myenteric ganglion: a cluster of large neurons with vesicular nuclei.</summary>
    sealed class Ganglion : Feature
    {
        readonly float _cx, _cy, _r; readonly uint _seed;
        public Ganglion(float cx, float cy, float r, uint seed)
        {
            _cx = cx; _cy = cy; _r = r; _seed = seed;
            MinX = cx - r * 2f; MaxX = cx + r * 2f; MinY = cy - r; MaxY = cy + r;
        }
        public override bool Shade(ref Px p, ref Stains s)
        {
            float nx = (p.X - _cx) / (_r * 1.8f), ny = (p.Y - _cy) / (_r * 0.8f);
            if (nx * nx + ny * ny > 1f) return false;
            s = default;
            s.Comp = Compartment.Neural; s.E = 0.3f; s.Dab = 0.5f;
            Worley.Eval(p.X, p.Y, 26f, _seed + 1, 0.8f, out var c);
            if (c.D1 < 11f)
            {
                s.E = 0.62f; s.H = 0.12f * Smooth(0.6f, 0.8f, Value(p.X * 1.2f, p.Y * 1.2f, _seed + 2)) * p.Detail; s.Dab = 1.0f;
                float w = TissueModel.Resolve(p, 4f);
                if (w > 0f) TissueModel.Nucleus(p, c.Cx, c.Cy, 4.2f, 1.05f, 1f, 0f, 0.6f * w, c.H, 0f, 1f, ref s);
            }
            else TissueModel.Inflammatory(p, 9f, 0.35f, _seed + 3, ref s);
            return true;
        }
    }
}
