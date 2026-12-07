using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using RefineryConsole.Models;
using RefineryConsole.Rendering;
using RefineryConsole.Simulation;

namespace RefineryConsole.Controls;

/// <summary>
/// An isometric overview of the same plant: the plan position of each item comes from the synoptic layout,
/// heights from the equipment type. Objects are drawn back to front.
/// </summary>
public sealed class IsometricCanvas : PanZoomCanvas
{
    private const double C = 0.866, S = 0.5;
    private static readonly Matrix Ground = new(C, S, -C, S, 0, 0);

    private sealed class Obj
    {
        public Equipment? Eq;
        public string? Label;
        public int Kind; // 0 cylinder, 1 box, 2 sphere, 3 rack segment, 4 elevated slab
        public double X, Y, W, D, H, Z0, R;
        public bool AlongX;
        public double Depth;
        public Rect Hit;
    }

    private readonly List<Obj> _objs = new();
    private readonly List<Rect> _flags = new();
    private Equipment? _hover;

    public IsometricCanvas()
    {
        Animate = true;
    }

    private static Point Iso(double gx, double gy, double z) => new((gx - gy) * C, (gx + gy) * S - z);

    public override Rect WorldBounds => new(-2050, -330, 5980, 3740);

    protected override void OnContextChanged(ConsoleContext? old, ConsoleContext? ctx)
    {
        _objs.Clear();
        if (ctx == null) return;
        foreach (var e in ctx.Plant.Equipment)
        {
            var b = e.Bounds;
            double cx = b.Center.X, by = b.Bottom;
            var o = new Obj { Eq = e };
            switch (e.Type)
            {
                case EqType.Tower: case EqType.Stripper: case EqType.Reactor: case EqType.Regenerator:
                    o.Kind = 0; o.R = b.Width * 0.4; o.H = b.Height * 0.8; o.X = cx; o.Y = by - o.R;
                    break;
                case EqType.Tank:
                    o.Kind = 0; o.R = 92; o.H = 120; o.X = cx; o.Y = b.Center.Y;
                    break;
                case EqType.Sphere:
                    o.Kind = 2; o.R = 78; o.H = 190; o.X = cx; o.Y = b.Center.Y;
                    break;
                case EqType.Flare:
                    o.Kind = 0; o.R = 11; o.H = 520; o.X = cx; o.Y = by - 40;
                    break;
                case EqType.Heater: case EqType.Boiler:
                    o.Kind = 1; o.W = b.Width * 0.8; o.D = 130; o.H = 190; o.X = cx - o.W / 2; o.Y = by - o.D;
                    break;
                case EqType.CoolingTower:
                    o.Kind = 1; o.W = b.Width; o.D = 150; o.H = 115; o.X = b.X; o.Y = by - o.D;
                    break;
                case EqType.AirCooler:
                    o.Kind = 4; o.W = b.Width; o.D = 90; o.H = 26; o.Z0 = 95; o.X = b.X; o.Y = by - o.D;
                    break;
                case EqType.Compressor:
                    o.Kind = 1; o.W = b.Width; o.D = 90; o.H = 78; o.X = b.X; o.Y = by - o.D;
                    break;
                case EqType.Pump:
                    o.Kind = 1; o.W = b.Width * 0.8; o.D = 44; o.H = 30; o.X = b.X; o.Y = by - o.D;
                    break;
                default:
                    o.Kind = 1; o.W = b.Width; o.D = 52; o.H = 46; o.Z0 = 22; o.X = b.X; o.Y = by - o.D;
                    break;
            }
            _objs.Add(o);
        }
        // buildings
        _objs.Add(new Obj { Kind = 1, Label = "CONTROL BUILDING", X = 3180, Y = 1945, W = 330, D = 130, H = 62 });
        _objs.Add(new Obj { Kind = 1, Label = "SUBSTATION 6.6 kV", X = 3960, Y = 1930, W = 170, D = 120, H = 52 });
        _objs.Add(new Obj { Kind = 1, Label = "WORKSHOP", X = 2800, Y = 1375, W = 230, D = 140, H = 70 });
        // pipe racks in short segments, so that they sort with everything else
        for (double x = 100; x < 4300; x += 150)
            _objs.Add(new Obj { Kind = 3, X = x, Y = 1195, W = 150, D = 56, H = 78, AlongX = true });
        foreach (double x in new[] { 900.0, 1960, 2720, 3585 })
            for (double y = 190; y < 1190; y += 150)
                _objs.Add(new Obj { Kind = 3, X = x, Y = y, W = 46, D = 150, H = 78 });
        foreach (var o in _objs)
            o.Depth = o.Kind is 0 or 2 ? o.X + o.Y : o.X + o.W / 2 + o.Y + o.D / 2;
        _objs.Sort((a, b) => a.Depth.CompareTo(b.Depth));
        FitAll(false);
    }

