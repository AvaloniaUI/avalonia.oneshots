using System;
using System.Collections.Generic;
using static Lumenscope.Engine.Noise;

namespace Lumenscope.Engine.Tissues;

/// <summary>Liver: lobules of radiating hepatocyte plates and sinusoids around central veins, portal tracts at the corners.</summary>
public sealed class LiverTissue : TissueModel
{
    const float LobuleSize = 900f;
    const float WarpAmp = 85f;

    public LiverTissue() : base(0x11E5u, 7600f, 5600f)
    {
        // Portal tracts sit at lobule corners: circumcentres of neighbouring lobule centres.
        var rng = new Random(77);
        int nx = (int)(Width / LobuleSize) + 2, ny = (int)(Height / LobuleSize) + 2;
        for (int j = -1; j < ny; j++)
        for (int i = -1; i < nx; i++)
        {
            var a = Centre(i, j); var b = Centre(i + 1, j); var c = Centre(i, j + 1); var d = Centre(i + 1, j + 1);
            TryPortal(a, b, c, rng, (uint)(i * 131 + j * 17));
            TryPortal(b, d, c, rng, (uint)(i * 131 + j * 17 + 7));
        }
    }

    (float X, float Y) Centre(int i, int j)
    {
        uint h = Hash(i, j, Seed + 1);
        float x = (i + 0.5f + (U(h) - 0.5f) * 0.75f) * LobuleSize;
        float y = (j + 0.5f + (U2(h) - 0.5f) * 0.75f) * LobuleSize;
        // Lobule centres live in warped space; map back to the world approximately.
        float wx = x, wy = y;
        for (int k = 0; k < 3; k++)
        {
            Warp(wx, wy, out float qx, out float qy);
            wx += x - qx; wy += y - qy;
        }
        return (wx, wy);
    }

    void Warp(float x, float y, out float qx, out float qy)
    {
        qx = x + WarpAmp * Perlin(x * 0.0016f, y * 0.0016f, Seed + 2);
        qy = y + WarpAmp * Perlin(x * 0.0016f + 7.3f, y * 0.0016f, Seed + 3);
    }

    void TryPortal((float X, float Y) a, (float X, float Y) b, (float X, float Y) c, Random rng, uint id)
    {
        float d = 2f * (a.X * (b.Y - c.Y) + b.X * (c.Y - a.Y) + c.X * (a.Y - b.Y));
        if (MathF.Abs(d) < 1e-3f) return;
        float a2 = a.X * a.X + a.Y * a.Y, b2 = b.X * b.X + b.Y * b.Y, c2 = c.X * c.X + c.Y * c.Y;
        float ux = (a2 * (b.Y - c.Y) + b2 * (c.Y - a.Y) + c2 * (a.Y - b.Y)) / d;
        float uy = (a2 * (c.X - b.X) + b2 * (a.X - c.X) + c2 * (b.X - a.X)) / d;
        if (rng.NextDouble() > 0.78) return;
        if (Blob(ux, uy, 3800f, 2800f, 3500f, 2550f, Seed) < 120f) return;
        AddFeature(new PortalTract(ux, uy, 115f + (float)rng.NextDouble() * 70f, Seed + 500u + id, rng));
    }

