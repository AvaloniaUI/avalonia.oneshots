using System;
using System.Collections.Generic;
using Avalonia.Media.Imaging;

namespace Lumenscope.Engine;

/// <summary>
/// Renders whole-slide overviews and region captures a few rows per frame and caches the results,
/// so the collection, the navigator and the journal never stall the canvas.
/// </summary>
public static class Thumbnails
{
    static readonly Dictionary<string, WriteableBitmap> s_cache = new();
    static readonly Dictionary<string, List<Action<WriteableBitmap>>> s_pending = new();
    static readonly Dictionary<StainKind, StainProfile> s_profiles = new();

    public static StainProfile ProfileFor(StainKind kind)
    {
        if (!s_profiles.TryGetValue(kind, out var p)) { p = new StainProfile(); p.Set(kind); s_profiles[kind] = p; }
        return p;
    }

    /// <summary>Whole-slide overview fitted in w×h with transparent glass. Calls back when ready (immediately if cached).</summary>
    public static WriteableBitmap? Overview(Specimen s, StainKind kind, int w, int h, Action<WriteableBitmap>? ready = null)
    {
        string key = $"ov:{s.Id}:{kind}:{w}x{h}";
        // Cached: hand it back directly. The callback is only for later completion, never from inside a render pass.
        if (s_cache.TryGetValue(key, out var bmp)) return bmp;
        double um = Math.Max(s.Width / w, s.Height / h);
        Render(key, s, ProfileFor(kind), s.Width / 2, s.Height / 2, um, 0, w, h, 0, true, ready);
        return null;
    }

    /// <summary>Renders an arbitrary camera view (for journal captures and report figures).</summary>
    public static void Capture(Specimen s, StainProfile profile, double cx, double cy, double umPerPx, double rotation, double focus,
        int w, int h, Action<WriteableBitmap> ready)
    {
        // A private copy keeps later adjustments from changing a capture that is still rendering.
        var p = new StainProfile(); p.CopyFrom(profile);
        Render(null, s, p, cx, cy, umPerPx, rotation, w, h, (float)focus, false, ready, urgent: true);
    }

    static void Render(string? key, Specimen s, StainProfile profile, double cx, double cy, double um, double rot, int w, int h,
        float focus, bool transparent, Action<WriteableBitmap>? ready, bool urgent = false)
    {
        if (key != null)
        {
            if (s_pending.TryGetValue(key, out var list)) { if (ready != null) list.Add(ready); return; }
            s_pending[key] = ready != null ? new List<Action<WriteableBitmap>> { ready } : new List<Action<WriteableBitmap>>();
        }
        var px = new uint[w * h];
        int row = 0;
        FrameLoop.Enqueue((clock, budget) =>
        {
            while (row < h && clock.Elapsed.TotalMilliseconds < budget)
            {
                int end = Math.Min(h, row + 2);
                TileEngine.RenderRegion(s, profile, cx, cy, um, rot, w, h, px, row, end, focus, transparent);
                row = end;
            }
            if (row < h) return false;
            var bmp = TileEngine.ToBitmap(px, w, h);
            if (key != null)
            {
                s_cache[key] = bmp;
                if (s_pending.Remove(key, out var cbs)) foreach (var cb in cbs) cb(bmp);
            }
            else ready?.Invoke(bmp);
            return true;
        }, urgent);
    }
}