    private static StreamGeometry Quad(Point a, Point b, Point c2, Point d)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(a, true);
        c.LineTo(b); c.LineTo(c2); c.LineTo(d);
        c.EndFigure(true);
        return g;
    }

    public override void Render(DrawingContext c)
    {
        var ctx = Context;
        c.DrawRectangle(Pal.Ivory, null, new Rect(Bounds.Size));
        if (ctx == null) return;
        double px = 1 / Scale;
        double u = Math.Clamp(Scale, 0.8, 1.3) / Scale;
        var vw = VisibleWorld.Inflate(200);
        var pen = new Pen(Pal.Ink, Math.Max(1.3 * px, 1.1));
        var thin = new Pen(Pal.Ink2, Math.Max(0.8 * px, 0.5));
        var fine = new Pen(Pal.Ink3, Math.Max(0.7 * px, 0.4));

        using (c.PushTransform(Matrix.CreateScale(Scale, Scale) * Matrix.CreateTranslation(Off.X, Off.Y)))
        {
            // ground plane: site slab, grid and area pads, drawn in plan coordinates
            using (c.PushTransform(Ground))
            {
                var w = ctx.Plant.World;
                c.DrawRectangle(Pal.IvoryDim, pen, w.Inflate(40));
                var grid = new Pen(Pal.GridMajor, Math.Max(px, 0.8));
                for (double x = 0; x <= w.Width; x += 200) c.DrawLine(grid, new Point(x, w.Y - 40), new Point(x, w.Bottom + 40));
                for (double y = 0; y <= w.Height + 1; y += 200) c.DrawLine(grid, new Point(w.X - 40, y), new Point(w.Right + 40, y));
                foreach (var a in ctx.Plant.Areas)
                {
                    bool alarm = ctx.TryAlarm(a, out var sev, out _) && sev != Severity.Advisory;
                    c.DrawRectangle(Pal.Glint, new Pen(alarm ? Pal.Sev(sev) : Pal.Line, Math.Max(alarm ? 2 * px : px, 1)), a.Bounds);
                    double ts = Math.Clamp(34 * Scale, 9, 30) / Scale;
                    Txt.Draw(c, a.Id + "  " + a.Name, a.Bounds.X + ts * 0.5, a.Bounds.Bottom - ts * 0.3, ts, Pal.CondS, Pal.Ink2, 0, 2);
                }
            }

            var sel = ctx.Selected;
            foreach (var o in _objs)
            {
                var e = o.Eq;
                EqState st = e != null ? ctx.State(e) : EqState.Running;
                IBrush top = st == EqState.Running ? Pal.Ivory : Pal.IvoryDim;
                IBrush side = Pal.IvoryDim, dark = Pal.IvoryDeep;
                IPen op = e != null && e == sel ? new Pen(Pal.BlueDeep, Math.Max(2.4 * px, 2)) : e != null && e == _hover ? new Pen(Pal.Blue, Math.Max(1.6 * px, 1.4)) : pen;
                switch (o.Kind)
                {
                    case 0:
                    {
                        var p0 = Iso(o.X, o.Y, o.Z0);
                        double rx = o.R * 1.2247, ry = o.R * 0.7071;
                        o.Hit = new Rect(p0.X - rx, p0.Y - o.H - ry, rx * 2, o.H + ry * 2);
                        if (!vw.Intersects(o.Hit)) break;
                        c.DrawEllipse(side, op, p0, rx, ry);
                        c.DrawRectangle(side, null, new Rect(p0.X - rx, p0.Y - o.H, rx * 2, o.H));
                        if (e?.Tank != null)
                        {
                            // product inventory shown as a band up the shell
                            double lv = ctx.V(e.Tank.LevelTag) / 100;
                            if (double.IsNaN(lv)) lv = e.Tank.Level;
                            double lh = o.H * Math.Clamp(lv, 0, 1);
                            var pb = Pal.Product(e.Tank.Fluid);
                            c.DrawEllipse(pb, null, p0, rx, ry);
                            c.DrawRectangle(pb, null, new Rect(p0.X - rx, p0.Y - lh, rx * 2, lh));
                            c.DrawEllipse(side, null, new Point(p0.X, p0.Y - lh), rx, ry);
                            c.DrawRectangle(side, null, new Rect(p0.X - rx, p0.Y - o.H, rx * 2, o.H - lh));
                        }
                        c.DrawRectangle(Pal.Shade, null, new Rect(p0.X + rx * 0.2, p0.Y - o.H, rx * 0.8, o.H));
                        c.DrawLine(op, new Point(p0.X - rx, p0.Y), new Point(p0.X - rx, p0.Y - o.H));
                        c.DrawLine(op, new Point(p0.X + rx, p0.Y), new Point(p0.X + rx, p0.Y - o.H));
                        c.DrawEllipse(top, op, new Point(p0.X, p0.Y - o.H), rx, ry);
                        if (e?.Type is EqType.Tower or EqType.Stripper && o.H > 250)
                            foreach (double f in new[] { 0.35, 0.65 })
                                c.DrawEllipse(null, thin, new Point(p0.X, p0.Y - o.H * f), rx * 1.18, ry * 1.18);
                        if (e?.Type == EqType.Flare)
                        {
                            double inten = Math.Clamp((double.IsNaN(ctx.V(e.Tags[0])) ? 0.4 : ctx.V(e.Tags[0])) / 6.5, 0, 1);
                            double fh = (26 + 80 * inten) * (1 + 0.1 * Math.Sin(Clock * 11)), fw = 12 + 20 * inten;
                            var tip = new Point(p0.X, p0.Y - o.H);
                            var g = new StreamGeometry();
                            using (var gc = g.Open())
                            {
                                gc.BeginFigure(new Point(tip.X - fw, tip.Y), true);
                                gc.LineTo(new Point(tip.X + 6 * Math.Sin(Clock * 3), tip.Y - fh));
                                gc.LineTo(new Point(tip.X + fw, tip.Y));
                                gc.EndFigure(true);
                            }
                            c.DrawGeometry(inten > 0.35 ? Pal.AmberWash : Pal.BlueSoft, thin, g);
                        }
                        break;
                    }
                    case 2:
                    {
                        var p0 = Iso(o.X, o.Y, 0);
                        var ctr = new Point(p0.X, p0.Y - 30 - o.R);
                        o.Hit = new Rect(ctr.X - o.R, ctr.Y - o.R, o.R * 2, o.R * 2 + 30);
                        if (!vw.Intersects(o.Hit)) break;
                        foreach (double f in new[] { -0.6, 0, 0.6 })
                            c.DrawLine(thin, new Point(ctr.X + o.R * f, ctr.Y + o.R * 0.7), new Point(ctr.X + o.R * f, p0.Y + 8 * (1 - Math.Abs(f))));
                        c.DrawEllipse(top, null, ctr, o.R, o.R);
                        using (c.PushGeometryClip(new EllipseGeometry(new Rect(ctr.X - o.R, ctr.Y - o.R, o.R * 2, o.R * 2))))
                        {
                            double lv = e?.Tank != null ? ctx.V(e.Tank.LevelTag) / 100 : 0;
                            if (double.IsNaN(lv)) lv = e!.Tank!.Level;
                            c.DrawRectangle(Pal.Product(Fluid.Lpg), null, new Rect(ctr.X - o.R, ctr.Y + o.R - 2 * o.R * lv, o.R * 2, 2 * o.R * lv));
                            c.DrawRectangle(Pal.Shade, null, new Rect(ctr.X + o.R * 0.3, ctr.Y - o.R, o.R, o.R * 2));
                        }
                        c.DrawEllipse(null, op, ctr, o.R, o.R);
                        c.DrawEllipse(null, fine, ctr, o.R, o.R * 0.3);
                        break;
                    }
                    case 1:
                    case 4:
                    {
                        Box(c, o, top, side, dark, op, vw);
                        if (o.Kind == 4)
                        {
                            // air cooler on legs
                            foreach (var (lx, ly) in new[] { (o.X, o.Y + o.D), (o.X + o.W, o.Y + o.D), (o.X + o.W, o.Y) })
                                c.DrawLine(thin, Iso(lx, ly, 0), Iso(lx, ly, o.Z0));
                        }
                        if (e?.Type is EqType.Heater or EqType.Boiler)
                        {
                            var p0 = Iso(o.X + o.W / 2, o.Y + o.D / 2, o.H);
                            double sh = e.Bounds.Height * 0.55, rx = 15 * 1.2247, ry = 15 * 0.7071;
                            c.DrawRectangle(side, null, new Rect(p0.X - rx, p0.Y - sh, rx * 2, sh));
                            c.DrawRectangle(Pal.Shade, null, new Rect(p0.X + rx * 0.2, p0.Y - sh, rx * 0.8, sh));
                            c.DrawLine(pen, new Point(p0.X - rx, p0.Y), new Point(p0.X - rx, p0.Y - sh));
                            c.DrawLine(pen, new Point(p0.X + rx, p0.Y), new Point(p0.X + rx, p0.Y - sh));
                            c.DrawEllipse(top, pen, new Point(p0.X, p0.Y - sh), rx, ry);
                            o.Hit = o.Hit.Union(new Rect(p0.X - rx, p0.Y - sh - ry, rx * 2, sh));
                        }
                        if (e?.Type == EqType.CoolingTower)
                            for (int i = 0; i < 3; i++)
                            {
                                var p0 = Iso(o.X + o.W * (i + 0.5) / 3, o.Y + o.D / 2, o.H);
                                double rx = 44 * 1.2247, ry = 44 * 0.7071;
                                c.DrawRectangle(side, null, new Rect(p0.X - rx, p0.Y - 34, rx * 2, 34));
                                c.DrawLine(pen, new Point(p0.X - rx, p0.Y), new Point(p0.X - rx, p0.Y - 34));
                                c.DrawLine(pen, new Point(p0.X + rx, p0.Y), new Point(p0.X + rx, p0.Y - 34));
                                c.DrawEllipse(Pal.IvoryDeep, pen, new Point(p0.X, p0.Y - 34), rx, ry);
                                double ang = Clock * 5 * ctx.Run(e) + i;
                                c.DrawLine(thin, new Point(p0.X - Math.Cos(ang) * rx * 0.9, p0.Y - 34 - Math.Sin(ang) * ry * 0.9),
                                    new Point(p0.X + Math.Cos(ang) * rx * 0.9, p0.Y - 34 + Math.Sin(ang) * ry * 0.9));
                            }
                        if (o.Label != null && Scale > 0.2)
                            using (c.PushTransform(Ground * Matrix.CreateTranslation(0, -o.H)))
                                Txt.Draw(c, o.Label, o.X + 10, o.Y + o.D - 8, 20, Pal.CondM, Pal.Ink2, 0, 2);
                        break;
                    }
                    case 3:
                        Rack(c, ctx, o, thin, vw, px);
                        break;
                }
            }

            // readings and status flags
            double aFlag = Pal.Smooth(0.085, 0.125, Scale), aAllFlags = Pal.Smooth(0.36, 0.52, Scale);
            _flags.Clear();
            foreach (var o in _objs)
            {
                var e = o.Eq;
                if (e == null || !vw.Intersects(o.Hit)) continue;
                double al = e.Major ? aFlag : aAllFlags;
                bool alarm = ctx.TryAlarm(e, out var sev, out bool un);
                if (alarm && sev != Severity.Advisory) al = 1;
                if (e == sel) al = 1;
                if (al < 0.02) continue;
                using (c.PushOpacity(al))
                    Flag(c, ctx, e, o, u, px, alarm ? sev : null, un);
            }
        }
        Txt.Draw(c, "ISOMETRIC OVERVIEW   30 DEG   NOT TO SCALE", 12, Bounds.Height - 12, 10, Pal.MonoR, Pal.Ink2, 0, 2);
    }

    private void Box(DrawingContext c, Obj o, IBrush top, IBrush side, IBrush dark, IPen pen, Rect vw)
    {
        double z0 = o.Z0, z1 = o.Z0 + o.H;
        var a0 = Iso(o.X, o.Y + o.D, z0); var a1 = Iso(o.X, o.Y + o.D, z1);
        var b0 = Iso(o.X + o.W, o.Y + o.D, z0); var b1 = Iso(o.X + o.W, o.Y + o.D, z1);
        var c0 = Iso(o.X + o.W, o.Y, z0); var c1 = Iso(o.X + o.W, o.Y, z1);
        var d1 = Iso(o.X, o.Y, z1);
        o.Hit = new Rect(a1.X, d1.Y, c0.X - a1.X, b0.Y - d1.Y);
        if (!vw.Intersects(o.Hit)) return;
        c.DrawGeometry(side, pen, Quad(a0, b0, b1, a1));
        c.DrawGeometry(dark, pen, Quad(b0, c0, c1, b1));
        c.DrawGeometry(top, pen, Quad(a1, b1, c1, d1));
    }

    private void Rack(DrawingContext c, ConsoleContext ctx, Obj o, IPen thin, Rect vw, double px)
    {
        var p = Iso(o.X, o.Y, o.H);
        o.Hit = default;
        if (!vw.Contains(p)) return;
        double z = o.H;
        // two portal frames and the pipes they carry
        if (o.AlongX)
        {
            c.DrawLine(thin, Iso(o.X, o.Y, 0), Iso(o.X, o.Y, z));
            c.DrawLine(thin, Iso(o.X, o.Y + o.D, 0), Iso(o.X, o.Y + o.D, z));
            c.DrawLine(thin, Iso(o.X, o.Y, z), Iso(o.X, o.Y + o.D, z));
            double flow = Math.Clamp(ctx.Sim.Throughput, 0, 1.2);
            for (int i = 0; i < 5; i++)
            {
                double y = o.Y + 6 + i * (o.D - 12) / 4;
                bool live = i % 2 == 0;
                var a = Iso(o.X, y, z + 4); var b = Iso(o.X + o.W, y, z + 4);
                c.DrawLine(new Pen(live ? Pal.Blue : Pal.Ink3, Math.Max(1.6 * px, 2.2)), a, b);
                if (live)
                    c.DrawLine(new Pen(Pal.Pulse, Math.Max(0.8 * px, 1), new DashStyle(new double[] { 4, 10 }, 14 - (Clock * 18 * flow * (i == 2 ? -1 : 1)) % 14)), a, b);
            }
        }
        else
        {
            c.DrawLine(thin, Iso(o.X, o.Y, 0), Iso(o.X, o.Y, z));
            c.DrawLine(thin, Iso(o.X + o.W, o.Y, 0), Iso(o.X + o.W, o.Y, z));
            c.DrawLine(thin, Iso(o.X, o.Y, z), Iso(o.X + o.W, o.Y, z));
            for (int i = 0; i < 4; i++)
            {
                double x = o.X + 5 + i * (o.W - 10) / 3;
                var a = Iso(x, o.Y, z + 4); var b = Iso(x, o.Y + o.D, z + 4);
                bool live = i % 2 == 0;
                c.DrawLine(new Pen(live ? Pal.Blue : Pal.Ink3, Math.Max(1.6 * px, 2.2)), a, b);
                if (live)
                    c.DrawLine(new Pen(Pal.Pulse, Math.Max(0.8 * px, 1), new DashStyle(new double[] { 4, 10 }, 14 - (Clock * 18) % 14)), a, b);
            }
        }
    }

    private void Flag(DrawingContext c, ConsoleContext ctx, Equipment e, Obj o, double u, double px, Severity? sev, bool unacked)
    {
        var tag = e.Tags.FirstOrDefault(t => !t.Hidden);
        string val = tag == null ? "" : tag.Text(ctx.V(tag)) + " " + tag.Unit;
        double idW = Txt.Width(e.Id, Pal.CondS, 13 * u), valW = Txt.Width(val, Pal.MonoM, 9.5 * u);
        double w = Math.Max(idW + 16 * u, valW) + 12 * u, h = 28 * u;
        var anchor = new Point(o.Hit.Center.X, o.Hit.Y);
        var box = new Rect(anchor.X - w / 2, anchor.Y - 16 * u - h, w, h);
        // step a flag up its pole when another one already stands there
        for (int k = 0; k < 5; k++)
        {
            bool clash = false;
            foreach (var f in _flags)
                if (f.Intersects(box)) { clash = true; break; }
            if (!clash) break;
            box = box.Translate(new Vector(0, -(h + 3 * u)));
        }
        _flags.Add(box.Inflate(1.5 * u));
        var st = ctx.State(e);
        IBrush mark = sev == Severity.Critical || st == EqState.Tripped ? Pal.Red
            : sev == Severity.Warning || st == EqState.Maintenance ? Pal.Amber
            : st == EqState.Standby ? Pal.Ink3 : Pal.Blue;
        c.DrawLine(new Pen(Pal.Ink3, Math.Max(0.9 * px, 0.7 * u)), anchor, new Point(anchor.X, box.Bottom));
        c.DrawRectangle(Pal.Ivory, new Pen(e == ctx.Selected ? Pal.BlueDeep : Pal.Line, Math.Max(px, 0.8 * u)), box);
        double blink = unacked ? 0.45 + 0.55 * (0.5 + 0.5 * Math.Sin(Clock * 4.2)) : 1;
        using (c.PushOpacity(blink))
            c.DrawRectangle(mark, null, new Rect(box.X + 5 * u, box.Y + 5 * u, 7 * u, 7 * u));
        Txt.Draw(c, e.Id, box.X + 16 * u, box.Y + 0.5 * u, 13 * u, Pal.CondS, Pal.Ink);
        if (tag != null)
            Txt.Draw(c, val, box.X + 6 * u, box.Y + 15 * u, 9.5 * u, Pal.MonoM,
                ctx.Limit(tag) switch { 2 => Pal.Red, 1 => Pal.Amber, -1 => Pal.Ink3, _ => Pal.Ink });
        o.Hit = o.Hit.Union(box);
    }

    private Equipment? At(Point screen)
    {
        var w = ToWorld(screen);
        for (int i = _objs.Count - 1; i >= 0; i--)
            if (_objs[i].Eq != null && _objs[i].Hit.Contains(w)) return _objs[i].Eq;
        return null;
    }

    protected override void OnTap(Point screen) => Context?.Select(At(screen));

    protected override void OnHover(Point screen)
    {
        var h = At(screen);
        Cursor = h != null ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
        if (h == _hover) return;
        _hover = h;
        Dirty();
    }
}