    public override void Sample(ref Px p, out Stains s)
    {
        s = Glass();
        float edge = Blob(p.X, p.Y, 3800f, 2800f, 3500f, 2550f, Seed);
        if (edge < 0f) return;
        if (edge < 14f)
        {
            // Glisson's capsule.
            Stroma(p, 0.8f, 0.6f, 0.8f, 2f, Seed + 9, ref s, 0.5f);
            return;
        }
        if (Features(ref p, ref s)) return;

        Warp(p.X, p.Y, out float wx, out float wy);
        Worley.Eval(wx, wy, LobuleSize, Seed + 1, 0.75f, out var lob);
        float rho = lob.D1;
        float cvR = 42f + 30f * U3(lob.H);
        float rx = wx - lob.Cx, ry = wy - lob.Cy;
        float rl = 1f / MathF.Max(0.01f, rho);
        float dirX = rx * rl, dirY = ry * rl;

        // Central vein.
        float cvEdge = cvR * (1f + 0.12f * (Value(p.X * 0.03f, p.Y * 0.03f, Seed + 4) - 0.5f));
        if (rho < cvEdge + 6f)
        {
            if (rho < cvEdge)
            {
                s.Comp = Compartment.Vascular; s.E = 0.04f;
                float w = Resolve(p, 3.4f);
                if (w > 0f)
                {
                    Worley.Eval(p.X, p.Y, 9f, Seed + 5, 0.9f, out var rc);
                    if (U3(rc.H) < 0.22f) RedCell(p, rc.Cx, rc.Cy, 3.4f, (U4(rc.H) - 0.5f) * 4f, ref s);
                }
                return;
            }
            s.E = 0.5f; s.Col = 0.85f; s.Pas = 0.3f; s.Comp = Compartment.Vascular;
            float w2 = Resolve(p, 2f);
            if (w2 > 0f)
            {
                Worley.Eval(p.X, p.Y, 20f, Seed + 6, 1f, out var ec);
                if (U3(ec.H) < 0.5f) Nucleus(p, ec.Cx, ec.Cy, 5f, 4f, -dirY, dirX, 1.2f * w2, ec.H, 0f, 0f, ref s);
            }
            return;
        }

        // Radiating plates: sinusoids are lines of constant angle, wobbling with radius,
        // with extra sinusoids splitting the plates further out.
        float theta = MathF.Atan2(ry, rx);
        const int cords = 26;
        float f = (theta / (MathF.PI * 2f) + 0.5f) * cords
                  + 0.55f * (Loop(theta, 1.7f, rho * 0.006f + (lob.H & 63), Seed + 7) - 0.5f) * 2f
                  + 0.25f * (Value(rho * 0.02f, theta * 0.5f + (lob.H & 31), Seed + 8) - 0.5f);
        float arc = MathF.PI * 2f * rho / cords;
        int k = (int)MathF.Floor(f);
        float fr = f - k;
        float dS = MathF.Min(fr, 1f - fr) * arc;
        float split = 210f + 170f * U(Hash(k, (int)(lob.H & 0xFFFF), Seed + 9));
        if (rho > split) dS = MathF.Min(dS, MathF.Abs(fr - 0.5f) * arc);
        float sw = 2.6f + 2.2f * Value(p.X * 0.05f, p.Y * 0.05f, Seed + 10) + MathF.Min(2f, rho * 0.004f);
        float zone = Smooth(cvR, 430f, rho); // 0 near the central vein, 1 towards portal tracts

        if (dS < sw)
        {
            s.Comp = Compartment.Vascular;
            s.E = 0.06f; s.Col = 0.2f; s.Pas = 0.05f;
            float w = Resolve(p, 3f);
            if (w > 0f)
            {
                Worley.Eval(p.X, p.Y, 11f, Seed + 11, 0.9f, out var rc);
                if (U3(rc.H) < 0.2f) RedCell(p, rc.Cx, rc.Cy, 3.3f, (U4(rc.H) - 0.5f) * 4f, ref s);
                Worley.Eval(p.X, p.Y, 34f, Seed + 12, 1f, out var kc);
                if (U3(kc.H) < 0.55f) Nucleus(p, kc.Cx, kc.Cy, 4.6f, 3.4f, dirX, dirY, 1.2f * w, kc.H, 0f, 0f, ref s);
            }
            s.E += 0.05f * (1f - w);
            return;
        }

        // Hepatocytes.
        s.Comp = Compartment.Parenchyma;
        Worley.Eval(wx, wy, 21f, Seed + 13, 0.8f, out var c);
        float det = p.Detail;
        float gran = Value(p.X * 1.15f, p.Y * 1.15f, Seed + 14);
        float coarse = Value(p.X * 0.25f, p.Y * 0.25f, Seed + 15);
        s.E = 0.64f + 0.16f * (gran - 0.5f) * det + 0.08f * (coarse - 0.5f) - 0.06f * zone;
        s.Pas = (0.35f + 0.55f * zone) * (0.55f + 0.7f * coarse) * (0.8f + 0.4f * gran * det);
        s.H = 0.05f + 0.03f * gran * det;
        s.Col = 0f;
        // Occasional clear glycogen pockets
        float vac = Smooth(0.78f, 0.86f, Value(p.X * 0.35f, p.Y * 0.35f, Seed + 16)) * zone * det;
        s.E *= 1f - 0.5f * vac;
        if (c.Edge < 0.55f + p.Size * 0.3f) { s.E += 0.14f; s.Pas += 0.15f; }
        // Bile canaliculi: tiny lumens between cells.
        if (c.Edge < 0.6f && Value(p.X * 0.4f, p.Y * 0.4f, Seed + 17) > 0.8f) { s.E *= 0.4f; s.Dab += 0.2f; }

        float wN = Resolve(p, 4f);
        if (wN > 0f)
        {
            float z = (U4(c.H) - 0.5f) * 5f;
            float r = 4.0f + 0.9f * U2(c.H * 3u);
            float ax = U(c.H * 5u) - 0.5f, ay = U(c.H * 9u) - 0.5f; float n = 1f / MathF.Sqrt(ax * ax + ay * ay + 1e-4f);
            float before = s.H;
            float cov;
            if (U3(c.H) < 0.13f)
            {
                cov = Nucleus(p, c.Cx - ax * n * 4.6f, c.Cy - ay * n * 4.6f, r * 0.9f, 1.05f, ax * n, ay * n, 0.82f * wN, c.H, z, 1f, ref s);
                cov = MathF.Max(cov, Nucleus(p, c.Cx + ax * n * 4.6f, c.Cy + ay * n * 4.6f, r * 0.9f, 1.05f, ax * n, ay * n, 0.82f * wN, c.H * 7u, z, 1f, ref s));
            }
            else cov = Nucleus(p, c.Cx, c.Cy, r, 1.06f, ax * n, ay * n, 0.78f * wN, c.H, z, 1f, ref s);
            if (cov > 0f)
            {
                s.Pas *= 1f - cov * 0.8f;
                if (U(c.H * 13u) < 0.16f) s.Dab += 1.25f * cov;
            }
            if (s.H < before) s.H = before;
        }
        s.H += 0.1f * (1f - wN);
    }

