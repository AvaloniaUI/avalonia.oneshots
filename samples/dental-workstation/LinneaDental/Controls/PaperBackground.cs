using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using LinneaDental.Drawing;

namespace LinneaDental.Controls;

public enum PaperTone { Porcelain, Sage, Paper, White }

/// <summary>
/// A subtle paper texture: a small tile of grain and fibres generated once per tone and repeated across the control.
/// </summary>
public sealed class PaperBackground : Control
{
    public static readonly StyledProperty<PaperTone> ToneProperty =
        AvaloniaProperty.Register<PaperBackground, PaperTone>(nameof(Tone));

    private const int Tile = 192;
    private static readonly Dictionary<PaperTone, (WriteableBitmap Tile, IBrush Flat)> Tiles = new();

    static PaperBackground()
    {
        AffectsRender<PaperBackground>(ToneProperty);
    }

    public PaperTone Tone
    {
        get => GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }

    public override void Render(DrawingContext dc)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        var (tile, flat) = TileFor(Tone);
        var area = new Rect(Bounds.Size);
        // The flat tone goes down first so that any hairline between tiles at a fractional display scale is invisible.
        dc.DrawRectangle(flat, null, area);
        // The tiles are laid by hand: a tiled ImageBrush draws its bitmap at device size on a high-density
        // browser canvas, leaving gaps between half-sized tiles.
        using (dc.PushClip(area))
        {
            var source = new Rect(0, 0, Tile, Tile);
            for (double y = 0; y < area.Height; y += Tile)
            for (double x = 0; x < area.Width; x += Tile)
                dc.DrawImage(tile, source, new Rect(x, y, Tile, Tile));
        }
    }

    private static (WriteableBitmap Tile, IBrush Flat) TileFor(PaperTone tone)
    {
        if (Tiles.TryGetValue(tone, out var t)) return t;
        var colour = tone switch
        {
            PaperTone.Sage => Palette.SageMist,
            PaperTone.Paper => Palette.Paper,
            PaperTone.White => Palette.White,
            _ => Palette.Porcelain
        };
        t = (CreateTile(colour, 4 + (int)tone), new ImmutableSolidColorBrush(colour));
        Tiles[tone] = t;
        return t;
    }

    private static unsafe WriteableBitmap CreateTile(Color colour, int seed)
    {
        var rng = new Random(seed);
        var shade = new float[Tile * Tile];
        // Fine grain.
        for (var i = 0; i < shade.Length; i++) shade[i] = (float)(rng.NextDouble() - 0.5) * 5.5f;
        // Soft mottling: a few broad, faint blotches that wrap at the edges.
        for (var n = 0; n < 26; n++)
        {
            var cx = rng.Next(Tile);
            var cy = rng.Next(Tile);
            var r = 10 + rng.Next(22);
            var amp = (float)(rng.NextDouble() - 0.5) * 3.2f;
            for (var dy = -r; dy <= r; dy++)
            for (var dx = -r; dx <= r; dx++)
            {
                var d2 = dx * dx + dy * dy;
                if (d2 > r * r) continue;
                var f = 1f - (float)Math.Sqrt(d2) / r;
                shade[Wrap(cy + dy) * Tile + Wrap(cx + dx)] += amp * f * f;
            }
        }
        // Fibres: short, slightly darker or lighter hairs.
        for (var n = 0; n < 70; n++)
        {
            double x = rng.Next(Tile), y = rng.Next(Tile);
            var angle = rng.NextDouble() * Math.PI * 2;
            var len = 5 + rng.Next(16);
            var amp = rng.NextDouble() < 0.6 ? -4.5f : 4f;
            for (var k = 0; k < len; k++)
            {
                shade[Wrap((int)y) * Tile + Wrap((int)x)] += amp;
                angle += (rng.NextDouble() - 0.5) * 0.35;
                x += Math.Cos(angle);
                y += Math.Sin(angle);
            }
        }

        var bmp = new WriteableBitmap(new PixelSize(Tile, Tile), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using var fb = bmp.Lock();
        for (var y = 0; y < Tile; y++)
        {
            var row = (byte*)fb.Address + y * fb.RowBytes;
            for (var x = 0; x < Tile; x++)
            {
                var v = shade[y * Tile + x];
                row[x * 4 + 0] = Clamp(colour.B + v * 1.15f);
                row[x * 4 + 1] = Clamp(colour.G + v);
                row[x * 4 + 2] = Clamp(colour.R + v * 0.95f);
                row[x * 4 + 3] = 255;
            }
        }
        return bmp;

        static int Wrap(int v) => ((v % Tile) + Tile) % Tile;
        static byte Clamp(float v) => (byte)Math.Clamp(v, 0f, 255f);
    }
}
