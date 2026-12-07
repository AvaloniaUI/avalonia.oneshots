using System;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Aubera.Sim;

public enum ProbeKind { Linear, Convex, Phased }

public sealed class ProbeSpec
{
    public string Key = "", Name = "", Model = "", Blurb = "";
    public ProbeKind Kind;
    public double FreqMin, FreqMax, DepthMin, DepthMax, DepthStep = 0.5;
    public double HalfAperture, Radius, HalfAngle;   // cm, cm, radians
    public double Footprint;                         // contact length on the skin, cm
    public string[] Presets = Array.Empty<string>();

    public static readonly ProbeSpec Linear = new()
    {
        Key = "linear", Name = "Linear array", Model = "L12-4", Blurb = "38 mm · 4–12 MHz", Kind = ProbeKind.Linear,
        FreqMin = 4, FreqMax = 12, DepthMin = 2, DepthMax = 8, HalfAperture = 1.9, Footprint = 3.8,
        Presets = new[] { "vascular", "msk", "thyroid" },
    };
    public static readonly ProbeSpec Convex = new()
    {
        Key = "convex", Name = "Convex array", Model = "C5-1", Blurb = "50 mm R · 1.5–5 MHz", Kind = ProbeKind.Convex,
        FreqMin = 1.5, FreqMax = 5, DepthMin = 6, DepthMax = 24, DepthStep = 1, Radius = 5.0, HalfAngle = 0.60, Footprint = 5.6,
        Presets = new[] { "abdominal", "cardiac" },
    };
    public static readonly ProbeSpec Phased = new()
    {
        Key = "phased", Name = "Phased array", Model = "P4-1", Blurb = "20 mm · 1.5–4.5 MHz", Kind = ProbeKind.Phased,
        FreqMin = 1.5, FreqMax = 4.5, DepthMin = 6, DepthMax = 24, DepthStep = 1, Radius = 0, HalfAngle = 0.75, Footprint = 2.0,
        Presets = new[] { "cardiac", "abdominal" },
    };
    public static readonly ProbeSpec[] All = { Linear, Convex, Phased };

    public static ProbeSpec Get(string key)
    {
        foreach (var p in All) if (p.Key == key) return p;
        return Linear;
    }
}

public sealed class Preset
{
    public string Key = "", Name = "", Probe = "";
    public double Depth, Freq, Gain = 55, DynRange = 60, Focus;
    public double X, Y, Rot, Tilt;
    public double ColorScale = 40;
    public int Tint;

    public static readonly Preset[] All =
    {
        new() { Key = "cardiac", Name = "Cardiac", Probe = "phased", Depth = 16, Freq = 2.5, Focus = 8, DynRange = 54, Gain = 56, X = 1.3, Y = 0, Rot = 0, Tilt = 0, ColorScale = 64, Tint = 1 },
        new() { Key = "abdominal", Name = "Abdominal", Probe = "convex", Depth = 15, Freq = 3.5, Focus = 8, DynRange = 62, Gain = 55, X = -3.2, Y = 1.4, Rot = 78, Tilt = 0, ColorScale = 30, Tint = 0 },
        new() { Key = "vascular", Name = "Vascular", Probe = "linear", Depth = 4, Freq = 7.5, Focus = 2, DynRange = 58, Gain = 55, X = 0.1, Y = 2.4, Rot = 0, Tilt = 16, ColorScale = 40, Tint = 0 },
        new() { Key = "msk", Name = "MSK", Probe = "linear", Depth = 4.5, Freq = 10, Focus = 1.8, DynRange = 60, Gain = 55, X = 0.5, Y = 0, Rot = 0, Tilt = 0, ColorScale = 20, Tint = 2 },
        new() { Key = "thyroid", Name = "Thyroid", Probe = "linear", Depth = 4.5, Freq = 9, Focus = 1.8, DynRange = 62, Gain = 55, X = -1.6, Y = 0.1, Rot = 0, Tilt = 12, ColorScale = 36, Tint = 0 },
    };

    public static Preset Get(string key)
    {
        foreach (var p in All) if (p.Key == key) return p;
        return All[0];
    }
}

