using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using GlassCockpit.Sim;

namespace GlassCockpit.Drawing;

/// <summary>Elevation-to-colour ramps shared by the map and the synthetic vision view.</summary>
static class Ramp
{
    public const int Size = 256;
    public const float FtPerStep = 56f;

    // Muted topographic tints for the plan-view map.
    public static readonly int[] Map = Build(
        (0, 0x2B3A2D), (700, 0x39452F), (1800, 0x4A4B35), (3200, 0x5A5038), (4800, 0x675844),
        (6500, 0x73675A), (8500, 0x86817A), (10500, 0x9E9D99), (13000, 0xB9B9B6));

    // Slightly richer tints for the out-of-the-window view.
    public static readonly int[] Svs = Build(
        (0, 0x40603A), (900, 0x566A3C), (2200, 0x6E6A42), (3800, 0x80694A), (5600, 0x8A7860),
        (7600, 0x94897A), (9400, 0xB4B0AA), (11000, 0xE2E4E6), (14000, 0xF4F6F8));

    static int[] Build(params (int ft, int rgb)[] stops)
    {
        var lut = new int[Size];
        for (int i = 0; i < Size; i++)
        {
            float ft = i * FtPerStep;
            int k = 0;
            while (k < stops.Length - 2 && ft > stops[k + 1].ft) k++;
            float t = Math.Clamp((ft - stops[k].ft) / (stops[k + 1].ft - stops[k].ft), 0f, 1f);
            lut[i] = Mix(stops[k].rgb, stops[k + 1].rgb, t);
        }
        return lut;
    }

    public static int Mix(int a, int b, float t)
    {
        int ar = (a >> 16) & 255, ag = (a >> 8) & 255, ab = a & 255;
        int br = (b >> 16) & 255, bg = (b >> 8) & 255, bb = b & 255;
        return ((int)(ar + (br - ar) * t) << 16) | ((int)(ag + (bg - ag) * t) << 8) | (int)(ab + (bb - ab) * t);
    }
}

/// <summary>
/// North-up terrain raster for the moving map. It is regenerated only when the aircraft
/// nears its edge or the range changes; rotation and zoom are done by the draw transform.
/// </summary>
public sealed class MapBitmap
{
    const int Px = 448;
    const int RowsPerFrame = 56;
    readonly int[] _buf = new int[Px * Px];
    float[] _prev = new float[Px + 1], _cur = new float[Px + 1];
    public readonly WriteableBitmap Bitmap = new(new PixelSize(Px, Px), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);

    /// <summary>Raster size in pixels, for the draw call's source rectangle.</summary>
    public const int Size = Px;

    /// <summary>World rectangle the visible raster covers.</summary>
    public double CentreX, CentreY, Half;
    bool _valid;

    // A replacement raster is built a few rows per frame so a range change never stalls the display.
    double _genX, _genY, _genHalf;
    int _genRow = int.MinValue;

    /// <summary>Makes sure the raster covers a circle of the given radius around the aircraft.</summary>
    public void Ensure(Terrain t, double ax, double ay, double needRadiusNm)
    {
        if (!_valid)
        {
            Begin(ax, ay, needRadiusNm);
            Rows(t, Px + 1);
            return;
        }
        if (_genRow != int.MinValue)
        {
            Rows(t, RowsPerFrame);
            return;
        }
        bool ok = Math.Abs(ax - CentreX) + needRadiusNm <= Half
                  && Math.Abs(ay - CentreY) + needRadiusNm <= Half
                  && Half <= needRadiusNm * 2.6;
        if (ok) return;
        Begin(ax, ay, needRadiusNm);
        Rows(t, RowsPerFrame);
    }

    void Begin(double ax, double ay, double need)
    {
        _genX = ax;
        _genY = ay;
        _genHalf = need * 1.4;
        _genRow = -1;
    }

