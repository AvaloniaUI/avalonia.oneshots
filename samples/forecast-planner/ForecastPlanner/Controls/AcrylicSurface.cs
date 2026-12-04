using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace ForecastPlanner.Controls;

/// <summary>
/// A translucent Fluent surface: tint, film-grain noise, a light edge and a soft shadow, with a reveal
/// highlight that follows the pointer. Avalonia has no in-view backdrop blur, so the material is composed
/// here and laid over the soft sky gradient, which keeps it identical on desktop and in the browser.
/// </summary>
public class AcrylicSurface : Decorator
{
    public static readonly StyledProperty<IBrush?> BackgroundProperty =
        Border.BackgroundProperty.AddOwner<AcrylicSurface>();

    public static readonly StyledProperty<IBrush?> BorderBrushProperty =
        Border.BorderBrushProperty.AddOwner<AcrylicSurface>();

    public static readonly StyledProperty<CornerRadius> CornerRadiusProperty =
        Border.CornerRadiusProperty.AddOwner<AcrylicSurface>();

    public static readonly StyledProperty<BoxShadows> BoxShadowProperty =
        Border.BoxShadowProperty.AddOwner<AcrylicSurface>();

    public static readonly StyledProperty<bool> IsRevealEnabledProperty =
        AvaloniaProperty.Register<AcrylicSurface, bool>(nameof(IsRevealEnabled), true);

    public static readonly StyledProperty<Color> RevealColorProperty =
        AvaloniaProperty.Register<AcrylicSurface, Color>(nameof(RevealColor), Color.FromArgb(60, 255, 255, 255));

    public static readonly StyledProperty<Color> RevealEdgeColorProperty =
        AvaloniaProperty.Register<AcrylicSurface, Color>(nameof(RevealEdgeColor), Colors.White);

    public static readonly StyledProperty<double> RevealOpacityProperty =
        AvaloniaProperty.Register<AcrylicSurface, double>(nameof(RevealOpacity));

    public static readonly StyledProperty<double> NoiseOpacityProperty =
        AvaloniaProperty.Register<AcrylicSurface, double>(nameof(NoiseOpacity), 1);

    private const int NoiseSize = 256;

    private static WriteableBitmap? s_noise;
    private Point _pointer;

    static AcrylicSurface()
    {
        AffectsRender<AcrylicSurface>(
            BackgroundProperty, BorderBrushProperty, CornerRadiusProperty, BoxShadowProperty,
            IsRevealEnabledProperty, RevealColorProperty, RevealEdgeColorProperty,
            RevealOpacityProperty, NoiseOpacityProperty);
    }

    public AcrylicSurface()
    {
        Transitions =
        [
            new DoubleTransition { Property = RevealOpacityProperty, Duration = TimeSpan.FromMilliseconds(260) }
        ];
    }

    public IBrush? Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    public IBrush? BorderBrush
    {
        get => GetValue(BorderBrushProperty);
        set => SetValue(BorderBrushProperty, value);
    }

    public CornerRadius CornerRadius
    {
        get => GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    public BoxShadows BoxShadow
    {
        get => GetValue(BoxShadowProperty);
        set => SetValue(BoxShadowProperty, value);
    }

    public bool IsRevealEnabled
    {
        get => GetValue(IsRevealEnabledProperty);
        set => SetValue(IsRevealEnabledProperty, value);
    }

    /// <summary>Colour of the soft light under the pointer.</summary>
    public Color RevealColor
    {
        get => GetValue(RevealColorProperty);
        set => SetValue(RevealColorProperty, value);
    }

    /// <summary>Colour of the light that runs along the border near the pointer.</summary>
    public Color RevealEdgeColor
    {
        get => GetValue(RevealEdgeColorProperty);
        set => SetValue(RevealEdgeColorProperty, value);
    }

    /// <summary>0 when the pointer is away, 1 when it is over the surface. Animated by a transition.</summary>
    public double RevealOpacity
    {
        get => GetValue(RevealOpacityProperty);
        set => SetValue(RevealOpacityProperty, value);
    }

    public double NoiseOpacity
    {
        get => GetValue(NoiseOpacityProperty);
        set => SetValue(NoiseOpacityProperty, value);
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        _pointer = e.GetPosition(this);
        // A local value, not SetCurrentValue: the transition animates above it and then falls back to it.
        // A current value has no entry to fall back to, so the highlight would fade in and snap off.
        if (IsRevealEnabled)
            RevealOpacity = 1;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _pointer = e.GetPosition(this);
        if (IsRevealEnabled)
            InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        RevealOpacity = 0;
    }

    public override void Render(DrawingContext context)
    {
        var rect = new Rect(Bounds.Size);
        if (rect.Width <= 0 || rect.Height <= 0)
            return;

        var radius = CornerRadius.TopLeft;
        var reveal = IsRevealEnabled ? RevealOpacity : 0;

        context.DrawRectangle(Background, null, rect, radius, radius, BoxShadow);

        using (context.PushClip(new RoundedRect(rect, radius)))
        {
            if (NoiseOpacity > 0)
            {
                // Drawn tile by tile with explicit rectangles. A tiled image brush sizes its tile from the
                // bitmap's DPI, which leaves gaps between tiles on a high-density browser canvas.
                var noise = s_noise ??= CreateNoise();
                var source = new Rect(0, 0, NoiseSize, NoiseSize);
                using (context.PushOpacity(NoiseOpacity))
                {
                    for (double y = 0; y < rect.Height; y += NoiseSize)
                    {
                        for (double x = 0; x < rect.Width; x += NoiseSize)
                            context.DrawImage(noise, source, new Rect(x, y, NoiseSize, NoiseSize));
                    }
                }
            }

            if (reveal > 0.01)
                context.DrawRectangle(Spotlight(RevealColor, reveal, 190), null, rect);
        }

        var edge = rect.Deflate(0.5);
        if (BorderBrush is { } border)
            context.DrawRectangle(null, new Pen(border), edge, radius, radius);

        if (reveal > 0.01)
            context.DrawRectangle(null, new Pen(Spotlight(RevealEdgeColor, reveal, 150), 1.5), edge, radius, radius);
    }

    private RadialGradientBrush Spotlight(Color color, double strength, double radius)
    {
        var centre = new RelativePoint(_pointer, RelativeUnit.Absolute);
        var size = new RelativeScalar(radius, RelativeUnit.Absolute);
        return new RadialGradientBrush
        {
            Center = centre,
            GradientOrigin = centre,
            RadiusX = size,
            RadiusY = size,
            GradientStops =
            {
                new GradientStop(Color.FromArgb((byte)(color.A * strength), color.R, color.G, color.B), 0),
                new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1)
            }
        };
    }

    /// <summary>A tile of faint black and white speckles, repeated across every surface.</summary>
    private static WriteableBitmap CreateNoise()
    {
        const int size = NoiseSize;
        var pixels = new byte[size * size * 4];
        var random = new Random(7);
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var alpha = (byte)random.Next(0, 22);
            var value = random.Next(2) == 0 ? (byte)0 : alpha; // premultiplied black or white
            pixels[i] = value;
            pixels[i + 1] = value;
            pixels[i + 2] = value;
            pixels[i + 3] = alpha;
        }

        var bitmap = new WriteableBitmap(
            new PixelSize(size, size), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var buffer = bitmap.Lock())
        {
            for (var row = 0; row < size; row++)
                Marshal.Copy(pixels, row * size * 4, buffer.Address + row * buffer.RowBytes, size * 4);
        }

        return bitmap;
    }
}
