using System;
using System.Globalization;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using InfusionPumpSim.Services;

namespace InfusionPumpSim.Controls;

/// <summary>
/// Draws one channel's fluid path: a graduated reservoir, a drip chamber, a line clamp,
/// the tubing, a peristaltic pump head and a line sensor. The clamp is a touch target.
/// </summary>
public class ChannelFlowVisual : Control
{
    public static readonly StyledProperty<double> LevelProperty =
        AvaloniaProperty.Register<ChannelFlowVisual, double>(nameof(Level), 1);
    public static readonly StyledProperty<double> CapacityProperty =
        AvaloniaProperty.Register<ChannelFlowVisual, double>(nameof(Capacity), 500);
    public static readonly StyledProperty<Color> AccentProperty =
        AvaloniaProperty.Register<ChannelFlowVisual, Color>(nameof(Accent), Palette.TealColor);
    public static readonly StyledProperty<bool> IsFlowingProperty =
        AvaloniaProperty.Register<ChannelFlowVisual, bool>(nameof(IsFlowing));
    public static readonly StyledProperty<double> PhaseProperty =
        AvaloniaProperty.Register<ChannelFlowVisual, double>(nameof(Phase));
    public static readonly StyledProperty<double> RotorAngleProperty =
        AvaloniaProperty.Register<ChannelFlowVisual, double>(nameof(RotorAngle));
    public static readonly StyledProperty<bool> HeldProperty =
        AvaloniaProperty.Register<ChannelFlowVisual, bool>(nameof(Held));
    public static readonly StyledProperty<int> FaultLevelProperty =
        AvaloniaProperty.Register<ChannelFlowVisual, int>(nameof(FaultLevel));
    public static readonly StyledProperty<bool> SensorOkProperty =
        AvaloniaProperty.Register<ChannelFlowVisual, bool>(nameof(SensorOk), true);
    public static readonly StyledProperty<ICommand?> ClampCommandProperty =
        AvaloniaProperty.Register<ChannelFlowVisual, ICommand?>(nameof(ClampCommand));

    private static readonly Typeface NumFace = new(new FontFamily(AppFonts.Numeric));
    private static readonly IBrush Glass = Palette.Solid(Colors.White, 0.6);
    private static readonly IBrush Shine = Palette.Solid(Colors.White, 0.55);
    private static readonly IBrush Housing = Palette.Solid("#E4E9E8");
    private static readonly IBrush Track = Palette.Solid("#F7F9F8");
    private static readonly IBrush InkStrong = Palette.Solid(Palette.InkColor, 0.78);
    private static readonly IPen GlassPen = new Pen(Palette.Solid(Palette.InkColor, 0.42), 1.6);
    private static readonly IPen TickPen = new Pen(Palette.Solid(Palette.InkColor, 0.5), 1);
    private static readonly IPen ThinPen = new Pen(Palette.Solid(Palette.InkColor, 0.34), 1.3);
    private static readonly IPen TubePen =
        new Pen(Palette.Solid(Palette.InkColor, 0.26), 7.5, null, PenLineCap.Round, PenLineJoin.Round);

    private Rect _clampRect;

    static ChannelFlowVisual()
    {
        AffectsRender<ChannelFlowVisual>(LevelProperty, CapacityProperty, AccentProperty, IsFlowingProperty,
            PhaseProperty, RotorAngleProperty, HeldProperty, FaultLevelProperty, SensorOkProperty);
    }

