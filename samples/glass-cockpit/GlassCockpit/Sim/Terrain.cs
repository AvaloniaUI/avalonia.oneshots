using System;
using System.Collections.Generic;

namespace GlassCockpit.Sim;

/// <summary>
/// A procedurally generated 240 NM square of fictional landscape: sea to the west and south,
/// a coastal plain, rolling hills and a mountain chain. Everything is derived from a hash-based
/// value noise, so the world is identical on every run and needs no data files.
/// </summary>
public sealed class Terrain
{
    public const int N = 320;
    public const double World = 240.0;
    public const double Cell = World / (N - 1);
    public const double InvCell = (N - 1) / World;

    /// <summary>Elevation in feet, row-major, row 0 = south edge. Negative values are sea bed.</summary>
    public readonly float[] H = new float[N * N];

    /// <summary>Precomputed hill shading, 128 = flat, brighter = facing the north-west light.</summary>
    public readonly byte[] Shade = new byte[N * N];

    /// <summary>River polylines as x0,y0,x1,y1,... in world NM.</summary>
    public readonly List<double[]> Rivers = new();

    public Terrain(NavData nav)
    {
        Generate();
        foreach (var a in nav.Airports) SnapToCoast(a);
        nav.PlaceCentrelineFixes();
        foreach (var a in nav.Airports) Flatten(a);
        TraceRivers();
        ComputeShade();
    }

    static float Hash(int x, int y)
    {
        uint h = unchecked((uint)(x * 374761393 + y * 668265263));
        h = (h ^ (h >> 13)) * 1274126177u;
        return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
    }

