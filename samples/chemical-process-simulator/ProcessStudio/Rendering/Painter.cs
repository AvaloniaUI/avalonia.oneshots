using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using ProcessStudio.Model;
using ProcessStudio.Simulation;
using Effect = ProcessStudio.Model.Effect;

namespace ProcessStudio.Rendering;

/// <summary>Everything the painter needs besides the equipment and its state.</summary>
public struct PaintArgs
{
    /// <summary>World units per screen pixel, for hairlines that stay one pixel wide.</summary>
    public double Px;

    /// <summary>0 overview, 1 standard, 2 detail, 3 inspection cutaway.</summary>
    public int Lod;

    public bool Thermal;
    public ThermalScale Scale;
    public Material[] Mats;
    public Color Accent;
    public bool Labels;
}

/// <summary>Cutaway illustrations of every equipment type, drawn in the equipment's local coordinates.</summary>
public static class Painter
{
    private static readonly Color Ink = Bp.Ink;
    private static readonly Color Paper = Bp.Paper;
    private static readonly Color Glass = Bp.Turquoise;

    private enum Roof { Dome, Cone, Flat }

    private enum Base { Dish, Flat }

    /// <summary>Shell dimensions of a vertical vessel in local coordinates.</summary>
    private sealed class Shell
    {
        public double X0, X1, Top, Shoulder, BodyBottom, Bottom, Wall = 4;
        public Roof Roof;
        public Base Base;
        public Geometry Outer = null!;
        public Geometry Inner = null!;
        public Geometry Hatch = null!;
        public double Cx => (X0 + X1) / 2;
        public double InnerBottom => Bottom - Wall;
        public double InnerTop => Top + Wall;
    }

    private static readonly Dictionary<EqType, Shell> Shells = new();
    private static readonly Dictionary<string, Geometry> Statics = new();

    // ------------------------------------------------------------------ public entry points

    public static void DrawNode(DrawingContext dc, Node n, in NodeState s, in PaintArgs a)
    {
        using (dc.PushTransform(Matrix.CreateTranslation(n.X, n.Y)))
        {
            DrawBody(dc, n, s, a);
            if (a.Labels && a.Lod < 3) DrawLabel(dc, n, a);
        }
    }

    public static void DrawBody(DrawingContext dc, Node n, in NodeState s, in PaintArgs a)
    {
        switch (n.Type)
        {
            case EqType.Feed: Feed(dc, n, s, a); break;
            case EqType.Storage: Storage(dc, n, s, a); break;
            case EqType.Mixer: Mixer(dc, n, s, a); break;
            case EqType.Reactor: Reactor(dc, n, s, a); break;
            case EqType.Exchanger: Exchanger(dc, n, s, a); break;
            case EqType.Column: Column(dc, n, s, a); break;
            case EqType.Pump: Pump(dc, n, s, a); break;
            case EqType.Filter: Filter(dc, n, s, a); break;
            case EqType.Valve: Valve(dc, n, s, a); break;
        }
    }

    /// <summary>The span of the liquid in local coordinates, for level scales.</summary>
    public static (double Top, double Bottom) LevelRange(EqType t)
    {
        var sh = GetShell(t);
        if (sh == null) return (0, 0);
        return t == EqType.Column ? (232, sh.InnerBottom) : (sh.Shoulder, sh.InnerBottom);
    }

    /// <summary>Named internal parts, for the leader-line callouts of the inspection view.</summary>
    public static IReadOnlyList<(string Label, Point At)> Parts(EqType t) => t switch
    {
        EqType.Feed => new[] { ("CONICAL ROOF", new Point(50, 14)), ("SUPPLY INLET", new Point(34, 6)), ("SHELL WALL · SECTIONED", new Point(15, 80)), ("OUTLET NOZZLE N2", new Point(92, 120)), ("SUPPORT LEG", new Point(20, 134)) },
        EqType.Storage => new[] { ("DOME ROOF", new Point(70, 10)), ("HEATING COIL", new Point(40, 156)), ("SHELL WALL · SECTIONED", new Point(12, 100)), ("SKIRT SUPPORT", new Point(30, 174)), ("OUTLET NOZZLE N2", new Point(134, 160)) },
        EqType.Mixer => new[] { ("DRIVE MOTOR", new Point(60, -16)), ("AGITATOR SHAFT", new Point(60, 70)), ("PITCHED-BLADE IMPELLER", new Point(84, 138)), ("BAFFLE", new Point(16, 96)), ("DISHED HEAD", new Point(60, 176)) },
        EqType.Reactor => new[] { ("DRIVE MOTOR", new Point(70, -16)), ("HEATING JACKET", new Point(12, 110)), ("UPPER IMPELLER", new Point(96, 100)), ("RUSHTON TURBINE", new Point(98, 148)), ("SPARGER RING", new Point(70, 176)), ("THERMOWELL", new Point(108, 80)) },
        EqType.Exchanger => new[] { ("TUBE BUNDLE", new Point(90, 24)), ("SEGMENTAL BAFFLE", new Point(66, 40)), ("CHANNEL HEAD", new Point(16, 30)), ("UTILITY INLET", new Point(40, 6)), ("UTILITY OUTLET", new Point(140, 54)) },
        EqType.Column => new[] { ("FEED DISTRIBUTOR", new Point(30, 160)), ("OVERHEAD NOZZLE", new Point(74, 30)), ("CONTACT STAGE", new Point(40, 88)), ("SUMP", new Point(40, 270)), ("BOTTOMS NOZZLE", new Point(74, 280)) },
        EqType.Pump => new[] { ("VOLUTE CASING", new Point(14, 32)), ("IMPELLER", new Point(24, 40)), ("DISCHARGE", new Point(54, 20)), ("MOTOR", new Point(50, 44)), ("BASE PLATE", new Point(30, 58)) },
        EqType.Filter => new[] { ("INLET TROUGH", new Point(20, 30)), ("FILTER CAKE", new Point(40, 72)), ("SAND MEDIA", new Point(40, 86)), ("GRAVEL SUPPORT", new Point(40, 104)), ("UNDERDRAIN", new Point(40, 116)) },
        _ => new[] { ("ACTUATOR", new Point(20, -12)), ("STEM", new Point(20, -2)), ("VALVE BODY", new Point(20, 10)) },
    };

    public static Color LiquidColor(in NodeState s) => Bp.Rgb(s.R, s.G, s.B);

    // ------------------------------------------------------------------ labels

    public static void DrawLabel(DrawingContext dc, Node n, in PaintArgs a)
    {
        var w = n.W;
        var below = n.H + n.Type switch { EqType.Valve => 4, EqType.Pump => 4, _ => 8 };
        if (a.Lod == 0)
        {
            var t = Bp.Text(n.Tag, 22, Ink, FontKind.SansSemi);
            dc.DrawText(t, new Point(w / 2 - t.Width / 2, below));
            return;
        }
        var tag = Bp.Text(n.Tag, 12, Ink, FontKind.SansSemi);
        dc.DrawText(tag, new Point(w / 2 - tag.Width / 2, below));
        var name = Bp.Text(n.Name.ToUpperInvariant(), 7, Bp.WithAlpha(Ink, 0.62), FontKind.Mono);
        dc.DrawText(name, new Point(w / 2 - name.Width / 2, below + tag.Height));
    }

    // ------------------------------------------------------------------ shared helpers

    private static double Hair(in PaintArgs a, double px = 1) => px * a.Px;

    private static double Line(double world, in PaintArgs a, double minPx = 0.8) => Math.Max(world, minPx * a.Px);

    private static double Hash(int i, int k)
    {
        var x = Math.Sin(i * 127.1 + k * 311.7) * 43758.5453;
        return x - Math.Floor(x);
    }