    void Rows(Terrain t, int count)
    {
        double half = _genHalf, step = 2 * half / Px;
        float interval = half < 20 ? 500f : half < 90 ? 1000f : 2000f;
        float inv = 1f / interval;
        float shadeScale = 1f / (float)(step * 6500.0);
        var lut = Ramp.Map;
        var prev = _prev;
        var cur = _cur;

        for (int n = 0; n < count && _genRow < Px; n++, _genRow++)
        {
            int py = _genRow;
            // Raster row 0 is the northern edge.
            double wy = _genY + half - (py + 0.5) * step;
            for (int px = 0; px <= Px; px++)
                cur[px] = t.Sample(_genX - half + (px - 0.5) * step, wy);

            if (py >= 0)
            {
                int o = py * Px;
                for (int px = 0; px < Px; px++)
                {
                    float e = cur[px + 1], west = cur[px], north = prev[px + 1];
                    int rgb;
                    if (e <= 0f)
                    {
                        float depth = Math.Clamp(-e / 2600f, 0f, 1f);
                        rgb = Ramp.Mix(0x17384A, 0x0A1B29, depth);
                        if (west > 0f || north > 0f) rgb = 0x8C8A76;
                    }
                    else
                    {
                        int idx = (int)(e / Ramp.FtPerStep);
                        if (idx >= Ramp.Size) idx = Ramp.Size - 1;
                        rgb = lut[idx];

                        // Elevation-dependent shading from the west and north neighbours.
                        float slope = (e - west) + (e - north);
                        float k = 1f + Math.Clamp(slope * shadeScale, -0.30f, 0.34f);
                        int r = (int)(((rgb >> 16) & 255) * k), g = (int)(((rgb >> 8) & 255) * k), b = (int)((rgb & 255) * k);
                        if (r > 255) r = 255;
                        if (g > 255) g = 255;
                        if (b > 255) b = 255;

                        bool contour = (int)(e * inv) != (int)(west * inv) || (int)(e * inv) != (int)(north * inv);
                        if (west <= 0f || north <= 0f)
                        {
                            r = 0x8C;
                            g = 0x8A;
                            b = 0x76;
                        }
                        else if (contour)
                        {
                            r = r * 3 / 4 + 20;
                            g = g * 3 / 4 + 18;
                            b = b * 3 / 4 + 14;
                        }
                        rgb = (r << 16) | (g << 8) | b;
                    }
                    _buf[o + px] = unchecked((int)0xFF000000) | rgb;
                }
            }
            (prev, cur) = (cur, prev);
        }
        _prev = prev;
        _cur = cur;
        if (_genRow < Px) return;

        using (var fb = Bitmap.Lock())
        {
            if (fb.RowBytes == Px * 4) Marshal.Copy(_buf, 0, fb.Address, _buf.Length);
            else
                for (int y = 0; y < Px; y++)
                    Marshal.Copy(_buf, y * Px, fb.Address + y * fb.RowBytes, Px);
        }
        CentreX = _genX;
        CentreY = _genY;
        Half = _genHalf;
        _genRow = int.MinValue;
        _valid = true;
    }
}

/// <summary>
/// Synthetic vision: a height-field ray march (one ray per column, front to back) into a small
/// raster. Roll is not baked in; the PFD rotates the finished image, so a bank costs nothing.
/// </summary>
public sealed class SvsBitmap
{
    public const int W = 200, Hh = 150;
    public const double DegPerPx = 0.44;
    const int Steps = 92;

    readonly int[] _buf = new int[W * Hh];
    readonly int[] _sky = new int[Hh];
    readonly double[] _dist = new double[Steps];
    readonly float[] _invFt = new float[Steps];
    readonly int[] _fog = new int[Steps];
    public readonly WriteableBitmap Bitmap = new(new PixelSize(W, Hh), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);

    /// <summary>Attitude the current raster was drawn for, so the PFD can correct between refreshes.</summary>
    public double Pitch, Heading;

    public int HorizonColour, ZenithColour, GroundHaze;
    double _lastT = -1;
    double _visFor = -1;

    public SvsBitmap()
    {
        double d = 0.06, step = 0.035;
        for (int i = 0; i < Steps; i++)
        {
            _dist[i] = d;
            _invFt[i] = (float)(1.0 / (d * Geo.FtPerNm));
            d += step;
            step *= 1.055;
        }
    }

