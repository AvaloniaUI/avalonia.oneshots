using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Taktwerk.Sim;

namespace Taktwerk.Controls;

/// <summary>Draws a side view of a tool in its HSK holder from the tool's own dimensions.</summary>
public static class ToolArt
{
    private static readonly Dictionary<uint, IBrush> Metal = new();

    /// <summary>Total drawn length in millimetres, holder taper to tool tip.</summary>
    public static double Length(ToolDef t) => ToolLibrary.HolderLength + t.Stickout;

    private static IBrush Cylinder(uint argb)
    {
        if (Metal.TryGetValue(argb, out var b)) return b;
        b = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromUInt32(Ui.Mix(argb, 0xFF000000, 0.55)), 0),
                new GradientStop(Color.FromUInt32(Ui.Mix(argb, 0xFFFFFFFF, 0.38)), 0.3),
                new GradientStop(Color.FromUInt32(argb), 0.55),
                new GradientStop(Color.FromUInt32(Ui.Mix(argb, 0xFF000000, 0.62)), 1)
            }
        }.ToImmutable();
        Metal[argb] = b;
        return b;
    }

    /// <summary>
    /// Draws the tool with the top of the holder taper at <paramref name="o"/>, pointing down,
    /// at <paramref name="s"/> pixels per millimetre.
    /// </summary>
    public static void Draw(DrawingContext c, ToolDef t, Point o, double s, double wear = 0)
    {
        var edge = Ui.Pen(0xC0101214, Math.Max(0.6, Math.Min(1, s * 0.6)));

        void Body(double y0, double hw0, double y1, double hw1, uint col)
        {
            var g = Ui.Polygon(new Point(o.X - hw0 * s, o.Y + y0 * s), new Point(o.X + hw0 * s, o.Y + y0 * s),
                new Point(o.X + hw1 * s, o.Y + y1 * s), new Point(o.X - hw1 * s, o.Y + y1 * s));
            c.DrawGeometry(Cylinder(col), edge, g);
        }

        void HLine(double y, double hw, uint col, double thick = 1) =>
            c.DrawLine(Ui.Pen(col, thick), new Point(o.X - hw * s, o.Y + y * s), new Point(o.X + hw * s, o.Y + y * s));

        // HSK-A63 holder: hollow taper, gripper flange with V groove, body and nose
        double hl = ToolLibrary.HolderLength;
        Body(0, 9.5, 13, 13, 0xFFA2A9B0);
        Body(13, 22.5, 16.5, 22.5, 0xFFB4BAC1);
        Body(16.5, 19, 19.5, 19, 0xFF6C737A);
        Body(19.5, 22.5, 24, 22.5, 0xFFB4BAC1);
        double nose = t.Kind == ToolKind.Probe ? 20 : Math.Max(t.ShankDiameter / 2 + 5.5, 9);
        Body(24, 17, 30, 17, 0xFF8D949B);
        Body(30, 17, hl - 9, nose, 0xFF8D949B);
        Body(hl - 9, nose, hl, nose, 0xFF4E555C);
        if (s > 1.2)
        {
            HLine(hl - 6, nose, 0x70000000);
            HLine(hl - 3, nose, 0x70000000);
        }

        double tip = hl + t.Stickout, r = t.Radius, sr = t.ShankDiameter / 2;
        double fluteTop = tip - t.FluteLength;
        const uint carbide = 0xFF858C94;
        uint coat = t.CoatingArgb;

        switch (t.Kind)
        {
            case ToolKind.FaceMill:
            {
                Body(hl, sr, fluteTop, sr, 0xFF6F767D);
                Body(fluteTop, r * 0.72, tip - 7, r, 0xFF5B6168);
                Body(tip - 7, r, tip - 1.5, r, 0xFF4A5056);
                int n = Math.Max(3, t.Flutes);
                for (int i = 0; i < n; i++)
                {
                    double u = n == 1 ? 0 : -1 + 2.0 * i / (n - 1);
                    double ix = u * (r - 4.2), half = 4.2 * (0.55 + 0.45 * (1 - Math.Abs(u) * 0.5));
                    c.DrawGeometry(Cylinder(coat), edge,
                        Ui.Polygon(new Point(o.X + (ix - half) * s, o.Y + (tip - 8.5) * s),
                            new Point(o.X + (ix + half) * s, o.Y + (tip - 8.5) * s),
                            new Point(o.X + (ix + half * 0.8) * s, o.Y + tip * s),
                            new Point(o.X + (ix - half * 0.8) * s, o.Y + tip * s)));
                }

                break;
            }
            case ToolKind.Probe:
            {
                Body(hl, 20, hl + 30, 20, 0xFF3A4046);
                Body(hl + 30, 20, hl + 40, 9, 0xFF2E3338);
                HLine(hl + 8, 20, 0xFFE0303A, Math.Max(1.2, s * 1.6));
                HLine(hl + 22, 20, 0x90BFE6F5, Math.Max(1, s));
                Body(hl + 40, 4, fluteTop + 4, 3, 0xFF8D949B);
                Body(fluteTop + 4, 1.3, tip - r, 1.3, 0xFFD8DCE0);
                c.DrawEllipse(new RadialGradientBrush
                {
                    GradientOrigin = new RelativePoint(0.35, 0.3, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.FromUInt32(0xFFFF9AA4), 0), new GradientStop(Color.FromUInt32(coat), 0.55),
                        new GradientStop(Color.FromUInt32(0xFF5A0A14), 1)
                    }
                }, edge, new Point(o.X, o.Y + (tip - r) * s), r * s, r * s);
                break;
            }
            default:
            {
                if (fluteTop > hl + 0.5)
                {
                    Body(hl, sr, fluteTop - 1.5, sr, carbide);
                    Body(fluteTop - 1.5, sr, fluteTop, r, carbide);
                }

                double end = tip;
                if (t.Kind == ToolKind.BallNose) end = tip - r;
                else if (t.Kind == ToolKind.Drill) end = tip - r * 0.6;
                else if (t.Kind is ToolKind.SpotDrill or ToolKind.Chamfer) end = tip - r;
                else if (t.Kind == ToolKind.Tap) end = tip - 2.5;
                end = Math.Max(end, fluteTop);
                Body(fluteTop, r, end, r, coat);

                // Tip
                if (t.Kind == ToolKind.BallNose)
                {
                    var g = new StreamGeometry();
                    using (var gc = g.Open())
                    {
                        gc.BeginFigure(new Point(o.X - r * s, o.Y + end * s), true);
                        gc.ArcTo(new Point(o.X + r * s, o.Y + end * s), new Size(r * s, r * s), 0, false, SweepDirection.CounterClockwise);
                        gc.EndFigure(true);
                    }

                    c.DrawGeometry(Cylinder(coat), edge, g);
                }
                else if (t.Kind is ToolKind.Drill or ToolKind.SpotDrill or ToolKind.Chamfer)
                {
                    double flat = t.Kind == ToolKind.Chamfer ? 0.6 : 0;
                    c.DrawGeometry(Cylinder(coat), edge,
                        Ui.Polygon(new Point(o.X - r * s, o.Y + end * s), new Point(o.X + r * s, o.Y + end * s),
                            new Point(o.X + flat * s, o.Y + tip * s), new Point(o.X - flat * s, o.Y + tip * s)));
                }
                else if (t.Kind == ToolKind.Tap)
                {
                    Body(end, r, tip, r * 0.72, coat);
                }

                // Flutes: helical edges for cutters, straight thread crests for the tap
                using (c.PushClip(new Rect(o.X - r * s, o.Y + fluteTop * s, 2 * r * s, (end - fluteTop) * s)))
                {
                    var dark = Ui.Pen(0x8C000000, Math.Max(0.8, s * 0.55));
                    var light = Ui.Pen(0x50FFFFFF, Math.Max(0.6, s * 0.3));
                    if (t.Kind == ToolKind.Tap)
                    {
                        for (double y = fluteTop + 1; y < end; y += 1.25)
                            c.DrawLine(dark, new Point(o.X - r * s, o.Y + y * s), new Point(o.X + r * s, o.Y + (y + 0.5) * s));
                    }
                    else
                    {
                        double lead = t.Diameter * (t.Kind == ToolKind.Drill ? 1.5 : 1.15);
                        double pitch = Math.Max(2.2, lead * 2 / Math.Max(2, t.Flutes));
                        for (double y = fluteTop - lead; y < end; y += pitch)
                        {
                            var a = new Point(o.X - r * s, o.Y + (y + lead) * s);
                            var b = new Point(o.X + r * s, o.Y + y * s);
                            c.DrawLine(dark, a, b);
                            c.DrawLine(light, new Point(a.X, a.Y + s * 0.9), new Point(b.X, b.Y + s * 0.9));
                        }

                        if (t.Kind == ToolKind.Rougher)
                            for (double y = fluteTop + 1.5; y < end; y += 2.4)
                            {
                                c.DrawLine(dark, new Point(o.X - r * s, o.Y + y * s), new Point(o.X - (r - 1.4) * s, o.Y + y * s));
                                c.DrawLine(dark, new Point(o.X + r * s, o.Y + y * s), new Point(o.X + (r - 1.4) * s, o.Y + y * s));
                            }
                    }
                }

                break;
            }
        }

        // Wear land near the cutting edge once the tool is well used
        if (wear > 0.55 && t.Kind != ToolKind.Probe)
        {
            double a = Math.Clamp((wear - 0.55) / 0.45, 0, 1);
            c.FillRectangle(Ui.Brush(wear > 0.9 ? Ui.Red : Ui.Amber, 0.25 + 0.45 * a),
                new Rect(o.X - r * s, o.Y + (tip - Math.Min(6, t.FluteLength * 0.4)) * s, 2 * r * s, Math.Min(6, t.FluteLength * 0.4) * s));
        }
    }
}