/// <summary>
/// Imaging field of a transducer at a given depth: beam layout in the image plane, the
/// plane-to-pixel calibration, and the scan-conversion table from display pixels to beam samples.
/// </summary>
public sealed unsafe class Field
{
    public const int NL = 120, NS = 176, MaxDim = 288;

    public readonly ProbeSpec Probe;
    public readonly double Depth, HalfAngle, R0, HalfAp;
    public readonly double X0, X1, Z0, Z1;     // bounds in plane coordinates, cm
    public readonly int W, H;                  // used region of the display buffer
    public readonly double Scale;              // display pixels per cm
    public readonly float Dr;
    readonly int[] _lut;
    readonly byte[] _wt, _wa;

    public Field(ProbeSpec probe, double depth)
    {
        Probe = probe; Depth = depth;
        HalfAngle = probe.HalfAngle; R0 = probe.Radius; HalfAp = probe.HalfAperture;
        Dr = (float)(depth / NS);
        if (probe.Kind == ProbeKind.Linear) { X0 = -HalfAp; X1 = HalfAp; Z0 = 0; Z1 = depth; }
        else
        {
            double hw = (R0 + depth) * Math.Sin(HalfAngle);
            X0 = -hw; X1 = hw; Z0 = R0 * Math.Cos(HalfAngle) - R0; Z1 = depth;
        }
        double aspect = (X1 - X0) / (Z1 - Z0);
        if (aspect >= 1) { W = MaxDim; H = Math.Max(8, (int)Math.Round(MaxDim / aspect)); }
        else { H = MaxDim; W = Math.Max(8, (int)Math.Round(MaxDim * aspect)); }
        Scale = W / (X1 - X0);

        _lut = new int[W * H]; _wt = new byte[W * H]; _wa = new byte[W * H];
        bool lin = probe.Kind == ProbeKind.Linear;
        double invS = 1 / Scale, invTheta = lin ? 0 : 1 / HalfAngle;
        for (int py = 0; py < H; py++)
        {
            double z = Z0 + (py + 0.5) * invS;
            for (int px = 0; px < W; px++)
            {
                double x = X0 + (px + 0.5) * invS, u, r;
                if (lin) { u = x / HalfAp; r = z; }
                else
                {
                    double zz = z + R0;
                    u = Math.Atan2(x, zz) * invTheta;
                    r = Math.Sqrt(x * x + zz * zz) - R0;
                }
                int n = py * W + px;
                if (u < -1.004 || u > 1.004 || r < 0 || r >= depth) { _lut[n] = -1; continue; }
                double li = (u + 1) * 0.5 * (NL - 1);
                int i0 = (int)li;
                if (i0 < 0) i0 = 0; else if (i0 > NL - 2) i0 = NL - 2;
                double f = li - i0;
                double rj = r / depth * NS - 0.5;
                int j = (int)rj;
                if (rj < 0) { j = 0; rj = 0; } else if (j > NS - 2) { j = NS - 2; rj = NS - 1; }
                _lut[n] = i0 * NS + j;
                _wt[n] = (byte)Math.Clamp((int)(f * 256), 0, 255);
                _wa[n] = (byte)Math.Clamp((int)((rj - j) * 256), 0, 255);
            }
        }
    }

    /// <summary>Beam i in plane coordinates: origin on the transducer face and unit direction.</summary>
    public void BeamPlane(double u, out double ox, out double oz, out double dx, out double dz)
    {
        if (Probe.Kind == ProbeKind.Linear) { ox = HalfAp * u; oz = 0; dx = 0; dz = 1; return; }
        double phi = HalfAngle * u, s = Math.Sin(phi), c = Math.Cos(phi);
        ox = R0 * s; oz = R0 * c - R0; dx = s; dz = c;
    }

    public static double LineU(int i) => -1 + 2.0 * i / (NL - 1);

    /// <summary>Plane point (cm) for a beam parameter u in -1..1 and a range r along it.</summary>
    public Point BeamPoint(double u, double r)
    {
        BeamPlane(u, out var ox, out var oz, out var dx, out var dz);
        return new Point(ox + dx * r, oz + dz * r);
    }

