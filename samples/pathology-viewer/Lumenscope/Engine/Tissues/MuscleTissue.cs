using System;
using static Lumenscope.Engine.Noise;

namespace Lumenscope.Engine.Tissues;

/// <summary>Skeletal muscle: a transverse block of fascicles beside a longitudinal strip with cross-striations.</summary>
public sealed class MuscleTissue : TissueModel
{
    const float Split = 3700f;

    public MuscleTissue() : base(0x3C1Eu, 7600f, 4600f)
    {
        var rng = new Random(97);
        for (int i = 0; i < 16; i++)
        {
            float x = 300f + (float)rng.NextDouble() * 7000f, y = 300f + (float)rng.NextDouble() * 4000f;
            if (MathF.Abs(x - Split) < 200f) continue;
            bool art = rng.NextDouble() < 0.5;
            AddFeature(new Vessel(x, y, art ? 12f + (float)rng.NextDouble() * 10f : 16f + (float)rng.NextDouble() * 22f,
                art ? VesselKind.Artery : VesselKind.Vein, 1f + (float)rng.NextDouble() * 0.6f, (float)rng.NextDouble() * 3f, 0.7f, Seed + 50u + (uint)i));
        }
    }

    public override void Sample(ref Px p, out Stains s)
    {
        s = Glass();
        float edge = Blob(p.X, p.Y, 3800f, 2300f, 3600f, 2100f, Seed, 0.9f);
        if (edge < 0f) return;
        if (edge < 40f) { Stroma(p, 1f, 0.1f, 0.9f, 2.4f, Seed + 1, ref s, 0.35f); return; } // epimysium
        if (Features(ref p, ref s)) return;

        float split = Split + 120f * Perlin(p.Y * 0.0007f, 0.5f, Seed + 2);
        if (MathF.Abs(p.X - split) < 34f) { Stroma(p, 0.05f, 1f, 0.85f, 2.4f, Seed + 3, ref s, 0.3f); return; }
        if (p.X < split) Transverse(ref p, ref s);
        else Longitudinal(ref p, ref s);
    }

    void Transverse(ref Px p, ref Stains s)
    {
        // Fascicles: large warped Voronoi cells separated by perimysium.
        float fx = p.X + 70f * Perlin(p.X * 0.002f, p.Y * 0.002f, Seed + 4);
        float fy = p.Y + 70f * Perlin(p.X * 0.002f + 9f, p.Y * 0.002f, Seed + 5);
        Worley.Eval(fx, fy, 560f, Seed + 6, 0.9f, out var fas);
        float peri = 9f + 10f * Smooth(80f, 0f, fas.D3 - fas.D1);
        if (fas.Edge < peri)
        {
            Stroma(p, 0.6f, 0.8f, 0.8f, 2.4f, Seed + 7, ref s, 0.3f);
            if (fas.Edge < peri * 0.35f && fas.D3 - fas.D1 < 60f) { s.Comp = Compartment.Adipose; s.E = 0.02f; s.Col = 0f; s.H = 0f; }
            return;
        }
        // Fibres: polygonal profiles ~55 µm across.
        float wx = p.X + 4f * Perlin(p.X * 0.03f, p.Y * 0.03f, Seed + 8);
        float wy = p.Y + 4f * Perlin(p.X * 0.03f + 4f, p.Y * 0.03f, Seed + 9);
        Worley.Eval(wx, wy, 52f, Seed + 10, 0.85f, out var f);
        float soft = MathF.Max(0.35f, p.Size * 0.6f);
        float endo = 1.1f;
        s.Comp = Compartment.Muscle;
        if (f.Edge < endo + soft)
        {
            float k = Smooth(endo + soft, endo - soft, f.Edge);
            s.E = Lerp(0.78f, 0.18f, k); s.Col = Lerp(0.05f, 0.8f, k); s.Pas = 0.4f * k; s.Dab = 1.6f * k;
            // Capillaries at fibre corners.
            float w = Resolve(p, 2f);
            if (w > 0f)
            {
                Worley.Eval(p.X, p.Y, 11f, Seed + 22, 0.9f, out var rc);
                if (U3(rc.H) < 0.4f) RedCell(p, rc.Cx, rc.Cy, 2.6f, 0f, ref s);
            }
            return;
        }
        float tone = 0.74f + 0.12f * (U(f.H) - 0.5f) + 0.04f * (Value(wx * 0.4f, wy * 0.4f, Seed + 11) - 0.5f) * p.Detail;
        // Myofibril stippling (Cohnheim fields) at high power.
        float stip = Value(wx * 1.1f, wy * 1.1f, f.H & 1023u);
        s.E = tone * (1f - 0.12f * Smooth(0.55f, 0.8f, stip) * p.Detail);
        s.Pas = 0.25f + 0.2f * U3(f.H);
        // Peripheral nuclei just under the sarcolemma.
        float wN = Resolve(p, 2.2f);
        if (wN > 0f && f.Edge < 6f)
        {
            float a = MathF.Atan2(wy - f.Cy, wx - f.Cx);
            int sector = (int)MathF.Floor((a + MathF.PI) / (MathF.PI * 2f) * 7f);
            uint hs = Hash((int)(f.H & 0xFFFF), sector, Seed + 12);
            if (U(hs) < 0.32f)
            {
                float am = ((sector + 0.5f) / 7f) * MathF.PI * 2f - MathF.PI + (U2(hs) - 0.5f) * 0.5f;
                float rr = f.D1 + f.Edge - 3.6f; // close to the boundary along the current ray
                float nx = f.Cx + MathF.Cos(am) * rr, ny = f.Cy + MathF.Sin(am) * rr;
                Px q = p; q.X = wx; q.Y = wy;
                Nucleus(q, nx, ny, 3.6f, 2.1f, -MathF.Sin(am), MathF.Cos(am), 1.15f * wN, hs, (U3(hs) - 0.5f) * 4f, 0.1f, ref s);
            }
        }
        s.H += 0.05f * (1f - wN);
    }

