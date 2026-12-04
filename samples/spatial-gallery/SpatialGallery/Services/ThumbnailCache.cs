using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using SpatialGallery.Models;

namespace SpatialGallery.Services;

/// <summary>
/// Downloads, decodes and caches photo thumbnails. Requests are served nearest-first with a
/// cap on parallel downloads; decoding is rationed per frame so it never stalls the animation;
/// the least recently drawn bitmaps are released once the cache is over capacity.
/// </summary>
public sealed class ThumbnailCache
{
    private const int MaxParallelDownloads = 6;
    private const int Capacity = 170;
    private const int ThumbnailSide = 360;
    private const int LargeSide = 1080;
    private const double DecodeBudgetMs = 3.0;

    private enum State
    {
        Idle,
        Loading,
        Decoding,
        Ready,
        Failed,
    }

    private sealed class Entry
    {
        public Entry(Photo photo) => Photo = photo;

        public Photo Photo { get; }
        public State State;
        public Bitmap? Bitmap;
        public byte[]? Bytes;
        public long LastUsed;
        public double Priority;
        public double ReadyAt;
        public double RetryAt;
    }

    private readonly HttpClient _http = new();
    private readonly Dictionary<int, Entry> _entries = new();
    private readonly Queue<Entry> _decodeQueue = new();
    private readonly List<Entry> _evictable = new();
    private readonly List<Bitmap> _retired = new();
    private Entry? _large;
    private int _downloads;
    private int _ready;
    private bool _wanted;
    private double _now;

    /// <summary>Raised when a download finishes, so the view knows to draw again.</summary>
    public event Action? Updated;

    public int CachedCount => _ready;

    public bool IsBusy => _downloads > 0 || _decodeQueue.Count > 0;

    /// <summary>
    /// Returns the thumbnail if it is ready and records that it is wanted this frame.
    /// A lower priority value is fetched sooner.
    /// </summary>
    public Bitmap? Get(Photo photo, double priority, long frame, out double readyAt)
    {
        if (!_entries.TryGetValue(photo.Id, out var entry))
        {
            entry = new Entry(photo);
            _entries.Add(photo.Id, entry);
        }

        entry.LastUsed = frame;
        entry.Priority = priority;
        readyAt = entry.ReadyAt;
        if (entry.State is State.Idle or State.Failed)
            _wanted = true;
        return entry.Bitmap;
    }

    /// <summary>Asks for a sharper version of one photo, replacing any earlier request.</summary>
    public void SetLarge(Photo? photo)
    {
        if (_large is not null && ReferenceEquals(_large.Photo, photo))
            return;

        if (_large?.Bitmap is { } old)
            _retired.Add(old);

        _large = photo is null ? null : new Entry(photo);
        if (_large is not null)
            _ = DownloadAsync(_large, large: true);
    }

    public Bitmap? GetLarge(Photo photo) =>
        _large is not null && ReferenceEquals(_large.Photo, photo) ? _large.Bitmap : null;

    /// <summary>Starts downloads and decodes what has arrived. Call once per frame.</summary>
    public void Pump(long frame, double now, bool allowLargeDecode)
    {
        _now = now;

        var started = Stopwatch.GetTimestamp();
        while (_decodeQueue.Count > 0)
        {
            Decode(_decodeQueue.Dequeue(), now, large: false);
            if (Stopwatch.GetElapsedTime(started).TotalMilliseconds > DecodeBudgetMs)
                break;
        }

        if (allowLargeDecode && _large is { State: State.Decoding } large)
            Decode(large, now, large: true);

        if (!_wanted || _downloads >= MaxParallelDownloads)
            return;

        // Take the most urgent photo that was asked for in the last couple of frames.
        Entry? best = null;
        var more = false;
        foreach (var entry in _entries.Values)
        {
            if (frame - entry.LastUsed > 2)
                continue;
            if (entry.State == State.Failed && now < entry.RetryAt)
                continue;
            if (entry.State is not (State.Idle or State.Failed))
                continue;

            if (best is null || entry.Priority < best.Priority)
            {
                more |= best is not null;
                best = entry;
            }
            else
            {
                more = true;
            }
        }

        _wanted = more;
        if (best is not null)
            _ = DownloadAsync(best, large: false);
    }

    /// <summary>
    /// Releases bitmaps that have not been drawn for a while. Call only just before the draw
    /// list is rebuilt, so nothing still on screen holds a released bitmap.
    /// </summary>
    public void Evict(long frame)
    {
        foreach (var bitmap in _retired)
            bitmap.Dispose();
        _retired.Clear();

        if (_ready <= Capacity + 10)
            return;

        _evictable.Clear();
        foreach (var entry in _entries.Values)
        {
            if (entry.State == State.Ready && frame - entry.LastUsed > 45)
                _evictable.Add(entry);
        }

        _evictable.Sort(static (a, b) => a.LastUsed.CompareTo(b.LastUsed));
        var excess = _ready - Capacity;
        for (var i = 0; i < _evictable.Count && excess > 0; i++, excess--)
        {
            var entry = _evictable[i];
            entry.Bitmap?.Dispose();
            entry.Bitmap = null;
            entry.State = State.Idle;
            entry.ReadyAt = 0;
            _ready--;
        }

        _evictable.Clear();
    }

    private async Task DownloadAsync(Entry entry, bool large)
    {
        entry.State = State.Loading;
        if (!large)
            _downloads++;

        try
        {
            var bytes = await _http.GetByteArrayAsync(UrlFor(entry.Photo, large ? LargeSide : ThumbnailSide));
            if (large && !ReferenceEquals(entry, _large))
                return; // replaced by a newer request while downloading

            entry.Bytes = bytes;
            entry.State = State.Decoding;
            if (!large)
                _decodeQueue.Enqueue(entry);
        }
        catch (Exception)
        {
            // Offline or blocked: the tile keeps its colour placeholder and tries again later.
            entry.State = State.Failed;
            entry.RetryAt = _now + 20;
        }
        finally
        {
            if (!large)
                _downloads--;
        }

        Updated?.Invoke();
    }

    private void Decode(Entry entry, double now, bool large)
    {
        var bytes = entry.Bytes;
        entry.Bytes = null;
        if (bytes is null)
        {
            entry.State = State.Failed;
            entry.RetryAt = now + 30;
            return;
        }

        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            entry.Bitmap = new Bitmap(stream);
            entry.State = State.Ready;
            entry.ReadyAt = now;
            if (!large)
                _ready++;
        }
        catch (Exception)
        {
            entry.State = State.Failed;
            entry.RetryAt = now + 30;
        }
    }

    private static string UrlFor(Photo photo, int side)
    {
        var width = photo.Aspect >= 1 ? side : (int)Math.Round(side * photo.Aspect);
        var height = photo.Aspect >= 1 ? (int)Math.Round(side / photo.Aspect) : side;
        return string.Create(CultureInfo.InvariantCulture,
            $"https://picsum.photos/id/{photo.Id}/{width}/{height}");
    }
}
