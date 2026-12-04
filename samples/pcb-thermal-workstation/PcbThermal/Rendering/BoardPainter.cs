using System;
using Avalonia;
using Avalonia.Media;
using PcbThermal.Models;

namespace PcbThermal.Rendering;

/// <summary>Draws a board in millimetre units: substrate, copper, vias, silkscreen and every part.</summary>
public sealed partial class BoardPainter
{
    private readonly BoardDesign _d;
    private readonly Color _pad, _padHi, _silk;

    public BoardPainter(BoardDesign design)
    {
        _d = design;
        _pad = design.Pad;
        _padHi = design.PadHi;
        _silk = design.Silk;
        Outline = BuildOutline(design);
    }

    /// <summary>Board edge with mounting holes and the key notch cut out (even-odd fill).</summary>
    public Geometry Outline { get; }

    private static Geometry BuildOutline(BoardDesign d)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.SetFillRule(FillRule.EvenOdd);
            double w = d.Width, h = d.Height, r = d.CornerRadius;
            var sz = new Size(r, r);
            c.BeginFigure(new Point(r, 0), true);
            c.LineTo(new Point(w - r, 0));
            c.ArcTo(new Point(w, r), sz, 0, false, SweepDirection.Clockwise);
            c.LineTo(new Point(w, h - r));
            c.ArcTo(new Point(w - r, h), sz, 0, false, SweepDirection.Clockwise);
            if (d.KeyNotchX is { } nx)
            {
                c.LineTo(new Point(nx + 0.6, h));
                c.LineTo(new Point(nx + 0.6, h - 3.9));
                c.LineTo(new Point(nx - 0.6, h - 3.9));
                c.LineTo(new Point(nx - 0.6, h));
            }
            c.LineTo(new Point(r, h));
            c.ArcTo(new Point(0, h - r), sz, 0, false, SweepDirection.Clockwise);
            c.LineTo(new Point(0, r));
            c.ArcTo(new Point(r, 0), sz, 0, false, SweepDirection.Clockwise);
            c.EndFigure(true);
            foreach (var hole in d.Holes)
            {
                double hr = hole.Drill / 2;
                var hs = new Size(hr, hr);
                c.BeginFigure(new Point(hole.X + hr, hole.Y), true);
                c.ArcTo(new Point(hole.X - hr, hole.Y), hs, 0, false, SweepDirection.Clockwise);
                c.ArcTo(new Point(hole.X + hr, hole.Y), hs, 0, false, SweepDirection.Clockwise);
                c.EndFigure(true);
            }
        }
        return g;
    }

    private static bool Hit(Rect? cull, Rect r) => cull is not { } c || c.Intersects(r);

    public void DrawShadow(DrawingContext ctx)
    {
        var b = _d.Bounds;
        for (int i = 5; i >= 1; i--)
        {
            double g = i * 0.32;
            ctx.DrawRectangle(Theme.B(Color.FromArgb(13, 20, 30, 45)), null,
                b.Inflate(g).Translate(new Vector(0.35, 0.6)), _d.CornerRadius + g, _d.CornerRadius + g);
        }
    }

    /// <summary>Draws the physical board. <paramref name="cull"/> is the visible area in board units, or null for everything.</summary>
    public void Draw(DrawingContext ctx, Rect? cull)
    {
        var d = _d;
        var bounds = d.Bounds;
        using (ctx.PushGeometryClip(Outline))
        {
            // Substrate rim, then solder mask over a ground pour.
            ctx.DrawRectangle(Theme.B(d.Substrate), null, bounds);
            ctx.DrawRectangle(Theme.B(d.MaskCopper), null, bounds.Deflate(0.14), Math.Max(0, d.CornerRadius - 0.14), Math.Max(0, d.CornerRadius - 0.14));

            // Glass weave showing faintly through the mask.
            var weaveA = Theme.P(Color.FromArgb(16, d.MaskDeep.R, d.MaskDeep.G, d.MaskDeep.B), 0.09);
            var weaveB = Theme.P(Color.FromArgb(11, 255, 255, 255), 0.07);
            double x0 = cull?.X ?? 0, x1 = cull?.Right ?? d.Width, y0 = cull?.Y ?? 0, y1 = cull?.Bottom ?? d.Height;
            x0 = Math.Max(0, x0); y0 = Math.Max(0, y0); x1 = Math.Min(d.Width, x1); y1 = Math.Min(d.Height, y1);
            for (double x = Math.Floor(x0 / 0.5) * 0.5; x <= x1; x += 0.5)
                ctx.DrawLine(((int)Math.Round(x * 2) & 1) == 0 ? weaveA : weaveB, new Point(x, y0), new Point(x, y1));
            for (double y = Math.Floor(y0 / 0.5) * 0.5; y <= y1; y += 0.5)
                ctx.DrawLine(((int)Math.Round(y * 2) & 1) == 0 ? weaveA : weaveB, new Point(x0, y), new Point(x1, y));

            // Copper-free areas: antenna keep-out and the pull-back along the board edge.
            foreach (var k in d.Keepouts)
                if (Hit(cull, k)) ctx.DrawRectangle(Theme.B(Theme.Mix(d.Mask, d.Substrate, 0.16)), null, k, 0.5, 0.5);
            ctx.DrawRectangle(null, Theme.P(d.Mask, 0.34), bounds.Deflate(0.3), d.CornerRadius, d.CornerRadius);

            // Bottom-layer copper is only a shadow seen through the laminate.
            var deep = Color.FromArgb(70, d.MaskDeep.R, d.MaskDeep.G, d.MaskDeep.B);
            foreach (var t in d.Traces)
            {
                if (!t.Bottom || !Hit(cull, t.Bounds)) continue;
                var pen = Theme.P(deep, t.Width, 1);
                for (int i = 1; i < t.Points.Length; i++) ctx.DrawLine(pen, t.Points[i - 1], t.Points[i]);
            }

            // Power pours are isolated from the ground pour by a clearance gap.
            foreach (var p in d.Pours)
            {
                if (!Hit(cull, p.Rect)) continue;
                ctx.DrawRectangle(Theme.B(Theme.Mix(d.MaskCopper, Colors.White, 0.05)), Theme.P(d.Mask, 0.32), p.Rect, p.Radius, p.Radius);
            }

            // Top traces: clearance first, then the conductor.
            foreach (var t in d.Traces)
            {
                if (t.Bottom || !Hit(cull, t.Bounds)) continue;
                var gap = Theme.P(d.Mask, t.Width + 0.34, 1);
                for (int i = 1; i < t.Points.Length; i++) ctx.DrawLine(gap, t.Points[i - 1], t.Points[i]);
            }
            var copper = Theme.Mix(d.MaskCopper, Colors.White, 0.07);
            foreach (var t in d.Traces)
            {
                if (t.Bottom || !Hit(cull, t.Bounds)) continue;
                var pen = Theme.P(copper, t.Width, 1);
                for (int i = 1; i < t.Points.Length; i++) ctx.DrawLine(pen, t.Points[i - 1], t.Points[i]);
            }
            foreach (var a in d.AntennaTraces)
            {
                var pen = Theme.P(Theme.Mix(d.MaskCopper, Colors.White, 0.16), 0.5, 1);
                for (int i = 1; i < a.Length; i++) ctx.DrawLine(pen, a[i - 1], a[i]);
            }

            // Tented vias.
            var ring = Theme.B(Theme.Mix(d.MaskCopper, Colors.White, 0.13));
            var drill = Theme.B(d.MaskDeep);
            foreach (var v in d.Vias)
            {
                if (cull is { } c && !c.Contains(new Point(v.X, v.Y))) continue;
                ctx.DrawEllipse(ring, null, new Point(v.X, v.Y), v.Pad / 2, v.Pad / 2);
                ctx.DrawEllipse(drill, null, new Point(v.X, v.Y), v.Drill / 2, v.Drill / 2);
            }

            // Plated mounting holes.
            foreach (var h in d.Holes)
            {
                var c = new Point(h.X, h.Y);
                ctx.DrawEllipse(Theme.B(d.Mask), null, c, h.Pad / 2 + 0.25, h.Pad / 2 + 0.25);
                ctx.DrawEllipse(Theme.B(_pad), null, c, h.Pad / 2, h.Pad / 2);
                ctx.DrawEllipse(null, Theme.P(_padHi, 0.12), c, h.Pad / 2 - 0.22, h.Pad / 2 - 0.22);
                ctx.DrawEllipse(null, Theme.P(Theme.Mix(_pad, Colors.Black, 0.35), 0.14), c, h.Drill / 2 + 0.07, h.Drill / 2 + 0.07);
            }

            // Card-edge fingers on bare laminate.
            if (d.EdgeFingers is { } f && Hit(cull, f))
            {
                ctx.DrawRectangle(Theme.B(Theme.Mix(d.Substrate, Colors.Black, 0.28)), null, new Rect(0, f.Y - 0.25, d.Width, d.Height - f.Y + 0.25));
                double fw = d.FingerPitch * 0.62;
                for (double x = f.X; x < f.Right; x += d.FingerPitch)
                {
                    if (d.KeyNotchX is { } nx && Math.Abs(x + fw / 2 - nx) < 1.1) continue;
                    ctx.DrawRectangle(Theme.B(_pad), null, new Rect(x, f.Y, fw, f.Height + 0.4), fw / 2, fw / 2);
                    ctx.DrawRectangle(Theme.B(_padHi), null, new Rect(x + fw * 0.2, f.Y + 0.25, fw * 0.22, f.Height - 0.2));
                }
            }

            // Silkscreen legends.
            foreach (var l in d.SilkLines) ctx.DrawLine(Theme.P(_silk, l.Width, 1), l.A, l.B);
            foreach (var s in d.SilkTexts)
                Theme.BoardText(ctx, s.Text, s.X, s.Y, s.Size * 1.15, _silk, s.Bold ? Theme.LabelBold : Theme.Label, s.Rotation, s.Align);

            foreach (var c in d.Components)
            {
                if (!Hit(cull, c.Bounds.Inflate(1.2))) continue;
                DrawPart(ctx, c);
            }
            foreach (var c in d.Components)
            {
                if (!c.LabelVisible || (cull is { } cr && !cr.Contains(c.LabelPos))) continue;
                Theme.BoardText(ctx, c.Ref, c.LabelPos.X, c.LabelPos.Y, d.SilkSize * 1.1, _silk, Theme.Label, c.LabelRotation);
            }
        }
        // Routed edge: a light line where the laminate was cut.
        ctx.DrawGeometry(null, Theme.P(Color.FromArgb(120, 255, 255, 255), 0.07), Outline);
        ctx.DrawGeometry(null, Theme.P(Color.FromArgb(150, 30, 40, 55), 0.05), Outline);
    }

    /// <summary>Clip-on heatsinks, drawn above the board when a heatsink configuration is active.</summary>
    public void DrawHeatsinks(DrawingContext ctx, int mode, double time, Rect? cull)
    {
        if (mode <= 0) return;
        foreach (var c in _d.Components)
        {
            if (!c.HeatsinkCapable) continue;
            var b = c.Bounds;
            double grow = mode == 1 ? -Math.Min(0.6, b.Width * 0.08) : Math.Min(1.4, b.Width * 0.18);
            var r = b.Inflate(grow);
            if (!Hit(cull, r.Inflate(1))) continue;
            ctx.DrawRectangle(Theme.B(Color.FromArgb(70, 10, 16, 24)), null, r.Translate(new Vector(0.25, 0.4)), 0.3, 0.3);
            ctx.DrawRectangle(Theme.B(0xFFAEB5BD), Theme.P(0xFF7E8791, 0.08), r, 0.25, 0.25);
            int fins = Math.Max(3, (int)(r.Height / (mode == 1 ? 1.1 : 0.62)));
            double pitch = r.Height / fins;
            for (int i = 0; i < fins; i++)
            {
                double y = r.Y + (i + 0.5) * pitch;
                ctx.DrawRectangle(Theme.B(0xFFD9DEE3), null, new Rect(r.X + 0.15, y - pitch * 0.3, r.Width - 0.3, pitch * 0.34));
                ctx.DrawRectangle(Theme.B(0xFF8D959E), null, new Rect(r.X + 0.15, y + pitch * 0.08, r.Width - 0.3, pitch * 0.2));
            }
            if (mode != 3) continue;
            var centre = r.Center;
            double rad = Math.Min(r.Width, r.Height) * 0.44;
            ctx.DrawEllipse(Theme.B(0xFF23272C), Theme.P(0xFF0F1114, 0.12), centre, rad, rad);
            ctx.DrawEllipse(Theme.B(0xFF14171A), null, centre, rad * 0.86, rad * 0.86);
            var blade = Theme.P(0xFF4A515A, rad * 0.26, 1);
            double spin = time * 2.4;
            for (int i = 0; i < 7; i++)
            {
                double a = spin + i * Math.PI * 2 / 7;
                ctx.DrawLine(blade,
                    new Point(centre.X + Math.Cos(a) * rad * 0.3, centre.Y + Math.Sin(a) * rad * 0.3),
                    new Point(centre.X + Math.Cos(a + 0.55) * rad * 0.74, centre.Y + Math.Sin(a + 0.55) * rad * 0.74));
            }
            ctx.DrawEllipse(Theme.B(0xFF2E3339), Theme.P(0xFF596069, 0.06), centre, rad * 0.3, rad * 0.3);
        }
    }
}
