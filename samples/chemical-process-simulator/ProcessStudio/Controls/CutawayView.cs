using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ProcessStudio.Model;
using ProcessStudio.Rendering;
using ProcessStudio.ViewModels;

namespace ProcessStudio.Controls;

/// <summary>
/// The enlarged cross-section shown in inspection mode. It grows out of the equipment's place on the drawing,
/// then adds part callouts, dimension lines and a graduated level gauge.
/// </summary>
public sealed class CutawayView : Control
{
    private double _t = 1;

    public MainViewModel? Vm { get; set; }

    /// <summary>The canvas the inspection opened from, used to start the enlarge animation in the right place.</summary>
    public FlowCanvas? Source { get; set; }

    public CutawayView()
    {
        ClipToBounds = true;
    }

    public void Open() => _t = 0;

    public void Advance(double dt)
    {
        if (_t < 1) _t = Math.Min(1, _t + dt / 0.6);
        InvalidateVisual();
    }

    private static Rect Content(Node n)
    {
        var extraTop = n.Type is EqType.Mixer or EqType.Reactor ? 30 : n.Type == EqType.Valve ? 20 : n.Type == EqType.Exchanger ? 14 : 8;
        var extraLeft = n.Type == EqType.Feed ? 62 : n.Type == EqType.Exchanger ? 10 : 6;
        var extraBottom = n.Type == EqType.Exchanger ? 14 : 8;
        return new Rect(-extraLeft, -extraTop, n.W + extraLeft + 10, n.H + extraTop + extraBottom);
    }

    private static Rect Lerp(Rect a, Rect b, double t) => new(
        a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Width + (b.Width - a.Width) * t, a.Height + (b.Height - a.Height) * t);

    public override void Render(DrawingContext ctx)
    {
        var vm = Vm;
        var b = new Rect(Bounds.Size);
        if (vm == null || b.Width < 40 || b.Height < 40) return;
        var n = vm.Sheet.FindNode(vm.InspectedNodeId);
        if (n == null || !vm.View.TryNode(n.Id, out var s)) return;

        // Fine blueprint grid behind the section.
        var fine = Bp.P(Bp.Ink, 1, 0.035);
        var coarse = Bp.P(Bp.Ink, 1, 0.075);
        for (var x = 0.5; x < b.Width; x += 12) ctx.DrawLine(Math.Abs((x - 0.5) % 60) < 0.1 ? coarse : fine, new Point(x, 0), new Point(x, b.Height));
        for (var y = 0.5; y < b.Height; y += 12) ctx.DrawLine(Math.Abs((y - 0.5) % 60) < 0.1 ? coarse : fine, new Point(0, y), new Point(b.Width, y));

        var narrow = b.Width < 620;
        var vessel = n.Info.IsVessel;
        var marginL = narrow ? 26 : 190;
        var marginR = narrow ? (vessel ? 70 : 26) : (vessel ? 150 : 90);
        var marginB = narrow ? 64 : 40;
        var avail = b.Deflate(new Thickness(marginL, 46, marginR, marginB));
        if (avail.Width < 20 || avail.Height < 20) return;

        var content = Content(n);
        var scale = Math.Min(Math.Min(avail.Width / content.Width, avail.Height / content.Height), 7);
        var target = new Rect(avail.Center.X - content.Width * scale / 2, avail.Center.Y - content.Height * scale / 2, content.Width * scale, content.Height * scale);

        var e = 1 - Math.Pow(1 - _t, 3);
        var start = target;
        if (_t < 1 && Source != null && vm.InspectionOrigin.Width > 1)
        {
            var o = vm.InspectionOrigin;
            var tl = Source.TranslatePoint(o.TopLeft, this);
            if (tl is { } p)
            {
                var s0 = o.Width / n.W;
                start = new Rect(p.X + content.X * s0, p.Y + content.Y * s0, content.Width * s0, content.Height * s0);
            }
        }
        var cur = Lerp(start, target, e);
        var sc = cur.Width / content.Width;
        Point M(Point local) => new(cur.X + (local.X - content.X) * sc, cur.Y + (local.Y - content.Y) * sc);

        // Section title.
        var title = Bp.Text($"SECTION A–A  ·  {n.Tag}  ·  {n.Info.Title.ToUpperInvariant()}", narrow ? 9 : 11, Bp.Ink, FontKind.SansSemi);
        ctx.DrawText(title, new Point(16, 12));
        var sub = Bp.Text($"SCALE 1:{Math.Max(2, Math.Round(50 / Math.Max(0.1, sc / 0.55))):0}  ·  CUTAWAY, ILLUSTRATIVE", 8, Bp.WithAlpha(Bp.Ink, 0.6), FontKind.Mono);
        ctx.DrawText(sub, new Point(16, 14 + title.Height));

        var args = new PaintArgs
        {
            Px = 1 / sc, Lod = 3, Thermal = vm.IsThermal, Scale = vm.Thermal, Mats = vm.Sheet.Materials, Accent = vm.Sheet.Accent, Labels = false,
        };
        // Centre line, as on a sectioned drawing.
        var cx = M(new Point(n.W / 2, 0)).X;
        if (n.Type != EqType.Exchanger && n.Type != EqType.Pump && n.Type != EqType.Valve)
        {
            ctx.DrawLine(Bp.P(Bp.Violet, 1, 0.6, PenLineCap.Flat, 3), new Point(cx, cur.Y - 14), new Point(cx, cur.Bottom + 14));
        }
        using (ctx.PushTransform(Matrix.CreateScale(sc, sc) * Matrix.CreateTranslation(cur.X - content.X * sc, cur.Y - content.Y * sc)))
        {
            Painter.DrawBody(ctx, n, s, args);
        }
        if (e < 0.55) return;
        using var fade = ctx.PushOpacity(Math.Min(1, (e - 0.55) / 0.45));

        DrawCallouts(ctx, n, M, cur, avail, narrow, b);
        DrawDimensions(ctx, n, M, vessel, narrow);
        if (vessel) DrawLevelGauge(ctx, n, s, M, narrow);
    }

