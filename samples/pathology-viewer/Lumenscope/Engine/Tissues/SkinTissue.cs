using System;
using static Lumenscope.Engine.Noise;

namespace Lumenscope.Engine.Tissues;

/// <summary>Thin skin: basket-weave keratin, epidermis with rete ridges, papillary and reticular dermis, adnexa and subcutis.</summary>
public sealed class SkinTissue : TissueModel
{
    public SkinTissue() : base(0x5C17u, 8000f, 3400f)
    {
        var rng = new Random(4021);
        // Hair follicles running obliquely down from the surface, each with a sebaceous gland and an arrector pili.
        float x = 900f;
        int idx = 0;
        while (x < 7200f)
        {
            float top = Surface(x) + 40f;
            float lean = (float)(rng.NextDouble() * 0.5 - 0.1);
            float depth = 1500f + (float)rng.NextDouble() * 500f;
            float bx = x + lean * depth, by = Surface(x) + depth;
            uint fs = Seed + 1000u + (uint)idx * 37u;
            var f = new Follicle(x, top, bx, by, 0.9f + (float)rng.NextDouble() * 0.25f, fs);
            AddFeature(f);
            // Sebaceous lobules beside the upper third.
            float t = 0.22f + (float)rng.NextDouble() * 0.08f;
            float sx = x + (bx - x) * t, sy = top + (by - top) * t;
            float side = idx % 2 == 0 ? 1f : -1f;
            for (int k = 0; k < 3; k++)
            {
                float r = 70f + (float)rng.NextDouble() * 50f;
                AddFeature(new Sebaceous(sx + side * (80f + r * 0.8f) + (float)rng.NextDouble() * 40f,
                    sy + (k - 1) * 110f + (float)rng.NextDouble() * 30f, r, fs + (uint)k * 11u));
            }
            // Arrector pili from the follicle's middle up towards the junction.
            float mt = 0.45f;
            float ax0 = x + (bx - x) * mt + side * 60f, ay0 = top + (by - top) * mt;
            AddFeature(new Arrector(ax0, ay0, ax0 + side * 260f, Surface(ax0 + side * 260f) + 190f, fs + 99u));
            x += 900f + (float)rng.NextDouble() * 400f;
            idx++;
        }

        // Eccrine coils in the deep dermis.
        for (int i = 0; i < 9; i++)
        {
            float cx = 600f + (float)rng.NextDouble() * 6800f;
            float cy = 2000f + (float)rng.NextDouble() * 300f;
            int n = 9 + rng.Next(6);
            for (int k = 0; k < n; k++)
            {
                float a = (float)(rng.NextDouble() * Math.PI * 2), rr = (float)Math.Sqrt(rng.NextDouble()) * 95f;
                bool duct = rng.NextDouble() < 0.3;
                float outer = duct ? 15f : 18f + (float)rng.NextDouble() * 5f;
                var g = new Gland(cx + MathF.Cos(a) * rr, cy + MathF.Sin(a) * rr * 0.8f, outer, duct ? 3.5f : 6f,
                    Seed + 3000u + (uint)(i * 40 + k), 1f + (float)rng.NextDouble() * 0.6f, (float)(rng.NextDouble() * 3))
                {
                    Cyto = duct ? 0.58f : 0.36f, Chroma = duct ? 1.35f : 1.05f, NucR = 2.8f, CytoPas = duct ? 0.1f : 0.35f,
                    CytoDab = 0.75f, Basal = duct ? 0.5f : 0.65f
                };
                AddFeature(g);
            }
        }

        // Vessels: venules and small arteries through the dermis, larger pairs in the subcutis.
        for (int i = 0; i < 46; i++)
        {
            float vx = 500f + (float)rng.NextDouble() * 7000f;
            float vy = 800f + (float)rng.NextDouble() * 1400f;
            bool art = rng.NextDouble() < 0.25;
            float r = art ? 9f + (float)rng.NextDouble() * 10f : 10f + (float)rng.NextDouble() * 22f;
            AddFeature(new Vessel(vx, vy, r, art ? VesselKind.Artery : VesselKind.Venule, 1f + (float)rng.NextDouble() * 1.4f,
                (float)(rng.NextDouble() * 3.14), 0.4f + (float)rng.NextDouble() * 0.5f, Seed + 5000u + (uint)i));
        }
        for (int i = 0; i < 5; i++)
        {
            float vx = 1000f + i * 1400f + (float)rng.NextDouble() * 400f, vy = 2650f + (float)rng.NextDouble() * 200f;
            AddFeature(new Vessel(vx, vy, 38f, VesselKind.Artery, 1.2f, 0.3f, 0.6f, Seed + 6000u + (uint)i));
            AddFeature(new Vessel(vx + 150f, vy + 30f, 75f, VesselKind.Vein, 1.6f, 0.2f, 0.75f, Seed + 6100u + (uint)i));
        }
    }

