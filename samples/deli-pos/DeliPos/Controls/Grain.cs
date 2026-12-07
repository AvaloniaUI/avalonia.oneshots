using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using DeliPos.Services;

namespace DeliPos.Controls;

/// <summary>
/// Paper grain over whatever sits beneath it. The tile is drawn explicitly, one image per cell,
/// because a tiled ImageBrush does not scale its tile with the display on every backend.
/// </summary>
public sealed class Grain : Control
{
    public static readonly StyledProperty<bool> StrongProperty =
        AvaloniaProperty.Register<Grain, bool>(nameof(Strong));

    static Grain()
    {
        AffectsRender<Grain>(StrongProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<Grain>(false);
        ClipToBoundsProperty.OverrideDefaultValue<Grain>(true);
    }

    public bool Strong { get => GetValue(StrongProperty); set => SetValue(StrongProperty, value); }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0) return;

        var tile = Strong ? PaperTexture.Strong : PaperTexture.Soft;
        const double size = PaperTexture.Size;
        var source = new Rect(0, 0, size, size);
        for (double y = 0; y < h; y += size)
            for (double x = 0; x < w; x += size)
                context.DrawImage(tile, source, new Rect(x, y, size, size));
    }
}
