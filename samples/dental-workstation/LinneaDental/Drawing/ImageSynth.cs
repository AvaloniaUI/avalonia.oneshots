using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using LinneaDental.Models;
using LinneaDental.Services;

namespace LinneaDental.Drawing;

/// <summary>
/// Synthesises the practice's images (panoramic radiographs, bitewings and intraoral photographs) from the
/// dental chart as it stood on the image's date. Nothing is loaded from disk or from a network.
///
/// An image is rasterised once per size into a compact buffer (one byte per pixel for radiographs, three
/// for photographs) and cached. Brightness and contrast are applied through a 256 entry lookup table when
/// the buffer is copied into a bitmap, so the viewer's sliders never trigger a new rasterisation.
/// The cache checks itself against the chart: an entry carries a signature of the tooth records that were
/// in force on the image's date, so a restoration recorded today shows up in images dated today or later
/// the next time they are asked for, and never in earlier ones.
/// </summary>
public static partial class ImageSynth
{
    /// <summary>A rasterised image before brightness and contrast: luminance, or blue-green-red triplets.</summary>
    private sealed class Frame
    {
        public int W;
        public int H;
        public bool Colour;
        public byte[] Pixels = Array.Empty<byte>();
        public int Signature;
    }

    private const int MaxFrames = 8;
    public const int ThumbnailWidth = 240;

    private static readonly Dictionary<(int Id, int Width), Frame> Frames = new();
    private static readonly List<(int Id, int Width)> Recent = new();
    private static readonly Dictionary<int, (int Signature, Bitmap Bitmap)> Thumbnails = new();
    private static readonly uint[] GreyLut = new uint[256];
    private static readonly byte[] Lut = new byte[256];

    /// <summary>The pixel width the viewer works at for an image of the given kind.</summary>
    public static int ViewerWidth(ImageKind kind) => kind switch
    {
        ImageKind.Panoramic => 1080,
        ImageKind.IntraoralFrontal => 840,
        ImageKind.IntraoralUpper or ImageKind.IntraoralLower => 760,
        _ => 800
    };

    public static PixelSize SizeFor(ImageKind kind, int pixelWidth)
    {
        var w = Math.Max(16, pixelWidth);
        return new PixelSize(w, Math.Max(16, (int)Math.Round(w / ImageLayout.Aspect(kind))));
    }

