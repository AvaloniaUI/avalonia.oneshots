using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Windowsill.Models;

namespace Windowsill.Controls;

/// <summary>A small hand-drawn weather picture: sun, cloud, rain, snow, fog or storm.</summary>
public class WeatherGlyph : Control
{
    public static readonly StyledProperty<SkyKind> KindProperty =
        AvaloniaProperty.Register<WeatherGlyph, SkyKind>(nameof(Kind), SkyKind.PartlyCloudy);

    private static readonly ImmutableSolidColorBrush Sun = new ImmutableSolidColorBrush(Color.Parse("#E3A33A"));
    private static readonly ImmutableSolidColorBrush Cloud = new ImmutableSolidColorBrush(Color.Parse("#CDBBAA"));
    private static readonly ImmutableSolidColorBrush CloudDark = new ImmutableSolidColorBrush(Color.Parse("#A99788"));
    private static readonly ImmutableSolidColorBrush Rain = new ImmutableSolidColorBrush(Color.Parse("#4E8A8B"));
    private static readonly IBrush Snow = new ImmutableSolidColorBrush(Color.Parse("#8FB1BD"));
    private static readonly IBrush Bolt = new ImmutableSolidColorBrush(Color.Parse("#D08A1F"));

    private static readonly IPen SunPen = new ImmutablePen(Sun, 3, lineCap: PenLineCap.Round);
    private static readonly IPen RainPen = new ImmutablePen(Rain, 3, lineCap: PenLineCap.Round);
    private static readonly IPen FogPen = new ImmutablePen(CloudDark, 3.5, lineCap: PenLineCap.Round);

    static WeatherGlyph()
    {
        AffectsRender<WeatherGlyph>(KindProperty);
    }

    public SkyKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= 0)
            return;

        // Everything is drawn on a 48 x 48 grid and scaled to fit.
        var scale = size / 48;
        var matrix = Matrix.CreateScale(scale, scale)
                     * Matrix.CreateTranslation((Bounds.Width - size) / 2, (Bounds.Height - size) / 2);

        using (context.PushTransform(matrix))
        {
            switch (Kind)
            {
                case SkyKind.Clear:
                    DrawSun(context, new Point(24, 24), 9, 15, 20);
                    break;
                case SkyKind.PartlyCloudy:
                    DrawSun(context, new Point(17, 17), 6.5, 10.5, 14);
                    DrawCloud(context, 4, 6, Cloud);
                    break;
                case SkyKind.Overcast:
                    DrawCloud(context, -6, -4, CloudDark, 0.8);
                    DrawCloud(context, 3, 4, Cloud);
                    break;
                case SkyKind.Fog:
                    context.DrawLine(FogPen, new Point(8, 16), new Point(36, 16));
                    context.DrawLine(FogPen, new Point(12, 24), new Point(40, 24));
                    context.DrawLine(FogPen, new Point(8, 32), new Point(32, 32));
                    break;
                case SkyKind.Rain:
                    DrawCloud(context, 0, -5, CloudDark);
                    context.DrawLine(RainPen, new Point(16, 35), new Point(13, 42));
                    context.DrawLine(RainPen, new Point(25, 35), new Point(22, 42));
                    context.DrawLine(RainPen, new Point(34, 35), new Point(31, 42));
                    break;
                case SkyKind.Snow:
                    DrawCloud(context, 0, -5, Cloud);
                    context.DrawEllipse(Snow, null, new Point(15, 38), 2.4, 2.4);
                    context.DrawEllipse(Snow, null, new Point(24, 41), 2.4, 2.4);
                    context.DrawEllipse(Snow, null, new Point(33, 38), 2.4, 2.4);
                    break;
                default:
                    DrawCloud(context, 0, -6, CloudDark);
                    var bolt = new StreamGeometry();
                    using (var g = bolt.Open())
                    {
                        g.BeginFigure(new Point(26, 30), true);
                        g.LineTo(new Point(18, 39));
                        g.LineTo(new Point(23, 39));
                        g.LineTo(new Point(20, 46));
                        g.LineTo(new Point(30, 36));
                        g.LineTo(new Point(25, 36));
                        g.EndFigure(true);
                    }

                    context.DrawGeometry(Bolt, null, bolt);
                    break;
            }
        }
    }

    private static void DrawSun(DrawingContext context, Point centre, double radius, double rayStart, double rayEnd)
    {
        context.DrawEllipse(Sun, null, centre, radius, radius);
        for (var i = 0; i < 8; i++)
        {
            var angle = i * Math.PI / 4;
            var direction = new Vector(Math.Cos(angle), Math.Sin(angle));
            context.DrawLine(SunPen, centre + direction * rayStart, centre + direction * rayEnd);
        }
    }

    private static void DrawCloud(DrawingContext context, double dx, double dy, IBrush brush, double scale = 1)
    {
        var origin = new Point(24 + dx, 28 + dy);
        context.DrawEllipse(brush, null, origin + new Vector(-9, 3) * scale, 7 * scale, 7 * scale);
        context.DrawEllipse(brush, null, origin + new Vector(0, -3) * scale, 10 * scale, 10 * scale);
        context.DrawEllipse(brush, null, origin + new Vector(10, 3) * scale, 7 * scale, 7 * scale);
        context.DrawRectangle(
            brush,
            null,
            new Rect(origin.X - 9 * scale, origin.Y + 2 * scale, 19 * scale, 8 * scale));
    }
}