    private static Shell? GetShell(EqType t)
    {
        if (Shells.TryGetValue(t, out var s)) return s;
        s = t switch
        {
            EqType.Feed => new Shell { X0 = 14, X1 = 86, Top = 8, Shoulder = 22, BodyBottom = 128, Bottom = 128, Roof = Roof.Cone, Base = Base.Flat },
            EqType.Storage => new Shell { X0 = 10, X1 = 130, Top = 6, Shoulder = 26, BodyBottom = 168, Bottom = 168, Roof = Roof.Dome, Base = Base.Flat },
            EqType.Mixer => new Shell { X0 = 8, X1 = 112, Top = 12, Shoulder = 12, BodyBottom = 166, Bottom = 180, Roof = Roof.Flat, Base = Base.Dish },
            EqType.Reactor => new Shell { X0 = 18, X1 = 122, Top = 8, Shoulder = 30, BodyBottom = 182, Bottom = 198, Roof = Roof.Dome, Base = Base.Dish },
            EqType.Column => new Shell { X0 = 12, X1 = 68, Top = 4, Shoulder = 18, BodyBottom = 282, Bottom = 296, Roof = Roof.Dome, Base = Base.Dish, Wall = 3.5 },
            EqType.Filter => new Shell { X0 = 10, X1 = 70, Top = 4, Shoulder = 16, BodyBottom = 126, Bottom = 138, Roof = Roof.Dome, Base = Base.Dish, Wall = 3.5 },
            _ => null,
        };
        if (s == null) return null;
        s.Outer = ShellPath(s.X0, s.X1, s.Top, s.Shoulder, s.BodyBottom, s.Bottom, s.Roof, s.Base);
        var w = s.Wall;
        s.Inner = ShellPath(s.X0 + w, s.X1 - w, s.Roof == Roof.Flat ? s.Top + w : s.Top + w, s.Roof == Roof.Flat ? s.Shoulder + w : s.Shoulder,
            s.BodyBottom, s.Base == Base.Flat ? s.Bottom - w : s.Bottom - w, s.Roof, s.Base);
        var hatch = new StreamGeometry();
        using (var c = hatch.Open())
        {
            HatchRect(c, new Rect(s.X0, s.Shoulder, w, s.BodyBottom - s.Shoulder), 3.2);
            HatchRect(c, new Rect(s.X1 - w, s.Shoulder, w, s.BodyBottom - s.Shoulder), 3.2);
        }
        s.Hatch = hatch;
        Shells[t] = s;
        return s;
    }

