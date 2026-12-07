using System;
using System.Collections.Generic;
using System.Diagnostics;
using Avalonia.Threading;

namespace Lumenscope.Engine;

/// <summary>A slice of background work that runs a little each frame. Return true when finished.</summary>
public delegate bool FrameJob(Stopwatch clock, double budgetMs);

/// <summary>
/// The single heartbeat of the app. Each frame it advances animations, then spends a fixed budget on tile
/// generation and queued jobs (thumbnails, analysis), and sleeps when nothing is pending.
/// </summary>
public static class FrameLoop
{
    static readonly DispatcherTimer s_timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(15) };
    static readonly LinkedList<FrameJob> s_jobs = new();
    static readonly Stopwatch s_clock = new();
    static bool s_wake;
    static TimeSpan s_last;

    /// <summary>Per-frame animation callback with the elapsed seconds since the previous frame.</summary>
    public static event Action<double>? Tick;

    public static double Budget { get; } = OperatingSystem.IsBrowser() ? 9 : 14;

    static FrameLoop()
    {
        s_timer.Tick += (_, _) => Step();
        s_clock.Start();
    }

    /// <summary>Asks for at least one more frame.</summary>
    public static void Wake()
    {
        s_wake = true;
        if (!s_timer.IsEnabled) { s_last = s_clock.Elapsed; s_timer.Start(); }
    }

    public static void Enqueue(FrameJob job, bool urgent = false)
    {
        if (urgent) s_jobs.AddFirst(job); else s_jobs.AddLast(job);
        Wake();
    }

    static void Step()
    {
        var now = s_clock.Elapsed;
        double dt = Math.Clamp((now - s_last).TotalSeconds, 0.001, 0.1);
        s_last = now;
        s_wake = false;
        Tick?.Invoke(dt);

        var sw = Stopwatch.StartNew();
        bool tilesLeft = TileEngine.Shared.Pump(Budget * 0.75);
        while (s_jobs.First != null && sw.Elapsed.TotalMilliseconds < Budget)
        {
            var job = s_jobs.First.Value;
            bool done;
            try { done = job(sw, Budget); }
            catch (Exception ex) { Debug.WriteLine(ex); done = true; }
            if (done) s_jobs.RemoveFirst();
            else break;
        }
        if (!s_wake && !tilesLeft && s_jobs.Count == 0) s_timer.Stop();
    }
}
