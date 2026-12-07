using System;
using System.Collections.Generic;
using System.Diagnostics;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Lumenscope.Engine;

public readonly record struct TileKey(Specimen Specimen, int Level, int Tx, int Ty, int FocusQ);

/// <summary>A 256×256 block of packed stain densities, plus its colour bitmaps for each stain profile in use.</summary>
public sealed class Tile
{
    public TileKey Key { get; }
    internal byte[]? Dens;
    internal int Rows;
    public bool Ready => Rows >= TileEngine.Size;
    internal long LastUsed;
    internal readonly Dictionary<int, (int Version, WriteableBitmap Bitmap)> Colours = new();
    public Tile(TileKey key) { Key = key; }
}

/// <summary>
/// Generates tissue tiles on the UI thread under a per-frame time budget, so the browser build, which has a single
/// thread, never blocks. Densities are cached once and recoloured cheaply for every stain profile; jobs are rendered
/// a few rows at a time, the most important first, and the least recently used tiles are evicted.
/// </summary>
public sealed class TileEngine
{
    public const int Size = 256;
    public const int MaxLevel = 7;
    const int MaxTiles = 150;
    public const float FocusStep = 0.5f;

    public static TileEngine Shared { get; } = new();

    readonly Dictionary<TileKey, Tile> _tiles = new();
    readonly Dictionary<TileKey, (double Priority, int Age)> _wanted = new();
    readonly List<KeyValuePair<TileKey, (double Priority, int Age)>> _order = new();
    long _clock;

    /// <summary>Raised after a pump that finished at least one tile.</summary>
    public event Action? TilesCompleted;

    public static double LevelUm(int level) => 0.25 * (1 << level);

    /// <summary>The finest level whose pixels are no smaller than the view's pixels.</summary>
    public static int LevelFor(double umPerPx)
    {
        int l = 0;
        while (l < MaxLevel && LevelUm(l + 1) <= umPerPx * 1.05) l++;
        return l;
    }

    public static int QuantiseFocus(double focus) => (int)Math.Round(focus / FocusStep);

    public Tile? Get(in TileKey key)
    {
        if (_tiles.TryGetValue(key, out var t) && t.Ready) { t.LastUsed = _clock; return t; }
        return null;
    }

    /// <summary>Asks for a tile this frame; lower priority values render first.</summary>
    public void Request(in TileKey key, double priority)
    {
        if (_tiles.TryGetValue(key, out var t) && t.Ready) { t.LastUsed = _clock; return; }
        if (_wanted.TryGetValue(key, out var p) && p.Age == 0 && p.Priority <= priority) return;
        _wanted[key] = (priority, 0);
    }

    public bool HasWork => _wanted.Count > 0;

    /// <summary>Renders requested tiles for up to the given time. Returns true if requests remain.</summary>
    public bool Pump(double budgetMs)
    {
        _clock++;
        if (_wanted.Count == 0) return false;
        var sw = Stopwatch.StartNew();
        _order.Clear();
        _order.AddRange(_wanted);
        _order.Sort((a, b) => a.Value.Priority.CompareTo(b.Value.Priority));
        _wanted.Clear();
        bool completed = false;
        int i = 0;
        for (; i < _order.Count; i++)
        {
            var key = _order[i].Key;
            if (!_tiles.TryGetValue(key, out var tile))
            {
                tile = new Tile(key);
                _tiles[key] = tile;
                Evict();
            }
            tile.LastUsed = _clock;
            if (tile.Ready) continue;
            while (!tile.Ready && sw.Elapsed.TotalMilliseconds < budgetMs) RenderRows(tile, 8);
            if (tile.Ready) completed = true;
            else break;
        }
        // Whatever was not reached stays wanted until the views ask again.
        for (; i < _order.Count; i++)
        {
            var (pr, age) = _order[i].Value;
            if (age < 120 && (!_tiles.TryGetValue(_order[i].Key, out var t) || !t.Ready)) _wanted[_order[i].Key] = (pr, age + 1);
        }
        if (completed) TilesCompleted?.Invoke();
        return _wanted.Count > 0;
    }

    /// <summary>Drops pending requests (for example after a specimen change) so stale jobs do not run.</summary>
    public void ClearRequests() => _wanted.Clear();

