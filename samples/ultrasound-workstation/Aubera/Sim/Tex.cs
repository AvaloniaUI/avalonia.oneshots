using System;

namespace Aubera.Sim;

/// <summary>
/// Tileable 256x256 procedural textures generated once at start-up:
/// correlated Rayleigh speckle, smooth low-frequency mottling, fibre streaks and white noise.
/// </summary>
public static class Tex
{
    public const int N = 256;
    public const int Mask = N - 1;

    public static readonly float[] SpeckleA = MakeSpeckle(1771);
    public static readonly float[] SpeckleB = MakeSpeckle(9241);
    public static readonly float[] Smooth = MakeSmooth(311, 8, 16);
    public static readonly float[] Fibre = MakeFibre(733);
    public static readonly float[] White = MakeWhite(57);

    static uint Hash(uint x)
    {
        x ^= x >> 16; x *= 0x7feb352d; x ^= x >> 15; x *= 0x846ca68b; x ^= x >> 16;
        return x;
    }

    public static float Hash01(int a, int b, int seed)
        => (Hash((uint)(a * 73856093) ^ (uint)(b * 19349663) ^ (uint)(seed * 83492791)) & 0xFFFFFF) / 16777216f;

    static float[] MakeWhite(int seed)
    {
        var a = new float[N * N];
        var r = new Random(seed);
        for (int i = 0; i < a.Length; i++) a[i] = (float)r.NextDouble();
        return a;
    }

    /// <summary>Magnitude of a slightly low-passed complex Gaussian field: fully developed speckle, mean 1.</summary>
    static float[] MakeSpeckle(int seed)
    {
        var r = new Random(seed);
        var re = new float[N * N];
        var im = new float[N * N];
        for (int i = 0; i < re.Length; i++)
        {
            double u1 = 1 - r.NextDouble(), u2 = r.NextDouble();
            double m = Math.Sqrt(-2 * Math.Log(u1));
            re[i] = (float)(m * Math.Cos(2 * Math.PI * u2));
            im[i] = (float)(m * Math.Sin(2 * Math.PI * u2));
        }
        var o = new float[N * N];
        double sum = 0;
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float a = 0, b = 0;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                float w = (dx == 0 ? 2f : 1f) * (dy == 0 ? 2f : 0.8f);
                int k = ((y + dy) & Mask) * N + ((x + dx) & Mask);
                a += re[k] * w; b += im[k] * w;
            }
            float mag = MathF.Sqrt(a * a + b * b);
            o[y * N + x] = mag; sum += mag;
        }
        float inv = (float)(o.Length / sum);
        for (int i = 0; i < o.Length; i++) o[i] *= inv;
        return o;
    }

    static float Lattice(int x, int y, int px, int py, int seed) => Hash01(x & (px - 1), y & (py - 1), seed);

    static float ValueNoise(float x, float y, int px, int py, int seed)
    {
        int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y);
        float fx = x - xi, fy = y - yi;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        float a = Lattice(xi, yi, px, py, seed), b = Lattice(xi + 1, yi, px, py, seed);
        float c = Lattice(xi, yi + 1, px, py, seed), d = Lattice(xi + 1, yi + 1, px, py, seed);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }

    /// <summary>Two octaves of value noise, range about 0..1, mean 0.5.</summary>
    static float[] MakeSmooth(int seed, int p1, int p2)
    {
        var o = new float[N * N];
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float v = 0.62f * ValueNoise(x * p1 / (float)N, y * p1 / (float)N, p1, p1, seed)
                    + 0.38f * ValueNoise(x * p2 / (float)N, y * p2 / (float)N, p2, p2, seed + 7);
            o[y * N + x] = v;
        }
        return o;
    }

    /// <summary>Long streaks along x, fine along y: fibrillar muscle and tendon pattern.</summary>
    static float[] MakeFibre(int seed)
    {
        var o = new float[N * N];
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float v = 0.7f * ValueNoise(x * 4 / (float)N, y * 64 / (float)N, 4, 64, seed)
                    + 0.3f * ValueNoise(x * 16 / (float)N, y * 128 / (float)N, 16, 128, seed + 3);
            o[y * N + x] = v;
        }
        return o;
    }
}