    private void DrawCallouts(DrawingContext ctx, Node n, Func<Point, Point> m, Rect cur, Rect avail, bool narrow, Rect b)
    {
        var parts = Painter.Parts(n.Type).Select((p, i) => (p.Label, At: m(p.At), Index: i + 1)).OrderBy(p => p.At.Y).ToList();
        var ink = Bp.Ink;
        var leader = Bp.P(ink, 1, 0.8);
        if (narrow)
        {
            // Numbered markers on the section with a legend below.
            foreach (var p in parts)
            {
                ctx.DrawEllipse(Bp.Brush(Bp.PaperDeep), Bp.P(Bp.Turquoise, 1.2), p.At, 8, 8);
                Bp.DrawTextCentered(ctx, Bp.Text(p.Index.ToString(), 8, Bp.Turquoise, FontKind.SansSemi), p.At);
            }
            var cols = 2;
            var colW = (b.Width - 32) / cols;
            var i = 0;
            foreach (var p in parts.OrderBy(p => p.Index))
            {
                var x = 16 + colW * (i % cols);
                var y = b.Height - 58 + 16 * (i / cols);
                var t = Bp.Text($"{p.Index}  {p.Label}", 8, Bp.WithAlpha(ink, 0.85), FontKind.Mono);
                ctx.DrawText(t, new Point(x, y));
                i++;
            }
            return;
        }
        var colX = avail.X - 30;
        var spacing = Math.Max(30, Math.Min(56, avail.Height / Math.Max(1, parts.Count)));
        var y0 = Math.Max(avail.Y, cur.Center.Y - spacing * (parts.Count - 1) / 2);
        for (var i = 0; i < parts.Count; i++)
        {
            var p = parts[i];
            var ly = y0 + spacing * i;
            var label = Bp.Text(p.Label, 10, ink, FontKind.SansSemi);
            var num = Bp.Text($"{p.Index:00}", 8.5, Bp.Turquoise, FontKind.MonoMedium);
            var lx = colX - label.Width;
            ctx.DrawText(label, new Point(lx, ly - label.Height / 2));
            ctx.DrawText(num, new Point(lx - num.Width - 8, ly - num.Height / 2));
            ctx.DrawLine(Bp.P(ink, 1, 0.35), new Point(lx - num.Width - 8, ly + label.Height / 2 + 2), new Point(colX, ly + label.Height / 2 + 2));
            var knee = new Point(colX + 18, ly);
            ctx.DrawLine(leader, new Point(colX + 4, ly), knee);
            ctx.DrawLine(leader, knee, p.At);
            ctx.DrawEllipse(Bp.Brush(Bp.PaperDeep), Bp.P(Bp.Turquoise, 1.2), p.At, 3.5, 3.5);
        }
    }