    float Surface(float x) => 520f + 70f * Fbm(x * 0.0007f, 3.1f, 2, Seed) + 12f * Perlin(x * 0.012f, 1.7f, Seed + 1);

    float BasalDepth(float x)
    {
        float ph = x / 165f + 1.6f * Perlin(x * 0.0025f, 0.3f, Seed + 2);
        float ridge = 0.5f + 0.5f * MathF.Sin(ph * MathF.PI * 2f);
        ridge = ridge * ridge * (0.7f + 0.6f * Value(x * 0.004f, 0.5f, Seed + 12));
        return 64f + 80f * ridge + 8f * Perlin(x * 0.02f, 2.2f, Seed + 13);
    }

    public override void Sample(ref Px p, out Stains s)
    {
        s = Glass();
        float left = 380f + 80f * Perlin(p.Y * 0.004f, 5.5f, Seed + 3);
        float right = 7620f + 80f * Perlin(p.Y * 0.004f, 9.5f, Seed + 4);
        if (p.X < left || p.X > right) return;
        float bottom = 3080f + 110f * Fbm(p.X * 0.0011f, 7.7f, 3, Seed + 5);
        if (p.Y > bottom) return;
        float sy = Surface(p.X);
        float d = p.Y - sy;
        if (d < -34f) return;

        if (d < 0f)
        {
            // Stratum corneum: loose basket-weave lamellae.
            float top = -22f - 12f * Value(p.X * 0.012f, 1.3f, Seed + 6);
            if (d < top) return;
            float wv = MathF.Sin((d + 7f * Perlin(p.X * 0.025f, d * 0.06f, Seed + 7)) * 1.2f);
            float lam = Smooth(-0.3f, 0.6f, wv);
            float res = Smooth(4f, 1.4f, p.Size);
            lam = Lerp(0.5f, lam, res);
            float flake = Smooth(0.3f, 0.55f, Value(p.X * 0.018f, d * 0.15f, Seed + 8));
            s.E = 0.46f * lam * (0.45f + 0.55f * flake);
            s.H = 0.025f; s.Pas = 0.06f; s.Dab = 0.35f * lam; s.Comp = Compartment.Keratin;
            return;
        }

        float basal = BasalDepth(p.X);
        if (d < basal)
        {
            Epidermis(ref p, d, basal, ref s);
            return;
        }

        if (Features(ref p, ref s)) return;

        float dd = d - basal;
        float dermEnd = 2150f + 150f * Fbm(p.X * 0.0012f, 3.3f, 3, Seed + 20) - sy * 0.2f + 110f;
        if (p.Y > dermEnd + 120f * Perlin(p.X * 0.004f, p.Y * 0.004f, Seed + 21))
        {
            Subcutis(ref p, ref s);
            return;
        }
        if (dd < 1.3f) { s.E = 0.5f; s.Col = 0.8f; s.Pas = 0.9f; s.Comp = Compartment.Stroma; return; }

        float looseness = Smooth(150f, 50f, dd);
        Flow(0.06f, out float fx, out float fy);
        Stroma(p, fx, fy, Lerp(0.85f, 0.55f, looseness), Lerp(1f, 2.4f, looseness), Seed + 23, ref s, Lerp(0.35f, 0.65f, looseness));
        if (looseness > 0.2f) Inflammatory(p, 34f, 0.12f * looseness, Seed + 24, ref s);

        // Papillary capillaries.
        if (dd < 260f)
        {
            float w = Resolve(p, 3.4f);
            Worley.Eval(p.X, p.Y, 46f, Seed + 25, 0.9f, out var c);
            if (U3(c.H) < 0.22f && c.D1 < 7f)
            {
                if (c.D1 < 5.2f) { s.E = 0.08f; s.Comp = Compartment.Vascular; s.Col = 0f; if (w > 0) RedCell(p, c.Cx, c.Cy, 3.3f, 0f, ref s); }
                else { s.E = 0.5f; s.Pas = 0.5f; s.Col = 0.3f; s.Comp = Compartment.Vascular; }
            }
        }
    }