    static float VNoise(float x, float y)
    {
        int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y);
        float fx = x - xi, fy = y - yi;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        float a = Hash(xi, yi), b = Hash(xi + 1, yi), c = Hash(xi, yi + 1), d = Hash(xi + 1, yi + 1);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }

    static float Fbm(float x, float y, int octaves)
    {
        float amp = 0.5f, sum = 0f, norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum += amp * VNoise(x, y);
            norm += amp;
            x = x * 2.03f + 17.1f;
            y = y * 2.03f + 9.7f;
            amp *= 0.5f;
        }
        return sum / norm;
    }

    static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    void Generate()
    {
        for (int iy = 0; iy < N; iy++)
        {
            float v = (float)(iy * Cell);
            for (int ix = 0; ix < N; ix++)
            {
                float u = (float)(ix * Cell);

                // Domain warp so coastlines and ridges meander instead of following the grid.
                float wx = u + 16f * (Fbm(u * 0.021f + 31.7f, v * 0.021f + 5.3f, 2) - 0.5f);
                float wy = v + 16f * (Fbm(u * 0.021f - 12.1f, v * 0.021f + 47.9f, 2) - 0.5f);

                float westCoast = 44f + 13f * MathF.Sin(v * 0.031f + 1.2f) + 20f * (Fbm(u * 0.03f + 80f, v * 0.03f, 3) - 0.5f);
                float southCoast = 14f + 8f * MathF.Sin(u * 0.027f);
                float inland = MathF.Min(wx - westCoast, (wy - southCoast) * 1.3f);

                float baseN = Fbm(wx * 0.035f, wy * 0.035f, 5);
                float hills = 120f + 2600f * baseN * baseN;

                float ridgeX = 178f - 0.16f * (wy - 120f);
                float mask = Smooth(1f - MathF.Abs(wx - ridgeX) / 48f);
                float r = Fbm(wx * 0.05f + 9f, wy * 0.05f + 3f, 5);
                r = 1f - MathF.Abs(2f * r - 1f);
                r *= r;
                float mountains = mask * (1700f + 12500f * r * (0.5f + 0.5f * baseN));

                float e;
                if (inland > 0f)
                {
                    float ramp = Math.Clamp(inland / 16f, 0f, 1f);
                    ramp *= 2f - ramp;
                    e = 12f + (hills + mountains) * ramp;
                }
                else
                {
                    e = inland * 130f - 15f;
                }
                H[iy * N + ix] = e;
            }
        }
    }

    /// <summary>Moves a coastal airport to sit a few miles inland of the generated shoreline.</summary>
    void SnapToCoast(Waypoint a)
    {
        if (a.Coast == 'W')
        {
            for (double x = 6; x < World / 2; x += Cell)
                if (Sample(x, a.Y) > 0f && Sample(x + 2, a.Y) > 0f && Sample(x + 4, a.Y) > 0f)
                {
                    a.X = x + 5.5;
                    return;
                }
        }
        else if (a.Coast == 'S')
        {
            for (double y = 4; y < World / 2; y += Cell)
                if (Sample(a.X, y) > 0f && Sample(a.X, y + 2) > 0f && Sample(a.X, y + 4) > 0f)
                {
                    a.Y = y + 5.5;
                    return;
                }
        }
    }

    /// <summary>Levels the ground around an airport so its runway sits at the published elevation.</summary>
    void Flatten(Waypoint a)
    {
        int cx = (int)(a.X * InvCell), cy = (int)(a.Y * InvCell);
        int rad = (int)(10 * InvCell) + 1;
        for (int iy = Math.Max(0, cy - rad); iy <= Math.Min(N - 1, cy + rad); iy++)
        for (int ix = Math.Max(0, cx - rad); ix <= Math.Min(N - 1, cx + rad); ix++)
        {
            double d = Geo.Dist(ix * Cell, iy * Cell, a.X, a.Y);
            float w = 1f - Smooth((float)((d - 3.2) / 6.5));
            if (w <= 0f) continue;
            int i = iy * N + ix;
            // Keep open water open beyond the immediate airfield so coastal airports stay coastal.
            if (H[i] < 0f && d > 3.4) continue;
            H[i] += ((float)a.Elev - H[i]) * w;
        }
    }

    void TraceRivers()
    {
        // Sources: evenly spaced probes that land on mid-altitude slopes.
        for (int k = 0; k < 40 && Rivers.Count < 9; k++)
        {
            double sx = 96 + Hash(k * 7 + 3, 11) * 120;
            double sy = 26 + Hash(k * 13 + 5, 29) * 190;
            float e0 = Sample(sx, sy);
            if (e0 < 1400 || e0 > 6500) continue;

            var pts = new List<double> { sx, sy };
            double x = sx, y = sy, pdx = -1, pdy = 0;
            bool reachedSea = false;
            for (int step = 0; step < 520; step++)
            {
                const double h = 0.9;
                double gx = Sample(x + h, y) - Sample(x - h, y);
                double gy = Sample(x, y + h) - Sample(x, y - h);
                double len = Math.Sqrt(gx * gx + gy * gy);
                double dx, dy;
                if (len > 1e-3)
                {
                    dx = -gx / len;
                    dy = -gy / len;
                }
                else
                {
                    dx = pdx;
                    dy = pdy;
                }
                // Momentum plus a gentle pull towards the western sea carries water across flats.
                dx = dx * 0.62 + pdx * 0.3 - 0.16;
                dy = dy * 0.62 + pdy * 0.3;
                len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1e-6) break;
                dx /= len;
                dy /= len;
                x += dx * 0.55;
                y += dy * 0.55;
                pdx = dx;
                pdy = dy;
                if (x < 1 || y < 1 || x > World - 1 || y > World - 1) break;
                pts.Add(x);
                pts.Add(y);
                if (Sample(x, y) <= 0f)
                {
                    reachedSea = true;
                    break;
                }
            }
            if (pts.Count / 2 * 0.55 < 22 && !reachedSea) continue;
            Rivers.Add(pts.ToArray());

            // Carve a shallow valley so the river reads on the shaded relief.
            for (int i = 0; i < pts.Count; i += 2)
            {
                int ix = (int)(pts[i] * InvCell), iy = (int)(pts[i + 1] * InvCell);
                if (ix < 1 || iy < 1 || ix >= N - 1 || iy >= N - 1) continue;
                int c = iy * N + ix;
                if (H[c] > 40f) H[c] -= MathF.Min(90f, H[c] * 0.06f);
            }
        }
    }

    void ComputeShade()
    {
        float k = 1f / (float)(2 * Cell * Geo.FtPerNm);
        for (int iy = 0; iy < N; iy++)
        for (int ix = 0; ix < N; ix++)
        {
            int i = iy * N + ix;
            if (H[i] <= 0f || ix == 0 || iy == 0 || ix == N - 1 || iy == N - 1)
            {
                Shade[i] = 128;
                continue;
            }
            float dzdx = (MathF.Max(H[i + 1], 0f) - MathF.Max(H[i - 1], 0f)) * k;
            float dzdy = (MathF.Max(H[i + N], 0f) - MathF.Max(H[i - N], 0f)) * k;
            float s = 128f + Math.Clamp(300f * (dzdx - dzdy), -78f, 110f);
            Shade[i] = (byte)s;
        }
    }

    /// <summary>Bilinear elevation in feet; open sea outside the world.</summary>
    public float Sample(double x, double y)
    {
        double gx = x * InvCell, gy = y * InvCell;
        if (gx < 0 || gy < 0 || gx >= N - 1 || gy >= N - 1) return -400f;
        int ix = (int)gx, iy = (int)gy;
        float fx = (float)(gx - ix), fy = (float)(gy - iy);
        int i = iy * N + ix;
        float a = H[i], b = H[i + 1], c = H[i + N], d = H[i + N + 1];
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }

    /// <summary>Ground elevation with the sea surface at zero.</summary>
    public double Ground(double x, double y) => Math.Max(0.0, Sample(x, y));
}