    public void Update(FlightSim s, double uiTime)
    {
        if (uiTime - _lastT < 0.045 && _lastT >= 0) return;
        _lastT = uiTime;

        float light;
        int tint;
        switch (s.Tod)
        {
            case TimeOfDay.Dusk:
                ZenithColour = 0x1B2750;
                HorizonColour = 0xD98A52;
                light = 0.50f;
                tint = 0x8A6A78;
                break;
            case TimeOfDay.Night:
                ZenithColour = 0x04060E;
                HorizonColour = 0x1A2440;
                light = 0.24f;
                tint = 0x5870A0;
                break;
            default:
                ZenithColour = 0x1F5FB0;
                HorizonColour = 0xA6C6E2;
                light = 1f;
                tint = 0xFFFFFF;
                break;
        }
        GroundHaze = Ramp.Mix(HorizonColour, 0x7F8C92, s.Tod == TimeOfDay.Day ? 0.35f : 0.15f);
        int hr = (GroundHaze >> 16) & 255, hg = (GroundHaze >> 8) & 255, hb = GroundHaze & 255;
        int tr = (int)(((tint >> 16) & 255) * light), tg = (int)(((tint >> 8) & 255) * light), tb = (int)((tint & 255) * light);

        if (Math.Abs(_visFor - s.VisNm) > 0.01)
        {
            _visFor = s.VisNm;
            for (int i = 0; i < Steps; i++)
                _fog[i] = (int)(256 * (1 - Math.Exp(-_dist[i] / (s.VisNm * 0.55))));
        }

        Pitch = s.Pitch;
        Heading = s.Heading;
        double focal = 57.2958 / DegPerPx;
        double horizon = Hh / 2.0 + s.Pitch / DegPerPx;
        for (int y = 0; y < Hh; y++)
        {
            double up = (horizon - y) * DegPerPx;
            float k = (float)Math.Sqrt(Math.Clamp(up / 34.0, 0, 1));
            _sky[y] = unchecked((int)0xFF000000) | (up >= 0 ? Ramp.Mix(HorizonColour, ZenithColour, k) : GroundHaze);
        }

        var terrain = s.Terrain;
        var hmap = terrain.H;
        var shade = terrain.Shade;
        var lut = Ramp.Svs;
        const int n = Terrain.N;
        double inv = Terrain.InvCell;
        float alt = (float)s.Alt;
        float f = (float)focal, hz = (float)horizon;
        int water = Ramp.Mix(0x2C5C86, 0x16304A, s.Tod == TimeOfDay.Day ? 0f : 0.7f);

        for (int col = 0; col < W; col++)
        {
            double az = (s.Heading + (col - W / 2 + 0.5) * DegPerPx) * Geo.D2R;
            double sx = Math.Sin(az) * inv, cz = Math.Cos(az) * inv;
            double gx0 = s.X * inv, gy0 = s.Y * inv;
            int ybuf = Hh;

            for (int i = 0; i < Steps && ybuf > 0; i++)
            {
                double gx = gx0 + sx * _dist[i], gy = gy0 + cz * _dist[i];
                float e;
                int sh = 128;
                if (gx < 0 || gy < 0 || gx >= n - 1 || gy >= n - 1) e = 0f;
                else
                {
                    int ix = (int)gx, iy = (int)gy;
                    float fx = (float)(gx - ix), fy = (float)(gy - iy);
                    int o = iy * n + ix;
                    float a = hmap[o], b = hmap[o + 1], c = hmap[o + n], d = hmap[o + n + 1];
                    e = a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
                    sh = shade[o];
                }
                bool sea = e <= 0f;
                if (sea) e = 0f;

                int row = (int)(hz - f * (e - alt) * _invFt[i]);
                if (row >= ybuf) continue;
                if (row < 0) row = 0;

                int rgb = sea ? water : lut[Math.Min(Ramp.Size - 1, (int)(e / Ramp.FtPerStep))];
                int r = (((rgb >> 16) & 255) * sh >> 7) * tr >> 8;
                int g = (((rgb >> 8) & 255) * sh >> 7) * tg >> 8;
                int bl = ((rgb & 255) * sh >> 7) * tb >> 8;
                int fg = _fog[i];
                r += (hr - r) * fg >> 8;
                g += (hg - g) * fg >> 8;
                bl += (hb - bl) * fg >> 8;
                if (r > 255) r = 255;
                if (g > 255) g = 255;
                if (bl > 255) bl = 255;
                int px = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | bl;

                for (int y = row; y < ybuf; y++) _buf[y * W + col] = px;
                ybuf = row;
            }
            for (int y = 0; y < ybuf; y++) _buf[y * W + col] = _sky[y];
        }

        using var fb = Bitmap.Lock();
        if (fb.RowBytes == W * 4) Marshal.Copy(_buf, 0, fb.Address, _buf.Length);
        else
            for (int y = 0; y < Hh; y++)
                Marshal.Copy(_buf, y * W, fb.Address + y * fb.RowBytes, W);
    }
}
