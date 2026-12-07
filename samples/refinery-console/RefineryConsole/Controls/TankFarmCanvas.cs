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

/// <summary>Illustrated tank farm: one cutaway tank per cell, reflowing to the available width.</summary>
public sealed class TankFarmCanvas : LiveControl
{
    private const double CellH = 262;
    private readonly List<(Rect Rect, Equipment Eq)> _cells = new();
    private List<Equipment> _tanks = new();

    public TankFarmCanvas()
    {
        Animate = true;
    }

    protected override void OnContextChanged(ConsoleContext? old, ConsoleContext? ctx)
    {
        _tanks = ctx?.Plant.Equipment.Where(e => e.Tank != null).OrderBy(e => e.Id).ToList() ?? new();
        InvalidateMeasure();
    }

    private static int Columns(double width) => Math.Clamp((int)(width / 218), 1, 6);

    protected override Size MeasureOverride(Size availableSize)
    {
        double w = double.IsInfinity(availableSize.Width) ? 900 : availableSize.Width;
        int cols = Columns(w);
        int rows = (int)Math.Ceiling(Math.Max(1, _tanks.Count) / (double)cols);
        return new Size(w, rows * CellH + 6);
    }

    private static string N(double v, string f = "0") => v.ToString(f, CultureInfo.InvariantCulture);

    private static string Vol(double v)
    {
        // thousands separated by a thin gap, as on an engineering sheet
        string s = Math.Round(v).ToString("0", CultureInfo.InvariantCulture);
        return s.Length > 3 ? s[..^3] + " " + s[^3..] : s;
    }

