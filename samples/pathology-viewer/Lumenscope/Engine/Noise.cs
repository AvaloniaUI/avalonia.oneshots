using System;
using System.Runtime.CompilerServices;

namespace Lumenscope.Engine;

/// <summary>
/// Deterministic procedural primitives. Everything the tissue generators produce is a pure function of the
/// world position (in micrometres) and a seed, so any tile at any resolution can be rendered on its own and
/// neighbouring tiles always agree at their seams.
/// </summary>
public static class Noise
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Hash(int x, int y, uint seed)
    {
        uint h = seed ^ 0x9E3779B9u;
        h += (uint)x * 0x27D4EB2Du;
        h = (h << 13 | h >> 19) * 0x85EBCA77u;
        h += (uint)y * 0x165667B1u;
        h ^= h >> 15; h *= 0x2C1B3C6Du;
        h ^= h >> 12; h *= 0x297A2D39u;
        h ^= h >> 15;
        return h;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Hash(uint a, uint b)
    {
        uint h = a * 0x9E3779B1u ^ (b + 0x7F4A7C15u);
        h ^= h >> 16; h *= 0x7FEB352Du;
        h ^= h >> 15; h *= 0x846CA68Bu;
        h ^= h >> 16;
        return h;
    }

    /// <summary>Uniform float in [0,1) from a hash.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float U(uint h) => (h >> 8) * (1f / 16777216f);

    /// <summary>A second, independent uniform from the same hash.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float U2(uint h) => U(h * 0x2545F491u + 0x6A09E667u);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float U3(uint h) => U(h * 0x9E3779B1u ^ 0xBB67AE85u);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float U4(uint h) => U((h ^ 0x3C6EF372u) * 0x5851F42Du);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static int FastFloor(float v) { int i = (int)v; return v < i ? i - 1 : i; }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

    /// <summary>Value noise in [0,1].</summary>
    public static float Value(float x, float y, uint seed)
    {
        int ix = FastFloor(x), iy = FastFloor(y);
        float fx = x - ix, fy = y - iy;
        float a = U(Hash(ix, iy, seed)), b = U(Hash(ix + 1, iy, seed));
        float c = U(Hash(ix, iy + 1, seed)), d = U(Hash(ix + 1, iy + 1, seed));
        float u = Fade(fx), v = Fade(fy);
        float ab = a + (b - a) * u, cd = c + (d - c) * u;
        return ab + (cd - ab) * v;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static float Grad(uint h, float x, float y)
    {
        // Eight gradient directions.
        switch (h & 7u)
        {
            case 0: return x + y;
            case 1: return -x + y;
            case 2: return x - y;
            case 3: return -x - y;
            case 4: return x * 1.4142f;
            case 5: return -x * 1.4142f;
            case 6: return y * 1.4142f;
            default: return -y * 1.4142f;
        }
    }

    /// <summary>Gradient (Perlin-style) noise in roughly [-1,1].</summary>
    public static float Perlin(float x, float y, uint seed)
    {
        int ix = FastFloor(x), iy = FastFloor(y);
        float fx = x - ix, fy = y - iy;
        float n00 = Grad(Hash(ix, iy, seed), fx, fy);
        float n10 = Grad(Hash(ix + 1, iy, seed), fx - 1, fy);
        float n01 = Grad(Hash(ix, iy + 1, seed), fx, fy - 1);
        float n11 = Grad(Hash(ix + 1, iy + 1, seed), fx - 1, fy - 1);
        float u = Fade(fx), v = Fade(fy);
        float a = n00 + (n10 - n00) * u, b = n01 + (n11 - n01) * u;
        return (a + (b - a) * v) * 0.75f;
    }

    /// <summary>Fractal gradient noise in roughly [-1,1].</summary>
    public static float Fbm(float x, float y, int octaves, uint seed, float lacunarity = 2.03f, float gain = 0.5f)
    {
        float sum = 0, amp = 1, norm = 0;
        for (int i = 0; i < octaves; i++)
        {
            sum += Perlin(x, y, seed + (uint)i * 1013u) * amp;
            norm += amp;
            amp *= gain;
            x = x * lacunarity + 17.13f;
            y = y * lacunarity - 9.71f;
        }
        return sum / norm;
    }

    /// <summary>Ridged fractal noise in [0,1], 1 along thin ridges.</summary>
    public static float Ridged(float x, float y, int octaves, uint seed)
    {
        float sum = 0, amp = 1, norm = 0;
        for (int i = 0; i < octaves; i++)
        {
            float n = 1f - MathF.Abs(Perlin(x, y, seed + (uint)i * 7919u) * 1.3f);
            sum += n * n * amp;
            norm += amp;
            amp *= 0.5f;
            x = x * 2.07f + 3.1f;
            y = y * 2.07f - 1.7f;
        }
        return sum / norm;
    }

    /// <summary>
    /// Smooth periodic noise along one axis: a 1D value noise sampled from a closed loop through 2D noise,
    /// used where a pattern must wrap around a centre without a seam.
    /// </summary>
    public static float Loop(float angle, float radius, float r2, uint seed)
        => Value(MathF.Cos(angle) * radius + r2, MathF.Sin(angle) * radius - r2 * 0.37f, seed);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Smooth(float e0, float e1, float x)
    {
        float t = (x - e0) / (e1 - e0);
        if (t <= 0) return 0;
        if (t >= 1) return 1;
        return t * t * (3f - 2f * t);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Lerp(float a, float b, float t) => a + (b - a) * t;
}

/// <summary>Nearest and second-nearest feature points of a jittered grid (Worley / Voronoi cells).</summary>
public struct Cell
{
    public int Ix, Iy;      // lattice cell of the nearest point
    public uint H;          // hash of the nearest point
    public float Cx, Cy;    // nearest point
    public float D1;        // distance to the nearest point
    public float D2;        // distance to the second nearest
    public float Edge;      // distance to the Voronoi boundary between the two nearest
    public float D3;        // distance to the third nearest
    public float C2x, C2y;  // second nearest point
    public uint H2;
}

public static class Worley
{
    /// <summary>
    /// Evaluates a jittered-grid Voronoi field. <paramref name="size"/> is the grid spacing in µm;
    /// <paramref name="sy"/> stretches the lattice vertically (values under 1 make cells taller).
    /// </summary>
    public static void Eval(float x, float y, float size, uint seed, float jitter, out Cell c, float sy = 1f)
    {
        float inv = 1f / size;
        float gx = x * inv, gy = y * inv * sy;
        int ix = (int)MathF.Floor(gx), iy = (int)MathF.Floor(gy);
        float b1 = float.MaxValue, b2 = float.MaxValue, b3 = float.MaxValue;
        float p1x = 0, p1y = 0, p2x = 0, p2y = 0;
        int n1x = 0, n1y = 0;
        uint h1 = 0, h2 = 0;
        int rx = sy < 0.7f ? 2 : 1;
        for (int j = -1; j <= 1; j++)
        for (int i = -rx; i <= rx; i++)
        {
            int cx = ix + i, cy = iy + j;
            uint h = Noise.Hash(cx, cy, seed);
            float px = cx + 0.5f + (Noise.U(h) - 0.5f) * jitter;
            float py = cy + 0.5f + (Noise.U2(h) - 0.5f) * jitter;
            float dx = px - gx, dy = (py - gy) / sy;
            float d = dx * dx + dy * dy;
            if (d < b1)
            {
                b3 = b2; b2 = b1; p2x = p1x; p2y = p1y; h2 = h1;
                b1 = d; p1x = px; p1y = py; n1x = cx; n1y = cy; h1 = h;
            }
            else if (d < b2)
            {
                b3 = b2; b2 = d; p2x = px; p2y = py; h2 = h;
            }
            else if (d < b3) b3 = d;
        }
        c.Ix = n1x; c.Iy = n1y; c.H = h1; c.H2 = h2;
        c.Cx = p1x * size; c.Cy = p1y * size / sy;
        c.C2x = p2x * size; c.C2y = p2y * size / sy;
        c.D1 = MathF.Sqrt(b1) * size;
        c.D2 = MathF.Sqrt(b2) * size;
        c.D3 = MathF.Sqrt(b3) * size;
        float sep = MathF.Sqrt((c.C2x - c.Cx) * (c.C2x - c.Cx) + (c.C2y - c.Cy) * (c.C2y - c.Cy));
        c.Edge = sep > 1e-4f ? (c.D2 * c.D2 - c.D1 * c.D1) / (2f * sep) : 0f;
    }
}
