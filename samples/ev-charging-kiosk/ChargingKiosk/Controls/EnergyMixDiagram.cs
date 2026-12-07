using System;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace ChargingKiosk.Controls;

/// <summary>
/// Where the station's energy is coming from: wind turbines, solar panels and the wider grid,
/// each joined to the charger by a flowing band whose width follows its share.
/// </summary>
public class EnergyMixDiagram : AnimatedControl
{
    public static readonly StyledProperty<double> WindProperty =
        AvaloniaProperty.Register<EnergyMixDiagram, double>(nameof(Wind), 0.5);

    public static readonly StyledProperty<double> SolarProperty =
        AvaloniaProperty.Register<EnergyMixDiagram, double>(nameof(Solar), 0.2);

    public static readonly StyledProperty<double> GridProperty =
        AvaloniaProperty.Register<EnergyMixDiagram, double>(nameof(Grid), 0.3);

    private double _wind = 0.5, _solar = 0.2, _grid = 0.3, _spin;

    public double Wind
    {
        get => GetValue(WindProperty);
        set => SetValue(WindProperty, value);
    }

    public double Solar
    {
        get => GetValue(SolarProperty);
        set => SetValue(SolarProperty, value);
    }

    public double Grid
    {
        get => GetValue(GridProperty);
        set => SetValue(GridProperty, value);
    }