    public override void Render(DrawingContext c)
    {
        var ctx = Context;
        if (ctx == null) return;
        _cells.Clear();
        int cols = Columns(Bounds.Width);
        double cw = Bounds.Width / cols;
        var line = new Pen(Pal.Line, 1);
        var thin = new Pen(Pal.Ink2, 1);

        for (int i = 0; i < _tanks.Count; i++)
        {
            var e = _tanks[i];
            var k = e.Tank!;
            var cell = new Rect(i % cols * cw, i / cols * CellH, cw, CellH);
            _cells.Add((cell, e));
            double lvl = ctx.V(k.LevelTag) / 100;
            bool stale = double.IsNaN(lvl);
            if (stale) lvl = k.Level;
            double inF = NaNTo(ctx.V(k.InTag)), outF = NaNTo(ctx.V(k.OutTag));
            int lim = ctx.Limit(k.LevelTag);
            bool sel = ctx.Selected == e;

            c.DrawRectangle(sel ? Pal.BlueWash : null, null, cell.Deflate(3));
            c.DrawLine(line, new Point(cell.Right - 0.5, cell.Y + 8), new Point(cell.Right - 0.5, cell.Bottom - 8));
            c.DrawLine(line, new Point(cell.X + 8, cell.Bottom - 0.5), new Point(cell.Right - 8, cell.Bottom - 0.5));

            // header
            c.DrawRectangle(Pal.Product(k.Fluid), thin, new Rect(cell.X + 12, cell.Y + 13, 11, 11));
            Txt.Draw(c, e.Id, cell.X + 29, cell.Y + 7, 19, Pal.CondS, Pal.Ink);
            Txt.Draw(c, k.Product, cell.Right - 12, cell.Y + 12, 11.5, Pal.CondM, Pal.Ink2, 2);

            // tank with graduated scale
            double tw = Math.Min(cw * 0.44, 112), th = 150;
            var tr = e.Type == EqType.Sphere
                ? new Rect(cell.X + 44, cell.Y + 44, tw, th)
                : new Rect(cell.X + 44, cell.Y + 40, tw, th + 6);
            var a = new PaintArgs
            {
                Px = 1, Detail = 1, Time = Clock, State = EqState.Running, Run = 1, Level = lvl, Liquid = Pal.Product(k.Fluid)
            };
            EquipmentPainter.Draw(c, e, tr, a);

            double top, bot;
            if (e.Type == EqType.Sphere)
            {
                double rad = Math.Min(tr.Width, tr.Height * 0.86) / 2;
                top = tr.Y; bot = tr.Y + rad * 2;
            }
            else
            {
                top = tr.Y + tr.Height * 0.07; bot = tr.Bottom - tr.Height * 0.035;
            }
            double sx = tr.X - 8;
            c.DrawLine(thin, new Point(sx, top), new Point(sx, bot));
            for (int p = 0; p <= 100; p += 10)
            {
                double y = bot - (bot - top) * p / 100;
                c.DrawLine(thin, new Point(sx - (p % 50 == 0 ? 6 : 3), y), new Point(sx, y));
                if (p % 50 == 0) Txt.Draw(c, N(p), sx - 9, y, 8.5, Pal.MonoR, Pal.Ink2, 2, 1);
            }
            Mark(c, sx, bot - (bot - top) * 0.96, Pal.Ink);
            Mark(c, sx, bot - (bot - top) * 0.90, Pal.Amber);
            Mark(c, sx, bot - (bot - top) * 0.08, Pal.Amber);
            // level pointer
            double ly = bot - (bot - top) * lvl;
            var pointer = new StreamGeometry();
            using (var g = pointer.Open())
            {
                g.BeginFigure(new Point(tr.Right + 3, ly), true);
                g.LineTo(new Point(tr.Right + 10, ly - 4));
                g.LineTo(new Point(tr.Right + 10, ly + 4));
                g.EndFigure(true);
            }
            c.DrawGeometry(lim == 2 ? Pal.Red : lim == 1 ? Pal.Amber : Pal.Ink, null, pointer);

            // fill and drain activity inside the cutaway
            if (inF > 1) Flow(c, new Point(tr.X + tr.Width * 0.16, top + 4), new Point(tr.X + tr.Width * 0.16, Math.Max(top + 8, ly - 3)), true);
            if (outF > 1) Flow(c, new Point(tr.X + tr.Width * 0.34, Math.Min(bot - 8, ly + 6)), new Point(tr.X + tr.Width * 0.34, bot - 3), true);

            // readouts
            double rx = tr.Right + 20, ry = cell.Y + 42;
            IBrush lb = stale ? Pal.Ink3 : lim == 2 ? Pal.Red : lim == 1 ? Pal.Amber : Pal.Ink;
            Txt.Draw(c, "LEVEL", rx, ry, 9.5, Pal.CondM, Pal.Ink2);
            Txt.Draw(c, stale ? "-----" : N(lvl * 100, "0.0"), rx, ry + 9, 21, Pal.MonoM, lb);
            Txt.Draw(c, "%", rx + Txt.Width(stale ? "-----" : N(lvl * 100, "0.0"), Pal.MonoM, 21) + 4, ry + 19, 10, Pal.MonoR, Pal.Ink2);
            ry += 40;
            Row(c, rx, ry, "VOLUME", Vol(k.Capacity * lvl) + " m³"); ry += 24;
            Row(c, rx, ry, "CAPACITY", Vol(k.Capacity) + " m³"); ry += 24;
            Row(c, rx, ry, "ULLAGE", Vol(k.Capacity * (1 - lvl)) + " m³"); ry += 24;
            Row(c, rx, ry, "TEMP", ctx.V(k.TempTag) is var tv && !double.IsNaN(tv) ? N(tv, "0.0") + " °C" : "-----");

            // receipts, dispatches and state
            double by = cell.Bottom - 46;
            c.DrawLine(line, new Point(cell.X + 12, by), new Point(cell.Right - 12, by));
            Tri(c, new Point(cell.X + 17, by + 13), true, inF > 1 ? Pal.Blue : Pal.Ink3);
            Txt.Draw(c, "IN  " + N(inF), cell.X + 26, by + 6, 10.5, Pal.MonoM, inF > 1 ? Pal.Ink : Pal.Ink3);
            Tri(c, new Point(cell.X + 17, by + 29), false, outF > 1 ? Pal.Blue : Pal.Ink3);
            Txt.Draw(c, "OUT " + N(outF), cell.X + 26, by + 22, 10.5, Pal.MonoM, outF > 1 ? Pal.Ink : Pal.Ink3);
            Txt.Draw(c, "m³/h", cell.X + 26 + Txt.Width("OUT 0000", Pal.MonoM, 10.5) + 4, by + 15, 8.5, Pal.MonoR, Pal.Ink3);
            double net = inF - outF;
            string state = stale ? "NO DATA" : inF > 1 && outF > 1 ? "RECEIVING + FEEDING" : inF > 1 ? "FILLING" : outF > 1 ? "DISPATCHING" : "STATIC";
            Txt.Draw(c, state, cell.Right - 12, by + 6, 11, Pal.CondS, stale ? Pal.Ink3 : Math.Abs(net) > 1 ? Pal.BlueDeep : Pal.Ink2, 2);
            Txt.Draw(c, (net >= 0 ? "+" : "-") + N(Math.Abs(net)) + " NET", cell.Right - 12, by + 22, 9.5, Pal.MonoR, Pal.Ink2, 2);

            if (ctx.TryAlarm(e, out var sev, out bool un) && sev != Severity.Advisory)
            {
                double op = un ? 0.45 + 0.55 * (0.5 + 0.5 * Math.Sin(Clock * 4.2)) : 1;
                using (c.PushOpacity(op))
                    c.DrawRectangle(null, new Pen(Pal.Sev(sev), 2), cell.Deflate(4));
            }
            else if (sel) c.DrawRectangle(null, new Pen(Pal.BlueDeep, 1.6), cell.Deflate(4));
        }
    }

