using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace LinneaDental.Controls;

/// <summary>
/// Eases its content in when it appears: a fade with a small rise, and optionally a slight growth for
/// illustrations. Used in the patient consultation so that each screen settles into place a part at a time.
/// </summary>
public sealed class ConsultationReveal : Decorator
{
    public static readonly StyledProperty<double> DelayProperty =
        AvaloniaProperty.Register<ConsultationReveal, double>(nameof(Delay));

    public static readonly StyledProperty<double> DurationProperty =
        AvaloniaProperty.Register<ConsultationReveal, double>(nameof(Duration), 520);

    public static readonly StyledProperty<double> RiseProperty =
        AvaloniaProperty.Register<ConsultationReveal, double>(nameof(Rise), 14);

    public static readonly StyledProperty<double> GrowFromProperty =
        AvaloniaProperty.Register<ConsultationReveal, double>(nameof(GrowFrom), 1);

    private readonly FrameAnimator _animator;
    private double _elapsed;

    public ConsultationReveal()
    {
        _animator = new FrameAnimator(this, Tick);
        RenderTransformOrigin = RelativePoint.Center;
    }

    /// <summary>Milliseconds to wait before the content starts to appear.</summary>
    public double Delay
    {
        get => GetValue(DelayProperty);
        set => SetValue(DelayProperty, value);
    }

    /// <summary>Milliseconds the content takes to settle.</summary>
    public double Duration
    {
        get => GetValue(DurationProperty);
        set => SetValue(DurationProperty, value);
    }

    /// <summary>Pixels the content rises through as it appears.</summary>
    public double Rise
    {
        get => GetValue(RiseProperty);
        set => SetValue(RiseProperty, value);
    }

    /// <summary>Scale the content starts from; 1 means no growth.</summary>
    public double GrowFrom
    {
        get => GetValue(GrowFromProperty);
        set => SetValue(GrowFromProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _elapsed = 0;
        Apply(0);
        _animator.Start();
        // Without a frame clock there is nothing to animate with: show the content as it is.
        if (!_animator.IsRunning) Apply(1);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _animator.Stop();
        Apply(1);
    }

    private bool Tick(double dt)
    {
        _elapsed += dt * 1000;
        var t = Math.Clamp((_elapsed - Delay) / Math.Max(1, Duration), 0, 1);
        Apply(t);
        return t < 1;
    }

    private void Apply(double t)
    {
        var e = Ease.OutCubic(t);
        Opacity = e;
        if (t >= 1)
        {
            RenderTransform = null;
            return;
        }
        var scale = Ease.Lerp(GrowFrom, 1, e);
        RenderTransform = new MatrixTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(0, Rise * (1 - e)));
    }
}