    /// <summary>Inverse of BeamPoint. Returns false when the point is outside the field.</summary>
    public bool PlaneToBeam(double x, double z, out double u, out double r)
    {
        if (Probe.Kind == ProbeKind.Linear) { u = x / HalfAp; r = z; }
        else
        {
            double zz = z + R0;
            u = Math.Atan2(x, zz) / HalfAngle;
            r = Math.Sqrt(x * x + zz * zz) - R0;
        }
        return u >= -1 && u <= 1 && r >= 0 && r <= Depth;
    }

    /// <summary>Field outline as 48 plane points with the same parametrisation for every probe (for morphing).</summary>
    public Point[] Outline()
    {
        var pts = new Point[48];
        int n = 0;
        for (int i = 0; i < 16; i++) pts[n++] = BeamPoint(-1 + 2.0 * i / 15, 0);
        for (int i = 0; i < 8; i++) pts[n++] = BeamPoint(1, Depth * (i + 1) / 9.0);
        for (int i = 0; i < 16; i++) pts[n++] = BeamPoint(1 - 2.0 * i / 15, Depth);
        for (int i = 0; i < 8; i++) pts[n++] = BeamPoint(-1, Depth * (8 - i) / 9.0);
        return pts;
    }

    public static WriteableBitmap NewBitmap(int w = MaxDim, int h = MaxDim)
        => new(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);

    /// <summary>
    /// Scan conversion: paints the beam-space grey image (and optional colour-flow indices) into
    /// the top-left W x H region of a display bitmap, interpolating between neighbouring beams
    /// and between neighbouring samples along each beam.
    /// </summary>
    public void Blit(byte[] gray, byte[]? col, uint[] gpal, uint[] cpal, int alpha, WriteableBitmap bmp)
    {
        using var fb = bmp.Lock();
        int stride = fb.RowBytes / 4;
        uint* dst = (uint*)fb.Address;
        int w = W, h = H;
        fixed (int* lut = _lut)
        fixed (byte* wt = _wt, wa = _wa, g = gray, c = col)
        fixed (uint* gp = gpal, cp = cpal)
        {
            int ia = 256 - alpha;
            for (int y = 0; y < h; y++)
            {
                uint* row = dst + y * stride;
                int* l = lut + y * w;
                byte* ww = wt + y * w;
                byte* aa = wa + y * w;
                for (int x = 0; x < w; x++)
                {
                    int k = l[x];
                    if (k < 0) { row[x] = 0xFF000000; continue; }
                    int f = ww[x], a = aa[x];
                    int g0 = g[k] * (256 - a) + g[k + 1] * a, g1 = g[k + NS] * (256 - a) + g[k + NS + 1] * a;
                    uint px = gp[(g0 * (256 - f) + g1 * f) >> 16];
                    if (c != null)
                    {
                        int ci = c[(f < 128 ? k : k + NS) + (a >> 7)];
                        if (ci != 0)
                        {
                            uint q = cp[ci];
                            uint rb = (((px & 0xFF00FF) * (uint)ia + (q & 0xFF00FF) * (uint)alpha) >> 8) & 0xFF00FF;
                            uint gg = (((px & 0x00FF00) * (uint)ia + (q & 0x00FF00) * (uint)alpha) >> 8) & 0x00FF00;
                            px = 0xFF000000 | rb | gg;
                        }
                    }
                    row[x] = px;
                }
            }
        }
    }

    /// <summary>Quarter-resolution grey thumbnail of a beam-space frame (cine filmstrip).</summary>
    public void BlitThumb(byte[] gray, byte[]? col, uint[] gpal, uint[] cpal, WriteableBitmap bmp, int step)
    {
        using var fb = bmp.Lock();
        int stride = fb.RowBytes / 4;
        uint* dst = (uint*)fb.Address;
        int tw = Math.Min(fb.Size.Width, W / step), th = Math.Min(fb.Size.Height, H / step);
        for (int y = 0; y < th; y++)
        {
            uint* row = dst + y * stride;
            int sy = Math.Min(H - 1, y * step + step / 2);
            for (int x = 0; x < tw; x++)
            {
                int k = _lut[sy * W + Math.Min(W - 1, x * step + step / 2)];
                if (k < 0) { row[x] = 0xFF000000; continue; }
                int ci = col != null ? col[k] : 0;
                row[x] = ci != 0 ? cpal[ci] : gpal[gray[k]];
            }
        }
    }
}