    private static double NaNTo(double v) => double.IsNaN(v) ? 0 : v;

    private void Flow(DrawingContext c, Point a, Point b, bool down)
    {
        if (b.Y - a.Y < 6) return;
        double off = down ? 9 - (Clock * 14) % 9 : (Clock * 14) % 9;
        c.DrawLine(new Pen(Pal.Ivory, 2.2, new DashStyle(new double[] { 1.6, 2.4 }, off / 2.2)), a, b);
    }

    private static void Mark(DrawingContext c, double x, double y, IBrush b)
    {
        var g = new StreamGeometry();
        using (var gc = g.Open())
        {
            gc.BeginFigure(new Point(x + 1, y), true);
            gc.LineTo(new Point(x + 7, y - 3));
            gc.LineTo(new Point(x + 7, y + 3));
            gc.EndFigure(true);
        }
        c.DrawGeometry(b, null, g);
    }

    private static void Tri(DrawingContext c, Point p, bool up, IBrush b)
    {
        var g = new StreamGeometry();
        using (var gc = g.Open())
        {
            gc.BeginFigure(new Point(p.X, p.Y + (up ? -4.5 : 4.5)), true);
            gc.LineTo(new Point(p.X + 4.5, p.Y + (up ? 3.5 : -3.5)));
            gc.LineTo(new Point(p.X - 4.5, p.Y + (up ? 3.5 : -3.5)));
            gc.EndFigure(true);
        }
        c.DrawGeometry(b, null, g);
    }

    private static void Row(DrawingContext c, double x, double y, string key, string value)
    {
        Txt.Draw(c, key, x, y, 9.5, Pal.CondM, Pal.Ink2);
        Txt.Draw(c, value, x, y + 9.5, 11.5, Pal.MonoM, Pal.Ink);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetPosition(this);
        foreach (var (rect, eq) in _cells)
            if (rect.Contains(p)) { Context?.Select(eq); break; }
    }
}

/// <summary>Enlarged cutaway of the selected equipment with instrument balloons.</summary>
public sealed class CrossSectionView : LiveControl
{
    public CrossSectionView()
    {
        Animate = true;
    }

