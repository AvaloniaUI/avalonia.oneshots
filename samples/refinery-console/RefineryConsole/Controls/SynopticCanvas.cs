using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using RefineryConsole.Models;
using RefineryConsole.Rendering;
using RefineryConsole.Simulation;

namespace RefineryConsole.Controls;

/// <summary>
/// The process synoptic: every area, equipment item, line and measurement of the plant on one zoomable sheet.
/// Detail is revealed in steps as the view zooms in, each step cross-fading over a range of scales.
/// </summary>
public sealed class SynopticCanvas : PanZoomCanvas
{
    public event Action<Tag, PointerEventArgs, int>? TagDrag;
    public event Action? TagDragCancelled;

    private readonly Dictionary<Pipe, StreamGeometry> _geo = new();
    private readonly Dictionary<Pipe, double> _phase = new();
    private readonly Dictionary<Equipment, Tag?> _levelTag = new();
    private readonly List<(Rect Rect, Tag Tag)> _tagHits = new();
    private Equipment? _hover;
    private Tag? _flare;

    public SynopticCanvas()
    {
        Animate = true;
    }

    public override Rect WorldBounds => Context?.Plant.World ?? new Rect(0, 0, 100, 100);

    protected override void OnContextChanged(ConsoleContext? old, ConsoleContext? ctx)
    {
        if (old != null) old.NavigateRequested -= OnNavigate;
        _geo.Clear();
        _phase.Clear();
        _levelTag.Clear();
        if (ctx == null) return;
        ctx.NavigateRequested += OnNavigate;
        foreach (var p in ctx.Plant.Pipes)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(p.Points[0], false);
                for (int i = 1; i < p.Points.Length; i++) c.LineTo(p.Points[i]);
                c.EndFigure(false);
            }
            _geo[p] = g;
            _phase[p] = 0;
        }
        foreach (var e in ctx.Plant.Equipment)
            _levelTag[e] = e.Tank?.LevelTag ?? e.Tags.FirstOrDefault(t => t.Kind == TagKind.Level);
        ctx.Plant.Tag.TryGetValue("FI-604", out _flare);
        FitAll(false);
    }

    private void OnNavigate(Rect world) => Frame(world);

    protected override bool OnFrame(double dt)
    {
        var ctx = Context;
        if (ctx != null)
        {
            double boost = Math.Max(1, 0.45 / Math.Max(Scale, 0.01));
            foreach (var p in ctx.Plant.Pipes)
            {
                double f = ctx.FlowFrac(p);
                if (double.IsNaN(f) || f < 0.03) continue;
                _phase[p] += (24 + 105 * Math.Min(f, 1.6)) * boost * dt;
            }
        }
        return base.OnFrame(dt);
    }

    // ------------------------------------------------------------------ drawing

    public override void Render(DrawingContext c)
    {
        var ctx = Context;
        var size = Bounds.Size;
        c.DrawRectangle(Pal.Ivory, null, new Rect(size));
        if (ctx == null) return;

        DrawGrid(c, size);

        double px = 1 / Scale;
        var vw = VisibleWorld.Inflate(80);
        double aMajor = Pal.Smooth(0.105, 0.15, Scale);
        double aAll = Pal.Smooth(0.21, 0.31, Scale);
        double aFull = Pal.Smooth(0.5, 0.74, Scale);
        // the deepest detail waits until a label, which stops growing on screen at 1.45x, is small enough beside its
        // equipment to carry the extra lines without reaching the next label
        double aDeep = Pal.Smooth(2.0, 2.6, Scale);
        double u = Math.Clamp(Scale, 0.62, 1.45) / Scale;

        using (c.PushTransform(Matrix.CreateScale(Scale, Scale) * Matrix.CreateTranslation(Off.X, Off.Y)))
        {
            DrawSheet(c, ctx, px);
            // zoomed right out, the area headings are drawn last on a plate so they stay readable over the equipment
            bool plates = Scale < 0.14;
            DrawAreas(c, ctx, px, aAll, true, !plates, false);
            var sel = ctx.Selected;
            if (sel != null)
                c.DrawRectangle(Pal.BlueWash, null, sel.Bounds.Inflate(10 * u));
            DrawPipes(c, ctx, px, vw, aAll, u);
            DrawConnectors(c, ctx, px, u, aMajor);

            foreach (var e in ctx.Plant.Equipment)
            {
                if (!vw.Intersects(e.Bounds)) continue;
                var lt = _levelTag[e];
                double lv = lt == null ? double.NaN : ctx.V(lt) / 100;
                if (lt != null && double.IsNaN(lv)) lv = lt.Value / 100;
                var a = new PaintArgs
                {
                    Px = px, Detail = aFull, Time = Clock, State = ctx.State(e), Run = ctx.Run(e), Level = lv,
                    Liquid = e.Tank != null ? Pal.Product(e.Tank.Fluid) : null,
                    Aux = e.Type == EqType.Flare && _flare != null ? NaNTo(ctx.V(_flare), 0.4) / 6.5 : 0
                };
                EquipmentPainter.Draw(c, e, e.Bounds, a);
            }
            if (plates) DrawAreas(c, ctx, px, aAll, false, true, true);

            foreach (var e in ctx.Plant.Equipment)
            {
                if (!vw.Intersects(e.Bounds)) continue;
                if (ctx.TryAlarm(e, out var sev, out bool un))
                {
                    double op = un ? 0.45 + 0.55 * (0.5 + 0.5 * Math.Sin(Clock * 4.2)) : 1;
                    using (c.PushOpacity(op))
                        Brackets(c, e.Bounds.Inflate(7 * u), new Pen(Pal.Sev(sev), Math.Max(2.2 * px, 1.6 * u)), 13 * u);
                }
                if (e == sel) Brackets(c, e.Bounds.Inflate(12 * u), new Pen(Pal.BlueDeep, Math.Max(2.4 * px, 2 * u)), 18 * u);
                else if (e == _hover) c.DrawRectangle(null, new Pen(Pal.Blue, px), e.Bounds.Inflate(5 * u));
            }

            _tagHits.Clear();
            foreach (var e in ctx.Plant.Equipment)
            {
                if (!vw.Intersects(e.Bounds.Inflate(260 * u))) continue;
                DrawLabels(c, ctx, e, px, u, e.Major ? aMajor : aAll, aAll, aFull, aDeep);
            }
        }

        DrawOverlay(c, size, aMajor, aAll, aFull, aDeep);
    }

    private static double NaNTo(double v, double fallback) => double.IsNaN(v) ? fallback : v;

    private void DrawGrid(DrawingContext c, Size size)
    {
        double step = 20;
        while (step * Scale < 9) step *= 5;
        var minor = new Pen(Pal.GridMinor, 1);
        var major = new Pen(Pal.GridMajor, 1);
        var w0 = ToWorld(default);
        var w1 = ToWorld(new Point(size.Width, size.Height));
        for (double x = Math.Floor(w0.X / step) * step; x <= w1.X; x += step)
        {
            double sx = Math.Round(x * Scale + Off.X) + 0.5;
            c.DrawLine((long)Math.Round(x / step) % 5 == 0 ? major : minor, new Point(sx, 0), new Point(sx, size.Height));
        }
        for (double y = Math.Floor(w0.Y / step) * step; y <= w1.Y; y += step)
        {
            double sy = Math.Round(y * Scale + Off.Y) + 0.5;
            c.DrawLine((long)Math.Round(y / step) % 5 == 0 ? major : minor, new Point(0, sy), new Point(size.Width, sy));
        }
    }

    private void DrawSheet(DrawingContext c, ConsoleContext ctx, double px)
    {
        var w = ctx.Plant.World;
        var frame = new Pen(Pal.Ink2, Math.Max(1.2 * px, 1.5));
        c.DrawRectangle(null, frame, w.Deflate(24));
        c.DrawRectangle(null, new Pen(Pal.Line, Math.Max(px, 0.8)), w.Deflate(34));
        // title block, once the sheet is large enough to carry it
        if (Scale > 0.15)
        {
            double ts = Math.Clamp(13 * Scale, 8.5, 15) / Scale;
            var tb = new Rect(w.Right - 34 - 330 * ts / 13, w.Bottom - 34 - 46 * ts / 13, 330 * ts / 13, 46 * ts / 13);
            c.DrawRectangle(Pal.Ivory, frame, tb);
            Txt.Draw(c, "TESSEL POINT REFINERY", tb.X + 8 * ts / 13, tb.Y + 5 * ts / 13, ts * 1.15, Pal.CondS, Pal.Ink);
            Txt.Draw(c, "PROCESS SYNOPTIC   DWG TP-PS-001   REV C   FICTIONAL", tb.X + 8 * ts / 13, tb.Y + 26 * ts / 13, ts * 0.7, Pal.MonoR, Pal.Ink2);
        }
        // pipe rack corridor
        if (Scale > 0.3)
            Txt.Draw(c, "MAIN PIPE RACK  PR-01", 960, 1296, Math.Clamp(11 * Scale, 9, 12) / Scale, Pal.MonoR, Pal.Ink3);
        if (Scale > 0.3)
            Txt.Draw(c, "FLARE HEADER  36 in", 1790, 52, Math.Clamp(11 * Scale, 9, 12) / Scale, Pal.MonoR, Pal.Ink3, 0, 2);
    }

    private void DrawAreas(DrawingContext c, ConsoleContext ctx, double px, double aAll, bool frames, bool headings, bool plate)
    {
        var pen = new Pen(Pal.Line, Math.Max(px, 0.9));
        var tick = new Pen(Pal.Ink, Math.Max(1.6 * px, 1.4));
        double ts = Math.Clamp(26 * Scale, 10.5, 24) / Scale;
        foreach (var a in ctx.Plant.Areas)
        {
            var r = a.Bounds;
            if (frames)
            {
                c.DrawRectangle(Pal.Glint, pen, r);
                Brackets(c, r, tick, 22 * Math.Max(1, px * 6 / 22));
            }
            if (!headings) continue;
            bool alarm = ctx.TryAlarm(a, out var sev, out bool un);
            double tx = r.X + ts * 0.5, ty = r.Y + ts * 0.3;
            if (plate)
                using (c.PushOpacity(0.88))
                    c.DrawRectangle(Pal.Ivory, null, new Rect(r.X + px, r.Y + px, r.Width - 2 * px, ts * 1.5));
            if (alarm)
            {
                double op = un ? 0.4 + 0.6 * (0.5 + 0.5 * Math.Sin(Clock * 4.2)) : 1;
                using (c.PushOpacity(op))
                    c.DrawRectangle(Pal.Sev(sev), null, new Rect(tx, ty + ts * 0.22, ts * 0.62, ts * 0.62));
                tx += ts * 0.9;
            }
            Txt.Draw(c, a.Id, tx, ty, ts, Pal.CondS, Pal.Ink);
            double idw = Txt.Width(a.Id, Pal.CondS, ts);
            // the heading gives way as the area gets small on screen: first the name, then the reading
            double right = r.Right - ts * 0.5, used = tx + idw + ts * 0.45;
            if (ctx.CommFault(a))
            {
                string s = a.Rio + " LINK LOST - DATA STALE";
                double sw = Txt.Width(s, Pal.MonoM, ts * 0.62);
                if (right - sw < used) { s = "LINK LOST"; sw = Txt.Width(s, Pal.MonoM, ts * 0.62); }
                if (right - sw >= used)
                {
                    Txt.Draw(c, s, right, ty + ts * 0.2, ts * 0.62, Pal.MonoM, Pal.Amber, 2);
                    right -= sw + ts * 0.5;
                }
            }
            else if (a.KeyTag != null && aAll < 0.98)
            {
                // at overview scale each area carries its key reading
                var t = a.KeyTag;
                string s = t.Id + "  " + t.Text(ctx.V(t)) + " " + t.Unit;
                double sw = Txt.Width(s, Pal.MonoM, ts * 0.66);
                if (right - sw < used) { s = t.Text(ctx.V(t)) + " " + t.Unit; sw = Txt.Width(s, Pal.MonoM, ts * 0.66); }
                if (right - sw >= used)
                {
                    using (c.PushOpacity(1 - aAll))
                        Txt.Draw(c, s, right, ty + ts * 0.2, ts * 0.66, Pal.MonoM, LimitBrush(ctx.Limit(t)), 2);
                    right -= sw + ts * 0.5;
                }
            }
            if (used + Txt.Width(a.Name, Pal.CondM, ts * 0.78) <= right)
                Txt.Draw(c, a.Name, used, ty + ts * 0.18, ts * 0.78, Pal.CondM, Pal.Ink2);
        }
    }

    private static IBrush LimitBrush(int limit) => limit switch { 2 => Pal.Red, 1 => Pal.Amber, -1 => Pal.Ink3, _ => Pal.Ink };

    private static void Brackets(DrawingContext c, Rect r, IPen pen, double len)
    {
        len = Math.Min(len, Math.Min(r.Width, r.Height) / 2);
        c.DrawLine(pen, r.TopLeft, new Point(r.X + len, r.Y));
        c.DrawLine(pen, r.TopLeft, new Point(r.X, r.Y + len));
        c.DrawLine(pen, r.TopRight, new Point(r.Right - len, r.Y));
        c.DrawLine(pen, r.TopRight, new Point(r.Right, r.Y + len));
        c.DrawLine(pen, r.BottomLeft, new Point(r.X + len, r.Bottom));
        c.DrawLine(pen, r.BottomLeft, new Point(r.X, r.Bottom - len));
        c.DrawLine(pen, r.BottomRight, new Point(r.Right - len, r.Bottom));
        c.DrawLine(pen, r.BottomRight, new Point(r.Right, r.Bottom - len));
    }

    private void DrawPipes(DrawingContext c, ConsoleContext ctx, double px, Rect vw, double aAll, double u)
    {
        double th = Math.Max(3.2, 1.7 * px), thMinor = Math.Max(1.9, 1.1 * px);
        var sel = ctx.Selected;
        bool halos = Scale > 0.16;
        var stale = new DashStyle(new double[] { 3, 2 }, 0);
        // associated lines are drawn last so that they sit on top
        for (int pass = 0; pass < 2; pass++)
            foreach (var p in ctx.Plant.Pipes)
            {
                bool assoc = sel != null && (p.From == sel || p.To == sel);
                if (assoc != (pass == 1)) continue;
                if (!vw.Intersects(p.Bounds.Inflate(8))) continue;
                var g = _geo[p];
                double t = p.Minor ? thMinor : th;
                double f = ctx.FlowFrac(p);
                bool bad = double.IsNaN(f), active = !bad && f >= 0.03;
                if (assoc) t *= 1.55;
                if (halos) c.DrawGeometry(null, new Pen(Pal.Ivory, t + 3.2 * px), g);
                IBrush b = assoc ? Pal.BlueDeep : active ? Pal.Blue : Pal.Ink3;
                c.DrawGeometry(null, new Pen(b, t, bad ? stale : null, PenLineCap.Flat, PenLineJoin.Miter), g);
                if (active)
                {
                    double tw = t * 0.42;
                    double off = 12 - (_phase[p] / tw) % 12;
                    c.DrawGeometry(null, new Pen(Pal.Pulse, tw, new DashStyle(new double[] { 3.2, 8.8 }, off)), g);
                }
                if (aAll > 0.02 && !p.Minor) Arrow(c, p, b, Math.Max(10 * u, t * 2.2), aAll);
            }
    }

    private static void Arrow(DrawingContext c, Pipe p, IBrush b, double s, double opacity)
    {
        int best = -1;
        double len = 0;
        for (int i = 1; i < p.Points.Length; i++)
        {
            double l = p.Cum[i] - p.Cum[i - 1];
            if (l > len) { len = l; best = i; }
        }
        if (best < 0 || len < s * 4.5) return;
        var a = p.Points[best - 1];
        var q = p.Points[best];
        double dx = Math.Sign(q.X - a.X), dy = Math.Sign(q.Y - a.Y);
        var m = new Point((a.X + q.X) / 2 + dx * s * 0.5, (a.Y + q.Y) / 2 + dy * s * 0.5);
        var g = new StreamGeometry();
        using (var gc = g.Open())
        {
            gc.BeginFigure(m, true);
            gc.LineTo(new Point(m.X - dx * s - dy * s * 0.5, m.Y - dy * s - dx * s * 0.5));
            gc.LineTo(new Point(m.X - dx * s + dy * s * 0.5, m.Y - dy * s + dx * s * 0.5));
            gc.EndFigure(true);
        }
        using (c.PushOpacity(opacity))
            c.DrawGeometry(b, new Pen(Pal.Ivory, s * 0.12), g);
    }

    private void DrawConnectors(DrawingContext c, ConsoleContext ctx, double px, double u, double aMajor)
    {
        if (aMajor < 0.02) return;
        var pen = new Pen(Pal.Ink2, Math.Max(px, 0.9 * u));
        using (c.PushOpacity(aMajor))
            foreach (var o in ctx.Plant.Connectors)
            {
                double fs = 10.5 * u, w = Txt.Width(o.Text, Pal.MonoM, fs) + 22 * u, h = 20 * u;
                double x0 = o.PointsRight ? o.At.X : o.At.X - w;
                // an incoming flag grows as the view zooms out; it stays inside the sheet frame rather than run off it
                double yc = o.At.Y;
                if (!o.PointsRight)
                {
                    double min = ctx.Plant.World.X + 34 + h / 2 + 2 * u;
                    // held at the frame, the flag grows downward only, clear of the area heading above it
                    if (x0 < min) { x0 = min; yc += (h - 20) / 2; }
                }
                var g = new StreamGeometry();
                using (var gc = g.Open())
                {
                    if (o.PointsRight)
                    {
                        gc.BeginFigure(new Point(x0, yc - h / 2), true);
                        gc.LineTo(new Point(x0 + w - h / 2, yc - h / 2));
                        gc.LineTo(new Point(x0 + w, yc));
                        gc.LineTo(new Point(x0 + w - h / 2, yc + h / 2));
                        gc.LineTo(new Point(x0, yc + h / 2));
                    }
                    else
                    {
                        gc.BeginFigure(new Point(x0 + w, yc - h / 2), true);
                        gc.LineTo(new Point(x0 + w, yc + h / 2));
                        gc.LineTo(new Point(x0, yc + h / 2));
                        gc.LineTo(new Point(x0 - h / 2, yc));
                        gc.LineTo(new Point(x0, yc - h / 2));
                    }
                    gc.EndFigure(true);
                }
                c.DrawGeometry(Pal.IvoryDim, pen, g);
                Txt.Draw(c, o.Text, x0 + w / 2 - (o.PointsRight ? h / 6 : -h / 6), yc, fs, Pal.MonoM, Pal.Ink, 1, 1);
            }
    }

    private void DrawLabels(DrawingContext c, ConsoleContext ctx, Equipment e, double px, double u, double aHead,
        double aAll, double aFull, double aDeep)
    {
        if (aHead < 0.02) return;
        var r = e.Bounds;
        var tags = e.Tags.Where(t => !t.Hidden).ToList();
        int n = tags.Count;
        double headH = 17 * u, nameH = 11.5 * u * aFull, rowH = 14.5 * u;
        double rows = n == 0 || aAll < 0.02 ? 0 : 1 + (n - 1) * aFull;
        double plateH = rows > 0 ? rows * rowH + 4 * u : 0;
        double specH = aDeep > 0.02 ? Math.Min(3, e.Specs.Count - 1) * 11 * u * aDeep : 0;
        double w = (118 + 96 * aDeep) * u;
        double h = headH + nameH + plateH + specH;
        double gap = 18 * u;

        double bx, by;
        Point la, lb;
        switch (e.LabelSide)
        {
            case 'L':
                bx = r.X - gap - w; by = r.Center.Y - h / 2;
                la = new Point(r.X, r.Center.Y); lb = new Point(bx + w + 2 * u, r.Center.Y);
                break;
            case 'T':
                bx = r.X; by = r.Y - gap - h;
                la = new Point(r.X + Math.Min(12 * u, r.Width / 2), r.Y); lb = new Point(la.X, by + h + 2 * u);
                break;
            case 'B':
                bx = r.X; by = r.Bottom + gap;
                la = new Point(r.X + Math.Min(12 * u, r.Width / 2), r.Bottom); lb = new Point(la.X, by - 2 * u);
                break;
            default:
                bx = r.Right + gap; by = r.Center.Y - h / 2;
                la = new Point(r.Right, r.Center.Y); lb = new Point(bx - 2 * u, r.Center.Y);
                break;
        }

        using var _ = c.PushOpacity(aHead);
        var leader = new Pen(Pal.Ink3, Math.Max(0.9 * px, 0.7 * u));
        c.DrawLine(leader, la, lb);
        c.DrawEllipse(Pal.Ink2, null, la, 2.2 * u, 2.2 * u);

        var state = ctx.State(e);
        Txt.Draw(c, e.Id, bx, by, 15 * u, Pal.CondS, Pal.Ink);
        if (state != EqState.Running)
        {
            string st = state switch { EqState.Standby => "STBY", EqState.Maintenance => "MAINT", _ => "TRIP" };
            IBrush sb = state switch { EqState.Standby => Pal.Ink3, EqState.Maintenance => Pal.Amber, _ => Pal.Red };
            Txt.Draw(c, st, bx + Txt.Width(e.Id, Pal.CondS, 15 * u) + 6 * u, by + 4.5 * u, 9 * u, Pal.MonoM, sb);
        }
        double y = by + headH;
        if (aFull > 0.02)
        {
            using (c.PushOpacity(aFull))
                Txt.Draw(c, e.Name.ToUpperInvariant(), bx, y - 2 * u, 9.5 * u, Pal.CondR, Pal.Ink2);
            y += nameH;
        }
        if (rows > 0)
        {
            var plate = new Rect(bx, y, w, plateH);
            using (c.PushOpacity(aAll))
            {
                c.DrawRectangle(Pal.Ivory, new Pen(Pal.Line, Math.Max(0.8 * px, 0.6 * u)), plate);
                c.DrawRectangle(Pal.Ink2, null, new Rect(bx, y, 2.2 * u, plateH));
                using (c.PushClip(plate))
                    for (int i = 0; i < n; i++)
                    {
                        double ry = y + 2 * u + i * rowH;
                        if (ry > plate.Bottom) break;
                        var t = tags[i];
                        double v = ctx.V(t);
                        int lim = ctx.Limit(t);
                        using (c.PushOpacity(i == 0 ? 1 : aFull))
                        {
                            if (lim > 0) c.DrawRectangle(lim == 2 ? Pal.RedWash : Pal.AmberWash, null, new Rect(bx + 2.2 * u, ry, w - 2.2 * u, rowH));
                            Txt.Draw(c, t.Id, bx + 7 * u, ry + 1.5 * u, 9.5 * u, Pal.MonoR, Pal.Ink2);
                            Txt.Draw(c, t.Text(v), bx + 88 * u, ry + 0.8 * u, 10.5 * u, Pal.MonoM, LimitBrush(lim), 2);
                            Txt.Draw(c, t.Unit, bx + 91 * u, ry + 2.4 * u, 8 * u, Pal.MonoR, Pal.Ink3);
                            if (aDeep > 0.02)
                                using (c.PushOpacity(aDeep))
                                {
                                    // the last hour of this measurement, as numbers
                                    var (lo, hi) = Range(ctx, t, 180);
                                    string rs = "1H " + t.Text(lo) + " / " + t.Text(hi);
                                    double clear = bx + 95 * u + Txt.Width(t.Unit, Pal.MonoR, 8 * u);
                                    if (bx + w - 5 * u - Txt.Width(rs, Pal.MonoR, 8.2 * u) >= clear)
                                        Txt.Draw(c, rs, bx + w - 5 * u, ry + 2.2 * u, 8.2 * u, Pal.MonoR, Pal.Ink2, 2);
                                }
                        }
                        _tagHits.Add((new Rect(bx, ry, w, rowH), t));
                    }
            }
            y += plateH;
        }
        if (specH > 0.5)
            using (c.PushOpacity(aDeep))
                for (int i = 1; i <= Math.Min(3, e.Specs.Count - 1); i++)
                {
                    var s = e.Specs[i];
                    Txt.Draw(c, s.Key.ToUpperInvariant(), bx, y + 2 * u + (i - 1) * 11 * u, 8.6 * u, Pal.CondR, Pal.Ink3);
                    Txt.Draw(c, s.Value, bx + w, y + 2 * u + (i - 1) * 11 * u, 8.6 * u, Pal.CondM, Pal.Ink2, 2);
                }
    }

    private static (double Lo, double Hi) Range(ConsoleContext ctx, Tag t, int steps)
    {
        double lo = double.MaxValue, hi = double.MinValue;
        for (long s = ctx.ViewStep - steps; s <= ctx.ViewStep; s += 3)
        {
            double v = ctx.Sim.ValueAt(t, s);
            if (double.IsNaN(v)) continue;
            if (v < lo) lo = v;
            if (v > hi) hi = v;
        }
        return lo > hi ? (double.NaN, double.NaN) : (lo, hi);
    }

    private void DrawOverlay(DrawingContext c, Size size, double aMajor, double aAll, double aFull, double aDeep)
    {
        // scale bar: ten drawing units are one metre
        double target = 90 / Scale / 10;
        double[] nice = { 5, 10, 20, 50, 100, 200, 500 };
        double m = nice.FirstOrDefault(v => v >= target);
        if (m == 0) m = 500;
        double len = m * 10 * Scale;
        double x = 12, y = size.Height - 14;
        var pen = new Pen(Pal.Ink, 1.2);
        string lod = aDeep > 0.5 ? "LOD 4  PROPERTIES + 1 H RANGE" : aFull > 0.5 ? "LOD 3  FULL INSTRUMENTATION"
            : aAll > 0.5 ? "LOD 2  EQUIPMENT + KEY READINGS" : aMajor > 0.5 ? "LOD 1  MAJOR EQUIPMENT" : "LOD 0  AREAS";
        lod += "   " + (Scale / FitScale * 100).ToString("0", CultureInfo.InvariantCulture) + " %";
        // a plate keeps the legend readable over whatever part of the drawing is underneath
        double lw = Math.Max(Txt.Width(lod, Pal.MonoR, 10), len + 44);
        using (c.PushOpacity(0.86))
            c.DrawRectangle(Pal.Ivory, null, new Rect(x - 6, y - 28, lw + 12, 36));
        c.DrawLine(pen, new Point(x, y), new Point(x + len, y));
        c.DrawLine(pen, new Point(x, y - 4), new Point(x, y + 1));
        c.DrawLine(pen, new Point(x + len, y - 4), new Point(x + len, y + 1));
        c.DrawLine(pen, new Point(x + len / 2, y - 2.5), new Point(x + len / 2, y + 1));
        Txt.Draw(c, m.ToString("0", CultureInfo.InvariantCulture) + " m", x + len + 6, y, 10, Pal.MonoR, Pal.Ink2, 0, 1);
        Txt.Draw(c, lod, x, y - 12, 10, Pal.MonoR, Pal.Ink2, 0, 2);
    }

    // ------------------------------------------------------------------ interaction

    private Tag? TagAt(Point screen)
    {
        var w = ToWorld(screen);
        for (int i = _tagHits.Count - 1; i >= 0; i--)
            if (_tagHits[i].Rect.Contains(w)) return _tagHits[i].Tag;
        return null;
    }

    private Equipment? EquipmentAt(Point screen)
    {
        var ctx = Context;
        if (ctx == null) return null;
        var w = ToWorld(screen);
        double pad = 7 / Scale;
        Equipment? best = null;
        double area = double.MaxValue;
        foreach (var e in ctx.Plant.Equipment)
        {
            var r = e.Bounds.Inflate(pad);
            if (!r.Contains(w)) continue;
            double a = r.Width * r.Height;
            if (a < area) { area = a; best = e; }
        }
        return best;
    }

    protected override object? HitDraggable(Point screen) => TagAt(screen);

    protected override void OnItemDrag(object item, PointerEventArgs e, int phase)
    {
        if (item is Tag t) TagDrag?.Invoke(t, e, phase);
    }

    protected override void OnItemDragCancel() => TagDragCancelled?.Invoke();

    protected override void OnTap(Point screen)
    {
        var ctx = Context;
        if (ctx == null) return;
        var t = TagAt(screen);
        ctx.Select(t != null ? t.Eq : EquipmentAt(screen));
    }

    protected override void OnHover(Point screen)
    {
        var h = TagAt(screen)?.Eq ?? EquipmentAt(screen);
        Cursor = h != null ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
        if (h == _hover) return;
        _hover = h;
        Dirty();
    }
}