    void Epidermis(ref Px p, float d, float basal, ref Stains s)
    {
        s.Comp = Compartment.Epithelium;
        float dr = d / basal;
        float wx = p.X + 3f * Perlin(p.X * 0.05f, p.Y * 0.05f, Seed + 30);
        float yy = d + 1.15f * basal * (dr - 0.5f * dr * dr);
        Px q = p; q.X = wx; q.Y = yy + 2.5f * Perlin(p.X * 0.06f, p.Y * 0.06f, Seed + 31);
        Worley.Eval(q.X, q.Y, 11.5f, Seed + 32, 0.85f, out var c);

        float fine = Value(p.X * 0.8f, p.Y * 0.8f, Seed + 33);
        float det = p.Detail;
        s.E = 0.40f + 0.10f * (fine - 0.5f) * det;
        s.H = 0.03f;
        s.Dab = 0.5f;
        bool basalLayer = dr > 0.8f;
        if (basalLayer) { s.E = 0.34f; s.H += 0.07f; s.Dab = 0.75f; }

        // Pale intercellular spaces crossed by bridges in the spinous layer.
        if (dr > 0.12f && c.Edge < 0.9f)
        {
            float bridges = Smooth(0.62f, 0.8f, Value(p.X * 2.2f, p.Y * 2.2f, Seed + 34));
            float gap = (1f - c.Edge / 0.9f) * det;
            s.E *= 1f - 0.5f * gap * (1f - bridges);
            s.Dab += 0.35f * gap;
        }
        // Keratohyalin granules in the granular layer.
        if (dr < 0.16f)
        {
            float g = Smooth(0.66f, 0.8f, Value(p.X * 1.7f, p.Y * 1.7f, Seed + 35));
            s.H += Lerp(0.18f, 0.95f * g, det) * Smooth(0.16f, 0.06f, dr);
            s.E += 0.08f;
        }

        // Clear cells scattered in the basal layer.
        bool clear = basalLayer && U4(c.H) < 0.07f && c.D1 < 6f;
        if (clear) { s.E *= 0.35f; s.Dab *= 0.3f; }

        float w = Resolve(p, 3.2f);
        if (w > 0f)
        {
            float r, aspect, dx, dy, chroma = 1.1f;
            if (basalLayer) { r = 3.3f; aspect = 1.35f; dx = 0f; dy = 1f; chroma = 1.3f; }
            else if (dr < 0.2f) { r = 3.4f; aspect = 2.0f; dx = 1f; dy = 0f; chroma = 1.25f * Smooth(0.0f, 0.12f, dr); }
            else
            {
                r = 3.6f; aspect = 1.15f;
                float ax = U(c.H * 3u) - 0.5f, ay = U(c.H * 7u) - 0.5f; float n = 1f / MathF.Sqrt(ax * ax + ay * ay + 1e-4f);
                dx = ax * n; dy = ay * n;
            }
            float z = (U4(c.H * 11u) - 0.5f) * 5f;
            Nucleus(q, c.Cx, c.Cy, r, aspect, dx, dy, chroma * w * (clear ? 1.1f : 1f), c.H, z, 0.25f, ref s);
        }
        s.H += (basalLayer ? 0.32f : 0.2f) * (1f - w);
        if (d > basal - 1.2f) s.Pas += 0.8f;
    }

