using System;
using static Lumenscope.Engine.Noise;

namespace Lumenscope.Engine.Tissues;

/// <summary>Renal cortex: capsule, glomeruli, proximal and distal tubules, medullary rays and interlobular vessels.</summary>
public sealed class KidneyTissue : TissueModel
{
    public KidneyTissue() : base(0x4B1Du, 7600f, 5000f)
    {
        var rng = new Random(9091);
        const float spacing = 470f;
        for (float y = 420f; y < 4700f; y += spacing)
        for (float x = 300f; x < 7400f; x += spacing)
        {
            float gx = x + ((float)rng.NextDouble() - 0.5f) * spacing * 0.8f;
            float gy = y + ((float)rng.NextDouble() - 0.5f) * spacing * 0.8f;
            if (rng.NextDouble() > 0.78) continue;
            if (Ray(gx, gy) > 0.3f) continue;
            if (Outline(gx, gy) < 180f || gy - Capsule(gx) < 200f) continue;
            AddFeature(new Glomerulus(gx, gy, 86f + (float)rng.NextDouble() * 26f, Seed + 1000u + (uint)(x * 7 + y), rng));
        }
        for (int i = 0; i < 16; i++)
        {
            float x = 500f + (float)rng.NextDouble() * 6600f, y = 900f + (float)rng.NextDouble() * 3600f;
            if (Ray(x, y) > 0.2f) continue;
            bool art = rng.NextDouble() < 0.5;
            AddFeature(new Vessel(x, y, art ? 16f + (float)rng.NextDouble() * 10f : 22f + (float)rng.NextDouble() * 30f,
                art ? VesselKind.Artery : VesselKind.Vein, 1f + (float)rng.NextDouble() * 0.9f, (float)rng.NextDouble() * 3f, 0.6f, Seed + 300u + (uint)i));
        }
        // Arcuate vessels along the deep edge.
        for (int i = 0; i < 4; i++)
        {
            float x = 1200f + i * 1700f;
            AddFeature(new Vessel(x, 4500f, 70f, VesselKind.Artery, 1.5f, 0.1f, 0.5f, Seed + 400u + (uint)i));
            AddFeature(new Vessel(x + 230f, 4540f, 120f, VesselKind.Vein, 2f, 0.05f, 0.7f, Seed + 410u + (uint)i));
        }
    }

    float Capsule(float x) => 330f + 60f * Fbm(x * 0.0008f, 1.5f, 2, Seed + 1);
    float Outline(float x, float y) => Blob(x, y, 3800f, 2700f, 3700f, 2650f, Seed + 2, 0.7f);

    float Ray(float x, float y)
    {
        float xw = x + 120f * Perlin(y * 0.0007f, x * 0.0004f, Seed + 3);
        float period = 1050f;
        float k = MathF.Round(xw / period);
        float off = MathF.Abs(xw - (k * period + 380f));
        float half = 150f + 40f * Perlin(y * 0.002f, k, Seed + 4);
        return Smooth(half + 30f, half - 30f, off) * Smooth(Capsule(x) + 260f, Capsule(x) + 500f, y);
    }

