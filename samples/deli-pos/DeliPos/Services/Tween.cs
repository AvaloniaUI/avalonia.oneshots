using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace DeliPos.Services;

/// <summary>Frame-stepped tweens for the animations that are driven from code.</summary>
public static class Tween
{
    public static double OutCubic(double t) => 1 - Math.Pow(1 - t, 3);
    public static double InOutCubic(double t) => t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
    public static double OutBack(double t)
    {
        const double c1 = 1.70158, c3 = c1 + 1;
        return 1 + c3 * Math.Pow(t - 1, 3) + c1 * Math.Pow(t - 1, 2);
    }

    /// <summary>Calls <paramref name="step"/> with eased progress 0→1 over <paramref name="ms"/> milliseconds.</summary>
    public static Task Run(double ms, Action<double> step, Func<double, double>? ease = null)
    {
        var done = new TaskCompletionSource();
        var clock = Stopwatch.StartNew();
        ease ??= OutCubic;
        step(ease(0));
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (_, _) =>
        {
            var t = Math.Min(1, clock.ElapsedMilliseconds / ms);
            step(ease(t));
            if (t >= 1)
            {
                timer.Stop();
                done.TrySetResult();
            }
        };
        timer.Start();
        return done.Task;
    }
}
