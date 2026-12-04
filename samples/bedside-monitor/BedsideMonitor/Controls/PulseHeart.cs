using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using BedsideMonitor.Simulation;

namespace BedsideMonitor.Controls;

/// <summary>Heart symbol that swells on every detected R wave and relaxes between beats.</summary>
public sealed class PulseHeart : Control
{
    private static readonly Geometry Heart =
        Geometry.Parse("M12 20.5 L4 11.4 A4.8 4.8 0 1 1 12 6.6 A4.8 4.8 0 1 1 20 11.4 Z");

    public static readonly StyledProperty<VitalsEngine?> EngineProperty =
        AvaloniaProperty.Register<PulseHeart, VitalsEngine?>(nameof(Engine));

    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<PulseHeart, IBrush?>(nameof(Fill));

    static PulseHeart() => AffectsRender<PulseHeart>(EngineProperty, FillProperty);

    public VitalsEngine? Engine
    {
        get => GetValue(EngineProperty);
        set => SetValue(EngineProperty, value);
    }

    public IBrush? Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        FrameTicker.Tick += OnFrame;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        FrameTicker.Tick -= OnFrame;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnFrame()
    {
        if (IsEffectivelyVisible) InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        if (size < 2 || Fill is null) return;

        var since = Engine is { } engine ? Math.Max(0, engine.Time - engine.LastBeatTime) : 10;
        var beat = Math.Exp(-since / 0.11);
        var scale = size / 24 * (0.74 + 0.26 * beat);
        var opacity = 0.42 + 0.58 * Math.Exp(-since / 0.2);

        var matrix = Matrix.CreateTranslation(-12, -13)
                     * Matrix.CreateScale(scale, scale)
                     * Matrix.CreateTranslation(Bounds.Width / 2, Bounds.Height / 2);
        using (context.PushOpacity(opacity))
        using (context.PushTransform(matrix))
            context.DrawGeometry(Fill, null, Heart);
    }
}
