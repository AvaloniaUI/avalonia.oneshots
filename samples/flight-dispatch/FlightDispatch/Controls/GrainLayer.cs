using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace FlightDispatch.Controls;

/// <summary>Paints a fine paper grain: one small noise tile, generated once and repeated.</summary>
public class GrainLayer : Control
{
    private const int TileSize = 256;

    private static WriteableBitmap? s_tile;

    public GrainLayer()
    {
        IsHitTestVisible = false;
    }

    public override void Render(DrawingContext context)
    {
        s_tile ??= CreateTile();

        // Laid out by hand rather than with a tiled brush, which repeats at the bitmap's pixel
        // size on high-density screens and leaves gaps between tiles.
        var source = new Rect(0, 0, TileSize, TileSize);
        for (double y = 0; y < Bounds.Height; y += TileSize)
        {
            for (double x = 0; x < Bounds.Width; x += TileSize)
            {
                context.DrawImage(s_tile, source, new Rect(x, y, TileSize, TileSize));
            }
        }
    }

    private static WriteableBitmap CreateTile()
    {
        var bitmap = new WriteableBitmap(
            new PixelSize(TileSize, TileSize),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Premul);

        var random = new Random(1947);
        var pixels = new byte[TileSize * TileSize * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var roll = random.NextDouble();
            if (roll < 0.52)
            {
                // Dark fibre: warm brown at a very low alpha (premultiplied).
                var alpha = (byte)random.Next(3, 20);
                pixels[i] = (byte)(28 * alpha / 255);
                pixels[i + 1] = (byte)(48 * alpha / 255);
                pixels[i + 2] = (byte)(74 * alpha / 255);
                pixels[i + 3] = alpha;
            }
            else if (roll < 0.74)
            {
                // Light fleck.
                var alpha = (byte)random.Next(6, 34);
                pixels[i] = alpha;
                pixels[i + 1] = alpha;
                pixels[i + 2] = alpha;
                pixels[i + 3] = alpha;
            }
        }

        using (var buffer = bitmap.Lock())
        {
            for (var y = 0; y < TileSize; y++)
            {
                Marshal.Copy(pixels, y * TileSize * 4, buffer.Address + y * buffer.RowBytes, TileSize * 4);
            }
        }

        return bitmap;
    }
}
