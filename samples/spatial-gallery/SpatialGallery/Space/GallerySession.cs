using System;
using System.Collections.Generic;
using SpatialGallery.Models;

namespace SpatialGallery.Space;

/// <summary>The size of the view and the part of it that overlays leave clear.</summary>
public readonly struct Viewport
{
    public Viewport(double width, double height, double left, double top, double right, double bottom,
        double cornerWidth = 0, double cornerHeight = 0)
    {
        Width = width;
        Height = height;
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
        CornerWidth = cornerWidth;
        CornerHeight = cornerHeight;
        Focal = 0.9 * Math.Sqrt(Math.Max(1, width) * Math.Max(1, height));
    }

    public double Width { get; }

    public double Height { get; }

    public double Left { get; }

    public double Top { get; }

    public double Right { get; }

    public double Bottom { get; }

    /// <summary>Width of the detail card that takes the bottom right corner while a photo is framed.</summary>
    public double CornerWidth { get; }

    /// <summary>Height of that card.</summary>
    public double CornerHeight { get; }

    /// <summary>Focal length in pixels: the distance at which one world unit covers one pixel times itself.</summary>
    public double Focal { get; }

    public bool Equals(Viewport other) =>
        Width == other.Width && Height == other.Height && Left == other.Left && Top == other.Top &&
        Right == other.Right && Bottom == other.Bottom && CornerWidth == other.CornerWidth &&
        CornerHeight == other.CornerHeight;
}

/// <summary>A cluster near the camera, as listed in the overlay.</summary>
public readonly struct NearbyCluster
{
    public NearbyCluster(ClusterInfo info, PhotoCollection collection, int count, double distance)
    {
        Info = info;
        Collection = collection;
        Count = count;
        Distance = distance;
    }

    public ClusterInfo Info { get; }

    /// <summary>The collection the cluster is showing under the current filter.</summary>
    public PhotoCollection Collection { get; }

    public int Count { get; }

    public double Distance { get; }
}

/// <summary>Per-frame counters shown in the overlay.</summary>
public readonly struct GalleryStats
{
    public GalleryStats(int framesPerSecond, int chunks, int tiles, int cachedImages)
    {
        FramesPerSecond = framesPerSecond;
        Chunks = chunks;
        Tiles = tiles;
        CachedImages = cachedImages;
    }

    public int FramesPerSecond { get; }

    public int Chunks { get; }

    public int Tiles { get; }

    public int CachedImages { get; }
}

/// <summary>
/// The gallery's state: the catalogue, the filter, the loaded chunks of space, the camera and
/// the selection. The view draws it and feeds input into it; the view model drives it.
/// </summary>
public sealed class GallerySession
{
    // The space is a lattice of cells. Each cell holds one cluster of photos.
    public const double CellX = 2600;
    public const double CellY = 2000;
    public const double CellZ = 2800;

    // How far photos spread from the centre of their cluster.
    public const double SpreadX = 1150;
    public const double SpreadY = 860;
    public const double SpreadZ = 780;

    // The view volume, in world units ahead of the camera.
    public const double Near = 60;
    public const double NearFade = 270;
    public const double FogStart = 2400;
    public const double Far = 5400;

    // Far enough back to take in a whole cluster, and short of the layer of clusters behind:
    // CellZ - SpreadZ - jitter leaves the camera in the empty band between two layers.
    private const double ClusterViewDistance = 1800;
    private const double DriftSpeed = 150;

    /// <summary>A cluster closer than this to where the camera looks counts as the one in view.</summary>
    public const double HereDistance = 900;
    private const int MaxLoadedChunks = 72;

    private readonly Dictionary<(int, int, int), Cluster> _clusters = new();
    private readonly List<(int, int, int)> _evict = new();
    private readonly List<NearbyCluster> _nearby = new();
    private double _focusX;
    private double _focusY;
    private double _focusZ;
    private double _focusDistance;
    private bool _hasViewport;