/// <summary>A dimensioned portrait of one tool.</summary>
public sealed class ToolArtView : Control
{
    public static readonly StyledProperty<ToolDef?> ToolProperty = AvaloniaProperty.Register<ToolArtView, ToolDef?>(nameof(Tool));
    public static readonly StyledProperty<double> WearProperty = AvaloniaProperty.Register<ToolArtView, double>(nameof(Wear));

    static ToolArtView()
    {
        AffectsRender<ToolArtView>(ToolProperty, WearProperty);
    }

    public ToolDef? Tool
    {
        get => GetValue(ToolProperty);
        set => SetValue(ToolProperty, value);
    }

    public double Wear
    {
        get => GetValue(WearProperty);
        set => SetValue(WearProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var t = Tool;
        double w = Bounds.Width, h = Bounds.Height;
        if (t == null || w < 40 || h < 60) return;
        double len = ToolArt.Length(t);
        double s = Math.Min((h - 34) / len, (w - 96) / 52);
        if (s <= 0.2) return;
        double cx = w / 2 - 14, top = (h - len * s) / 2 - 4;

        // Spindle gauge line and centre line
        var ice = Ui.Pen(Ui.Brush(Ui.Ice, 0.55).Color.ToUInt32(), 1);
        var faint = new Pen(Ui.Brush(Ui.Ice, 0.3), 1, new DashStyle(new double[] { 8, 3, 2, 3 }, 0));
        context.DrawLine(faint, new Point(cx, top - 6), new Point(cx, top + len * s + 10));
        ToolArt.Draw(context, t, new Point(cx, top), s, Wear);

        // Length dimension on the right
        double x1 = cx + 27 * s + 16;
        double yg = top + 24 * s, yt = top + len * s;
        context.DrawLine(ice, new Point(cx + 23 * s, yg), new Point(x1 + 5, yg));
        context.DrawLine(ice, new Point(cx + t.Radius * s + 3, yt), new Point(x1 + 5, yt));
        context.DrawLine(ice, new Point(x1, yg), new Point(x1, yt));
        Arrow(context, new Point(x1, yg), -1);
        Arrow(context, new Point(x1, yt), 1);
        var lt = Ui.Text(string.Create(Geo.Inv, $"L {ToolLibrary.Gauge(t) - 24:0.0}"), Ui.Mono(), 11, Ui.Brush(Ui.Ice));
        context.DrawText(lt, new Point(Math.Min(x1 + 7, w - lt.Width - 1), (yg + yt) / 2 - 7));

        // Diameter dimension under the tip
        double yd = yt + 11, rr = t.Radius * s;
        context.DrawLine(ice, new Point(cx - rr, yt + 2), new Point(cx - rr, yd + 4));
        context.DrawLine(ice, new Point(cx + rr, yt + 2), new Point(cx + rr, yd + 4));
        context.DrawLine(ice, new Point(cx - rr - 9, yd), new Point(cx + rr + 9, yd));
        var dt = Ui.Text(string.Create(Geo.Inv, $"Ø{t.Diameter:0.##}"), Ui.Mono(), 11, Ui.Brush(Ui.Ice));
        context.DrawText(dt, new Point(cx + rr + 13, yd - 7));
        var gl = Ui.Text("GAUGE LINE", Ui.Display(FontWeight.Medium), 10.5, Ui.Brush(Ui.Dim));
        context.DrawText(gl, new Point(Math.Max(2, cx - 23 * s - gl.Width - 8), yg - 7));
    }

    private static void Arrow(DrawingContext c, Point p, int dir) =>
        c.DrawGeometry(Ui.Brush(Ui.Ice), null,
            Ui.Polygon(p, new Point(p.X - 3, p.Y - dir * 7), new Point(p.X + 3, p.Y - dir * 7)));
}

/// <summary>
/// The tool magazine seen along its axis: twelve pockets on a carousel that indexes the selected
/// tool to the pick-up station at the top.
/// </summary>
public sealed class MagazineView : Control
{
    public static readonly StyledProperty<int> SelectedProperty =
        AvaloniaProperty.Register<MagazineView, int>(nameof(Selected), 1, defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    private double _angle, _lastClock, _lastPaint;
    private bool _init;

    public Machine? Machine { get; set; }

    public int Selected
    {
        get => GetValue(SelectedProperty);
        set => SetValue(SelectedProperty, value);
    }

    public MagazineView()
    {
        ClipToBounds = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        FrameClock.Tick += OnTick;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        FrameClock.Tick -= OnTick;
    }

    private static double Target(int tool) => -(tool - 1) * Math.PI * 2 / ToolLibrary.All.Length;

    private void OnTick(double clock)
    {
        double dt = Math.Clamp(clock - _lastClock, 0, 0.1);
        _lastClock = clock;
        if (!IsEffectivelyVisible) return;
        double target = Target(Selected);
        if (!_init)
        {
            _init = true;
            _angle = target;
        }

        double d = Math.IEEERemainder(target - _angle, Math.PI * 2);
        if (Math.Abs(d) > 0.0008)
        {
            _angle += d * (1 - Math.Exp(-dt * 6.5));
            InvalidateVisual();
        }
        else if (clock - _lastPaint > 0.3)
        {
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        _lastPaint = FrameClock.Now;
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 60 || h < 60) return;
        double R = Math.Min(w, h) / 2 - 6;
        var c = new Point(w / 2, h / 2);
        var tools = ToolLibrary.All;
        int n = tools.Length;
        var m = Machine;

        // Carousel disc
        context.DrawEllipse(Ui.Brush(Ui.Graphite1), Ui.Pen(Ui.Line, 1), c, R, R);
        context.DrawEllipse(null, Ui.Pen(Ui.Graphite5, 1), c, R - 5, R - 5);
        double hub = R * 0.2;
        double longest = 0;
        foreach (var t in tools) longest = Math.Max(longest, ToolArt.Length(t));
        double s = (R - hub - 22) / longest;

        // Station marker at twelve o'clock
        context.DrawGeometry(Ui.Brush(Ui.Orange), null,
            Ui.Polygon(new Point(c.X - 8, c.Y - R - 4), new Point(c.X + 8, c.Y - R - 4), new Point(c.X, c.Y - R + 8)));

        for (int i = 0; i < n; i++)
        {
            var t = tools[i];
            double a = _angle + i * Math.PI * 2 / n;
            bool sel = t.Number == Selected;
            bool inSpindle = m != null && m.Tool == t.Number && m.Prog.Moves.Length > 0;
            double wear = m != null && m.Prog.Moves.Length > 0 ? m.WearFraction(t) : t.UsedMinutes / t.LifeMinutes;

            // Pocket wedge
            double half = Math.PI / n;
            if (sel)
            {
                var wedge = new StreamGeometry();
                using (var g = wedge.Open())
                {
                    g.BeginFigure(Polar(c, hub + 2, a - half), true);
                    g.LineTo(Polar(c, R - 6, a - half));
                    g.ArcTo(Polar(c, R - 6, a + half), new Size(R - 6, R - 6), 0, false, SweepDirection.Clockwise);
                    g.LineTo(Polar(c, hub + 2, a + half));
                    g.EndFigure(true);
                }

                context.DrawGeometry(Ui.Brush(Ui.Orange, 0.13), Ui.Pen(Ui.Brush(Ui.Orange, 0.7).Color.ToUInt32(), 1), wedge);
            }

            context.DrawLine(Ui.Pen(Ui.Graphite4, 1), Polar(c, hub + 2, a - half), Polar(c, R - 6, a - half));

            // The tool, holder towards the hub and tip outwards
            var mtx = Matrix.CreateRotation(a + Math.PI) * Matrix.CreateTranslation(c.X, c.Y);
            using (context.PushTransform(mtx))
            using (context.PushOpacity(inSpindle ? 0.22 : 1))
                ToolArt.Draw(context, t, new Point(0, hub + 6), s, wear);

            // Life arc on the rim
            double a0 = a - half * 0.78, a1 = a0 + half * 1.56 * (1 - wear);
            uint lifeCol = wear > 0.9 ? Ui.Red : wear > 0.7 ? Ui.Amber : Ui.Green;
            Arc(context, c, R - 2.5, a - half * 0.78, a + half * 0.78, Ui.Pen(Ui.Graphite4, 3));
            if (a1 > a0 + 0.004) Arc(context, c, R - 2.5, a0, a1, Ui.Pen(lifeCol, 3));

            // Pocket number near the hub
            var label = Ui.Text(t.Number.ToString("00", Geo.Inv), Ui.Mono(FontWeight.Medium), Math.Clamp(R * 0.058, 8, 12),
                Ui.Brush(sel ? Ui.Orange : inSpindle ? Ui.Cyan : Ui.Dim));
            var lp = Polar(c, hub - 1 + label.Height * 0.9, a);
            context.DrawText(label, new Point(lp.X - label.Width / 2, lp.Y - label.Height / 2));
        }

        // Hub
        context.DrawEllipse(Ui.Brush(Ui.Graphite3), Ui.Pen(Ui.Graphite5, 1), c, hub - 4, hub - 4);
        context.DrawEllipse(Ui.Brush(Ui.Graphite0), Ui.Pen(Ui.Line, 1), c, hub * 0.42, hub * 0.42);
        for (int k = 0; k < 6; k++)
        {
            var bp = Polar(c, hub * 0.66, _angle + k * Math.PI / 3);
            context.DrawEllipse(Ui.Brush(Ui.Graphite0), null, bp, 2, 2);
        }
    }

    private static Point Polar(Point c, double r, double a) => new(c.X + Math.Sin(a) * r, c.Y - Math.Cos(a) * r);

    private static void Arc(DrawingContext ctx, Point c, double r, double a0, double a1, IPen pen)
    {
        var g = new StreamGeometry();
        using (var gc = g.Open())
        {
            gc.BeginFigure(Polar(c, r, a0), false);
            gc.ArcTo(Polar(c, r, a1), new Size(r, r), 0, false, SweepDirection.Clockwise);
            gc.EndFigure(false);
        }

        ctx.DrawGeometry(null, pen, g);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetPosition(this);
        double dx = p.X - Bounds.Width / 2, dy = p.Y - Bounds.Height / 2;
        double R = Math.Min(Bounds.Width, Bounds.Height) / 2 - 6;
        double d = Math.Sqrt(dx * dx + dy * dy);
        if (d < R * 0.2 || d > R + 4) return;
        int n = ToolLibrary.All.Length;
        double a = Math.Atan2(dx, -dy) - _angle;
        int i = (int)Math.Round(a / (Math.PI * 2 / n));
        i = ((i % n) + n) % n;
        Selected = ToolLibrary.All[i].Number;
        e.Handled = true;
    }
}