    private static void DrawDimensions(DrawingContext ctx, Node n, Func<Point, Point> m, bool vessel, bool narrow)
    {
        var pen = Bp.P(Bp.Violet, 1, 0.9);
        var ext = Bp.P(Bp.Violet, 1, 0.45);
        // Overall width below the equipment.
        var a = m(new Point(0, n.H));
        var c = m(new Point(n.W, n.H));
        var y = a.Y + (narrow ? 14 : 22);
        ctx.DrawLine(ext, a, new Point(a.X, y + 5));
        ctx.DrawLine(ext, c, new Point(c.X, y + 5));
        ctx.DrawLine(pen, new Point(a.X, y), new Point(c.X, y));
        Arrow(ctx, new Point(a.X, y), new Vector(-1, 0));
        Arrow(ctx, new Point(c.X, y), new Vector(1, 0));
        var wt = Bp.Text($"{(vessel ? "Ø " : "")}{n.W * 18:#,0}".Replace(',', ' '), 9, Bp.Violet, FontKind.MonoMedium);
        ctx.DrawRectangle(Bp.Brush(Bp.Paper), null, new Rect((a.X + c.X) / 2 - wt.Width / 2 - 3, y - wt.Height / 2, wt.Width + 6, wt.Height));
        ctx.DrawText(wt, new Point((a.X + c.X) / 2 - wt.Width / 2, y - wt.Height / 2));
        if (narrow || !vessel) return;
        // Overall height on the far right.
        var top = m(new Point(n.W, 0));
        var bottom = m(new Point(n.W, n.H));
        var x = top.X + 96;
        ctx.DrawLine(ext, top, new Point(x + 5, top.Y));
        ctx.DrawLine(ext, bottom, new Point(x + 5, bottom.Y));
        ctx.DrawLine(pen, new Point(x, top.Y), new Point(x, bottom.Y));
        Arrow(ctx, new Point(x, top.Y), new Vector(0, -1));
        Arrow(ctx, new Point(x, bottom.Y), new Vector(0, 1));
        var ht = Bp.Text($"{n.H * 22:#,0}".Replace(',', ' '), 9, Bp.Violet, FontKind.MonoMedium);
        using (ctx.PushTransform(Matrix.CreateRotation(-Math.PI / 2) * Matrix.CreateTranslation(x - ht.Height / 2, (top.Y + bottom.Y) / 2 + ht.Width / 2)))
        {
            ctx.DrawRectangle(Bp.Brush(Bp.Paper), null, new Rect(-3, 0, ht.Width + 6, ht.Height));
            ctx.DrawText(ht, new Point(0, 0));
        }
    }

    private static void Arrow(DrawingContext ctx, Point tip, Vector d)
    {
        var nrm = new Vector(-d.Y, d.X);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(tip, true);
            c.LineTo(tip - d * 7 + nrm * 2.5);
            c.LineTo(tip - d * 7 - nrm * 2.5);
            c.EndFigure(true);
        }
        ctx.DrawGeometry(Bp.Brush(Bp.Violet), null, g);
    }

    private void DrawLevelGauge(DrawingContext ctx, Node n, in Simulation.NodeState s, Func<Point, Point> m, bool narrow)
    {
        var (lt, lb) = Painter.LevelRange(n.Type);
        if (lb <= lt) return;
        var top = m(new Point(n.W, lt));
        var bottom = m(new Point(n.W, lb));
        var x = top.X + (narrow ? 26 : 34);
        var tube = new Rect(x - 5, top.Y, 10, bottom.Y - top.Y);
        var liquid = Vm!.IsThermal ? Vm.Thermal.Color(s.Temp) : Painter.LiquidColor(s);
        var level = Math.Clamp(s.Level, 0, 1);
        var h = tube.Height * level;
        ctx.DrawRectangle(Bp.Brush(Bp.PaperDeep), Bp.P(Bp.Ink, 1.2), tube);
        ctx.DrawRectangle(Bp.Brush(liquid, 0.85), null, new Rect(tube.X + 1, tube.Bottom - h, tube.Width - 2, h));
        // Graduations every 10 %, figures every 20 %.
        var tick = Bp.P(Bp.Ink, 1, 0.75);
        for (var i = 0; i <= 10; i++)
        {
            var y = tube.Bottom - tube.Height * i / 10;
            var major = i % 2 == 0;
            ctx.DrawLine(tick, new Point(tube.Right, y), new Point(tube.Right + (major ? 8 : 4), y));
            if (major && !narrow)
            {
                var t = Bp.Text($"{i * 10}", 8, Bp.WithAlpha(Bp.Ink, 0.75));
                ctx.DrawText(t, new Point(tube.Right + 11, y - t.Height / 2));
            }
        }
        // Pointer at the current level.
        var py = tube.Bottom - h;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(tube.X - 2, py), true);
            c.LineTo(new Point(tube.X - 10, py - 5));
            c.LineTo(new Point(tube.X - 10, py + 5));
            c.EndFigure(true);
        }
        ctx.DrawGeometry(Bp.Brush(Vm.Sheet.Accent), null, g);
        var lv = Bp.Text($"{level * 100:0} %", 10, Vm.Sheet.Accent, FontKind.MonoMedium);
        ctx.DrawText(lv, new Point(tube.X - 12 - lv.Width, py - lv.Height / 2));
        var cap = Bp.Text("LEVEL", 7, Bp.WithAlpha(Bp.Ink, 0.7), FontKind.SansSemi);
        ctx.DrawText(cap, new Point(tube.Center.X - cap.Width / 2, tube.Y - cap.Height - 4));
    }
}