    public GallerySession(Catalog catalog)
    {
        Catalog = catalog;
        Filter = catalog.Filter(null, -1);
        Viewport = new Viewport(1280, 800, 0, 0, 0, 0);
        ResetView(instant: true);
    }

    public Catalog Catalog { get; }

    public Camera Camera { get; } = new();

    public CatalogFilter Filter { get; private set; }

    public int FilterVersion { get; private set; }

    public Viewport Viewport { get; private set; }

    public Tile? Selected { get; private set; }

    public Tile? Hovered { get; private set; }

    /// <summary>Slow forward cruise when nothing else is moving the camera.</summary>
    public bool Drift { get; set; }

    /// <summary>Seconds of session time.</summary>
    public double Time { get; private set; }

    public IReadOnlyList<NearbyCluster> Nearby => _nearby;

    public int LoadedChunks => _clusters.Count;

    public event Action? SelectionChanged;

    public event Action? HoverChanged;

    public event Action? FilterChanged;

    public event Action? NearbyChanged;

    public event Action<GalleryStats>? StatsChanged;

    public void SetViewport(Viewport viewport)
    {
        var first = !_hasViewport;
        if (!first && viewport.Equals(Viewport))
            return;

        _hasViewport = true;
        Viewport = viewport;

        if (Selected is not null)
            FocusOn(Selected);
        else if (first)
            ResetView(instant: true);
    }

    /// <summary>Advances time and the camera. Returns true if the camera moved.</summary>
    public bool Advance(double dt)
    {
        Time += dt;
        var cruising = Drift && Selected is null && !Camera.IsDragging;
        var moved = Camera.Step(dt, cruising ? DriftSpeed : 0);

        // Leaving the framed photo, by any means, lets go of it.
        if (Selected is not null && !Camera.IsGliding)
        {
            var dx = Camera.X - _focusX;
            var dy = Camera.Y - _focusY;
            var dz = Camera.Z - _focusZ;
            if (Math.Sqrt(dx * dx + dy * dy + dz * dz) > _focusDistance * 0.55 + 40)
                Select(null);
        }

        return moved;
    }

    /// <summary>Returns the chunk for a cell, generating or re-filtering it if needed.</summary>
    public Cluster GetCluster(int i, int j, int k, long frame)
    {
        var key = (i, j, k);
        if (!_clusters.TryGetValue(key, out var cluster))
        {
            var info = ClusterInfo.Describe(i, j, k, Catalog.Collections.Count);
            cluster = new Cluster(info, BuildSlots(info));
            _clusters.Add(key, cluster);
            Populate(cluster, animate: Time < 2.0);
        }
        else if (cluster.FilterVersion != FilterVersion)
        {
            Populate(cluster, animate: true);
        }

        cluster.LastTouched = frame;
        return cluster;
    }

    /// <summary>Unloads chunks that have been out of view for a while.</summary>
    public void TrimChunks(long frame)
    {
        if (_clusters.Count <= MaxLoadedChunks)
            return;

        _evict.Clear();
        foreach (var pair in _clusters)
        {
            if (frame - pair.Value.LastTouched > 240 && !ReferenceEquals(pair.Value, Selected?.Cluster))
                _evict.Add(pair.Key);
        }

        foreach (var key in _evict)
            _clusters.Remove(key);
    }

    public void SetFilter(string? query, int collection)
    {
        var normalised = (query ?? string.Empty).Trim().ToLowerInvariant();
        if (normalised == Filter.Query && collection == Filter.Collection)
            return;

        Select(null);
        Filter = Catalog.Filter(normalised, collection);
        FilterVersion++;
        RefreshNearby();

        // A filter can empty the clusters in view. Rather than leave the camera staring at
        // nothing, head for the fullest cluster nearby that still holds a match.
        if (_nearby.Count > 0 && _nearby[0].Distance > HereDistance)
        {
            var best = _nearby[0];
            foreach (var candidate in _nearby)
            {
                if (candidate.Count > best.Count)
                    best = candidate;
            }

            FlyTo(best.Info);
        }

        FilterChanged?.Invoke();
    }