/// <summary>Whole-plant thumbnail showing the part of the sheet in view; drag in it to move the view.</summary>
public sealed class MiniMap : LiveControl
{
    private PanZoomCanvas? _target;

    public PanZoomCanvas? Target
    {
        get => _target;
        set
        {
            if (_target != null) _target.ViewChanged -= Dirty;
            _target = value;
            if (_target != null) _target.ViewChanged += Dirty;
            Dirty();
        }
    }

    private (double S, double Ox, double Oy) Map()
    {
        var w = Context?.Plant.World ?? new Rect(0, 0, 1, 1);
        double s = Math.Min((Bounds.Width - 8) / w.Width, (Bounds.Height - 8) / w.Height);
        return (s, (Bounds.Width - w.Width * s) / 2, (Bounds.Height - w.Height * s) / 2);
    }

    public override void Render(DrawingContext c)
    {
        var ctx = Context;
        c.DrawRectangle(Pal.IvoryDim, new Pen(Pal.Ink2, 1), new Rect(Bounds.Size).Deflate(0.5));
        if (ctx == null) return;
        var (s, ox, oy) = Map();
        Rect M(Rect r) => new(r.X * s + ox, r.Y * s + oy, r.Width * s, r.Height * s);
        var areaPen = new Pen(Pal.Line, 1);
        foreach (var a in ctx.Plant.Areas)
        {
            c.DrawRectangle(Pal.Ivory, areaPen, M(a.Bounds));
            if (ctx.TryAlarm(a, out var sev, out _) && sev != Severity.Advisory)
                c.DrawRectangle(null, new Pen(Pal.Sev(sev), 1.5), M(a.Bounds).Deflate(1));
        }
        var pipePen = new Pen(Pal.Line, 0.8);
        foreach (var p in ctx.Plant.Pipes)
        {
            if (p.Minor) continue;
            for (int i = 1; i < p.Points.Length; i++)
                c.DrawLine(pipePen, new Point(p.Points[i - 1].X * s + ox, p.Points[i - 1].Y * s + oy),
                    new Point(p.Points[i].X * s + ox, p.Points[i].Y * s + oy));
        }
        foreach (var e in ctx.Plant.Equipment)
        {
            IBrush b = e == ctx.Selected ? Pal.BlueDeep
                : ctx.TryAlarm(e, out var sev, out _) && sev != Severity.Advisory ? Pal.Sev(sev) : Pal.Ink3;
            var r = M(e.Bounds);
            c.DrawRectangle(b, null, new Rect(r.X, r.Y, Math.Max(r.Width, 2), Math.Max(r.Height, 2)));
        }
        if (_target != null)
        {
            var v = M(_target.VisibleWorld).Intersect(new Rect(Bounds.Size));
            c.DrawRectangle(Pal.BlueWash, new Pen(Pal.BlueDeep, 1.4), v);
        }
    }

    private void Move(PointerEventArgs e)
    {
        if (_target == null) return;
        var (s, ox, oy) = Map();
        var p = e.GetPosition(this);
        _target.CenterOn(new Point((p.X - ox) / s, (p.Y - oy) / s));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        e.Pointer.Capture(this);
        Move(e);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (ReferenceEquals(e.Pointer.Captured, this)) Move(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        e.Pointer.Capture(null);
    }
}