    static void RenderRows(Tile tile, int rows)
    {
        var k = tile.Key;
        tile.Dens ??= new byte[Size * Size * 5];
        var model = k.Specimen.Model;
        float um = (float)LevelUm(k.Level);
        float focus = k.FocusQ * FocusStep;
        float detail = DetailFor(um, focus);
        float x0 = k.Tx * Size * um, y0 = k.Ty * Size * um;
        var dens = tile.Dens;
        int end = Math.Min(Size, tile.Rows + rows);
        for (int y = tile.Rows; y < end; y++)
        {
            var px = new Px { Y = y0 + (y + 0.5f) * um, Size = um, Focus = focus, Detail = detail };
            int o = y * Size * 5;
            for (int x = 0; x < Size; x++, o += 5)
            {
                px.X = x0 + (x + 0.5f) * um;
                var p = px;
                model.Sample(ref p, out var s);
                StainLut.Pack(in s, dens.AsSpan(o, 5));
            }
        }
        tile.Rows = end;
    }

    public static float DetailFor(float umPerPx, float focus) =>
        Noise.Smooth(2.2f, 0.45f, umPerPx) / (1f + 0.3f * MathF.Abs(focus));

    /// <summary>The colour bitmap of a ready tile for a stain profile, recoloured if the profile changed.</summary>
    public unsafe WriteableBitmap ColourFor(Tile tile, StainProfile profile)
    {
        if (tile.Colours.TryGetValue(profile.Id, out var c) && c.Version == profile.Version) return c.Bitmap;
        var bmp = c.Bitmap ?? new WriteableBitmap(new PixelSize(Size, Size), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var fb = bmp.Lock())
        {
            var lut = profile.Lut;
            if (fb.RowBytes == Size * 4) lut.Colourise(tile.Dens!, Size * Size, (uint*)fb.Address);
            else
            {
                var row = new byte[Size * 5];
                for (int y = 0; y < Size; y++)
                {
                    Buffer.BlockCopy(tile.Dens!, y * Size * 5, row, 0, row.Length);
                    lut.Colourise(row, Size, (uint*)((byte*)fb.Address + y * fb.RowBytes));
                }
            }
        }
        tile.Colours[profile.Id] = (profile.Version, bmp);
        return bmp;
    }

    void Evict()
    {
        if (_tiles.Count <= MaxTiles) return;
        Tile? oldest = null;
        foreach (var t in _tiles.Values)
            if (t.LastUsed < _clock - 1 && (oldest == null || t.LastUsed < oldest.LastUsed)) oldest = t;
        if (oldest == null) return;
        _tiles.Remove(oldest.Key);
        foreach (var c in oldest.Colours.Values) c.Bitmap.Dispose();
    }

    /// <summary>Renders an arbitrary region straight to pixels, for thumbnails, captures and the navigator.</summary>
    public static unsafe void RenderRegion(Specimen specimen, StainProfile profile, double cx, double cy, double umPerPx,
        double rotation, int w, int h, uint[] dst, int rowStart, int rowEnd, float focus = 0f, bool transparentGlass = false)
    {
        var model = specimen.Model;
        var lut = profile.Lut;
        float um = (float)umPerPx;
        float detail = DetailFor(um, focus);
        float cos = (float)Math.Cos(rotation), sin = (float)Math.Sin(rotation);
        for (int y = rowStart; y < rowEnd; y++)
        for (int x = 0; x < w; x++)
        {
            float vx = (x + 0.5f - w * 0.5f) * um, vy = (y + 0.5f - h * 0.5f) * um;
            var p = new Px
            {
                X = (float)cx + vx * cos + vy * sin,
                Y = (float)cy - vx * sin + vy * cos,
                Size = um, Focus = focus, Detail = detail
            };
            model.Sample(ref p, out var s);
            dst[y * w + x] = lut.Colour(in s, transparentGlass);
        }
    }

    public static unsafe WriteableBitmap ToBitmap(uint[] px, int w, int h)
    {
        var bmp = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var fb = bmp.Lock();
        fixed (uint* src = px)
            for (int y = 0; y < h; y++)
                Buffer.MemoryCopy(src + y * w, (byte*)fb.Address + y * fb.RowBytes, w * 4, w * 4);
        return bmp;
    }
}