    public void Select(Tile? tile)
    {
        if (ReferenceEquals(tile, Selected))
        {
            if (tile is not null)
                FocusOn(tile);
            return;
        }

        Selected = tile;
        if (tile is not null)
            FocusOn(tile);
        SelectionChanged?.Invoke();
    }

    /// <summary>Moves the selection to the next or previous photo in the same cluster.</summary>
    public void SelectAdjacent(int step)
    {
        if (Selected is null)
            return;

        var tiles = Selected.Cluster.Tiles;
        if (tiles.Count < 2)
            return;

        var index = tiles.IndexOf(Selected);
        if (index < 0)
            return;

        Select(tiles[((index + step) % tiles.Count + tiles.Count) % tiles.Count]);
    }

    public void SetHover(Tile? tile)
    {
        if (ReferenceEquals(tile, Hovered))
            return;

        Hovered = tile;
        HoverChanged?.Invoke();
    }

    public void ResetView(bool instant = false)
    {
        Select(null);
        var home = ClusterInfo.Describe(0, 0, 0, Catalog.Collections.Count);
        var (x, y, z) = ClusterViewpoint(home);
        if (instant)
            Camera.JumpTo(x, y, z);
        else
            Camera.GlideTo(x, y, z);
    }

    public void FlyTo(ClusterInfo cluster)
    {
        Select(null);
        var (x, y, z) = ClusterViewpoint(cluster);
        Camera.GlideTo(x, y, z);
    }

    public void ReportStats(GalleryStats stats) => StatsChanged?.Invoke(stats);

    /// <summary>Recomputes the clusters closest to where the camera is looking.</summary>
    public void RefreshNearby(int max = 5)
    {
        var lookX = Camera.X;
        var lookY = Camera.Y;
        var lookZ = Camera.Z + ClusterViewDistance * 0.7;
        var ci = (int)Math.Floor(lookX / CellX);
        var cj = (int)Math.Floor(lookY / CellY);
        var ck = (int)Math.Floor(lookZ / CellZ);
        var collections = Catalog.Collections;

        _nearby.Clear();
        for (var radius = 2; radius <= 4 && _nearby.Count < max; radius += 2)
        {
            _nearby.Clear();
            for (var k = ck - radius; k <= ck + radius; k++)
            for (var j = cj - radius; j <= cj + radius; j++)
            for (var i = ci - radius; i <= ci + radius; i++)
            {
                var info = ClusterInfo.Describe(i, j, k, collections.Count);
                var count = Math.Min(info.Capacity, Filter.Pools[info.Home].Length);
                if (count == 0)
                    continue;

                var dx = info.X - lookX;
                var dy = info.Y - lookY;
                var dz = info.Z - lookZ;
                var shown = Filter.Collection >= 0 ? collections[Filter.Collection] : collections[info.Home];
                _nearby.Add(new NearbyCluster(info, shown, count, Math.Sqrt(dx * dx + dy * dy + dz * dz)));
            }
        }

        _nearby.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        if (_nearby.Count > max)
            _nearby.RemoveRange(max, _nearby.Count - max);

        NearbyChanged?.Invoke();
    }

    private (double X, double Y, double Z) ClusterViewpoint(ClusterInfo cluster)
    {
        // Shift sideways so the cluster sits in the part of the view the overlays leave clear.
        var view = Viewport;
        var scale = ClusterViewDistance / view.Focal;
        var offsetX = (view.Left - view.Right) / 2;
        var offsetY = (view.Top - view.Bottom) / 2;
        return (cluster.X - offsetX * scale, cluster.Y - offsetY * scale, cluster.Z - ClusterViewDistance);
    }