    protected override void Step(double dt)
    {
        var k = Math.Min(1, dt * 2.5);
        _wind += (Wind - _wind) * k;
        _solar += (Solar - _solar) * k;
        _grid += (Grid - _grid) * k;
        _spin += dt * (0.6 + 3.2 * _wind);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // Wide and short on big screens, squarer on phones so the icons stay legible.
        var width = double.IsInfinity(availableSize.Width) ? 640 : availableSize.Width;
        var ratio = width < 520 ? 0.82 : 0.56;
        return new Size(width, Math.Min(width * ratio, double.IsInfinity(availableSize.Height) ? 520 : availableSize.Height));
    }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 80 || h < 80)
            return;
        var unit = Math.Min(w / 640.0, h / 360.0);
        unit = Math.Max(unit, 0.5);
        var cream = Palette.CreamColor;
        var line = new Pen(new ImmutableSolidColorBrush(cream), 3 * unit, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

        var sourceX = w * 0.17;
        var stationX = w * 0.88;
        var windY = h * 0.19;
        var solarY = h * 0.52;
        var gridY = h * 0.84;
        var stationY = h * 0.52;

        // Flows first, so the icons sit on top of them.
        var band = h * 0.26;
        var total = Math.Max(0.001, _wind + _solar + _grid);
        var windW = Math.Max(3 * unit, band * _wind / total);
        var solarW = _solar < 0.004 ? 0 : Math.Max(3 * unit, band * _solar / total);
        var gridW = Math.Max(3 * unit, band * _grid / total);
        var stack = windW + solarW + gridW;
        var y0 = stationY - stack / 2;

        Flow(context, new Point(sourceX + 54 * unit, windY), new Point(stationX - 40 * unit, y0 + windW / 2), windW, Palette.AcidColor, 1.0, unit);
        if (solarW > 0)
            Flow(context, new Point(sourceX + 54 * unit, solarY), new Point(stationX - 40 * unit, y0 + windW + solarW / 2), solarW, cream, 0.8, unit);
        Flow(context, new Point(sourceX + 54 * unit, gridY), new Point(stationX - 40 * unit, y0 + windW + solarW + gridW / 2), gridW, Palette.CoralColor, 0.6, unit);

        // Wind turbines.
        Turbine(context, new Point(sourceX - 22 * unit, windY + 6 * unit), 34 * unit, _spin, line, unit);
        Turbine(context, new Point(sourceX + 22 * unit, windY + 14 * unit), 24 * unit, _spin * 1.25 + 1, line, unit);

        // Solar panel and sun.
        var sun = new Point(sourceX + 30 * unit, solarY - 24 * unit);
        var glow = 0.35 + 0.65 * Math.Min(1, _solar * 4);
        context.DrawEllipse(new ImmutableSolidColorBrush(cream, glow), null, sun, 9 * unit, 9 * unit);
        for (var i = 0; i < 8; i++)
        {
            var a = i * Math.PI / 4 + Time * 0.4;
            context.DrawLine(new Pen(new ImmutableSolidColorBrush(cream, glow), 2 * unit, lineCap: PenLineCap.Round),
                new Point(sun.X + Math.Cos(a) * 13 * unit, sun.Y + Math.Sin(a) * 13 * unit),
                new Point(sun.X + Math.Cos(a) * 18 * unit, sun.Y + Math.Sin(a) * 18 * unit));
        }

        var panel = new StreamGeometry();
        using (var g = panel.Open())
        {
            g.BeginFigure(new Point(sourceX - 40 * unit, solarY + 22 * unit), true);
            g.LineTo(new Point(sourceX - 24 * unit, solarY - 10 * unit));
            g.LineTo(new Point(sourceX + 34 * unit, solarY - 10 * unit));
            g.LineTo(new Point(sourceX + 18 * unit, solarY + 22 * unit));
            g.EndFigure(true);
        }

        context.DrawGeometry(Palette.Ultra, line, panel);
        var thin = new Pen(new ImmutableSolidColorBrush(cream, 0.7), 1.6 * unit);
        for (var i = 1; i < 4; i++)
        {
            var t = i / 4.0;
            context.DrawLine(thin, new Point(sourceX - 40 * unit + 58 * unit * t, solarY + 22 * unit), new Point(sourceX - 24 * unit + 58 * unit * t, solarY - 10 * unit));
        }

        context.DrawLine(thin, new Point(sourceX - 32 * unit, solarY + 6 * unit), new Point(sourceX + 26 * unit, solarY + 6 * unit));
        context.DrawLine(line, new Point(sourceX - 11 * unit, solarY + 22 * unit), new Point(sourceX - 11 * unit, solarY + 32 * unit));

        // Grid pylon.
        var px = sourceX;
        var py = gridY;
        var coralPen = new Pen(new ImmutableSolidColorBrush(cream), 3 * unit, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        context.DrawLine(coralPen, new Point(px - 16 * unit, py + 30 * unit), new Point(px - 4 * unit, py - 30 * unit));
        context.DrawLine(coralPen, new Point(px + 16 * unit, py + 30 * unit), new Point(px + 4 * unit, py - 30 * unit));
        context.DrawLine(coralPen, new Point(px - 26 * unit, py - 14 * unit), new Point(px + 26 * unit, py - 14 * unit));
        context.DrawLine(coralPen, new Point(px - 18 * unit, py + 2 * unit), new Point(px + 18 * unit, py + 2 * unit));
        context.DrawLine(thin, new Point(px - 12 * unit, py + 14 * unit), new Point(px + 9 * unit, py + 2 * unit));
        context.DrawLine(thin, new Point(px + 12 * unit, py + 14 * unit), new Point(px - 9 * unit, py + 2 * unit));
        context.DrawEllipse(Palette.Coral, null, new Point(px - 26 * unit, py - 9 * unit), 3.5 * unit, 3.5 * unit);
        context.DrawEllipse(Palette.Coral, null, new Point(px + 26 * unit, py - 9 * unit), 3.5 * unit, 3.5 * unit);

        // Charger.
        var charger = new Rect(stationX - 30 * unit, stationY - 62 * unit, 60 * unit, 124 * unit);
        VehicleArt.DrawCharger(context, charger, cream, Palette.UltraColor, true);

        // Labels.
        var size = Math.Max(11, 15 * unit);
        Label(context, "WIND", $"{Wind * 100:0}%", new Point(sourceX + 62 * unit, windY - 34 * unit), size, Palette.AcidColor);
        Label(context, "SOLAR", $"{Solar * 100:0}%", new Point(sourceX + 62 * unit, solarY - 34 * unit), size, cream);
        Label(context, "GRID", $"{Grid * 100:0}%", new Point(sourceX + 62 * unit, gridY - 34 * unit), size, Palette.CoralColor);
    }

    private void Flow(DrawingContext context, Point from, Point to, double width, Color color, double speed, double unit)
    {
        var path = new StreamGeometry();
        using (var g = path.Open())
        {
            var mid = (from.X + to.X) / 2;
            g.BeginFigure(from, false);
            g.CubicBezierTo(new Point(mid, from.Y), new Point(mid, to.Y), to);
            g.EndFigure(false);
        }

        context.DrawGeometry(null, new Pen(new ImmutableSolidColorBrush(color, 0.30), width, lineCap: PenLineCap.Round), path);
        // Bright dashes ride along the band to show direction.
        var core = Math.Max(2 * unit, Math.Min(width * 0.34, 7 * unit));
        var dash = new DashStyle([3.5, 4.5], -Time * 9 * speed);
        context.DrawGeometry(null, new Pen(new ImmutableSolidColorBrush(color, 1), core, dash, PenLineCap.Round), path);
    }

    private static void Turbine(DrawingContext context, Point hub, double blade, double angle, Pen line, double unit)
    {
        context.DrawLine(line, hub, new Point(hub.X, hub.Y + blade * 1.5));
        for (var i = 0; i < 3; i++)
        {
            var a = angle + i * Math.PI * 2 / 3;
            var tip = new Point(hub.X + Math.Cos(a) * blade, hub.Y + Math.Sin(a) * blade);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                var nx = -Math.Sin(a) * blade * 0.13;
                var ny = Math.Cos(a) * blade * 0.13;
                c.BeginFigure(hub, true);
                c.QuadraticBezierTo(new Point(hub.X + Math.Cos(a) * blade * 0.4 + nx, hub.Y + Math.Sin(a) * blade * 0.4 + ny), tip);
                c.QuadraticBezierTo(new Point(hub.X + Math.Cos(a) * blade * 0.4 - nx * 0.3, hub.Y + Math.Sin(a) * blade * 0.4 - ny * 0.3), hub);
                c.EndFigure(true);
            }

            context.DrawGeometry(Palette.Acid, null, g);
        }

        context.DrawEllipse(Palette.Cream, null, hub, 3.6 * unit, 3.6 * unit);
    }

    private static void Label(DrawingContext context, string name, string value, Point at, double size, Color color)
    {
        var title = new FormattedText(name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(Palette.Inter, FontStyle.Normal, FontWeight.SemiBold), size * 0.72, new ImmutableSolidColorBrush(Palette.CreamColor, 0.75));
        var number = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(Palette.Inter, FontStyle.Normal, FontWeight.Bold), size * 1.5, new ImmutableSolidColorBrush(color));
        context.DrawText(number, at);
        context.DrawText(title, new Point(at.X + number.Width + size * 0.4, at.Y + number.Height - title.Height - size * 0.14));
    }
}