    public double Level { get => GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public double Capacity { get => GetValue(CapacityProperty); set => SetValue(CapacityProperty, value); }
    public Color Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public bool IsFlowing { get => GetValue(IsFlowingProperty); set => SetValue(IsFlowingProperty, value); }
    public double Phase { get => GetValue(PhaseProperty); set => SetValue(PhaseProperty, value); }
    public double RotorAngle { get => GetValue(RotorAngleProperty); set => SetValue(RotorAngleProperty, value); }
    public bool Held { get => GetValue(HeldProperty); set => SetValue(HeldProperty, value); }
    public int FaultLevel { get => GetValue(FaultLevelProperty); set => SetValue(FaultLevelProperty, value); }
    public bool SensorOk { get => GetValue(SensorOkProperty); set => SetValue(SensorOkProperty, value); }
    public ICommand? ClampCommand { get => GetValue(ClampCommandProperty); set => SetValue(ClampCommandProperty, value); }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_clampRect.Inflate(5).Contains(e.GetPosition(this)) && ClampCommand?.CanExecute(null) == true)
        {
            ClampCommand.Execute(null);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Cursor = _clampRect.Inflate(5).Contains(e.GetPosition(this)) ? new Cursor(StandardCursorType.Hand) : null;
    }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 60 || h < 120) return;

        var accent = Accent;
        bool flowing = IsFlowing;
        double phase = Phase;
        double pulse = flowing ? 0.5 + 0.5 * Math.Sin(phase * 3.2) : 0;
        double level = Math.Clamp(Level, 0, 1);

        // --- reservoir -----------------------------------------------------
        double resL = w * 0.06;
        double resW = Math.Min(w * 0.44, 118);
        double resR = resL + resW;
        double resT = h * 0.075, resB = h * 0.56;
        double cx = resL + resW / 2;
        var body = new Rect(resL, resT, resW, resB - resT);
        double rad = Math.Min(16, resW * 0.24);

        context.DrawLine(ThinPen, new Point(cx, 3), new Point(cx, resT));
        context.DrawEllipse(null, ThinPen, new Point(cx, 6), 4.5, 4.5);
        context.DrawRectangle(Glass, null, body, rad, rad);

        double usable = body.Height - 12;
        double floor = body.Bottom - 6;
        if (level > 0.002)
        {
            double top = floor - usable * level;
            double amp = flowing ? 1.5 : 0.5;
            using (context.PushClip(new RoundedRect(body.Deflate(3), Math.Max(2, rad - 3))))
            {
                var geo = new StreamGeometry();
                using (var g = geo.Open())
                {
                    g.BeginFigure(new Point(body.Left, top + amp * Math.Sin(phase * 2.2)), true);
                    for (double x = body.Left + 6; x <= body.Right + 6; x += 6)
                        g.LineTo(new Point(x, top + amp * Math.Sin(phase * 2.2 + (x - body.Left) * 0.11)));
                    g.LineTo(new Point(body.Right + 6, body.Bottom));
                    g.LineTo(new Point(body.Left, body.Bottom));
                    g.EndFigure(true);
                }
                var fluid = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(150, accent.R, accent.G, accent.B), 0),
                        new GradientStop(Color.FromArgb(205, accent.R, accent.G, accent.B), 0.55),
                        new GradientStop(Color.FromArgb(135, accent.R, accent.G, accent.B), 1),
                    },
                };
                context.DrawGeometry(fluid, null, geo);
                context.DrawLine(new Pen(Palette.Solid(Colors.White, 0.7), 1.2),
                    new Point(body.Left + 6, top + 2.5), new Point(body.Right - 6, top + 2.5));
            }
        }

        context.DrawRectangle(Shine, null, new Rect(resL + 7, resT + 12, 4.5, body.Height * 0.5), 2.2, 2.2);
        context.DrawRectangle(null, FaultLevel == 2 && level <= 0.002 ? new Pen(Palette.Red, 2) : GlassPen, body, rad, rad);

        for (int i = 0; i <= 8; i++)
        {
            double y = floor - usable * i / 8.0;
            bool major = i % 2 == 0;
            double len = major ? 10 : 5;
            context.DrawLine(TickPen, new Point(resR - len - 3, y), new Point(resR - 3, y));
            if (major)
            {
                var ft = Text(Math.Round(Capacity * i / 8.0).ToString("0", CultureInfo.InvariantCulture), 9.5, Palette.InkSoft);
                context.DrawText(ft, new Point(resR + 5, y - ft.Height / 2));
            }
        }
        var unit = Text("mL", 9, Palette.InkFaint);
        context.DrawText(unit, new Point(resR + 5, resT - 2 - unit.Height / 2 + 0));

        // --- drip chamber --------------------------------------------------
        double dripT = h * 0.60, dripB = h * 0.685;
        var fluidPen = new Pen(Palette.Solid(accent, level > 0.002 ? 0.62 : 0.14), 4.2 + pulse * 0.9,
            null, PenLineCap.Round, PenLineJoin.Round);
        context.DrawLine(TubePen, new Point(cx, resB), new Point(cx, dripT));
        context.DrawLine(fluidPen, new Point(cx, resB), new Point(cx, dripT));
        var drip = new Rect(cx - 7.5, dripT, 15, dripB - dripT);
        context.DrawRectangle(Glass, GlassPen, drip, 6, 6);
        if (level > 0.002)
        {
            context.DrawRectangle(Palette.Solid(accent, 0.6), null,
                new Rect(drip.Left + 2, drip.Bottom - drip.Height * 0.42, drip.Width - 4, drip.Height * 0.42 - 2), 4, 4);
            if (flowing)
            {
                double f = phase * 0.9 - Math.Floor(phase * 0.9);
                context.DrawEllipse(Palette.Solid(accent, 0.9), null,
                    new Point(cx, drip.Top + 3 + f * drip.Height * 0.5), 2, 2.6);
            }
        }

        // --- tubing and pump head ------------------------------------------
        double r = Math.Clamp(Math.Min(w * 0.165, h * 0.1), 13, 34);
        var rc = new Point(Math.Min(w * 0.7, w - r - 20), h * 0.815);
        double orbit = r + 4.5;
        double riseX = rc.X + orbit;
        double exitY = h * 0.615;

        var tube = new StreamGeometry();
        using (var g = tube.Open())
        {
            g.BeginFigure(new Point(cx, dripB), false);
            g.LineTo(new Point(cx, rc.Y - r * 0.2));
            g.CubicBezierTo(new Point(cx, rc.Y + orbit + 8), new Point(rc.X - r, rc.Y + orbit), new Point(rc.X, rc.Y + orbit));
            g.ArcTo(new Point(riseX, rc.Y), new Size(orbit, orbit), 0, false, SweepDirection.CounterClockwise);
            g.LineTo(new Point(riseX, exitY + 16));
            g.CubicBezierTo(new Point(riseX, exitY + 2), new Point(riseX + 4, exitY), new Point(w - 3, exitY));
            g.EndFigure(false);
        }

        // pump housing sits under the tube
        IBrush ring = FaultLevel == 2 ? Palette.Red : FaultLevel == 1 ? Palette.Amber : Palette.Solid(Palette.InkColor, 0.3);
        context.DrawEllipse(Housing, new Pen(ring, FaultLevel > 0 ? 2.4 : 1.4), rc, r + 10, r + 10);
        if (flowing)
            context.DrawEllipse(null, new Pen(Palette.Solid(accent, 0.12 + 0.38 * pulse), 2.2), rc, r + 13.5, r + 13.5);
        context.DrawEllipse(Track, ThinPen, rc, r, r);

        context.DrawGeometry(null, TubePen, tube);
        context.DrawGeometry(null, fluidPen, tube);
        if (flowing)
        {
            var dash = new Pen(Palette.Solid(Colors.White, 0.8), 2, new DashStyle(new[] { 1.4, 4.6 }, -phase * 5.5),
                PenLineCap.Round, PenLineJoin.Round);
            context.DrawGeometry(null, dash, tube);
        }

        double angle = RotorAngle;
        for (int k = 0; k < 3; k++)
        {
            double a = angle + k * Math.PI * 2 / 3;
            var p = new Point(rc.X + Math.Cos(a) * r * 0.62, rc.Y + Math.Sin(a) * r * 0.62);
            context.DrawLine(new Pen(InkStrong, 2), rc, p);
            context.DrawEllipse(InkStrong, null, p, r * 0.24, r * 0.24);
        }
        context.DrawEllipse(Palette.Solid(accent), null, rc, r * 0.2, r * 0.2);

        // --- clamp ----------------------------------------------------------
        double clampY = (dripB + rc.Y - r * 0.2) / 2;
        _clampRect = new Rect(cx - 16, clampY - 13, 32, 26);
        bool held = Held;
        context.DrawRectangle(held ? Palette.Amber : Track, held ? new Pen(Palette.AmberInk, 1.4) : GlassPen,
            new Rect(cx - 12, clampY - 7.5, 24, 15), 4.5, 4.5);
        context.DrawEllipse(held ? Palette.White : InkStrong, null, new Point(held ? cx : cx + 6.5, clampY), 3.6, 3.6);

        // --- line sensor and outlet ------------------------------------------
        double sensY = (rc.Y + exitY + 16) / 2 - 2;
        bool sensorOk = SensorOk;
        context.DrawRectangle(Track, sensorOk ? GlassPen : new Pen(Palette.Red, 1.8),
            new Rect(riseX - 7.5, sensY - 6.5, 15, 13), 3, 3);
        context.DrawEllipse(sensorOk ? Palette.Teal : Palette.Red, null, new Point(riseX, sensY), 2.6, 2.6);

        var arrow = new StreamGeometry();
        using (var g = arrow.Open())
        {
            g.BeginFigure(new Point(w - 1, exitY), true);
            g.LineTo(new Point(w - 8, exitY - 4.5));
            g.LineTo(new Point(w - 8, exitY + 4.5));
            g.EndFigure(true);
        }
        context.DrawGeometry(Palette.Solid(accent, flowing ? 1 : 0.45), null, arrow);
    }

    private static FormattedText Text(string text, double size, IBrush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, NumFace, size, brush);
}