    private static StreamGeometry ShellPath(double x0, double x1, double top, double shoulder, double bodyBottom, double bottom, Roof roof, Base bas)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        var cx = (x0 + x1) / 2;
        var rx = (x1 - x0) / 2;
        c.BeginFigure(new Point(x0, shoulder), true);
        switch (roof)
        {
            case Roof.Dome: c.ArcTo(new Point(x1, shoulder), new Size(rx, Math.Max(1, shoulder - top)), 0, false, SweepDirection.Clockwise); break;
            case Roof.Cone:
                c.LineTo(new Point(cx, top));
                c.LineTo(new Point(x1, shoulder));
                break;
            default: c.LineTo(new Point(x1, shoulder)); break;
        }
        c.LineTo(new Point(x1, bodyBottom));
        if (bas == Base.Dish) c.ArcTo(new Point(x0, bodyBottom), new Size(rx, Math.Max(1, bottom - bodyBottom)), 0, false, SweepDirection.Clockwise);
        else
        {
            c.LineTo(new Point(x1, bottom));
            c.LineTo(new Point(x0, bottom));
        }
        c.EndFigure(true);
        return g;
    }

    /// <summary>45-degree section hatching clipped analytically to a rectangle.</summary>
    private static void HatchRect(StreamGeometryContext c, Rect r, double spacing, bool reverse = false)
    {
        for (var k = r.X - r.Bottom; k <= r.Right - r.Y; k += spacing)
        {
            if (!reverse)
            {
                // Lines X - Y = k.
                var xa = Math.Max(r.X, r.Y + k);
                var xb = Math.Min(r.Right, r.Bottom + k);
                if (xb <= xa) continue;
                c.BeginFigure(new Point(xa, xa - k), false);
                c.LineTo(new Point(xb, xb - k));
                c.EndFigure(false);
            }
        }
        if (!reverse) return;
        for (var k = r.X + r.Y; k <= r.Right + r.Bottom; k += spacing)
        {
            // Lines X + Y = k.
            var xa = Math.Max(r.X, k - r.Bottom);
            var xb = Math.Min(r.Right, k - r.Y);
            if (xb <= xa) continue;
            c.BeginFigure(new Point(xa, k - xa), false);
            c.LineTo(new Point(xb, k - xb));
            c.EndFigure(false);
        }
    }

    private static Geometry Static(string key, Action<StreamGeometryContext> build)
    {
        if (Statics.TryGetValue(key, out var g)) return g;
        var sg = new StreamGeometry();
        using (var c = sg.Open()) build(c);
        Statics[key] = sg;
        return sg;
    }

    private static void Seg(StreamGeometryContext c, double x1, double y1, double x2, double y2)
    {
        c.BeginFigure(new Point(x1, y1), false);
        c.LineTo(new Point(x2, y2));
        c.EndFigure(false);
    }

    private static IBrush VGradient(Color bottom, Color top) => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
        GradientStops = new GradientStops { new GradientStop(bottom, 0), new GradientStop(top, 1) },
    };

    private static IBrush HGradient(Color left, Color right) => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
        GradientStops = new GradientStops { new GradientStop(left, 0), new GradientStop(right, 1) },
    };

    private static void Nozzle(DrawingContext dc, double x1, double y1, double x2, double y2, in PaintArgs a, double bore = 6)
    {
        var pen = Bp.P(Ink, Line(1.1, a));
        var horizontal = Math.Abs(y2 - y1) < Math.Abs(x2 - x1);
        var h = bore / 2;
        if (horizontal)
        {
            dc.DrawRectangle(Bp.Brush(Paper), pen, new Rect(Math.Min(x1, x2), y1 - h, Math.Abs(x2 - x1), bore));
            var fx = x2;
            dc.DrawLine(Bp.P(Ink, Line(1.6, a)), new Point(fx, y1 - h - 2.5), new Point(fx, y1 + h + 2.5));
        }
        else
        {
            dc.DrawRectangle(Bp.Brush(Paper), pen, new Rect(x1 - h, Math.Min(y1, y2), bore, Math.Abs(y2 - y1)));
            dc.DrawLine(Bp.P(Ink, Line(1.6, a)), new Point(x1 - h - 2.5, y2), new Point(x1 + h + 2.5, y2));
        }
    }

    private static Geometry Wave(double x0, double x1, double surf, double bottom, double phase, double amp, double dip, bool closed)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        var cx = (x0 + x1) / 2;
        var half = Math.Max(1, (x1 - x0) / 2);
        const int steps = 18;
        Point P(int i)
        {
            var x = x0 + (x1 - x0) * i / steps;
            var u = (x - cx) / half;
            var bowl = Math.Max(0, 1 - u * u);
            var y = surf + Math.Sin(x * 0.11 + phase) * amp + Math.Sin(x * 0.23 - phase * 1.3) * amp * 0.5 + dip * bowl * bowl;
            return new Point(x, y);
        }
        if (closed)
        {
            c.BeginFigure(new Point(x0, bottom), true);
            for (var i = 0; i <= steps; i++) c.LineTo(P(i));
            c.LineTo(new Point(x1, bottom));
            c.EndFigure(true);
        }
        else
        {
            c.BeginFigure(P(0), false);
            for (var i = 1; i <= steps; i++) c.LineTo(P(i));
            c.EndFigure(false);
        }
        return g;
    }

    /// <summary>Glass interior, liquid with a moving surface, and the liquid's colour or temperature gradient.</summary>
    private static double Liquid(DrawingContext dc, Shell sh, in NodeState s, in PaintArgs a, double levelTop, double dip, double ampScale = 1)
    {
        var level = Math.Clamp(s.Level, 0, 1);
        var bottom = sh.InnerBottom;
        var surf = bottom - level * (bottom - levelTop);
        var phase = s.Phase2 * 2.2;
        var amp = a.Lod == 0 ? 0 : (0.8 + s.Mixing * 1.6) * ampScale;

        if (a.Thermal)
        {
            dc.DrawGeometry(Bp.Brush(a.Scale.Color(s.TempTop - 1.5), 0.42), null, sh.Inner);
        }
        else
        {
            dc.DrawGeometry(Bp.Brush(Glass, 0.075), null, sh.Inner);
            // A soft vertical highlight suggests a translucent interior.
            var hl = new Rect(sh.X0 + sh.Wall + 4, sh.Shoulder, Math.Max(2, (sh.X1 - sh.X0) * 0.12), sh.BodyBottom - sh.Shoulder);
            dc.DrawRectangle(HGradient(Bp.WithAlpha(Glass, 0.0), Bp.WithAlpha(Glass, 0.10)), null, hl);
        }
        if (level <= 0.002) return bottom;

        var liq = Wave(sh.X0, sh.X1, surf, bottom + 4, phase, amp, dip, true);
        IBrush fill;
        if (a.Thermal)
        {
            fill = VGradient(Bp.WithAlpha(a.Scale.Color(s.TempBottom), 0.92), Bp.WithAlpha(a.Scale.Color(s.TempTop), 0.85));
        }
        else
        {
            var c = LiquidColor(s);
            var top = Bp.WithAlpha(Bp.Mix(c, Glass, 0.18), 0.40);
            var bot = Bp.WithAlpha(c, 0.74);
            if (a.Lod == 3)
            {
                // The cutaway blends a faint temperature gradient into the liquid.
                bot = Bp.Mix(bot, Bp.WithAlpha(a.Scale.Color(s.TempBottom), 0.74), 0.28);
                top = Bp.Mix(top, Bp.WithAlpha(a.Scale.Color(s.TempTop), 0.40), 0.28);
            }
            fill = VGradient(bot, top);
        }
        using (dc.PushGeometryClip(sh.Inner))
        {
            dc.DrawGeometry(fill, null, liq);
            if (a.Lod >= 1)
            {
                var line = Wave(sh.X0, sh.X1, surf, bottom, phase, amp, dip, false);
                dc.DrawGeometry(null, Bp.P(Ink, Line(0.9, a), 0.85), line);
            }
        }
        return surf;
    }

    private static void ShellOutline(DrawingContext dc, Shell sh, in PaintArgs a)
    {
        dc.DrawGeometry(null, Bp.P(Ink, Line(1.5, a)), sh.Outer);
        if (a.Lod >= 1)
        {
            dc.DrawGeometry(null, Bp.P(Ink, Line(0.8, a), 0.8), sh.Inner);
            if (a.Thermal || a.Lod == 3)
            {
                var wall = new Rect(sh.X0, sh.Shoulder, sh.X1 - sh.X0, sh.BodyBottom - sh.Shoulder);
                var tint = VGradient(Bp.WithAlpha(a.Scale.Color(s_lastBottom), 0.9), Bp.WithAlpha(a.Scale.Color(s_lastTop), 0.9));
                using (dc.PushClip(new Rect(wall.X, wall.Y, sh.Wall, wall.Height))) dc.DrawRectangle(tint, null, wall);
                using (dc.PushClip(new Rect(wall.Right - sh.Wall, wall.Y, sh.Wall, wall.Height))) dc.DrawRectangle(tint, null, wall);
            }
            dc.DrawGeometry(null, Bp.P(Ink, Line(0.55, a), 0.7), sh.Hatch);
        }
    }

    // The wall tint of the cutaway follows the vessel being drawn.
    private static double s_lastTop;
    private static double s_lastBottom;

    private static void Bubbles(DrawingContext dc, Rect r, double surf, double phase, int count, int seed, in PaintArgs a, double size = 1)
    {
        if (a.Lod == 0 || surf >= r.Bottom) return;
        var pen = Bp.P(Ink, Line(0.6, a, 0.5), 0.75);
        var fill = Bp.Brush(Colors.White, 0.16);
        var height = r.Bottom - surf;
        for (var i = 0; i < count; i++)
        {
            var speed = 0.55 + Hash(i, seed) * 0.9;
            var f = phase * 0.32 * speed + Hash(i, seed + 7);
            f -= Math.Floor(f);
            var y = r.Bottom - f * height;
            var x = r.X + Hash(i, seed + 3) * r.Width + Math.Sin(phase * 1.7 + i) * 1.5;
            var rad = (1.1 + Hash(i, seed + 11) * 1.9) * size * (0.6 + 0.4 * f);
            dc.DrawEllipse(fill, pen, new Point(x, y), rad, rad);
        }
    }

    private static void Particles(DrawingContext dc, Rect r, double surf, double phase, int count, int seed, Color c, in PaintArgs a)
    {
        if (a.Lod == 0) return;
        var b = Bp.Brush(Bp.Mix(c, Ink, 0.15), 0.85);
        var top = Math.Max(surf + 2, r.Y);
        if (top >= r.Bottom) return;
        for (var i = 0; i < count; i++)
        {
            var speed = 0.3 + Hash(i, seed) * 0.5;
            var f = phase * 0.06 * speed + Hash(i, seed + 5);
            f -= Math.Floor(f);
            var y = top + f * (r.Bottom - top);
            var x = r.X + Hash(i, seed + 9) * r.Width + Math.Sin(phase * 0.8 + i * 1.3) * 3;
            var rad = 0.7 + Hash(i, seed + 2) * 1.1;
            dc.DrawRectangle(b, null, new Rect(x - rad, y - rad, rad * 2, rad * 2));
        }
    }

    /// <summary>Material carried around two circulation loops either side of the shaft.</summary>
    private static void Circulation(DrawingContext dc, Shell sh, double surf, in NodeState s, in PaintArgs a, int count, bool droplets)
    {
        if (a.Lod == 0) return;
        var bottom = sh.InnerBottom - 6;
        if (bottom - surf < 16) return;
        var midY = (surf + bottom) / 2;
        var ry = (bottom - surf) * 0.36;
        var rx = (sh.X1 - sh.X0) * 0.19;
        var speed = 0.25 + s.Mixing * 1.6;
        var col = droplets ? Bp.Mix(LiquidColor(s), Colors.White, 0.55) : Bp.WithAlpha(Ink, 0.7);
        var fill = Bp.Brush(col, droplets ? 0.75 : 0.5);
        for (var side = -1; side <= 1; side += 2)
        {
            var cx = sh.Cx + side * (sh.X1 - sh.X0) * 0.24;
            if (a.Lod >= 2)
            {
                var loop = new StreamGeometry();
                using (var c = loop.Open())
                {
                    c.BeginFigure(new Point(cx - rx, midY), false);
                    c.ArcTo(new Point(cx + rx, midY), new Size(rx, ry), 0, false, SweepDirection.Clockwise);
                    c.ArcTo(new Point(cx - rx, midY), new Size(rx, ry), 0, false, SweepDirection.Clockwise);
                    c.EndFigure(false);
                }
                var dash = new Pen(Bp.Brush(Ink, 0.28), Line(0.7, a), new DashStyle(new double[] { 3, 5 }, -s.Phase2 * speed * 3 * side));
                dc.DrawGeometry(null, dash, loop);
            }
            for (var i = 0; i < count; i++)
            {
                var th = s.Phase2 * speed * 0.9 * side + i * 2 * Math.PI / count + Hash(i, 3) * 0.6;
                var x = cx + Math.Cos(th) * rx * (0.75 + 0.25 * Hash(i, 8));
                var y = midY + Math.Sin(th) * ry * (0.75 + 0.25 * Hash(i, 4));
                var r = droplets ? 1.6 + Hash(i, 6) * 1.4 : 0.9;
                if (droplets) dc.DrawEllipse(fill, Bp.P(Ink, Line(0.4, a, 0.4), 0.5), new Point(x, y), r * 1.2, r);
                else dc.DrawEllipse(fill, null, new Point(x, y), r, r);
            }
        }
    }

    /// <summary>An impeller seen from the side: blades rotate around the shaft with simple perspective.</summary>
    private static void Impeller(DrawingContext dc, double cx, double y, double r, double phase, int blades, bool turbine, in PaintArgs a)
    {
        var front = new List<(double depth, Geometry g)>();
        var hub = new Rect(cx - 4, y - 4, 8, 8);
        for (var b = 0; b < blades; b++)
        {
            var ang = phase + b * 2 * Math.PI / blades;
            var x = Math.Cos(ang) * r;
            var depth = Math.Sin(ang);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                if (turbine)
                {
                    var bw = 3 + 4 * Math.Abs(depth);
                    var x0 = cx + x * 0.55;
                    var x1 = cx + x;
                    c.BeginFigure(new Point(Math.Min(x0, x1) - bw * 0.1, y - 6), true);
                    c.LineTo(new Point(Math.Max(x0, x1), y - 6));
                    c.LineTo(new Point(Math.Max(x0, x1), y + 6));
                    c.LineTo(new Point(Math.Min(x0, x1), y + 6));
                    c.EndFigure(true);
                }
                else
                {
                    var skew = 4 * depth;
                    c.BeginFigure(new Point(cx, y - 2.5), true);
                    c.LineTo(new Point(cx + x, y - 2.5 - skew));
                    c.LineTo(new Point(cx + x, y + 2.5 - skew));
                    c.LineTo(new Point(cx, y + 2.5));
                    c.EndFigure(true);
                }
            }
            front.Add((depth, g));
        }
        front.Sort((p, q) => p.depth.CompareTo(q.depth));
        var pen = Bp.P(Ink, Line(0.9, a));
        foreach (var (depth, g) in front)
        {
            var alpha = depth < 0 ? 0.35 : 0.85;
            dc.DrawGeometry(Bp.Brush(Bp.Mix(Paper, Ink, depth < 0 ? 0.25 : 0.55), alpha), Bp.P(Ink, Line(0.8, a), depth < 0 ? 0.5 : 1), g);
        }
        if (turbine) dc.DrawRectangle(Bp.Brush(Paper), pen, new Rect(cx - r * 0.6, y - 1.2, r * 1.2, 2.4));
        dc.DrawRectangle(Bp.Brush(Paper), pen, hub);
    }

    private static void Motor(DrawingContext dc, double cx, double top, double bottom, double width, in PaintArgs a, double running)
    {
        var pen = Bp.P(Ink, Line(1.1, a));
        var body = new Rect(cx - width / 2, top, width, (bottom - top) * 0.62);
        dc.DrawRectangle(Bp.Brush(Paper), pen, body);
        if (a.Lod >= 1)
        {
            var fins = Bp.P(Ink, Line(0.5, a), 0.7);
            for (var fy = body.Y + 3; fy < body.Bottom - 1; fy += 3) dc.DrawLine(fins, new Point(body.X + 2, fy), new Point(body.Right - 2, fy));
        }
        var gear = new Rect(cx - width * 0.36, body.Bottom, width * 0.72, bottom - body.Bottom);
        dc.DrawRectangle(Bp.Brush(Paper), pen, gear);
        // A rotating cooling-fan mark shows the drive is turning.
        if (a.Lod >= 2)
        {
            var c = new Point(cx, body.Y + body.Height / 2);
            var ang = running;
            for (var k = 0; k < 3; k++)
            {
                var t = ang + k * 2 * Math.PI / 3;
                dc.DrawLine(Bp.P(Bp.Turquoise, Line(0.8, a)), c, c + new Vector(Math.Cos(t), Math.Sin(t) * 0.35) * width * 0.32);
            }
        }
    }

    private static void Graduations(DrawingContext dc, double x, double top, double bottom, in PaintArgs a, bool right = true)
    {
        if (a.Lod < 2) return;
        var pen = Bp.P(Ink, Line(0.5, a), 0.75);
        var dir = right ? 1 : -1;
        for (var i = 0; i <= 10; i++)
        {
            var y = bottom - (bottom - top) * i / 10.0;
            var len = i % 5 == 0 ? 6 : 3;
            dc.DrawLine(pen, new Point(x, y), new Point(x + dir * len, y));
            if (i % 5 == 0 && a.Lod >= 2)
            {
                var t = Bp.Text((i * 10).ToString(), 5, Bp.WithAlpha(Ink, 0.7));
                dc.DrawText(t, new Point(right ? x + 7 : x - 7 - t.Width, y - t.Height / 2));
            }
        }
        dc.DrawLine(pen, new Point(x, top), new Point(x, bottom));
    }

    private static void LevelPointer(DrawingContext dc, double x, double y, in PaintArgs a)
    {
        if (a.Lod < 2) return;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(x, y), true);
            c.LineTo(new Point(x + 5, y - 3));
            c.LineTo(new Point(x + 5, y + 3));
            c.EndFigure(true);
        }
        dc.DrawGeometry(Bp.Brush(Bp.Turquoise), null, g);
    }

    private static void Legs(DrawingContext dc, double y0, double y1, double xa, double xb, in PaintArgs a)
    {
        var pen = Bp.P(Ink, Line(1.4, a));
        dc.DrawLine(pen, new Point(xa, y0), new Point(xa, y1));
        dc.DrawLine(pen, new Point(xb, y0), new Point(xb, y1));
        dc.DrawLine(pen, new Point(xa - 5, y1), new Point(xa + 5, y1));
        dc.DrawLine(pen, new Point(xb - 5, y1), new Point(xb + 5, y1));
    }

    private static void SetWall(in NodeState s)
    {
        s_lastTop = s.TempTop;
        s_lastBottom = s.TempBottom;
    }

    private static Color SolidsColor(in PaintArgs a)
    {
        var best = -1.0;
        var col = Color.Parse("#A9865A");
        foreach (var m in a.Mats)
        {
            if (m.Solid > best)
            {
                best = m.Solid;
                col = m.Color;
            }
        }
        return col;
    }

    // ------------------------------------------------------------------ equipment

    private static void Feed(DrawingContext dc, Node n, in NodeState s, in PaintArgs a)
    {
        var sh = GetShell(EqType.Feed)!;
        SetWall(s);
        Legs(dc, sh.Bottom, 140, 22, 78, a);
        var surf = Liquid(dc, sh, s, a, sh.Shoulder + 2, 0);
        if (n.Fx == Effect.Particles) Particles(dc, new Rect(sh.X0 + 6, 0, sh.X1 - sh.X0 - 12, sh.InnerBottom - 2), surf, s.Phase2, 14, n.Id, SolidsColor(a), a);
        ShellOutline(dc, sh, a);
        Graduations(dc, sh.X1 + 2, sh.Shoulder, sh.InnerBottom, a);
        LevelPointer(dc, sh.X1 + 2, surf, a);
        Nozzle(dc, sh.X1, 120, 100, 120, a);

        // Supply from off-sheet, with an off-page connector.
        if (a.Lod >= 1)
        {
            var pen = Bp.P(Ink, Line(1.1, a));
            var con = new StreamGeometry();
            using (var c = con.Open())
            {
                c.BeginFigure(new Point(-60, -4), true);
                c.LineTo(new Point(-24, -4));
                c.LineTo(new Point(-14, 4));
                c.LineTo(new Point(-24, 12));
                c.LineTo(new Point(-60, 12));
                c.EndFigure(true);
            }
            dc.DrawGeometry(Bp.Brush(Paper), pen, con);
            var t = Bp.Text("SUPPLY", 6, Ink, FontKind.MonoMedium);
            dc.DrawText(t, new Point(-56, 4 - t.Height / 2));
            var route = new StreamGeometry();
            using (var c = route.Open())
            {
                c.BeginFigure(new Point(-14, 4), false);
                c.LineTo(new Point(34, 4));
                c.LineTo(new Point(34, 14.5));
                c.EndFigure(false);
            }
            var col = n.FeedComp.Length > 0 ? MaterialMix(n.FeedComp, a) : LiquidColor(s);
            dc.DrawGeometry(null, Bp.P(a.Thermal ? a.Scale.Color(n.FeedTemp) : col, Line(3, a), 0.9), route);
            if (s.Supply > 0.01 && a.Lod >= 1)
            {
                var dash = new Pen(Bp.Brush(Ink, 0.85), Line(1.1, a), new DashStyle(new double[] { 2, 4 }, -s.Phase2 * (0.5 + s.Supply * 0.12)));
                dc.DrawGeometry(null, dash, route);
            }
            if (a.Lod >= 2)
            {
                var ft = Bp.Text($"{s.Supply:0.0} m³/h", 6.5, Bp.Turquoise, FontKind.Mono);
                dc.DrawText(ft, new Point(-14, -6 - ft.Height));
            }
        }
    }

    private static Color MaterialMix(float[] comp, in PaintArgs a)
    {
        double r = 0, g = 0, b = 0, sum = 0;
        for (var k = 0; k < Math.Min(comp.Length, a.Mats.Length); k++)
        {
            var c = a.Mats[k].Color;
            r += comp[k] * c.R * c.R;
            g += comp[k] * c.G * c.G;
            b += comp[k] * c.B * c.B;
            sum += comp[k];
        }
        if (sum <= 0) return Ink;
        return Bp.Rgb((float)Math.Sqrt(r / sum), (float)Math.Sqrt(g / sum), (float)Math.Sqrt(b / sum));
    }

    private static void Storage(DrawingContext dc, Node n, in NodeState s, in PaintArgs a)
    {
        var sh = GetShell(EqType.Storage)!;
        SetWall(s);
        // Skirt with an access opening.
        var skirtPen = Bp.P(Ink, Line(1.2, a));
        dc.DrawLine(skirtPen, new Point(18, sh.Bottom), new Point(18, 180));
        dc.DrawLine(skirtPen, new Point(122, sh.Bottom), new Point(122, 180));
        dc.DrawLine(skirtPen, new Point(10, 180), new Point(130, 180));
        if (a.Lod >= 1) dc.DrawRectangle(null, Bp.P(Ink, Line(0.6, a), 0.7), new Rect(56, 170, 28, 8));

        var surf = Liquid(dc, sh, s, a, sh.Shoulder + 4, 0, 0.8);
        if (n.Fx == Effect.Particles) Particles(dc, new Rect(sh.X0 + 8, 0, sh.X1 - sh.X0 - 16, sh.InnerBottom - 2), surf, s.Phase2, 18, n.Id, SolidsColor(a), a);
        if (n.Fx == Effect.Droplets) Circulation(dc, sh, surf, s, a, 6, true);

        // Bottom heating coil.
        if (a.Lod >= 1)
        {
            var coil = Static("storage-coil", c =>
            {
                c.BeginFigure(new Point(22, 158), false);
                for (var i = 0; i < 8; i++)
                {
                    var x = 22 + i * 12;
                    c.LineTo(new Point(x + 6, 152));
                    c.LineTo(new Point(x + 12, 158));
                }
                c.EndFigure(false);
            });
            var hot = Math.Clamp(s.Heating, 0, 1);
            dc.DrawGeometry(null, Bp.P(Bp.Mix(Ink, Bp.Amber, hot), Line(1 + hot * 0.8, a), 0.6 + 0.4 * hot), coil);
        }
        ShellOutline(dc, sh, a);
        if (a.Lod >= 1)
        {
            // Roof vent and handrail.
            var p = Bp.P(Ink, Line(0.8, a));
            dc.DrawLine(p, new Point(104, 12), new Point(104, 2));
            dc.DrawLine(p, new Point(100, 2), new Point(108, 2));
            dc.DrawLine(Bp.P(Ink, Line(0.5, a), 0.6), new Point(20, 14), new Point(20, 6));
            dc.DrawLine(Bp.P(Ink, Line(0.5, a), 0.6), new Point(20, 6), new Point(48, 2));
        }
        Graduations(dc, sh.X0 - 2, sh.Shoulder + 4, sh.InnerBottom, a, false);
        Nozzle(dc, sh.X0, 30, 0, 30, a);
        Nozzle(dc, 70, sh.Top + 1, 70, 0, a);
        Nozzle(dc, sh.X1, 160, 140, 160, a);
    }

    private static void Mixer(DrawingContext dc, Node n, in NodeState s, in PaintArgs a)
    {
        var sh = GetShell(EqType.Mixer)!;
        SetWall(s);
        Legs(dc, 172, 186, 20, 100, a);
        var dip = n.Fx == Effect.Vortex ? 6 + s.Mixing * s.Active * 26 : s.Mixing * s.Active * 6;
        var surf = Liquid(dc, sh, s, a, sh.Shoulder + 6, dip);

        using (dc.PushGeometryClip(sh.Inner))
        {
            switch (n.Fx)
            {
                case Effect.Particles: Particles(dc, new Rect(sh.X0 + 8, 0, sh.X1 - sh.X0 - 16, sh.InnerBottom - 4), surf, s.Phase2, 22, n.Id, SolidsColor(a), a); break;
                case Effect.Bubbles: Bubbles(dc, new Rect(sh.X0 + 10, 0, sh.X1 - sh.X0 - 20, sh.InnerBottom - 6), surf, s.Phase2, 16, n.Id, a); break;
                case Effect.Droplets: Circulation(dc, sh, surf, s, a, 9, true); break;
            }
            if (n.Fx != Effect.Droplets) Circulation(dc, sh, surf, s, a, 6, false);
        }

        // Baffles.
        if (a.Lod >= 1)
        {
            var bp = Bp.P(Ink, Line(0.8, a));
            dc.DrawRectangle(Bp.Brush(Paper, 0.6), bp, new Rect(16, 34, 4, 126));
            dc.DrawRectangle(Bp.Brush(Paper, 0.6), bp, new Rect(100, 34, 4, 126));
        }
        // Shaft and impeller.
        dc.DrawLine(Bp.P(Ink, Line(1.6, a)), new Point(60, 12), new Point(60, 146));
        if (a.Lod >= 1) Impeller(dc, 60, 142, 30, s.Phase, 4, false, a);
        ShellOutline(dc, sh, a);
        Motor(dc, 60, -26, sh.Top, 22, a, s.Phase);
        Graduations(dc, sh.X1 + 2, sh.Shoulder + 6, sh.InnerBottom, a);
        LevelPointer(dc, sh.X1 + 2, surf, a);
        Nozzle(dc, sh.X0, 40, 0, 40, a);
        Nozzle(dc, 40, sh.Top, 40, 0, a);
        Nozzle(dc, 80, sh.Top, 80, 0, a);
        Nozzle(dc, sh.X1, 160, 120, 160, a);
    }

    private static void Reactor(DrawingContext dc, Node n, in NodeState s, in PaintArgs a)
    {
        var sh = GetShell(EqType.Reactor)!;
        SetWall(s);
        Legs(dc, 192, 204, 30, 110, a);

        // Heating jacket around the straight shell.
        var hot = Math.Clamp(s.Heating, 0, 1);
        var jacket = Static("reactor-jacket", c =>
        {
            c.BeginFigure(new Point(sh.X0, 40), true);
            c.LineTo(new Point(8, 46));
            c.LineTo(new Point(8, 176));
            c.LineTo(new Point(sh.X0, 184));
            c.EndFigure(true);
            c.BeginFigure(new Point(sh.X1, 40), true);
            c.LineTo(new Point(132, 46));
            c.LineTo(new Point(132, 176));
            c.LineTo(new Point(sh.X1, 184));
            c.EndFigure(true);
        });
        var jacketFill = a.Thermal
            ? Bp.Brush(a.Scale.Color(s.Temp + hot * 30), 0.85)
            : Bp.Brush(Bp.Mix(Bp.Violet, Bp.Amber, hot), 0.16 + hot * 0.38);
        dc.DrawGeometry(jacketFill, Bp.P(Ink, Line(1.2, a)), jacket);
        if (a.Lod >= 1)
        {
            var jdash = new Pen(Bp.Brush(hot > 0.02 ? Bp.Amber : Bp.Violet, 0.8), Line(0.9, a), new DashStyle(new double[] { 2, 5 }, -s.Phase2 * (1 + hot * 4)));
            dc.DrawLine(jdash, new Point(13, 172), new Point(13, 50));
            dc.DrawLine(jdash, new Point(127, 172), new Point(127, 50));
        }

        var dip = s.Mixing * s.Active * 10;
        var surf = Liquid(dc, sh, s, a, sh.Shoulder + 6, dip);
        using (dc.PushGeometryClip(sh.Inner))
        {
            var bubbleCount = n.Fx == Effect.Bubbles ? 26 : 8 + (int)(hot * 12);
            Bubbles(dc, new Rect(sh.X0 + 14, 0, sh.X1 - sh.X0 - 28, 176), surf, s.Phase2 * (1 + hot), bubbleCount, n.Id, a);
            if (n.Fx == Effect.Droplets) Circulation(dc, sh, surf, s, a, 10, true);
            else Circulation(dc, sh, surf, s, a, 6, false);
            if (n.Fx == Effect.Particles) Particles(dc, new Rect(sh.X0 + 8, 0, sh.X1 - sh.X0 - 16, sh.InnerBottom - 4), surf, s.Phase2, 16, n.Id, SolidsColor(a), a);
        }

        if (a.Lod >= 1)
        {
            // Sparger ring and thermowell.
            var ring = Bp.P(Ink, Line(1, a));
            dc.DrawEllipse(null, ring, new Point(70, 178), 26, 4);
            dc.DrawLine(ring, new Point(44, 178), new Point(44, 160));
            dc.DrawLine(Bp.P(Ink, Line(1.2, a)), new Point(108, 14), new Point(108, 126));
            dc.DrawEllipse(Bp.Brush(Paper), ring, new Point(108, 126), 1.8, 1.8);
        }
        dc.DrawLine(Bp.P(Ink, Line(1.6, a)), new Point(70, 8), new Point(70, 156));
        if (a.Lod >= 1)
        {
            Impeller(dc, 70, 100, 26, s.Phase * 0.9, 4, false, a);
            Impeller(dc, 70, 150, 28, s.Phase, 6, true, a);
        }
        ShellOutline(dc, sh, a);
        Motor(dc, 70, -28, sh.Top + 2, 24, a, s.Phase);
        Graduations(dc, 132 + 3, sh.Shoulder + 6, sh.InnerBottom, a);
        LevelPointer(dc, 135, surf, a);
        Nozzle(dc, 8, 50, 0, 50, a);
        Nozzle(dc, 50, 13, 50, 0, a);
        Nozzle(dc, 90, 13, 90, 0, a);
        Nozzle(dc, 132, 180, 140, 180, a);
        if (a.Lod >= 1)
        {
            // Jacket utility nozzles.
            var p = Bp.P(Ink, Line(0.9, a));
            dc.DrawLine(p, new Point(8, 168), new Point(0, 168));
            dc.DrawLine(p, new Point(132, 54), new Point(140, 54));
        }
    }

    private static void Column(DrawingContext dc, Node n, in NodeState s, in PaintArgs a)
    {
        var sh = GetShell(EqType.Column)!;
        SetWall(s);
        dc.DrawLine(Bp.P(Ink, Line(1.2, a)), new Point(16, 296), new Point(16, 300));
        dc.DrawLine(Bp.P(Ink, Line(1.2, a)), new Point(64, 296), new Point(64, 300));
        dc.DrawLine(Bp.P(Ink, Line(1.2, a)), new Point(8, 300), new Point(72, 300));

        // Interior: vapour space coloured by the temperature profile in thermal mode.
        if (a.Thermal)
        {
            dc.DrawGeometry(VGradient(Bp.WithAlpha(a.Scale.Color(s.TempBottom), 0.75), Bp.WithAlpha(a.Scale.Color(s.TempTop), 0.75)), null, sh.Inner);
        }
        var surf = Liquid(dc, sh, s, a, 232, 0, 0.6);
        var col = LiquidColor(s);
        var x0 = sh.X0 + sh.Wall;
        var x1 = sh.X1 - sh.Wall;

        using (dc.PushGeometryClip(sh.Inner))
        {
            if (n.Internals == ColumnInternals.Trays)
            {
                var trayPen = Bp.P(Ink, Line(1, a));
                var liq = Bp.Brush(a.Thermal ? Colors.Transparent : col, 0.55);
                for (var i = 0; i < 9; i++)
                {
                    var y = 44 + i * 22;
                    var left = i % 2 == 0;
                    var gx0 = left ? x0 + 12 : x0;
                    var gx1 = left ? x1 : x1 - 12;
                    if (a.Lod >= 1 && !a.Thermal)
                    {
                        var ripple = Math.Sin(s.Phase2 * 3 + i) * 0.6;
                        dc.DrawRectangle(liq, null, new Rect(gx0, y - 3 + ripple, gx1 - gx0, 3 - ripple));
                    }
                    dc.DrawLine(trayPen, new Point(gx0, y), new Point(gx1, y));
                    var dx = left ? gx0 : gx1;
                    dc.DrawLine(trayPen, new Point(dx, y - 4), new Point(dx, y + 14));
                }
                // Vapour rising through the trays.
                Bubbles(dc, new Rect(x0 + 4, 30, x1 - x0 - 8, 200), 30, s.Phase2 * 1.4, 18, n.Id + 3, a, 0.8);
            }
            else
            {
                var bed = Static("column-packing", c =>
                {
                    HatchRect(c, new Rect(15.5, 44, 49, 74), 5, true);
                    HatchRect(c, new Rect(15.5, 168, 49, 74), 5, true);
                });
                dc.DrawGeometry(null, Bp.P(Ink, Line(0.5, a), 0.55), bed);
                var grid = Bp.P(Ink, Line(1.1, a));
                dc.DrawLine(grid, new Point(x0, 118), new Point(x1, 118));
                dc.DrawLine(grid, new Point(x0, 242), new Point(x1, 242));
                dc.DrawLine(Bp.P(Ink, Line(0.7, a), 0.8, PenLineCap.Flat, 1), new Point(x0, 44), new Point(x1, 44));
                dc.DrawLine(Bp.P(Ink, Line(0.7, a), 0.8, PenLineCap.Flat, 1), new Point(x0, 168), new Point(x1, 168));
                // Liquid trickling down through the beds.
                if (a.Lod >= 1 && !a.Thermal)
                {
                    var drip = new Pen(Bp.Brush(col, 0.8), Line(1.2, a), new DashStyle(new double[] { 1.5, 6 }, s.Phase2 * 2));
                    for (var k = 0; k < 4; k++)
                    {
                        var x = x0 + 6 + k * (x1 - x0 - 12) / 3.0;
                        dc.DrawLine(drip, new Point(x, 46), new Point(x, 116));
                        dc.DrawLine(drip, new Point(x, 170), new Point(x, 240));
                    }
                }
            }
        }
        // Feed distributor.
        if (a.Lod >= 1)
        {
            var p = Bp.P(Ink, Line(1.1, a));
            dc.DrawLine(p, new Point(x0, 160), new Point(x1 - 6, 160));
            for (var x = x0 + 6; x < x1 - 6; x += 7) dc.DrawLine(Bp.P(Ink, Line(0.6, a)), new Point(x, 160), new Point(x, 163));
        }
        ShellOutline(dc, sh, a);
        Graduations(dc, sh.X0 - 2, 232, sh.InnerBottom, a, false);
        Nozzle(dc, sh.X0, 160, 0, 160, a);
        Nozzle(dc, sh.X1, 30, 80, 30, a);
        Nozzle(dc, sh.X1, 280, 80, 280, a);
        Nozzle(dc, 40, sh.Top, 40, -4, a, 5);
    }

    private static void Filter(DrawingContext dc, Node n, in NodeState s, in PaintArgs a)
    {
        var sh = GetShell(EqType.Filter)!;
        SetWall(s);
        var surf = Liquid(dc, sh, s, a, sh.Shoulder + 4, 0, s.Backwash ? 2.6 : 0.7);
        var x0 = sh.X0 + sh.Wall;
        var x1 = sh.X1 - sh.Wall;
        using (dc.PushGeometryClip(sh.Inner))
        {
            // Media: gravel support under sand.
            var gravel = Static("filter-gravel", c =>
            {
                for (var i = 0; i < 26; i++)
                {
                    var gx = 16 + (i % 13) * 4 + (i / 13) * 2;
                    var gy = 100 + (i / 13) * 6;
                    c.BeginFigure(new Point(gx + 1.8, gy), true);
                    c.ArcTo(new Point(gx - 1.8, gy), new Size(1.8, 1.8), 0, false, SweepDirection.Clockwise);
                    c.ArcTo(new Point(gx + 1.8, gy), new Size(1.8, 1.8), 0, false, SweepDirection.Clockwise);
                    c.EndFigure(true);
                }
            });
            dc.DrawRectangle(Bp.Brush(Paper, 0.85), null, new Rect(x0, 76, x1 - x0, 36));
            dc.DrawRectangle(Bp.Brush(Bp.Amber, a.Thermal ? 0.1 : 0.16), null, new Rect(x0, 76, x1 - x0, 20));
            if (a.Lod >= 1)
            {
                var sand = Static("filter-sand", c =>
                {
                    for (var i = 0; i < 60; i++)
                    {
                        var sx = 15 + Hash(i, 1) * 50;
                        var sy = 78 + Hash(i, 2) * 16;
                        Seg(c, sx, sy, sx + 0.8, sy + 0.4);
                    }
                });
                dc.DrawGeometry(null, Bp.P(Ink, Line(0.9, a), 0.75), sand);
                dc.DrawGeometry(null, Bp.P(Ink, Line(0.6, a), 0.8), gravel);
            }
            // Filter cake grows on the sand.
            var cake = Math.Clamp(s.Cake, 0, 1) * 16;
            if (cake > 0.3)
            {
                var cc = SolidsColor(a);
                dc.DrawRectangle(Bp.Brush(cc, 0.75), null, new Rect(x0, 76 - cake, x1 - x0, cake));
                if (a.Lod >= 1)
                {
                    var cg = new StreamGeometry();
                    using (var c = cg.Open()) HatchRect(c, new Rect(x0, 76 - cake, x1 - x0, cake), 2.5);
                    dc.DrawGeometry(null, Bp.P(Bp.Mix(cc, Ink, 0.4), Line(0.5, a), 0.8), cg);
                }
            }
            if (s.Backwash)
            {
                // Backwash: water and air forced up through the media.
                Bubbles(dc, new Rect(x0 + 2, 0, x1 - x0 - 4, 112), surf, s.Phase2 * 4, 22, n.Id, a, 1.1);
                if (a.Lod >= 1)
                {
                    var up = new Pen(Bp.Brush(Bp.Turquoise, 0.9), Line(1.1, a), new DashStyle(new double[] { 2, 3 }, s.Phase2 * 6));
                    for (var k = 0; k < 4; k++)
                    {
                        var x = x0 + 8 + k * (x1 - x0 - 16) / 3.0;
                        dc.DrawLine(up, new Point(x, 112), new Point(x, 60));
                    }
                }
            }
            else if (a.Lod >= 1 && s.QOut > 0.05)
            {
                var down = new Pen(Bp.Brush(Ink, 0.45), Line(0.8, a), new DashStyle(new double[] { 1.5, 5 }, -s.Phase2 * 3));
                for (var k = 0; k < 3; k++)
                {
                    var x = x0 + 10 + k * (x1 - x0 - 20) / 2.0;
                    dc.DrawLine(down, new Point(x, Math.Max(surf, 20)), new Point(x, 74 - cake));
                }
            }
        }
        // Underdrain.
        if (a.Lod >= 1)
        {
            var p = Bp.P(Ink, Line(1, a));
            dc.DrawLine(p, new Point(x0, 116), new Point(x1, 116));
            for (var x = x0 + 5; x < x1; x += 8) dc.DrawLine(p, new Point(x, 112), new Point(x, 116));
            dc.DrawLine(Bp.P(Ink, Line(0.9, a)), new Point(x0, 30), new Point(24, 30));
            dc.DrawLine(Bp.P(Ink, Line(0.9, a)), new Point(24, 30), new Point(24, 36));
        }
        ShellOutline(dc, sh, a);
        Graduations(dc, sh.X1 + 2, sh.Shoulder + 4, sh.InnerBottom, a);
        Nozzle(dc, sh.X0, 30, 0, 30, a);
        Nozzle(dc, sh.X1, 120, 80, 120, a);
        Nozzle(dc, 40, sh.Bottom - 1, 40, 140, a);
        if (s.Backwash && a.Lod >= 1)
        {
            var t = Bp.Text("BACKWASH", 6.5, Bp.Amber, FontKind.MonoMedium);
            dc.DrawText(t, new Point(40 - t.Width / 2, -12));
        }
    }

    private static void Exchanger(DrawingContext dc, Node n, in NodeState s, in PaintArgs a)
    {
        var pen = Bp.P(Ink, Line(1.5, a));
        var heating = n.Setpoint >= s.TIn;
        var utility = heating ? Bp.Amber : Bp.Utility;
        var shell = new Rect(26, 12, 128, 36);

        // Shell side.
        IBrush shellFill = a.Thermal
            ? HGradient(Bp.WithAlpha(a.Scale.Color(n.Setpoint + (heating ? 6 : -6)), 0.6), Bp.WithAlpha(a.Scale.Color((n.Setpoint + s.TIn) / 2), 0.6))
            : Bp.Brush(utility, 0.08 + 0.2 * Math.Clamp(s.Heating, 0, 1));
        dc.DrawRectangle(shellFill, null, shell);

        // Tubes.
        var tin = a.Thermal ? a.Scale.Color(s.TIn) : LiquidColor(s);
        var tout = a.Thermal ? a.Scale.Color(s.TOut) : LiquidColor(s);
        var tubeBrush = HGradient(tin, tout);
        var flow = s.QIn > 0.05;
        for (var i = 0; i < 5; i++)
        {
            var y = 18 + i * 6;
            dc.DrawRectangle(tubeBrush, null, new Rect(26, y - 1.3, 128, 2.6));
            if (a.Lod >= 1) dc.DrawLine(Bp.P(Ink, Line(0.4, a), 0.6), new Point(26, y - 1.3), new Point(154, y - 1.3));
        }
        if (a.Lod >= 1 && flow)
        {
            var dash = new Pen(Bp.Brush(Ink, 0.75), Line(0.9, a), new DashStyle(new double[] { 2, 4 }, -s.Phase2 * (2 + s.QIn * 0.3)));
            for (var i = 0; i < 5; i++)
            {
                var y = 18 + i * 6;
                dc.DrawLine(dash, new Point(28, y), new Point(152, y));
            }
        }
        // Baffles and shell-side counter-flow.
        if (a.Lod >= 1)
        {
            var baffles = Static("exchanger-baffles", c =>
            {
                for (var i = 0; i < 5; i++)
                {
                    var x = 46 + i * 22;
                    if (i % 2 == 0) Seg(c, x, 12, x, 40);
                    else Seg(c, x, 20, x, 48);
                }
            });
            dc.DrawGeometry(null, Bp.P(Ink, Line(1, a)), baffles);
            var counter = new Pen(Bp.Brush(utility, 0.75), Line(0.8, a), new DashStyle(new double[] { 2, 4 }, s.Phase2 * (1 + s.Heating * 3)));
            var path = Static("exchanger-shellflow", c =>
            {
                c.BeginFigure(new Point(140, 46), false);
                c.LineTo(new Point(140, 14));
                c.LineTo(new Point(124, 14));
                c.LineTo(new Point(124, 46));
                c.LineTo(new Point(102, 46));
                c.LineTo(new Point(102, 14));
                c.LineTo(new Point(80, 14));
                c.LineTo(new Point(80, 46));
                c.LineTo(new Point(58, 46));
                c.LineTo(new Point(58, 14));
                c.LineTo(new Point(40, 14));
                c.EndFigure(false);
            });
            dc.DrawGeometry(null, counter, path);
        }
        dc.DrawRectangle(null, pen, shell);
        // Channel heads.
        var heads = Static("exchanger-heads", c =>
        {
            c.BeginFigure(new Point(26, 12), true);
            c.LineTo(new Point(16, 12));
            c.ArcTo(new Point(16, 48), new Size(10, 18), 0, false, SweepDirection.CounterClockwise);
            c.LineTo(new Point(26, 48));
            c.EndFigure(true);
            c.BeginFigure(new Point(154, 12), true);
            c.LineTo(new Point(164, 12));
            c.ArcTo(new Point(164, 48), new Size(10, 18), 0, false, SweepDirection.Clockwise);
            c.LineTo(new Point(154, 48));
            c.EndFigure(true);
        });
        dc.DrawGeometry(Bp.Brush(a.Thermal ? Colors.Transparent : LiquidColor(s), 0.25), pen, heads);
        if (a.Lod >= 1)
        {
            var tube = Bp.P(Ink, Line(1.8, a));
            dc.DrawLine(tube, new Point(26, 10), new Point(26, 50));
            dc.DrawLine(tube, new Point(154, 10), new Point(154, 50));
            var sup = Bp.P(Ink, Line(1.2, a));
            dc.DrawLine(sup, new Point(48, 48), new Point(44, 58));
            dc.DrawLine(sup, new Point(132, 48), new Point(136, 58));
            dc.DrawLine(sup, new Point(38, 58), new Point(54, 58));
            dc.DrawLine(sup, new Point(126, 58), new Point(142, 58));
        }
        // Utility nozzles.
        Nozzle(dc, 40, 12, 40, 2, a, 5);
        Nozzle(dc, 140, 48, 140, 58, a, 5);
        Nozzle(dc, 6, 30, 0, 30, a);
        Nozzle(dc, 174, 30, 180, 30, a);
        if (a.Lod >= 2)
        {
            var u = Bp.Text(heating ? "LP STEAM" : "CHILLED WATER", 5.5, utility, FontKind.MonoMedium);
            dc.DrawText(u, new Point(46, 1));
            var sp = Bp.Text($"SP {n.Setpoint:0} °C", 6, Ink, FontKind.Mono);
            dc.DrawText(sp, new Point(152 - sp.Width, 50));
        }
    }

    private static void Pump(DrawingContext dc, Node n, in NodeState s, in PaintArgs a)
    {
        var pen = Bp.P(Ink, Line(1.4, a));
        var running = s.Active > 0.5;
        var fluid = a.Thermal ? a.Scale.Color(s.TOut) : LiquidColor(s);

        // Base plate and motor.
        dc.DrawRectangle(Bp.Brush(Paper), Bp.P(Ink, Line(1.1, a)), new Rect(4, 54, 54, 5));
        var motor = new Rect(40, 32, 18, 21);
        dc.DrawRectangle(Bp.Brush(Paper), Bp.P(Ink, Line(1.1, a)), motor);
        if (a.Lod >= 1)
        {
            var fins = Bp.P(Ink, Line(0.5, a), 0.7);
            for (var fx = 43.0; fx < 56; fx += 3) dc.DrawLine(fins, new Point(fx, 34), new Point(fx, 51));
            dc.DrawLine(Bp.P(Ink, Line(1.4, a)), new Point(36, 42), new Point(40, 42));
        }
        // Discharge duct and volute.
        var vol = Static("pump-volute", c =>
        {
            c.BeginFigure(new Point(24, 26), true);
            c.LineTo(new Point(56, 26));
            c.LineTo(new Point(56, 14));
            c.LineTo(new Point(30, 14));
            c.ArcTo(new Point(38, 40), new Size(16, 16), 0, false, SweepDirection.Clockwise);
            c.ArcTo(new Point(24, 26), new Size(14, 14), 0, true, SweepDirection.Clockwise);
            c.EndFigure(true);
        });
        dc.DrawGeometry(Bp.Brush(fluid, a.Thermal ? 0.8 : 0.32), pen, vol);
        var eye = new Point(24, 40);
        dc.DrawEllipse(Bp.Brush(Paper, 0.5), Bp.P(Ink, Line(0.9, a)), eye, 11.5, 11.5);
        if (a.Lod >= 1)
        {
            // Curved impeller vanes.
            var vp = Bp.P(Ink, Line(1, a), running ? 1 : 0.6);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                for (var k = 0; k < 6; k++)
                {
                    var t0 = s.Phase + k * Math.PI / 3;
                    c.BeginFigure(eye + new Vector(Math.Cos(t0), Math.Sin(t0)) * 3.5, false);
                    c.QuadraticBezierTo(eye + new Vector(Math.Cos(t0 + 0.5), Math.Sin(t0 + 0.5)) * 7.5,
                        eye + new Vector(Math.Cos(t0 + 1.0), Math.Sin(t0 + 1.0)) * 10.5);
                    c.EndFigure(false);
                }
            }
            dc.DrawGeometry(null, vp, g);
            dc.DrawEllipse(Bp.Brush(Paper), Bp.P(Ink, Line(0.8, a)), eye, 3, 3);
        }
        // Nozzles.
        Nozzle(dc, 12.5, 40, 0, 40, a);
        Nozzle(dc, 56, 20, 60, 20, a, 8);
        // Run status: a filled ivory pip when running, a coral ring when stopped.
        if (a.Lod >= 1)
        {
            if (running) dc.DrawEllipse(Bp.Brush(Bp.Turquoise), null, new Point(49, 27.5), 1.8, 1.8);
            else dc.DrawEllipse(null, Bp.P(Bp.Coral, Line(1, a)), new Point(49, 27.5), 2.4, 2.4);
        }
        if (a.Lod >= 2)
        {
            var t = Bp.Text(running ? $"{s.Mixing * 100:0} %" : "STOP", 5.5, running ? Bp.Turquoise : Bp.Coral, FontKind.MonoMedium);
            dc.DrawText(t, new Point(4, 2));
        }
    }

    private static void Valve(DrawingContext dc, Node n, in NodeState s, in PaintArgs a)
    {
        var pen = Bp.P(Ink, Line(1.3, a));
        var open = Math.Clamp(s.Opening * s.Active, 0, 1);
        var fluid = a.Thermal ? a.Scale.Color(s.TOut) : LiquidColor(s);
        var body = Static("valve-body", c =>
        {
            c.BeginFigure(new Point(6, 3), true);
            c.LineTo(new Point(20, 10));
            c.LineTo(new Point(6, 17));
            c.EndFigure(true);
            c.BeginFigure(new Point(34, 3), true);
            c.LineTo(new Point(20, 10));
            c.LineTo(new Point(34, 17));
            c.EndFigure(true);
        });
        dc.DrawGeometry(Bp.Brush(fluid, 0.15 + 0.6 * open), pen, body);
        // Stem travel follows the opening.
        var stemTop = -8 - open * 4;
        dc.DrawLine(Bp.P(Ink, Line(1.2, a)), new Point(20, 10), new Point(20, stemTop));
        var dome = Static("valve-dome", c =>
        {
            c.BeginFigure(new Point(10, 0), true);
            c.ArcTo(new Point(30, 0), new Size(10, 8), 0, false, SweepDirection.Clockwise);
            c.EndFigure(true);
        });
        using (dc.PushTransform(Matrix.CreateTranslation(0, stemTop)))
        {
            dc.DrawGeometry(Bp.Brush(Paper), pen, dome);
        }
        Nozzle(dc, 6, 10, 0, 10, a, 5);
        Nozzle(dc, 34, 10, 40, 10, a, 5);
        if (a.Lod >= 2)
        {
            var t = Bp.Text($"{open * 100:0} %", 5.5, Bp.Turquoise, FontKind.MonoMedium);
            dc.DrawText(t, new Point(32, stemTop - 8));
        }
    }

    // ------------------------------------------------------------------ library icons

    /// <summary>Draws an equipment type fitted into a box, for the library and drag ghosts.</summary>
    public static void DrawIcon(DrawingContext dc, EqType type, Rect box, Material[]? mats = null)
    {
        var info = EqCatalog.Get(type);
        var extraTop = type is EqType.Mixer or EqType.Reactor ? 30 : type == EqType.Valve ? 18 : type == EqType.Feed ? 6 : 6;
        var extraLeft = type == EqType.Feed ? 62 : 4;
        var w = info.Width + extraLeft + 8;
        var h = info.Height + extraTop + 8;
        var scale = Math.Min(box.Width / w, box.Height / h);
        var ox = box.X + (box.Width - w * scale) / 2 + extraLeft * scale;
        var oy = box.Y + (box.Height - h * scale) / 2 + extraTop * scale;
        var node = new Node { Type = type, Mixing = 0.5, Fx = Effect.Plain, Setpoint = 60 };
        var state = new NodeState
        {
            Level = 0.58, Temp = 30, TempTop = 28, TempBottom = 34, TIn = 20, TOut = 50, Mixing = 0.5, Active = 1, Opening = 0.7,
            Phase = 0.6, Phase2 = 0.4, R = 76, G = 201, B = 214, QIn = 10, QOut = 10, Cake = 0.35,
        };
        var args = new PaintArgs
        {
            Px = 1 / scale, Lod = 1, Mats = mats ?? Array.Empty<Material>(), Accent = Bp.Turquoise,
            Scale = new ThermalScale(),
        };
        using (dc.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(ox, oy)))
        {
            DrawBody(dc, node, state, args);
        }
    }
}