    void Subcutis(ref Px p, ref Stains s)
    {
        Worley.Eval(p.X, p.Y, 720f, Seed + 40, 0.8f, out var lob);
        if (lob.Edge < 22f + 10f * Perlin(p.X * 0.01f, p.Y * 0.01f, Seed + 41))
        {
            Flow(1.2f, out float fx, out float fy);
            Stroma(p, fx, fy, 0.75f, 1.2f, Seed + 43, ref s, 0.4f);
            return;
        }
        float wx = p.X + 9f * Perlin(p.X * 0.012f, p.Y * 0.012f, Seed + 44);
        float wy = p.Y + 9f * Perlin(p.X * 0.012f + 4f, p.Y * 0.012f, Seed + 45);
        Worley.Eval(wx, wy, 82f, Seed + 46, 0.85f, out var c);
        s.Comp = Compartment.Adipose;
        float mem = 1.1f + p.Size * 0.4f;
        if (c.Edge < mem)
        {
            float k = 1f - c.Edge / mem;
            s.E = 0.5f * k + 0.05f; s.Col = 0.5f; s.Pas = 0.12f * k;
            if (U3(c.H) < 0.22f)
            {
                float w = Resolve(p, 2f);
                if (w > 0f)
                {
                    float tx = c.C2y - c.Cy, ty = -(c.C2x - c.Cx); float n = 1f / MathF.Sqrt(tx * tx + ty * ty + 1e-4f);
                    float mx = (c.Cx + c.C2x) * 0.5f, my = (c.Cy + c.C2y) * 0.5f;
                    Px q = p; q.X = wx; q.Y = wy;
                    Nucleus(q, mx + tx * n * (U4(c.H) - 0.5f) * 30f, my + ty * n * (U4(c.H) - 0.5f) * 30f, 5f, 3.8f, tx * n, ty * n, 1.15f * w, c.H, 0f, 0f, ref s);
                }
            }
        }
        else s.E = 0.012f;
    }

    /// <summary>A hair follicle sectioned along its length.</summary>
    sealed class Follicle : Feature
    {
        readonly float _ax, _ay, _bx, _by, _len, _ux, _uy, _scale;
        readonly uint _seed;
        public Follicle(float ax, float ay, float bx, float by, float scale, uint seed)
        {
            _ax = ax; _ay = ay; _bx = bx; _by = by; _seed = seed; _scale = scale;
            float dx = bx - ax, dy = by - ay; _len = MathF.Sqrt(dx * dx + dy * dy); _ux = dx / _len; _uy = dy / _len;
            float r = 120f * scale;
            MinX = MathF.Min(ax, bx) - r; MaxX = MathF.Max(ax, bx) + r; MinY = MathF.Min(ay, by) - r - 60f; MaxY = MathF.Max(ay, by) + r;
        }