    public override void Sample(ref Px p, out Stains s)
    {
        s = Glass();
        float cap = Capsule(p.X);
        if (p.Y < cap - 2f || Outline(p.X, p.Y) < 0f) return;
        if (p.Y < cap + 46f)
        {
            Stroma(p, 1f, 0.03f, 0.9f, 2.6f, Seed + 5, ref s, 0.5f);
            if (p.Y < cap + 3f) s.E *= 0.8f;
            return;
        }
        if (Features(ref p, ref s)) return;

        bool ray = Ray(p.X, p.Y) > 0.5f;
        float wx = p.X + 8f * Perlin(p.X * 0.012f, p.Y * 0.012f, Seed + 6);
        float wy = p.Y + 8f * Perlin(p.X * 0.012f + 4.4f, p.Y * 0.012f, Seed + 7);
        Cell c;
        if (ray) Worley.Eval(wx, wy, 40f, Seed + 8, 0.75f, out c, 0.3f);
        else Worley.Eval(wx, wy, 47f, Seed + 9, 0.92f, out c);

        float inter = 1.6f + 1.4f * Value(p.X * 0.03f, p.Y * 0.03f, Seed + 10) + 3f * Smooth(25f, 0f, c.D3 - c.D1);
        if (c.Edge < inter)
        {
            // Interstitium: thin collagen, peritubular capillaries.
            s.Comp = Compartment.Stroma;
            s.E = 0.3f; s.Col = 0.85f; s.H = 0.04f; s.Pas = c.Edge > inter - 0.9f ? 1.05f : 0.15f;
            float w = Resolve(p, 3f);
            if (w > 0f)
            {
                Worley.Eval(p.X, p.Y, 13f, Seed + 11, 0.9f, out var rc);
                if (U3(rc.H) < 0.25f) RedCell(p, rc.Cx, rc.Cy, 3.1f, 0f, ref s);
                Worley.Eval(p.X, p.Y, 24f, Seed + 12, 1f, out var nc);
                if (U3(nc.H) < 0.35f)
                {
                    float jx = c.C2x - c.Cx, jy = c.C2y - c.Cy; float jl = 1f / MathF.Max(0.001f, MathF.Sqrt(jx * jx + jy * jy));
                    Nucleus(p, nc.Cx, nc.Cy, 4.2f, 3f, -jy * jl, jx * jl, 1.2f * w, nc.H, 0f, 0f, ref s);
                }
            }
            return;
        }

        bool proximal = U3(c.H) < 0.64f;
        float R = c.D1 + c.Edge;
        float t = c.D1 / R;
        float lumen = proximal ? 0.2f + 0.06f * U4(c.H) : 0.4f + 0.08f * U4(c.H);
        float rx = p.X - c.Cx, ry = p.Y - c.Cy; float rl = 1f / MathF.Max(0.01f, MathF.Sqrt(rx * rx + ry * ry));
        if (t < lumen)
        {
            s.Comp = Compartment.Space;
            s.E = proximal ? 0.05f : 0.02f;
            return;
        }
        s.Comp = Compartment.Epithelium;
        float det = p.Detail;
        float gran = Value(p.X * 1.2f, p.Y * 1.2f, Seed + 13);
        if (proximal)
        {
            s.E = 0.8f + 0.18f * (gran - 0.5f) * det;
            s.Dab = 0.9f; s.Pas = 0.15f;
            float bb = (t - lumen) * R;
            if (bb < 2.2f) { s.Pas = 1.25f; s.E = 0.48f + 0.2f * gran * det; s.Dab = 1.1f; }
            // basal striations
            s.E *= 1f - 0.12f * Smooth(0.75f, 0.95f, t) * Value(rx * rl * 40f + p.X * 0.6f, ry * rl * 40f, Seed + 14) * det;
        }
        else
        {
            s.E = 0.5f + 0.12f * (gran - 0.5f) * det;
            s.Dab = 0.12f; s.Pas = 0.08f;
        }
        s.H = 0.04f;

        // Nuclei: placed around the tubule by angular sector.
        int n = proximal ? 7 : 10;
        float th = MathF.Atan2(ry, rx);
        float off = U(c.H * 17u);
        float f = (th / (MathF.PI * 2f) + 0.5f) * n + off * n;
        int k = (int)MathF.Floor(f);
        float fr = f - k;
        float arcW = MathF.Min(fr, 1f - fr) * MathF.PI * 2f * c.D1 / n;
        if (arcW < 0.45f && !proximal) s.E += 0.1f;
        float w2 = Resolve(p, 3.2f);
        if (w2 > 0f && !ray || w2 > 0f && U(Hash(k, 3, c.H)) < 0.7f)
        {
            uint hk = Hash(k, (int)(c.H & 0xFFF), Seed + 15);
            if (U(hk) < (proximal ? 0.75f : 0.92f))
            {
                float a0 = ((k + 0.5f) / n - off - 0.5f) * MathF.PI * 2f;
                float rr = R * (proximal ? 0.68f : 0.62f) + (U2(hk) - 0.5f) * 2f;
                float ncx = c.Cx + MathF.Cos(a0) * rr, ncy = c.Cy + MathF.Sin(a0) * rr;
                Nucleus(p, ncx, ncy, proximal ? 3.6f : 3.1f, 1.15f, MathF.Cos(a0), MathF.Sin(a0), (proximal ? 1.0f : 1.25f) * w2, hk, (U3(hk) - 0.5f) * 4f, proximal ? 0.6f : 0.2f, ref s);
            }
        }
        s.H += (proximal ? 0.12f : 0.2f) * (1f - w2);
    }

