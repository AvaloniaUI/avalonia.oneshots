using System;
using Avalonia.Controls;

namespace LinneaDental.Controls;

/// <summary>
/// Drives custom-drawn animation from the compositor's frame clock. The tick callback receives the
/// elapsed seconds and returns true while there is more to animate; the loop stops itself otherwise.
/// </summary>
public sealed class FrameAnimator
{
    private readonly Control _owner;
    private readonly Func<double, bool> _tick;
    private TimeSpan? _last;
    private bool _running;

    public FrameAnimator(Control owner, Func<double, bool> tick)
    {
        _owner = owner;
        _tick = tick;
    }

    public bool IsRunning => _running;

    public void Start()
    {
        if (_running) return;
        var top = TopLevel.GetTopLevel(_owner);
        if (top is null) return;
        _running = true;
        _last = null;
        top.RequestAnimationFrame(OnFrame);
    }

    public void Stop() => _running = false;

    private void OnFrame(TimeSpan now)
    {
        if (!_running) return;
        var dt = _last is { } l ? Math.Clamp((now - l).TotalSeconds, 0, 0.1) : 0.016;
        _last = now;
        var more = _tick(dt);
        var top = TopLevel.GetTopLevel(_owner);
        if (more && top is not null) top.RequestAnimationFrame(OnFrame);
        else _running = false;
    }
}

public static class Ease
{
    public static double OutCubic(double t) => 1 - Math.Pow(1 - Math.Clamp(t, 0, 1), 3);
    public static double InOutCubic(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
    }
    public static double OutBack(double t)
    {
        t = Math.Clamp(t, 0, 1);
        const double c1 = 1.70158, c3 = c1 + 1;
        return 1 + c3 * Math.Pow(t - 1, 3) + c1 * Math.Pow(t - 1, 2);
    }
    public static double Lerp(double a, double b, double t) => a + (b - a) * t;

    /// <summary>Moves a value towards a target at a rate that completes in about <paramref name="seconds"/>.</summary>
    public static double Approach(double value, double target, double dt, double seconds)
    {
        var step = dt / Math.Max(0.001, seconds);
        return value < target ? Math.Min(target, value + step) : Math.Max(target, value - step);
    }
}