        public override bool Shade(ref Px p, ref Stains s)
        {
            float dx = p.X - _ax, dy = p.Y - _ay;
            float t = dx * _ux + dy * _uy;
            float perpS = -dx * _uy + dy * _ux;
            float wave = 26f * Perlin(t * 0.0022f, 0.5f, _seed) + 5f * Perlin(t * 0.012f, 1.5f, _seed);
            perpS -= wave;
            float perp = MathF.Abs(perpS);
            float k = _scale;
            // Bulb at the deep end.
            float bdx = p.X - (_bx + _ux * 10f), bdy = p.Y - (_by + _uy * 10f);
            float bd = MathF.Sqrt(bdx * bdx + bdy * bdy);
            float bulbR = 92f * k;
            if (t > _len - bulbR * 1.4f && bd < bulbR + 14f)
            {
                s = default;
                if (bd > bulbR) { s.E = 0.62f; s.Col = 0.95f; s.Comp = Compartment.Stroma; return true; }
                // Dermal papilla invaginating from below.
                float pdx = p.X - (_bx + _ux * 55f * k), pdy = p.Y - (_by + _uy * 55f * k);
                float pd = MathF.Sqrt(pdx * pdx + pdy * pdy * 1.6f);
                if (pd < 42f * k)
                {
                    s.E = 0.22f; s.Col = 0.8f; s.Comp = Compartment.Stroma; s.Pas = 0.2f;
                    TissueModel.Inflammatory(p, 14f, 0.45f, _seed + 7, ref s);
                    return true;
                }
                // Matrix: crowded basophilic cells.
                s.E = 0.3f; s.H = 0.12f; s.Comp = Compartment.Epithelium; s.Dab = 0.4f;
                float w = TissueModel.Resolve(p, 2.8f);
                if (w > 0f)
                {
                    Worley.Eval(p.X, p.Y, 8.2f, _seed + 9, 0.9f, out var c);
                    TissueModel.Nucleus(p, c.Cx, c.Cy, 3f, 1.25f, _ux, _uy, 1.35f * w, c.H, (U4(c.H) - 0.5f) * 4f, 0.1f, ref s);
                }
                s.H += 0.4f * (1f - w);
                return true;
            }
            if (t < -10f || t > _len) return false;
            float taper = (1f - 0.15f * (t / _len)) * (1f + 0.12f * Perlin(t * 0.006f, 2.5f, _seed + 1));
            float rShaft = 17f * k * taper, rIrs = 28f * k * taper, rOrs = 52f * k * taper, rCt = 66f * k * taper;
            if (t < 120f) { float open = Smooth(120f, 0f, t); rShaft *= 1f; rOrs += open * 30f; rCt += open * 30f; }
            if (perp > rCt) return false;
            s = default;
            float along = t;
            if (perp < rShaft)
            {
                s.Comp = Compartment.Keratin;
                float str = Value(along * 0.08f, perpS * 0.9f, _seed + 3);
                s.E = 0.62f + 0.18f * (str - 0.5f) * p.Detail;
                s.H = 0.06f; s.Dab = 0.2f;
                if (perp < 4.5f * k) s.E *= 0.55f; // medulla
                // pigment granules
                s.H += 0.35f * Smooth(0.75f, 0.9f, Value(along * 0.6f, perpS * 1.4f, _seed + 4)) * p.Detail;
                return true;
            }
            if (perp < rIrs)
            {
                s.Comp = Compartment.Epithelium;
                s.E = 0.88f + 0.12f * Value(along * 0.2f, perp, _seed + 5);
                s.Dab = 0.5f;
                float tri = Smooth(0.72f, 0.85f, Value(p.X * 1.3f, p.Y * 1.3f, _seed + 6)) * Smooth(_len * 0.5f, _len, t);
                s.E += tri * 0.5f * p.Detail;
                return true;
            }
            if (perp < rOrs)
            {
                s.Comp = Compartment.Epithelium;
                s.E = 0.24f; s.Pas = 0.55f; s.Dab = 0.65f; s.H = 0.03f;
                float w = TissueModel.Resolve(p, 3f);
                Px q = p; q.X = along; q.Y = perpS;
                Worley.Eval(along, perpS, 10.5f, _seed + 8, 0.85f, out var c);
                if (c.Edge < 0.7f) s.E += 0.12f;
                if (w > 0f) TissueModel.Nucleus(q, c.Cx, c.Cy, 3.2f, 1.2f, 1f, 0f, 1.1f * w, c.H, (U4(c.H) - 0.5f) * 4f, 0.15f, ref s);
                s.H += 0.18f * (1f - w);
                if (perp > rOrs - 1.6f) s.Pas += 0.9f; // glassy membrane
                return true;
            }
            // Connective tissue sheath.
            TissueModel.Stroma(p, _ux, _uy, 0.8f, 2.2f, _seed + 10, ref s, 0.6f);
            return true;
        }
    }

