using System;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ChargingKiosk.Simulation;

namespace ChargingKiosk.Controls;

/// <summary>
/// Vehicle connection illustration. Stage 0 shows the connector gliding towards the charge
/// port, stage 1 shows the handshake, stage 2 shows the car locked in.
/// </summary>
public class ConnectArt : AnimatedControl
{
    public static readonly StyledProperty<VehicleKind> KindProperty =
        AvaloniaProperty.Register<ConnectArt, VehicleKind>(nameof(Kind));

    public static readonly StyledProperty<int> StageProperty =
        AvaloniaProperty.Register<ConnectArt, int>(nameof(Stage));

    public static readonly StyledProperty<double> SocProperty =
        AvaloniaProperty.Register<ConnectArt, double>(nameof(Soc));

    private double _seat;
    private double _reveal;

    public VehicleKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public int Stage
    {
        get => GetValue(StageProperty);
        set => SetValue(StageProperty, value);
    }

    public double Soc
    {
        get => GetValue(SocProperty);
        set => SetValue(SocProperty, value);
    }

    protected override void Step(double dt)
    {
        var seated = Stage > 0 ? 1.0 : 0.0;
        _seat += (seated - _seat) * Math.Min(1, dt * 6);
        var reveal = Stage == 2 ? 1.0 : 0.0;
        _reveal += (reveal - _reveal) * Math.Min(1, dt * 2.2);
    }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 40 || h < 40)
            return;
        var d = Math.Min(w, h);
        var unit = d / 420.0;

        // Car sits right of centre so the connector has room to approach from the left.
        var carBox = new Rect(w * 0.5 - d * 0.02, (h - d * 0.92) / 2, d * 0.46, d * 0.92);
        var port = VehicleArt.Port(carBox, Kind);

        // Ground disc.
        context.DrawEllipse(new ImmutableSolidColorBrush(Palette.UltraColor, 0.08), null,
            new Point(carBox.Center.X, carBox.Center.Y), d * 0.47, d * 0.47);

        VehicleArt.Draw(context, carBox, Kind, Soc * _reveal, Stage == 1, Time, Palette.InkColor, Palette.UltraColor);

        // Connector approaches, pauses, retreats; then stays seated.
        var cycle = (Time * 0.42) % 1.0;
        var approach = cycle < 0.6 ? Ease(cycle / 0.6) : cycle < 0.78 ? 1 : 1 - Ease((cycle - 0.78) / 0.22);
        var far = d * 0.30;
        var near = d * 0.075;
        var gapNow = Stage == 0 ? far + (near - far) * approach : far * (1 - _seat) + 2 * unit * _seat;
        var tip = new Point(port.X - gapNow, port.Y);

        // Target ring on the port.
        if (Stage == 0)
        {
            var t = (Time * 0.9) % 1.0;
            context.DrawEllipse(null, new Pen(new ImmutableSolidColorBrush(Palette.UltraColor, 0.8 * (1 - t)), 2.5 * unit), port, (8 + 26 * t) * unit, (8 + 26 * t) * unit);
            context.DrawLine(new Pen(new ImmutableSolidColorBrush(Palette.InkColor, 0.35), 2 * unit, new DashStyle([2, 3], -Time * 6)), tip, port);
        }

        // Cable back to the charger, off the left edge.
        var cable = new StreamGeometry();
        using (var g = cable.Open())
        {
            var grip = new Point(tip.X - 62 * unit, tip.Y);
            g.BeginFigure(grip, false);
            g.CubicBezierTo(new Point(grip.X - d * 0.16, grip.Y), new Point(w * 0.5 - d * 0.44, h * 0.5 + d * 0.16), new Point(w * 0.5 - d * 0.50, h * 0.5 + d * 0.46));
            g.EndFigure(false);
        }

        context.DrawGeometry(null, new Pen(Palette.Ink, 11 * unit, lineCap: PenLineCap.Round), cable);

        // Connector: grip, body and nose.
        var body = new Rect(tip.X - 64 * unit, tip.Y - 17 * unit, 50 * unit, 34 * unit);
        context.DrawRectangle(Palette.Ink, null, body, 11 * unit, 11 * unit);
        context.DrawRectangle(Palette.Acid, null, new Rect(body.X + 9 * unit, body.Y + 9 * unit, 20 * unit, 6 * unit), 3 * unit, 3 * unit);
        context.DrawRectangle(Palette.Ultra, new Pen(Palette.Ink, 3 * unit), new Rect(tip.X - 18 * unit, tip.Y - 11 * unit, 18 * unit, 22 * unit), 5 * unit, 5 * unit);

        // Handshake waves between charger and car.
        if (Stage == 1)
        {
            for (var i = 0; i < 3; i++)
            {
                var t = (Time * 0.8 + i / 3.0) % 1.0;
                var radius = (14 + 60 * t) * unit;
                context.DrawEllipse(null, new Pen(new ImmutableSolidColorBrush(Palette.UltraColor, 0.85 * (1 - t)), 3 * unit), port, radius, radius);
            }
        }

        // Locked in: a tick badge beside the port.
        if (_reveal > 0.02)
        {
            var badge = new Point(port.X - 26 * unit, port.Y - 46 * unit);
            var r = 22 * unit * Math.Min(1, _reveal * 1.4);
            context.DrawEllipse(Palette.Acid, new Pen(Palette.Ink, 3 * unit), badge, r, r);
            var tick = new StreamGeometry();
            using (var g = tick.Open())
            {
                g.BeginFigure(new Point(badge.X - r * 0.42, badge.Y + r * 0.02), false);
                g.LineTo(new Point(badge.X - r * 0.10, badge.Y + r * 0.34));
                g.LineTo(new Point(badge.X + r * 0.46, badge.Y - r * 0.32));
                g.EndFigure(false);
            }

            context.DrawGeometry(null, new Pen(Palette.Ink, 4.5 * unit, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), tick);
        }
    }
}