    /// <summary>A glomerulus: lobulated capillary tuft, Bowman's space and capsule.</summary>
    sealed class Glomerulus : Feature
    {
        readonly float _cx, _cy, _r, _space, _tx, _ty; readonly uint _seed;
        public Glomerulus(float cx, float cy, float r, uint seed, Random rng)
        {
            _cx = cx; _cy = cy; _r = r; _seed = seed;
            _space = 5f + (float)rng.NextDouble() * 6f;
            float a = (float)(rng.NextDouble() * Math.PI * 2);
            _tx = cx + MathF.Cos(a) * _space * 0.55f; _ty = cy + MathF.Sin(a) * _space * 0.55f;
            float ext = r + _space + 8f;
            MinX = cx - ext; MaxX = cx + ext; MinY = cy - ext; MaxY = cy + ext;
        }

        public override bool Shade(ref Px p, ref Stains s)
        {
            float dx = p.X - _cx, dy = p.Y - _cy;
            float dc = MathF.Sqrt(dx * dx + dy * dy);
            float outer = _r + _space;
            if (dc > outer + 4.5f) return false;
            s = default;
            if (dc > outer)
            {
                // Parietal epithelium and capsule.
                s.Comp = Compartment.Glomerulus; s.E = 0.45f; s.Col = 0.6f; s.Pas = 1.1f;
                float w = TissueModel.Resolve(p, 1.8f);
                if (w > 0f)
                {
                    Worley.Eval(p.X, p.Y, 16f, _seed + 1, 1f, out var c);
                    if (U3(c.H) < 0.5f) TissueModel.Nucleus(p, c.Cx, c.Cy, 4f, 3.4f, -dy / dc, dx / dc, 1.2f * w, c.H, 0f, 0f, ref s);
                }
                return true;
            }
            float tx = p.X - _tx, ty = p.Y - _ty;
            float dt = MathF.Sqrt(tx * tx + ty * ty);
            float rt = _r * (1f + 0.09f * (Value(p.X * 0.035f, p.Y * 0.035f, _seed + 2) - 0.5f) * 2f);
            Worley.Eval(p.X, p.Y, 56f, _seed + 3, 0.9f, out var lob);
            bool cleft = lob.Edge < 0.8f + p.Size * 0.3f && dt > _r * 0.45f;
            if (dt > rt || cleft)
            {
                s.Comp = Compartment.Space;
                return true;
            }
            s.Comp = Compartment.Glomerulus;
            Worley.Eval(p.X, p.Y, 9.5f, _seed + 4, 0.9f, out var loop);
            float lr = 1.5f + 1.3f * U(loop.H);
            float det = p.Detail;
            if (loop.D1 < lr)
            {
                s.E = 0.14f; s.Comp = Compartment.Vascular;
                if (U3(loop.H) < 0.5f) TissueModel.RedCell(p, loop.Cx, loop.Cy, 2.9f, 0f, ref s);
                return true;
            }
            if (loop.D1 < lr + 0.8f + p.Size * 0.3f) { s.Pas = 1.35f; s.E = 0.55f; return true; } // basement membrane
            s.E = 0.58f + 0.1f * (Value(p.X * 0.9f, p.Y * 0.9f, _seed + 5) - 0.5f) * det;
            s.Pas = 0.65f; s.Col = 0.1f; s.Dab = 0.1f;
            float w2 = TissueModel.Resolve(p, 2.4f);
            if (w2 > 0f)
            {
                Worley.Eval(p.X, p.Y, 6.5f, _seed + 6, 0.95f, out var nc);
                if (U3(nc.H) < 0.62f && nc.D1 + 0.5f < loop.D1 + 3f)
                    TissueModel.Nucleus(p, nc.Cx, nc.Cy, 2.5f, 1.15f, 0.6f, 0.8f, 1.4f * w2, nc.H, (U4(nc.H) - 0.5f) * 4f, 0f, ref s);
            }
            s.H += 0.42f * (1f - w2);
            return true;
        }
    }
}