    /// <summary>Renders an image <paramref name="pixelWidth"/> wide; the height follows <see cref="ImageLayout.Aspect"/>.</summary>
    public static WriteableBitmap Render(AppState state, ImageAsset image, int pixelWidth, double brightness = 0, double contrast = 0)
    {
        var frame = FrameFor(state, image, Math.Max(16, pixelWidth));
        var bmp = new WriteableBitmap(new PixelSize(frame.W, frame.H), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        Copy(frame, bmp, brightness, contrast);
        return bmp;
    }

    /// <summary>
    /// Re-applies brightness and contrast to a bitmap made by <see cref="Render"/> for the same image and width.
    /// Costs one pass over the pixels. Returns false when the bitmap does not fit the image.
    /// </summary>
    public static bool Adjust(AppState state, ImageAsset image, WriteableBitmap target, double brightness, double contrast)
    {
        var size = target.PixelSize;
        if (size != SizeFor(image.Kind, size.Width)) return false;
        Copy(FrameFor(state, image, size.Width), target, brightness, contrast);
        return true;
    }

    /// <summary>True when the image is already rasterised at this width and still matches the chart.</summary>
    public static bool IsCached(AppState state, ImageAsset image, int pixelWidth) =>
        Frames.TryGetValue((image.Id, Math.Max(16, pixelWidth)), out var f) && f.Signature == Signature(state, image);

    /// <summary>A small cached rendering for lists and the tooth inspector.</summary>
    public static Bitmap Thumbnail(AppState state, ImageAsset image)
    {
        var signature = Signature(state, image);
        if (Thumbnails.TryGetValue(image.Id, out var t) && t.Signature == signature) return t.Bitmap;
        var frame = Build(state, image, ThumbnailWidth);
        var bmp = new WriteableBitmap(new PixelSize(frame.W, frame.H), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        Copy(frame, bmp, 0, 0);
        Thumbnails[image.Id] = (signature, bmp);
        return bmp;
    }

    /// <summary>True when <see cref="Thumbnail"/> would return at once.</summary>
    public static bool HasThumbnail(AppState state, ImageAsset image) =>
        Thumbnails.TryGetValue(image.Id, out var t) && t.Signature == Signature(state, image);

    /// <summary>Drops every cached rendering, for example after the demonstration data is reset.</summary>
    public static void Invalidate()
    {
        Thumbnails.Clear();
        Frames.Clear();
        Recent.Clear();
    }

    /// <summary>Drops the cached renderings of one patient's images.</summary>
    public static void Invalidate(AppState state, int patientId)
    {
        foreach (var img in state.Data.Images)
        {
            if (img.PatientId != patientId) continue;
            Thumbnails.Remove(img.Id);
            for (var i = Recent.Count - 1; i >= 0; i--)
            {
                if (Recent[i].Id != img.Id) continue;
                Frames.Remove(Recent[i]);
                Recent.RemoveAt(i);
            }
        }
    }

    // ───────────────────────────── Cache ─────────────────────────────

    /// <summary>A fingerprint of everything the picture depends on: the image itself and the records in force on its date.</summary>
    private static int Signature(AppState state, ImageAsset image)
    {
        unchecked
        {
            var h = 17 * 31 + (int)image.Kind;
            h = h * 31 + image.Seed;
            h = h * 31 + image.PatientId;
            h = h * 31 + image.Date.Date.GetHashCode();
            var cut = image.Date.Date;
            var records = state.RecordsFor(image.PatientId);
            for (var i = 0; i < records.Count; i++)
            {
                var r = records[i];
                if (r.Date.Date > cut) continue;
                h = h * 31 + r.Id;
                h = h * 31 + r.Tooth;
                h = h * 31 + (int)r.Condition;
                h = h * 31 + (int)r.Surfaces;
                h = h * 31 + r.Date.Date.GetHashCode();
            }
            return h;
        }
    }

    private static Frame FrameFor(AppState state, ImageAsset image, int width)
    {
        var key = (image.Id, width);
        var signature = Signature(state, image);
        if (Frames.TryGetValue(key, out var f) && f.Signature == signature)
        {
            Recent.Remove(key);
            Recent.Add(key);
            return f;
        }
        f = Build(state, image, width);
        Frames[key] = f;
        Recent.Remove(key);
        Recent.Add(key);
        while (Recent.Count > MaxFrames)
        {
            Frames.Remove(Recent[0]);
            Recent.RemoveAt(0);
        }
        return f;
    }

    private static Frame Build(AppState state, ImageAsset image, int width)
    {
        var size = SizeFor(image.Kind, width);
        var teeth = new ToothState[49];
        foreach (var fdi in Teeth.All) teeth[fdi] = state.StateOf(image.PatientId, fdi, image.Date);
        var frame = new Frame { W = size.Width, H = size.Height, Signature = Signature(state, image) };
        switch (image.Kind)
        {
            case ImageKind.Panoramic:
                frame.Pixels = Panoramic(frame.W, frame.H, teeth, image);
                break;
            case ImageKind.BitewingLeft:
            case ImageKind.BitewingRight:
                frame.Pixels = Bitewing(frame.W, frame.H, teeth, image);
                break;
            case ImageKind.IntraoralFrontal:
                frame.Colour = true;
                frame.Pixels = Frontal(frame.W, frame.H, teeth, image);
                break;
            default:
                frame.Colour = true;
                frame.Pixels = Occlusal(frame.W, frame.H, teeth, image);
                break;
        }
        return frame;
    }

    // ───────────────────────────── Brightness and contrast ─────────────────────────────

    private static unsafe void Copy(Frame f, WriteableBitmap bmp, double brightness, double contrast)
    {
        var b = Math.Clamp(brightness, -1, 1);
        var c = Math.Clamp(contrast, -1, 1);
        var gain = c >= 0 ? 1 + 2.2 * c : 1 + 0.75 * c;
        for (var i = 0; i < 256; i++)
        {
            var v = (byte)Math.Clamp(((i / 255.0 - 0.5) * gain + 0.5 + b * 0.38) * 255.0 + 0.5, 0, 255);
            Lut[i] = v;
            GreyLut[i] = 0xFF000000u | ((uint)v << 16) | ((uint)v << 8) | v;
        }

        using var fb = bmp.Lock();
        var w = Math.Min(f.W, fb.Size.Width);
        var h = Math.Min(f.H, fb.Size.Height);
        fixed (byte* src = f.Pixels)
        fixed (uint* grey = GreyLut)
        fixed (byte* lut = Lut)
        {
            for (var y = 0; y < h; y++)
            {
                var row = (uint*)((byte*)fb.Address + y * fb.RowBytes);
                if (!f.Colour)
                {
                    var s = src + y * f.W;
                    for (var x = 0; x < w; x++) row[x] = grey[s[x]];
                }
                else
                {
                    var s = src + y * f.W * 3;
                    for (var x = 0; x < w; x++, s += 3)
                        row[x] = 0xFF000000u | ((uint)lut[s[2]] << 16) | ((uint)lut[s[1]] << 8) | lut[s[0]];
                }
            }
        }
    }

    // ───────────────────────────── Shared helpers ─────────────────────────────

    private const int TileSize = 256;
    private const int TileMask = TileSize - 1;
    /// <summary>Smooth value noise in -1..1, wrapping at the edges.</summary>
    private static readonly float[] Soft = MakeTile(11, 3, 3);
    /// <summary>Finer value noise in -1..1.</summary>
    private static readonly float[] Fine = MakeTile(29, 1, 2);
    /// <summary>A mesh of bright ridges with dark cells between them: cancellous bone.</summary>
    private static readonly float[] Trabecular = MakeTrabecular();

    private static float[] MakeTile(int seed, int radius, int passes)
    {
        var rng = new Random(seed);
        var a = new float[TileSize * TileSize];
        var b = new float[TileSize * TileSize];
        for (var i = 0; i < a.Length; i++) a[i] = (float)rng.NextDouble() - 0.5f;
        for (var p = 0; p < passes; p++)
        {
            // Separable box blur, wrapping.
            for (var y = 0; y < TileSize; y++)
            for (var x = 0; x < TileSize; x++)
            {
                var s = 0f;
                for (var k = -radius; k <= radius; k++) s += a[y * TileSize + ((x + k) & TileMask)];
                b[y * TileSize + x] = s;
            }
            for (var y = 0; y < TileSize; y++)
            for (var x = 0; x < TileSize; x++)
            {
                var s = 0f;
                for (var k = -radius; k <= radius; k++) s += b[((y + k) & TileMask) * TileSize + x];
                a[y * TileSize + x] = s;
            }
        }
        double sum = 0, sq = 0;
        foreach (var v in a) { sum += v; sq += v * v; }
        var mean = sum / a.Length;
        var sd = Math.Sqrt(Math.Max(1e-12, sq / a.Length - mean * mean));
        for (var i = 0; i < a.Length; i++) a[i] = Math.Clamp((float)((a[i] - mean) / (2.2 * sd)), -1f, 1f);
        return a;
    }

    private static float[] MakeTrabecular()
    {
        var t = new float[TileSize * TileSize];
        for (var y = 0; y < TileSize; y++)
        for (var x = 0; x < TileSize; x++)
        {
            var a = Soft[y * TileSize + x];
            var b = Soft[((y * 2 + 71) & TileMask) * TileSize + ((x * 2 + 37) & TileMask)];
            var ridge = 1f - 3.4f * MathF.Abs(a);
            var ridge2 = 1f - 3.0f * MathF.Abs(b);
            t[y * TileSize + x] = Math.Clamp(Math.Max(ridge, ridge2 * 0.8f) + 0.25f * Fine[y * TileSize + x], -1f, 1f);
        }
        return t;
    }

    /// <summary>Bilinear sample of a tile at tile coordinates.</summary>
    private static float Sample(float[] tile, float x, float y)
    {
        var fx = MathF.Floor(x);
        var fy = MathF.Floor(y);
        var ix = (int)fx;
        var iy = (int)fy;
        var tx = x - fx;
        var ty = y - fy;
        var x0 = ix & TileMask;
        var x1 = (ix + 1) & TileMask;
        var y0 = (iy & TileMask) * TileSize;
        var y1 = ((iy + 1) & TileMask) * TileSize;
        var a = tile[y0 + x0] + (tile[y0 + x1] - tile[y0 + x0]) * tx;
        var b = tile[y1 + x0] + (tile[y1 + x1] - tile[y1 + x0]) * tx;
        return a + (b - a) * ty;
    }

    private static float Sat(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

    /// <summary>Smoothstep of a value already scaled to 0..1.</summary>
    private static float Smooth(float v)
    {
        v = v < 0f ? 0f : v > 1f ? 1f : v;
        return v * v * (3f - 2f * v);
    }

    private static float Step(float edge0, float edge1, float v) => Smooth((v - edge0) / (edge1 - edge0));

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    /// <summary>A repeatable pseudo-random number in 0..1 from an integer.</summary>
    private static float Hash(int n)
    {
        unchecked
        {
            var h = (uint)n * 0x9E3779B1u;
            h ^= h >> 15;
            h *= 0x85EBCA77u;
            h ^= h >> 13;
            h *= 0xC2B2AE3Du;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }
    }

    /// <summary>One three-tap blur along each axis: softens every edge by about a pixel.</summary>
    private static void Soften(float[] buffer, int w, int h, int channels = 1)
    {
        // Both passes walk the buffer in memory order; a column-by-column pass costs several times as much.
        var n = w * channels;
        var line = new float[n];
        var above = new float[n];
        for (var y = 0; y < h; y++)
        {
            var o = y * n;
            Array.Copy(buffer, o, line, 0, n);
            for (var i = channels; i < n - channels; i++)
                buffer[o + i] = (line[i - channels] + 2f * line[i] + line[i + channels]) * 0.25f;
        }
        Array.Copy(buffer, 0, above, 0, n);
        for (var y = 1; y < h - 1; y++)
        {
            var o = y * n;
            Array.Copy(buffer, o, line, 0, n);
            for (var i = 0; i < n; i++)
                buffer[o + i] = (above[i] + 2f * line[i] + buffer[o + n + i]) * 0.25f;
            (above, line) = (line, above);
        }
    }

    // ───────────────────────────── Tooth proportions ─────────────────────────────

    /// <summary>
    /// The outline of a tooth seen from the side, as functions rather than paths so that it can be
    /// rasterised with soft edges. Local coordinates are millimetres: x towards distal, y from the biting
    /// edge towards the root tip.
    /// </summary>
    private sealed class Geom
    {
        public int Fdi;
        public ToothKind Kind;
        public bool Upper, Molar, Premolar, Anterior;
        public float W, Depth, Ch, Rl, Wc;
        public float Peak, TopNarrow;
        /// <summary>Roots: starting offset (in cervical widths), sideways drift at the tip (mm), half width (in cervical widths), length factor, density.</summary>
        public (float Ax0, float Drift, float Hw, float Len, float Density)[] Roots = Array.Empty<(float, float, float, float, float)>();
        public float Trunk;
        public float PulpTop, PulpHalf, CanalHalf;
        public float EnamelSide, EnamelTop;

        /// <summary>Half width of the crown at <paramref name="t"/>: 0 at the biting edge, 1 at the neck.</summary>
        public float CrownHalf(float t)
        {
            var cervical = Wc / W;
            float b;
            if (t >= Peak)
            {
                var q = Math.Min(1f, (t - Peak) / (1f - Peak));
                b = 0.5f * (1f + MathF.Cos(MathF.PI * q));
            }
            else
            {
                var q = (Peak - t) / Peak;
                b = 1f - TopNarrow * q * q;
            }
            return W * 0.5f * (cervical + (1f - cervical) * b);
        }

        /// <summary>How far below the highest cusp the biting surface lies at local x.</summary>
        public float Top(float lx)
        {
            var r = lx / (W * 0.5f);
            var ar = MathF.Abs(r);
            if (ar > 1.2f) ar = 1.2f;
            switch (Kind)
            {
                case ToothKind.CentralIncisor:
                case ToothKind.LateralIncisor:
                    return 0.7f * ar * ar * ar * ar + (r > 0 ? 0.7f * r * r * r : 0f);
                case ToothKind.Canine:
                    return 3.0f * MathF.Pow(ar, 1.3f);
                case ToothKind.FirstPremolar:
                case ToothKind.SecondPremolar:
                    return 1.9f * ar * ar;
                case ToothKind.ThirdMolar:
                    return 0.4f * (1f + MathF.Cos(2f * MathF.PI * r));
                default:
                    return 0.55f * (1f + MathF.Cos(2f * MathF.PI * r));
            }
        }
    }

    private static readonly Geom?[] Geoms = new Geom?[49];

    private static Geom GeomOf(int fdi)
    {
        if (Geoms[fdi] is { } g) return g;
        var d = ToothArt.Dimensions(fdi);
        var kind = Teeth.Kind(fdi);
        var upper = Teeth.IsUpper(fdi);
        g = new Geom
        {
            Fdi = fdi, Kind = kind, Upper = upper,
            Molar = Teeth.IsMolar(fdi), Premolar = Teeth.IsPremolar(fdi), Anterior = Teeth.IsAnterior(fdi),
            W = (float)d.Width, Depth = (float)d.Depth, Ch = (float)d.CrownHeight, Rl = (float)d.RootLength
        };
        if (g.Molar)
        {
            g.Wc = g.W * 0.8f; g.Peak = 0.38f; g.TopNarrow = 0.5f;
            g.PulpTop = 0.6f; g.PulpHalf = 0.17f * g.W; g.CanalHalf = 0.3f;
            g.EnamelSide = 1.15f; g.EnamelTop = 1.7f;
            if (kind == ToothKind.ThirdMolar)
            {
                g.Roots = new[] { (0f, 0.9f, 0.44f, 1f, 1f) };
                g.CanalHalf = 0.5f;
            }
            else if (upper)
            {
                var sp = kind == ToothKind.FirstMolar ? 1f : 0.7f;
                g.Roots = new[] { (0f, 0.1f, 0.24f, 0.95f, 0.8f), (-0.27f, -0.5f * sp, 0.22f, 1f, 1f), (0.27f, 0.7f * sp, 0.21f, 0.92f, 1f) };
                g.Trunk = 4.2f;
            }
            else
            {
                var sp = kind == ToothKind.FirstMolar ? 1f : 0.62f;
                g.Roots = new[] { (-0.27f, -0.5f * sp, 0.23f, 1f, 1f), (0.28f, 1.4f * sp, 0.21f, 0.93f, 1f) };
                g.Trunk = 3.2f;
            }
        }
        else if (g.Premolar)
        {
            g.Wc = g.W * 0.7f; g.Peak = 0.36f; g.TopNarrow = 0.55f;
            g.PulpTop = 0.5f; g.PulpHalf = 0.09f * g.W; g.CanalHalf = 0.48f;
            g.EnamelSide = 1.05f; g.EnamelTop = 1.55f;
            g.Roots = new[] { (0f, 0.7f, 0.5f, 1f, 1f) };
        }
        else
        {
            var canine = kind == ToothKind.Canine;
            g.Wc = g.W * 0.66f; g.Peak = canine ? 0.4f : 0.24f; g.TopNarrow = canine ? 0.45f : 0.22f;
            g.PulpTop = canine ? 0.44f : 0.4f; g.PulpHalf = (canine ? 0.085f : 0.1f) * g.W; g.CanalHalf = canine ? 0.52f : 0.44f;
            g.EnamelSide = 0.85f; g.EnamelTop = canine ? 1.4f : 1.0f;
            g.Roots = new[] { (0f, canine ? 1.0f : 0.6f, 0.5f, 1f, 1f) };
        }
        Geoms[fdi] = g;
        return g;
    }
}