    public override void Render(DrawingContext c)
    {
        var ctx = Context;
        var e = ctx?.Selected;
        var size = Bounds.Size;
        c.DrawRectangle(Pal.Ivory, null, new Rect(size));
        // engineering grid
        var minor = new Pen(Pal.GridMinor, 1);
        var major = new Pen(Pal.GridMajor, 1);
        for (int i = 0; i * 10 < size.Width; i++)
            c.DrawLine(i % 5 == 0 ? major : minor, new Point(i * 10 + 0.5, 0), new Point(i * 10 + 0.5, size.Height));
        for (int i = 0; i * 10 < size.Height; i++)
            c.DrawLine(i % 5 == 0 ? major : minor, new Point(0, i * 10 + 0.5), new Point(size.Width, i * 10 + 0.5));
        if (ctx == null || e == null) return;

        var tags = e.Tags.Where(t => !t.Hidden).Take(4).ToList();
        double left = 22, right = tags.Count > 0 ? 74 : 22, top = 24, bottom = 40;
        double aw = size.Width - left - right, ah = size.Height - top - bottom;
        if (aw < 30 || ah < 30) return;
        double k = Math.Min(aw / e.Bounds.Width, ah / e.Bounds.Height);
        double w = e.Bounds.Width * k, h = e.Bounds.Height * k;
        var r = new Rect(left + (aw - w) / 2, top + (ah - h) / 2, w, h);

        var lt = e.Tank?.LevelTag ?? e.Tags.FirstOrDefault(t => t.Kind == TagKind.Level);
        double lv = lt == null ? double.NaN : ctx.V(lt) / 100;
        if (lt != null && double.IsNaN(lv)) lv = lt.Value / 100;
        var a = new PaintArgs
        {
            Px = 1, Detail = 1, Time = Clock, State = ctx.State(e), Run = ctx.Run(e), Level = lv, Section = true,
            Liquid = e.Tank != null ? Pal.Product(e.Tank.Fluid) : null,
            Aux = e.Type == EqType.Flare ? (double.IsNaN(ctx.V(e.Tags[0])) ? 0.06 : ctx.V(e.Tags[0]) / 6.5) : 0
        };
        EquipmentPainter.Draw(c, e, r, a);

        // instrument balloons with leaders
        var thin = new Pen(Pal.Ink2, 1);
        for (int i = 0; i < tags.Count; i++)
        {
            var t = tags[i];
            double f = (i + 0.5) / tags.Count;
            var at = new Point(r.Right - w * 0.02, r.Y + h * (0.12 + 0.76 * f));
            var ctr = new Point(size.Width - 38, top + ah * f);
            c.DrawLine(thin, at, new Point(ctr.X - 15, ctr.Y));
            c.DrawEllipse(Pal.Ink2, null, at, 2, 2);
            int lim = ctx.Limit(t);
            c.DrawEllipse(Pal.Ivory, new Pen(lim == 2 ? Pal.Red : lim == 1 ? Pal.Amber : Pal.Ink, 1.3), ctr, 15, 15);
            c.DrawLine(thin, new Point(ctr.X - 15, ctr.Y), new Point(ctr.X + 15, ctr.Y));
            int dash = t.Id.IndexOf('-');
            Txt.Draw(c, t.Id[..dash], ctr.X, ctr.Y - 6.5, 9, Pal.MonoM, Pal.Ink, 1, 1);
            Txt.Draw(c, t.Id[(dash + 1)..], ctr.X, ctr.Y + 6, 8.5, Pal.MonoR, Pal.Ink, 1, 1);
            Txt.Draw(c, t.Text(ctx.V(t)), ctr.X, ctr.Y + 17, 9, Pal.MonoM, lim == 2 ? Pal.Red : lim == 1 ? Pal.Amber : Pal.Ink2, 1);
        }

        // dimension line under the section
        double dy = Math.Min(size.Height - 22, r.Bottom + 12);
        var pen = new Pen(Pal.Ink2, 1);
        c.DrawLine(pen, new Point(r.X, dy), new Point(r.Right, dy));
        c.DrawLine(pen, new Point(r.X, dy - 4), new Point(r.X, dy + 4));
        c.DrawLine(pen, new Point(r.Right, dy - 4), new Point(r.Right, dy + 4));
        if (e.Specs.Count > 1)
            Txt.Draw(c, e.Specs[1].Key.ToUpperInvariant() + "  " + e.Specs[1].Value, r.Center.X, dy + 3, 9, Pal.MonoR, Pal.Ink2, 1);
        Txt.Draw(c, "SECTION A-A", 8, 6, 10, Pal.CondS, Pal.Ink);
        Txt.Draw(c, "DWG TP-" + e.Id + "-XS  NTS", size.Width - 8, 7, 8.5, Pal.MonoR, Pal.Ink3, 2);
    }
}