    /// <summary>Portal tract: collagenous stroma with a portal vein, hepatic artery, bile duct and lymphocytes.</summary>
    sealed class PortalTract : Feature
    {
        readonly float _cx, _cy, _r; readonly uint _seed;
        readonly List<Feature> _parts = new();
        public PortalTract(float cx, float cy, float r, uint seed, Random rng)
        {
            _cx = cx; _cy = cy; _r = r; _seed = seed;
            MinX = cx - r * 1.4f; MaxX = cx + r * 1.4f; MinY = cy - r * 1.4f; MaxY = cy + r * 1.4f;
            float a = (float)(rng.NextDouble() * Math.PI * 2);
            float pvR = r * (0.32f + 0.1f * (float)rng.NextDouble());
            _parts.Add(new Vessel(cx + MathF.Cos(a) * r * 0.22f, cy + MathF.Sin(a) * r * 0.22f, pvR, VesselKind.Vein, 1.3f + (float)rng.NextDouble() * 0.5f, a, 0.35f, seed + 1));
            float a2 = a + 2.2f;
            _parts.Add(new Vessel(cx + MathF.Cos(a2) * r * 0.5f, cy + MathF.Sin(a2) * r * 0.5f, 7f + (float)rng.NextDouble() * 4f, VesselKind.Artery, 1.1f, a2, 0.4f, seed + 2));
            float a3 = a - 2.0f;
            _parts.Add(new Gland(cx + MathF.Cos(a3) * r * 0.52f, cy + MathF.Sin(a3) * r * 0.52f, 19f + (float)rng.NextDouble() * 5f, 5.5f, seed + 3, 1.1f, a3)
            {
                Cyto = 0.48f, Chroma = 1.3f, NucR = 3.1f, CytoDab = 0.85f, CytoPas = 0.15f, Basal = 0.55f
            });
            if (rng.NextDouble() < 0.5)
                _parts.Add(new Gland(cx + MathF.Cos(a3 + 0.7f) * r * 0.62f, cy + MathF.Sin(a3 + 0.7f) * r * 0.62f, 15f, 4f, seed + 4, 1.4f, a3)
                { Cyto = 0.5f, Chroma = 1.3f, NucR = 2.9f, CytoDab = 0.85f, Basal = 0.55f });
        }

        public override bool Shade(ref Px p, ref Stains s)
        {
            float dx = p.X - _cx, dy = p.Y - _cy;
            float d = MathF.Sqrt(dx * dx + dy * dy);
            float rb = _r * (1f + 0.22f * (Value(p.X * 0.012f, p.Y * 0.012f, _seed) - 0.5f) + 0.06f * (Value(p.X * 0.05f, p.Y * 0.05f, _seed + 1) - 0.5f));
            if (d > rb) return false;
            for (int i = 0; i < _parts.Count; i++)
                if (_parts[i].Shade(ref p, ref s)) return true;
            s = default;
            TissueModel.Stroma(p, 0.6f, 0.8f, 0.72f, 2.4f, _seed + 5, ref s, 0.35f);
            TissueModel.Inflammatory(p, 15f, 0.28f + 0.2f * Smooth(rb, rb * 0.4f, d), _seed + 6, ref s);
            return true;
        }
    }
}
