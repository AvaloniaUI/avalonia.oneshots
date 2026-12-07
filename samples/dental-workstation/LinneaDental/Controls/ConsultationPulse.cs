using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using LinneaDental.Drawing;
using LinneaDental.Models;

namespace LinneaDental.Controls;

/// <summary>
/// Lies over a non-interactive <see cref="DentalChartControl"/> of the same size and draws one soft copper
/// ripple around each of the given teeth, to show where on the arch the conversation is. It plays once when it
/// appears and again whenever the teeth change. It takes no input.
/// </summary>
public sealed class ConsultationPulse : Control
{
    public static readonly StyledProperty<IReadOnlyList<int>?> TeethProperty =
        AvaloniaProperty.Register<ConsultationPulse, IReadOnlyList<int>?>(nameof(Teeth));

    public static readonly StyledProperty<bool> CompactProperty =
        AvaloniaProperty.Register<ConsultationPulse, bool>(nameof(Compact));

    public static readonly StyledProperty<double> DelayProperty =
        AvaloniaProperty.Register<ConsultationPulse, double>(nameof(Delay), 520);

    public static readonly StyledProperty<bool> HoldProperty =
        AvaloniaProperty.Register<ConsultationPulse, bool>(nameof(Hold));

    private const double Length = 1500;
    private readonly FrameAnimator _animator;
    private double _elapsed;
    private bool _playing;

    static ConsultationPulse()
    {
        IsHitTestVisibleProperty.OverrideDefaultValue<ConsultationPulse>(false);
        AffectsRender<ConsultationPulse>(CompactProperty, HoldProperty);
    }

    public ConsultationPulse()
    {
        _animator = new FrameAnimator(this, Tick);
    }

    /// <summary>FDI numbers of the teeth to ripple around.</summary>
    public IReadOnlyList<int>? Teeth
    {
        get => GetValue(TeethProperty);
        set => SetValue(TeethProperty, value);
    }

    /// <summary>Set to match the chart underneath, whose margins differ when compact.</summary>
    public bool Compact
    {
        get => GetValue(CompactProperty);
        set => SetValue(CompactProperty, value);
    }

    /// <summary>Leave a thin copper ring around each tooth once the ripple has passed, so the place stays marked.</summary>
    public bool Hold
    {
        get => GetValue(HoldProperty);
        set => SetValue(HoldProperty, value);
    }

    /// <summary>Milliseconds to wait before the ripple begins.</summary>
    public double Delay
    {
        get => GetValue(DelayProperty);
        set => SetValue(DelayProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TeethProperty) Play();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Play();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _animator.Stop();
        _playing = false;
    }

    private void Play()
    {
        _elapsed = 0;
        _playing = Teeth is { Count: > 0 };
        if (_playing) _animator.Start();
        InvalidateVisual();
    }

    private bool Tick(double dt)
    {
        _elapsed += dt * 1000;
        if (_elapsed >= Delay + Length)
        {
            _playing = false;
            _elapsed = Delay + Length;
        }
        InvalidateVisual();
        return _playing;
    }

    public override void Render(DrawingContext dc)
    {
        var teeth = Teeth;
        if (teeth is null || teeth.Count == 0 || Bounds.Width < 10 || Bounds.Height < 10) return;
        var t = Math.Clamp((_elapsed - Delay) / Length, 0, 1);
        if (!Hold && (!_playing || t <= 0 || t >= 1)) return;

        // The same placement of the arches as the chart underneath.
        var pad = Compact ? 4.0 : 10.0;
        var w = Math.Max(40, Bounds.Width - 2 * pad);
        var h = Math.Max(40, Bounds.Height - 2 * pad);
        var arch = ArchLayout.Get(w / h > 1.42 ? ArchArrangement.SideBySide : ArchArrangement.Stacked);
        var scale = Math.Min(w / arch.Size.Width, h / arch.Size.Height);
        var ox = pad + (w - arch.Size.Width * scale) / 2;
        var oy = pad + (h - arch.Size.Height * scale) / 2;

        if (Hold && t > 0)
        {
            var settle = Ease.OutCubic(t);
            foreach (var fdi in teeth)
            {
                if (!Models.Teeth.IsValid(fdi) || !arch.Poses.TryGetValue(fdi, out var pose)) continue;
                var centre = new Point(ox + pose.Centre.X * scale, oy + pose.Centre.Y * scale);
                var m = ToothArt.OcclusalMatrix(centre, pose.Distal, pose.Buccal, scale);
                if (scale < 3)
                {
                    // On a small locator the tooth itself is only a few pixels across: mark the spot with a round ring.
                    var d = ToothArt.Dimensions(fdi);
                    var radius = Math.Max(10, Math.Max(d.Width, d.Depth) * scale * 0.5 + 5);
                    dc.DrawEllipse(Palette.Brush(Palette.Copper, 0.13 * settle), new Pen(Palette.Brush(Palette.Copper, 0.9 * settle), 1.8), centre, radius, radius);
                }
                else
                {
                    using (dc.PushTransform(Matrix.CreateScale(1.24, 1.24) * m))
                        dc.DrawGeometry(null, new Pen(Palette.Brush(Palette.Copper, 0.85 * settle), 1.5 / scale / 1.24), ToothArt.OcclusalOutline(fdi));
                }
            }
        }
        if (!_playing) return;

        // Two rings a beat apart read as a single calm ripple.
        for (var ring = 0; ring < 2; ring++)
        {
            var rt = t * 1.35 - ring * 0.35;
            if (rt <= 0 || rt >= 1) continue;
            var grow = 1.2 + 0.85 * Ease.OutCubic(rt);
            var opacity = 0.75 * (1 - rt) * Math.Min(1, rt * 6);
            foreach (var fdi in teeth)
            {
                if (!Models.Teeth.IsValid(fdi) || !arch.Poses.TryGetValue(fdi, out var pose)) continue;
                var centre = new Point(ox + pose.Centre.X * scale, oy + pose.Centre.Y * scale);
                var m = ToothArt.OcclusalMatrix(centre, pose.Distal, pose.Buccal, scale);
                using (dc.PushTransform(Matrix.CreateScale(grow, grow) * m))
                    dc.DrawGeometry(null, new Pen(Palette.Brush(Palette.Copper, opacity), 1.6 / scale / grow), ToothArt.OcclusalOutline(fdi));
            }
        }
    }
}
