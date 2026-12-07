using System;
using Avalonia;
using Avalonia.Controls;

namespace ChargingKiosk.Controls;

/// <summary>
/// Base for custom-drawn controls that animate. Runs on the top level's animation frames,
/// so it works the same on desktop and in the browser, and stops when detached.
/// </summary>
public abstract class AnimatedControl : Control
{
    private bool _running;
    private TimeSpan? _last;

    /// <summary>Seconds this control has been animating.</summary>
    protected double Time { get; private set; }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_running)
            return;
        var top = TopLevel.GetTopLevel(this);
        if (top is null)
            return;
        _running = true;
        _last = null;
        top.RequestAnimationFrame(OnFrame);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _running = false;
    }

    private void OnFrame(TimeSpan now)
    {
        if (!_running)
            return;
        var top = TopLevel.GetTopLevel(this);
        if (top is null)
        {
            _running = false;
            return;
        }

        var dt = _last is null ? 0 : Math.Clamp((now - _last.Value).TotalSeconds, 0, 0.1);
        _last = now;
        Time += dt;
        if (IsEffectivelyVisible)
        {
            Step(dt);
            InvalidateVisual();
        }

        top.RequestAnimationFrame(OnFrame);
    }

    protected virtual void Step(double dt)
    {
    }

    protected static double Ease(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
