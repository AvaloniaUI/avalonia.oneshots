using System;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ChargingKiosk.Simulation;

namespace ChargingKiosk.Controls;

/// <summary>
/// The centre of the charging screen: the vehicle from above, the charger it is plugged
/// into, and a stream of energy particles whose number and speed follow the charging power.
/// The progress ring is a chart layered underneath this control.
/// </summary>
public class ChargingStage : AnimatedControl
{
    public static readonly StyledProperty<VehicleKind> KindProperty =
        AvaloniaProperty.Register<ChargingStage, VehicleKind>(nameof(Kind));

    public static readonly StyledProperty<double> SocProperty =
        AvaloniaProperty.Register<ChargingStage, double>(nameof(Soc));

    public static readonly StyledProperty<double> PowerFractionProperty =
        AvaloniaProperty.Register<ChargingStage, double>(nameof(PowerFraction));

    public static readonly StyledProperty<bool> IsFlowingProperty =
        AvaloniaProperty.Register<ChargingStage, bool>(nameof(IsFlowing));

    private const int MaxParticles = 44;
    private readonly double[] _phase = new double[MaxParticles];
    private readonly double[] _wobble = new double[MaxParticles];
    private readonly double[] _size = new double[MaxParticles];
    private double _travel;
    private double _intensity;

    public ChargingStage()
    {
        var random = new Random(7);
        for (var i = 0; i < MaxParticles; i++)
        {
            _phase[i] = random.NextDouble();
            _wobble[i] = random.NextDouble() * Math.PI * 2;
            _size[i] = 0.6 + random.NextDouble() * 0.9;
        }
    }

    public VehicleKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public double Soc
    {
        get => GetValue(SocProperty);
        set => SetValue(SocProperty, value);
    }

    public double PowerFraction
    {
        get => GetValue(PowerFractionProperty);
        set => SetValue(PowerFractionProperty, value);
    }

    public bool IsFlowing
    {
        get => GetValue(IsFlowingProperty);
        set => SetValue(IsFlowingProperty, value);
    }

    protected override void Step(double dt)
    {
        var target = IsFlowing ? Math.Clamp(PowerFraction, 0.04, 1) : 0;
        _intensity += (target - _intensity) * Math.Min(1, dt * 3.5);
        _travel += dt * (0.16 + 0.85 * _intensity);
    }

    private static Point Bezier(Point a, Point b, Point c, Point d, double t)
    {
        var u = 1 - t;
        var x = u * u * u * a.X + 3 * u * u * t * b.X + 3 * u * t * t * c.X + t * t * t * d.X;
        var y = u * u * u * a.Y + 3 * u * u * t * b.Y + 3 * u * t * t * c.Y + t * t * t * d.Y;
        return new Point(x, y);
    }

    public override void Render(DrawingContext context)
    {
        var d = Math.Min(Bounds.Width, Bounds.Height);
        if (d < 40)
            return;
        var ox = (Bounds.Width - d) / 2;
        var oy = (Bounds.Height - d) / 2;
        var unit = d / 500.0;

        // Vehicle inside the ring.
        var carBox = new Rect(ox + d * 0.31, oy + d * 0.185, d * 0.38, d * 0.63);
        var flowing = _intensity > 0.02;

        // Charger pictogram at the lower left, outside the ring.
        var charger = new Rect(ox + d * 0.015, oy + d * 0.80, d * 0.085, d * 0.17);

        // Work out where the port is first (drawn below, after the cable).
        var portProbe = VehicleArt.Port(carBox, Kind);
        var start = new Point(charger.Right - d * 0.01, charger.Y + charger.Height * 0.32);
        var c1 = new Point(start.X + d * 0.16, start.Y - d * 0.02);
        var c2 = new Point(portProbe.X - d * 0.20, portProbe.Y + d * 0.10);

        // Cable.
        var cable = new StreamGeometry();
        using (var g = cable.Open())
        {
            g.BeginFigure(start, false);
            g.CubicBezierTo(c1, c2, portProbe);
            g.EndFigure(false);
        }

        context.DrawGeometry(null, new Pen(new ImmutableSolidColorBrush(Palette.InkColor, 0.9), 9 * unit, lineCap: PenLineCap.Round), cable);
        context.DrawGeometry(null, new Pen(new ImmutableSolidColorBrush(Palette.CreamColor, 0.22), 1.5 * unit, lineCap: PenLineCap.Round), cable);

        VehicleArt.Draw(context, carBox, Kind, Soc, flowing, Time, Palette.CreamColor, Color.Parse("#141D9C"));
        VehicleArt.DrawCharger(context, charger, Palette.CreamColor, Palette.DeepColor, flowing);

        if (!flowing)
            return;

        // Energy particles.
        var count = (int)Math.Round(5 + (MaxParticles - 5) * _intensity);
        for (var i = 0; i < count; i++)
        {
            var t = (_phase[i] + _travel) % 1.0;
            var p = Bezier(start, c1, c2, portProbe, t);
            var ahead = Bezier(start, c1, c2, portProbe, Math.Min(1, t + 0.02));
            var dx = ahead.X - p.X;
            var dy = ahead.Y - p.Y;
            var len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-6) continue;
            var nx = -dy / len;
            var ny = dx / len;
            var sway = Math.Sin(t * 9 + _wobble[i] + Time * 2) * 5.5 * unit * (1 - t * 0.7);
            var centre = new Point(p.X + nx * sway, p.Y + ny * sway);
            var fade = Math.Sin(Math.PI * t);
            var alpha = Math.Sqrt(Math.Max(0, fade));
            var r = (2.1 + 2.6 * _intensity) * _size[i] * unit;

            // A short comet tail behind each particle; longer when more power flows.
            var tail = (8 + 26 * _intensity) * unit;
            context.DrawLine(
                new Pen(new ImmutableSolidColorBrush(Palette.AcidColor, 0.35 * alpha), r * 1.1, lineCap: PenLineCap.Round),
                centre, new Point(centre.X - dx / len * tail, centre.Y - dy / len * tail));
            context.DrawEllipse(new ImmutableSolidColorBrush(Palette.AcidColor, 0.16 * alpha), null, centre, r * 3.2, r * 3.2);
            context.DrawEllipse(new ImmutableSolidColorBrush(Palette.AcidColor, alpha), null, centre, r, r);
        }
    }
}
