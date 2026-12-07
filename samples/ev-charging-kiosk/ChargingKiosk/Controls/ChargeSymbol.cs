using System;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace ChargingKiosk.Controls;

/// <summary>The oversized welcome symbol: a charging bolt in a disc, with pulses and orbiting sparks.</summary>
public class ChargeSymbol : AnimatedControl
{
    public static readonly StyledProperty<Color> DiscColorProperty =
        AvaloniaProperty.Register<ChargeSymbol, Color>(nameof(DiscColor), Palette.AcidColor);

    public static readonly StyledProperty<Color> BoltColorProperty =
        AvaloniaProperty.Register<ChargeSymbol, Color>(nameof(BoltColor), Palette.UltraColor);

    public static readonly StyledProperty<Color> RingColorProperty =
        AvaloniaProperty.Register<ChargeSymbol, Color>(nameof(RingColor), Palette.CreamColor);

    public Color DiscColor
    {
        get => GetValue(DiscColorProperty);
        set => SetValue(DiscColorProperty, value);
    }

    public Color BoltColor
    {
        get => GetValue(BoltColorProperty);
        set => SetValue(BoltColorProperty, value);
    }

    public Color RingColor
    {
        get => GetValue(RingColorProperty);
        set => SetValue(RingColorProperty, value);
    }

    public static StreamGeometry Bolt(Point centre, double size)
    {
        // A chunky, geometric lightning bolt on a 100-unit grid.
        Point P(double x, double y) => new(centre.X + (x - 50) / 100 * size, centre.Y + (y - 50) / 100 * size);
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(P(60, 2), true);
        c.LineTo(P(18, 56));
        c.LineTo(P(44, 56));
        c.LineTo(P(36, 98));
        c.LineTo(P(82, 40));
        c.LineTo(P(54, 40));
        c.EndFigure(true);
        return g;
    }

    public override void Render(DrawingContext context)
    {
        var d = Math.Min(Bounds.Width, Bounds.Height);
        if (d < 20)
            return;
        var centre = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var r = d * 0.30;

        // Pulses radiating from the disc.
        for (var i = 0; i < 3; i++)
        {
            var t = (Time * 0.32 + i / 3.0) % 1.0;
            var radius = r * (1.02 + 0.62 * Ease(t));
            var alpha = 0.55 * (1 - t);
            context.DrawEllipse(null, new Pen(new ImmutableSolidColorBrush(DiscColor, alpha), d * 0.012), centre, radius, radius);
        }

        // Orbiting dashed ring.
        var orbit = r * 1.34;
        var dash = new DashStyle([1.2, 3.2], Time * 2.2);
        context.DrawEllipse(null, new Pen(new ImmutableSolidColorBrush(RingColor, 0.55), d * 0.008, dash, PenLineCap.Round), centre, orbit, orbit);

        // Sparks travelling the orbit.
        for (var i = 0; i < 3; i++)
        {
            var a = Time * (0.7 + i * 0.22) + i * 2.1;
            var p = new Point(centre.X + Math.Cos(a) * orbit, centre.Y + Math.Sin(a) * orbit);
            context.DrawEllipse(new ImmutableSolidColorBrush(DiscColor, 0.25), null, p, d * 0.03, d * 0.03);
            context.DrawEllipse(new ImmutableSolidColorBrush(RingColor, 1), null, p, d * 0.012, d * 0.012);
        }

        // Disc breathes slightly.
        var breathe = 1 + 0.025 * Math.Sin(Time * 2.1);
        context.DrawEllipse(new ImmutableSolidColorBrush(DiscColor, 1), null, centre, r * breathe, r * breathe);

        // The bolt jolts every few seconds.
        var jolt = Math.Max(0, Math.Sin(Time * 1.6)) > 0.985 ? 1.06 : 1;
        context.DrawGeometry(new ImmutableSolidColorBrush(BoltColor, 1), null, Bolt(centre, r * 1.36 * jolt));
    }
}