    void Longitudinal(ref Px p, ref Stains s)
    {
        // Fibres run roughly horizontally with a gentle wave.
        float wave = 60f * Perlin(p.X * 0.0012f, 0.5f, Seed + 13) + 14f * Perlin(p.X * 0.006f, p.Y * 0.002f, Seed + 14);
        float yy = p.Y + wave;
        const float fw = 58f;
        int fi = (int)MathF.Floor(yy / fw);
        float local = yy - fi * fw;
        uint h = Hash(fi, 0, Seed + 15);
        float width = fw * (0.86f + 0.1f * U(h));
        float soft = MathF.Max(0.35f, p.Size * 0.6f);
        s.Comp = Compartment.Muscle;
        float distEdge = MathF.Min(local, width - local);
        if (local > width) distEdge = -(local - width);
        // Perimysial septa every few fibres.
        if (Hash(fi, 1, Seed + 16) % 6u == 0u && local > width - 1f)
        {
            Stroma(p, 1f, 0.05f, 0.8f, 2.4f, Seed + 17, ref s, 0.25f);
            return;
        }
        if (distEdge < 1.2f + soft)
        {
            float k = Smooth(1.2f + soft, 1.2f - soft, distEdge);
            s.E = Lerp(0.76f, 0.15f, k); s.Col = 0.7f * k; s.Pas = 0.4f * k; s.Dab = 1.5f * k;
            float w = Resolve(p, 2f);
            if (w > 0f && distEdge < 0.5f)
            {
                Worley.Eval(p.X, yy, 12f, Seed + 18, 0.9f, out var rc, 0.3f);
                if (U3(rc.H) < 0.3f) RedCell(p, rc.Cx, rc.Cy - wave, 2.5f, 0f, ref s);
            }
            return;
        }
        float tone = 0.73f + 0.12f * (U2(h) - 0.5f);
        // Cross-striations: A bands every 2.5 µm, visible only when the pixel is small enough.
        float sx = p.X + 0.8f * Perlin(yy * 0.05f, fi, Seed + 19) + fi * 0.37f;
        float phase = sx / 2.5f;
        float band = 0.5f + 0.5f * MathF.Cos(phase * MathF.PI * 2f);
        float vis = Smooth(1.1f, 0.35f, p.Size) * p.Detail;
        float zline = Smooth(0.92f, 1f, 0.5f - 0.5f * MathF.Cos(phase * MathF.PI * 2f)) * vis;
        s.E = tone * (1f + 0.22f * (band - 0.5f) * vis) * (1f - 0.04f * Value(p.X * 0.05f, yy * 0.3f, Seed + 20));
        s.H = 0.05f * zline;
        s.Pas = 0.25f + 0.15f * U3(h);
        // Elongated nuclei along the fibre margins.
        float wN = Resolve(p, 2.4f);
        if (wN > 0f && distEdge < 7f)
        {
            float slot = 34f;
            int sj = (int)MathF.Floor(p.X / slot);
            for (int dj = -1; dj <= 1; dj++)
            {
                uint hs = Hash(fi * 3 + (local < width * 0.5f ? 0 : 1), sj + dj, Seed + 21);
                if (U(hs) > 0.33f) continue;
                float nx = (sj + dj + 0.2f + 0.6f * U2(hs)) * slot;
                float ny = local < width * 0.5f ? 3.6f : width - 3.6f;
                Px q = p; q.Y = local;
                Nucleus(q, nx, ny, 2.4f, 4.5f, 1f, 0f, 1.1f * wN, hs, (U3(hs) - 0.5f) * 4f, 0f, ref s);
            }
        }
        s.H += 0.04f * (1f - wN);
    }
}
