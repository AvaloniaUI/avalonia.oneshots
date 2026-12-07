using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media;

namespace LinneaDental.Controls;

/// <summary>
/// The change from one consultation screen to the next: the old screen fades and drifts a little way out,
/// the new one fades in from the side it is coming from. Gentle rather than theatrical.
/// </summary>
public sealed class ConsultationTransition : IPageTransition
{
    /// <summary>Length of the whole change, in milliseconds.</summary>
    public double Duration { get; set; } = 400;

    /// <summary>How far, in pixels, a screen drifts while it fades.</summary>
    public double Distance { get; set; } = 44;

    public Task Start(Visual? from, Visual? to, bool forward, CancellationToken cancellationToken)
    {
        var top = TopLevel.GetTopLevel(to ?? from);
        if (cancellationToken.IsCancellationRequested || top is null)
        {
            Settle(from, to);
            return Task.CompletedTask;
        }

        var done = new TaskCompletionSource();
        var direction = forward ? 1.0 : -1.0;
        TimeSpan? started = null;

        if (to is not null)
        {
            to.Opacity = 0;
            to.IsVisible = true;
        }

        void Frame(TimeSpan now)
        {
            // A newer change has taken over both screens: leave them to it.
            if (cancellationToken.IsCancellationRequested)
            {
                done.TrySetResult();
                return;
            }
            started ??= now;
            var t = Math.Clamp((now - started.Value).TotalMilliseconds / Math.Max(1, Duration), 0, 1);

            if (from is not null)
            {
                // The outgoing screen leaves during the first 55 % of the change.
                var o = Ease.InOutCubic(t / 0.55);
                from.Opacity = 1 - o;
                from.RenderTransform = new TranslateTransform(-direction * Distance * 0.6 * o, 0);
            }
            if (to is not null)
            {
                // The incoming screen arrives during the last 70 %.
                var i = Ease.OutCubic((t - 0.3) / 0.7);
                to.Opacity = i;
                to.RenderTransform = new TranslateTransform(direction * Distance * (1 - i), 0);
            }

            if (t >= 1)
            {
                Settle(from, to);
                done.TrySetResult();
            }
            else
            {
                top.RequestAnimationFrame(Frame);
            }
        }

        top.RequestAnimationFrame(Frame);
        return done.Task;
    }

    private static void Settle(Visual? from, Visual? to)
    {
        if (from is not null)
        {
            from.IsVisible = false;
            from.Opacity = 1;
            from.RenderTransform = null;
        }
        if (to is not null)
        {
            to.IsVisible = true;
            to.Opacity = 1;
            to.RenderTransform = null;
        }
    }
}