    private void FocusOn(Tile tile)
    {
        var view = Viewport;
        var right = view.Right;
        var bottom = view.Bottom;
        var clearWidth = Math.Max(120, view.Width - view.Left - right);
        var clearHeight = Math.Max(120, view.Height - view.Top - bottom);
        var pixelsPerUnit = Fit(tile, clearWidth, clearHeight);

        // The detail card takes the bottom right corner. Frame the photo beside it or above it,
        // whichever leaves the photo larger.
        if (view.CornerWidth > 0 && view.CornerHeight > 0)
        {
            var beside = Fit(tile, Math.Max(120, clearWidth - view.CornerWidth), clearHeight);
            var above = Fit(tile, clearWidth, Math.Max(120, clearHeight - view.CornerHeight));
            if (beside >= above)
                right += view.CornerWidth;
            else
                bottom += view.CornerHeight;

            pixelsPerUnit = Math.Max(beside, above);
        }

        var distance = Math.Max(NearFade + 40, view.Focal / pixelsPerUnit);
        var offsetX = (view.Left - right) / 2;
        var offsetY = (view.Top - bottom) / 2;

        _focusDistance = distance;
        _focusX = tile.X - offsetX * distance / view.Focal;
        _focusY = tile.Y - offsetY * distance / view.Focal;
        _focusZ = tile.Z - distance;
        Camera.GlideTo(_focusX, _focusY, _focusZ);
    }

    private static double Fit(Tile tile, double width, double height) =>
        Math.Min(width * 0.84 / tile.Width, height * 0.8 / tile.Height);

    private static Slot[] BuildSlots(ClusterInfo info)
    {
        // Best-candidate sampling: each slot takes the most isolated of a few random positions,
        // so photos spread out instead of piling up.
        var rng = new Rng(info.Seed ^ 0xA5A5F00Du);
        var slots = new Slot[info.Capacity];
        Span<double> px = stackalloc double[info.Capacity];
        Span<double> py = stackalloc double[info.Capacity];
        Span<double> pz = stackalloc double[info.Capacity];

        for (var s = 0; s < slots.Length; s++)
        {
            double bestX = 0, bestY = 0, bestZ = 0, bestScore = -1;
            for (var attempt = 0; attempt < 9; attempt++)
            {
                var x = rng.Bell();
                var y = rng.Bell();
                var z = rng.Bell();
                var score = double.MaxValue;
                for (var other = 0; other < s; other++)
                {
                    var dx = x - px[other];
                    var dy = y - py[other];
                    var dz = z - pz[other];
                    score = Math.Min(score, dx * dx + dy * dy + 0.3 * dz * dz);
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestX = x;
                    bestY = y;
                    bestZ = z;
                }
            }

            px[s] = bestX;
            py[s] = bestY;
            pz[s] = bestZ;
            slots[s] = new Slot(bestX * SpreadX, bestY * SpreadY, bestZ * SpreadZ, rng.Range(330, 620));
        }

        return slots;
    }

    private void Populate(Cluster cluster, bool animate)
    {
        cluster.Tiles.Clear();
        cluster.FilterVersion = FilterVersion;

        var info = cluster.Info;
        var pool = Filter.Pools[info.Home];
        var count = Math.Min(cluster.Slots.Length, pool.Length);
        if (count == 0)
            return;

        // Step through the pool by a stride that shares no factor with its length, so a
        // cluster never repeats a photo and neighbouring clusters show different ones.
        var stride = 1;
        foreach (var candidate in (ReadOnlySpan<int>)[23, 19, 17, 13, 11, 7])
        {
            if (pool.Length % candidate != 0)
            {
                stride = candidate;
                break;
            }
        }

        var start = (int)(info.Seed % (uint)pool.Length);
        for (var index = 0; index < count; index++)
        {
            var photo = Catalog.Photos[pool[(int)((start + (long)index * stride) % pool.Length)]];
            var slot = cluster.Slots[index];
            var width = photo.Aspect >= 1 ? slot.Size : slot.Size * photo.Aspect;
            var height = photo.Aspect >= 1 ? slot.Size / photo.Aspect : slot.Size;
            var born = animate ? Time + 0.04 + index * 0.02 : double.NegativeInfinity;
            cluster.Tiles.Add(new Tile(photo, cluster, index, info.X + slot.Dx, info.Y + slot.Dy, info.Z + slot.Dz,
                width, height, born));
        }
    }
}
