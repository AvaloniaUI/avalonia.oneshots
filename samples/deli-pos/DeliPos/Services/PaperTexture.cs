using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace DeliPos.Services;

/// <summary>
/// Makes the paper grain once, in memory: a small seamless tile of speckle and fibre
/// that is laid over flat colour. Nothing is loaded from disk or the network.
/// It is drawn by <see cref="DeliPos.Controls.Grain"/>, tile by tile.
/// </summary>
public static class PaperTexture
{
    public const int Size = 192;
    private static Bitmap? _soft, _strong;

    /// <summary>The faint grain laid over large surfaces.</summary>
    public static Bitmap Soft => _soft ??= Create(11, 0.10);
    /// <summary>The heavier grain behind product illustrations.</summary>
    public static Bitmap Strong => _strong ??= Create(29, 0.17);

    private static Bitmap Create(int seed, double strength)
    {
        const int size = Size;
        var rng = new Random(seed);
        var grain = new float[size * size];

        for (var i = 0; i < grain.Length; i++)
            grain[i] = (float)((rng.NextDouble() - 0.5) * 0.9);

        // Fibres: short, nearly horizontal streaks that wrap round the tile edges.
        for (var f = 0; f < 150; f++)
        {
            double x = rng.Next(size), y = rng.Next(size);
            var len = 6 + rng.Next(22);
            var dy = (rng.NextDouble() - 0.5) * 0.5;
            var v = (float)((rng.NextDouble() < 0.6 ? -1 : 1) * (0.5 + rng.NextDouble() * 0.7));
            for (var s = 0; s < len; s++)
            {
                var px = ((int)(x + s) % size + size) % size;
                var py = ((int)Math.Round(y + s * dy) % size + size) % size;
                grain[py * size + px] += v * (float)Math.Sin(Math.PI * s / len);
            }
        }

        var pixels = new byte[size * size * 4];
        for (var i = 0; i < grain.Length; i++)
        {
            var g = grain[i];
            var alpha = (byte)Math.Clamp(Math.Abs(g) * 255 * strength, 0, 255);
            var tone = g < 0 ? (byte)40 : (byte)255;
            var pre = (byte)(tone * alpha / 255);
            pixels[i * 4 + 0] = pre;                         // B (premultiplied)
            pixels[i * 4 + 1] = pre;                         // G
            pixels[i * 4 + 2] = g < 0 ? (byte)(pre * 1.15 > 255 ? 255 : pre * 1.15) : pre; // R: grain leans warm
            pixels[i * 4 + 3] = alpha;
        }

        var bmp = new WriteableBitmap(new PixelSize(size, size), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var fb = bmp.Lock())
        {
            for (var row = 0; row < size; row++)
                Marshal.Copy(pixels, row * size * 4, fb.Address + row * fb.RowBytes, size * 4);
        }

        return bmp;
    }
}