    sealed class Sebaceous : Feature
    {
        readonly float _cx, _cy, _r; readonly uint _seed;
        public Sebaceous(float cx, float cy, float r, uint seed)
        {
            _cx = cx; _cy = cy; _r = r; _seed = seed;
            MinX = cx - r - 8; MaxX = cx + r + 8; MinY = cy - r - 8; MaxY = cy + r + 8;
        }
        public override bool Shade(ref Px p, ref Stains s)
        {
            float dx = p.X - _cx, dy = p.Y - _cy;
            float rr = _r * (1f + (Value(p.X * 0.02f, p.Y * 0.02f, _seed) - 0.5f) * 0.25f);
            float d = MathF.Sqrt(dx * dx + dy * dy * 1.15f);
            if (d > rr + 3f) return false;
            s = default;
            if (d > rr) { s.E = 0.5f; s.Col = 0.9f; s.Pas = 0.5f; s.Comp = Compartment.Stroma; return true; }
            s.Comp = Compartment.Epithelium;
            Worley.Eval(p.X, p.Y, 15f, _seed + 2, 0.85f, out var c);
            bool basal = d > rr - 9f;
            float w = TissueModel.Resolve(p, 2.8f);
            if (basal)
            {
                s.E = 0.35f; s.H = 0.1f; s.Dab = 0.3f;
                if (w > 0f) TissueModel.Nucleus(p, c.Cx, c.Cy, 2.8f, 1.6f, dx / d, dy / d, 1.3f * w, c.H, 0f, 0f, ref s);
                s.H += 0.3f * (1f - w);
                return true;
            }
            // Mature sebocytes: foamy, multivacuolated cytoplasm with a central nucleus.
            float foam = Smooth(0.45f, 0.62f, Value(p.X * 0.75f, p.Y * 0.75f, _seed + 3));
            s.E = Lerp(0.2f, 0.06f + 0.2f * foam, p.Detail);
            if (c.Edge < 0.8f) s.E += 0.32f;
            s.Dab = 0.15f;
            if (w > 0f && c.D1 < 5f) TissueModel.Nucleus(p, c.Cx, c.Cy, 2.6f, 1.05f, 1f, 0f, 1.0f * w, c.H, 0f, 0f, ref s);
            s.H += 0.06f * (1f - w);
            return true;
        }
    }

    sealed class Arrector : Feature
    {
        readonly float _ax, _ay, _ux, _uy, _len; readonly uint _seed;
        public Arrector(float ax, float ay, float bx, float by, uint seed)
        {
            _ax = ax; _ay = ay; _seed = seed;
            float dx = bx - ax, dy = by - ay; _len = MathF.Sqrt(dx * dx + dy * dy); _ux = dx / _len; _uy = dy / _len;
            MinX = MathF.Min(ax, bx) - 20; MaxX = MathF.Max(ax, bx) + 20; MinY = MathF.Min(ay, by) - 20; MaxY = MathF.Max(ay, by) + 20;
        }
        public override bool Shade(ref Px p, ref Stains s)
        {
            float dx = p.X - _ax, dy = p.Y - _ay;
            float t = dx * _ux + dy * _uy;
            if (t < 0 || t > _len) return false;
            float perp = -dx * _uy + dy * _ux + 8f * Perlin(t * 0.01f, 0.2f, _seed);
            float half = 9f * (1f - 0.4f * MathF.Abs(t / _len - 0.5f));
            if (MathF.Abs(perp) > half) return false;
            s = default;
            s.Comp = Compartment.Muscle;
            s.E = 0.7f + 0.12f * Value(t * 0.3f, perp * 0.8f, _seed + 1) * p.Detail; s.Col = 0.1f;
            float w = TissueModel.Resolve(p, 1.8f);
            if (w > 0f)
            {
                Worley.Eval(t, perp, 9f, _seed + 2, 0.9f, out var c);
                Px q = p; q.X = t; q.Y = perp;
                if (U3(c.H) < 0.5f) TissueModel.Nucleus(q, c.Cx, c.Cy, 5f, 5f, 1f, 0f, 1.15f * w, c.H, 0f, 0f, ref s);
            }
            return true;
        }
    }
}
