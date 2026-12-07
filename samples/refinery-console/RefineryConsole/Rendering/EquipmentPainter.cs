using System;
using Avalonia;
using Avalonia.Media;
using RefineryConsole.Models;

namespace RefineryConsole.Rendering;

public struct PaintArgs
{
    /// <summary>Drawing units per screen pixel, so line weights stay constant on screen.</summary>
    public double Px;
    /// <summary>0..1: how much internal detail to draw.</summary>
    public double Detail;
    public double Time;
    public EqState State;
    /// <summary>0..1 running factor, drives rotating parts.</summary>
    public double Run;
    /// <summary>0..1 liquid level, or NaN when the item has none.</summary>
    public double Level;
    public IBrush? Liquid;
    /// <summary>Type specific: flare intensity 0..1.</summary>
    public double Aux;
    /// <summary>Cutaway views draw more of the inside.</summary>
    public bool Section;
}

/// <summary>Vector silhouettes for every equipment type, drawn inside a rectangle.</summary>
public static class EquipmentPainter
{
    private static StreamGeometry Poly(bool closed, params Point[] pts)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(pts[0], closed);
        for (int i = 1; i < pts.Length; i++) c.LineTo(pts[i]);
        c.EndFigure(closed);
        return g;
    }

    public static void Draw(DrawingContext c, Equipment e, Rect r, in PaintArgs a)
    {
        double px = a.Px;
        bool idle = a.State != EqState.Running;
        IBrush ink = a.State == EqState.Running ? Pal.Ink : Pal.Ink2;
        var pen = new Pen(ink, Math.Max(1.5 * px, Math.Min(r.Width, r.Height) * 0.012),
            a.State == EqState.Tripped ? new DashStyle(new double[] { 4, 2.5 }, 0) : null, PenLineCap.Flat, PenLineJoin.Miter);
        var thin = new Pen(Pal.Ink2, Math.Max(0.8 * px, 0.4));
        var fine = new Pen(Pal.Ink3, Math.Max(0.7 * px, 0.3));
        IBrush fill = idle ? Pal.IvoryDim : Pal.Ivory;
        double x = r.X, y = r.Y, w = r.Width, h = r.Height;
        double d = a.Detail;

        switch (e.Type)
        {
            case EqType.Tower:
            case EqType.Stripper:
            case EqType.Reactor:
            {
                double skirt = Math.Min(w * 0.32, h * 0.07);
                var body = new Rect(x, y, w, h - skirt);
                double cap = Math.Min(w * 0.4, body.Height * 0.2);
                // skirt and base ring
                c.DrawGeometry(Pal.IvoryDeep, thin, Poly(true, new Point(x + w * 0.16, body.Bottom - cap * 0.5),
                    new Point(x + w * 0.84, body.Bottom - cap * 0.5), new Point(x + w * 0.92, r.Bottom), new Point(x + w * 0.08, r.Bottom)));
                c.DrawRectangle(fill, null, body, w / 2, cap);
                var straight = new Rect(x, y + cap, w, body.Height - 2 * cap);
                c.DrawRectangle(Pal.Shade, null, new Rect(x + w * 0.70, straight.Y, w * 0.24, straight.Height));
                c.DrawRectangle(Pal.Glint, null, new Rect(x + w * 0.10, straight.Y, w * 0.09, straight.Height));
                if (d > 0.05)
                {
                    using (c.PushOpacity(d))
                    {
                        if (e.Type == EqType.Reactor)
                        {
                            // catalyst beds with cross hatching
                            int beds = h > 420 ? 2 : 1;
                            for (int b = 0; b < beds; b++)
                            {
                                double by = straight.Y + straight.Height * (0.08 + b * 0.48);
                                var bed = new Rect(x + w * 0.1, by, w * 0.8, straight.Height * 0.38);
                                c.DrawRectangle(Pal.Shade, fine, bed);
                                double st = Math.Max(w * 0.12, 5 * px);
                                using (c.PushClip(bed))
                                    for (double s = -bed.Height; s < bed.Width; s += st)
                                    {
                                        c.DrawLine(fine, new Point(bed.X + s, bed.Bottom), new Point(bed.X + s + bed.Height, bed.Y));
                                        c.DrawLine(fine, new Point(bed.X + s, bed.Y), new Point(bed.X + s + bed.Height, bed.Bottom));
                                    }
                            }
                        }
                        else
                        {
                            // trays with alternating downcomers
                            int n = Math.Clamp((int)(straight.Height / Math.Max(w * 0.22, 9 * px)), 4, 40);
                            for (int i = 1; i < n; i++)
                            {
                                double ty = straight.Y + straight.Height * i / n;
                                bool left = i % 2 == 0;
                                c.DrawLine(fine, new Point(x + w * (left ? 0.03 : 0.2), ty), new Point(x + w * (left ? 0.8 : 0.97), ty));
                                double dx = x + w * (left ? 0.8 : 0.2);
                                c.DrawLine(fine, new Point(dx, ty), new Point(dx, ty + straight.Height / n * 0.6));
                            }
                        }
                    }
                }
                if (!double.IsNaN(a.Level))
                {
                    double lh = straight.Height * 0.16 * Math.Clamp(a.Level, 0, 1) / 0.5;
                    lh = Math.Min(lh, straight.Height * 0.3);
                    c.DrawRectangle(a.Liquid ?? Pal.BlueSoft, null, new Rect(x + w * 0.04, straight.Bottom - lh, w * 0.92, lh));
                }
                c.DrawRectangle(null, pen, body, w / 2, cap);
                if (e.Type != EqType.Reactor && h > 300)
                {
                    // platforms and ladder
                    foreach (double f in new[] { 0.3, 0.62 })
                    {
                        double py = y + body.Height * f;
                        c.DrawLine(pen, new Point(x - w * 0.14, py), new Point(x + w * 1.14, py));
                        c.DrawLine(thin, new Point(x - w * 0.14, py), new Point(x - w * 0.14, py - w * 0.12));
                        c.DrawLine(thin, new Point(x + w * 1.14, py), new Point(x + w * 1.14, py - w * 0.12));
                    }
                    c.DrawLine(thin, new Point(x + w * 1.07, y + body.Height * 0.3), new Point(x + w * 1.07, body.Bottom - cap));
                }
                else if (e.Type == EqType.Reactor)
                    c.DrawRectangle(null, thin, body.Deflate(Math.Max(2.5 * px, w * 0.03)), w / 2, cap);
                break;
            }
            case EqType.Regenerator:
            {
                var body = new Rect(x, y, w, h * 0.72);
                double cap = Math.Min(w * 0.38, body.Height * 0.25);
                c.DrawGeometry(fill, pen, Poly(true, new Point(x + w * 0.1, y + h * 0.64), new Point(x + w * 0.9, y + h * 0.64),
                    new Point(x + w * 0.6, y + h * 0.93), new Point(x + w * 0.4, y + h * 0.93)));
                c.DrawRectangle(fill, null, body, w / 2, cap);
                c.DrawRectangle(Pal.Shade, null, new Rect(x + w * 0.72, y + cap, w * 0.22, body.Height - 2 * cap));
                c.DrawRectangle(Pal.Glint, null, new Rect(x + w * 0.09, y + cap, w * 0.08, body.Height - 2 * cap));
                if (d > 0.05)
                    using (c.PushOpacity(d))
                    {
                        // dense bed and two cyclones
                        var bed = new Rect(x + w * 0.05, y + body.Height * 0.55, w * 0.9, body.Height * 0.3);
                        c.DrawRectangle(Pal.Shade, null, bed);
                        c.DrawLine(new Pen(Pal.Ink3, Math.Max(0.8 * px, 0.4), new DashStyle(new double[] { 4, 3 }, a.Time * 3 * a.Run)),
                            bed.TopLeft, bed.TopRight);
                        foreach (double f in new[] { 0.32, 0.68 })
                        {
                            double cx = x + w * f;
                            c.DrawGeometry(null, fine, Poly(true, new Point(cx - w * 0.09, y + cap * 0.8), new Point(cx + w * 0.09, y + cap * 0.8),
                                new Point(cx + w * 0.02, y + body.Height * 0.4), new Point(cx - w * 0.02, y + body.Height * 0.4)));
                            c.DrawLine(fine, new Point(cx, y + body.Height * 0.4), new Point(cx, y + body.Height * 0.58));
                        }
                    }
                c.DrawRectangle(null, pen, body, w / 2, cap);
                c.DrawLine(pen, new Point(x + w * 0.32, r.Bottom), new Point(x + w * 0.68, r.Bottom));
                c.DrawLine(thin, new Point(x + w * 0.4, y + h * 0.93), new Point(x + w * 0.4, r.Bottom));
                c.DrawLine(thin, new Point(x + w * 0.6, y + h * 0.93), new Point(x + w * 0.6, r.Bottom));
                break;
            }
            case EqType.Heater:
            {
                double cx = x + w / 2;
                var stack = new Rect(cx - w * 0.09, y, w * 0.18, h * 0.3);
                var conv = new Rect(x + w * 0.26, y + h * 0.3, w * 0.48, h * 0.14);
                var rad = new Rect(x, y + h * 0.54, w, h * 0.38);
                c.DrawRectangle(fill, pen, stack);
                c.DrawRectangle(Pal.Shade, null, new Rect(stack.X + stack.Width * 0.6, stack.Y, stack.Width * 0.4, stack.Height));
                c.DrawLine(thin, new Point(stack.X - w * 0.03, y + h * 0.02), new Point(stack.Right + w * 0.03, y + h * 0.02));
                c.DrawRectangle(fill, pen, conv);
                c.DrawGeometry(fill, pen, Poly(true, conv.BottomLeft, conv.BottomRight, rad.TopRight, rad.TopLeft));
                c.DrawRectangle(fill, pen, rad);
                c.DrawRectangle(Pal.Shade, null, new Rect(rad.X + rad.Width * 0.76, rad.Y, rad.Width * 0.24, rad.Height));
                c.DrawRectangle(Pal.Glint, null, new Rect(rad.X + rad.Width * 0.05, rad.Y, rad.Width * 0.06, rad.Height));
                if (d > 0.05)
                    using (c.PushOpacity(d))
                    {
                        int tubes = 9;
                        for (int i = 0; i < tubes; i++)
                        {
                            double tx = rad.X + rad.Width * (0.1 + 0.8 * i / (tubes - 1));
                            c.DrawLine(fine, new Point(tx, rad.Y + rad.Height * 0.1), new Point(tx, rad.Bottom - rad.Height * 0.22));
                        }
                        for (int i = 0; i < 5; i++)
                        {
                            double ty = conv.Y + conv.Height * (0.2 + 0.15 * i);
                            c.DrawLine(fine, new Point(conv.X + conv.Width * 0.08, ty), new Point(conv.Right - conv.Width * 0.08, ty));
                        }
                        // burners, with a flickering flame outline when firing
                        for (int i = 0; i < 4; i++)
                        {
                            double bx = rad.X + rad.Width * (0.2 + 0.2 * i);
                            c.DrawRectangle(Pal.IvoryDeep, fine, new Rect(bx - rad.Width * 0.03, rad.Bottom - rad.Height * 0.06, rad.Width * 0.06, rad.Height * 0.06));
                            if (a.Run > 0.2)
                            {
                                double fh = rad.Height * (0.13 + 0.03 * Math.Sin(a.Time * 9 + i * 1.7)) * a.Run;
                                c.DrawGeometry(Pal.BlueSoft, fine, Poly(true, new Point(bx - rad.Width * 0.025, rad.Bottom - rad.Height * 0.06),
                                    new Point(bx, rad.Bottom - rad.Height * 0.06 - fh), new Point(bx + rad.Width * 0.025, rad.Bottom - rad.Height * 0.06)));
                            }
                        }
                    }
                c.DrawLine(pen, new Point(x + w * 0.08, rad.Bottom), new Point(x + w * 0.08, r.Bottom));
                c.DrawLine(pen, new Point(x + w * 0.92, rad.Bottom), new Point(x + w * 0.92, r.Bottom));
                c.DrawLine(thin, new Point(x - w * 0.03, r.Bottom), new Point(x + w * 1.03, r.Bottom));
                break;
            }
            case EqType.Exchanger:
            {
                var shell = new Rect(x + w * 0.13, y + h * 0.2, w * 0.72, h * 0.52);
                var chan = new Rect(x, y + h * 0.13, w * 0.13, h * 0.66);
                var head = new Rect(x + w * 0.80, shell.Y, w * 0.20, shell.Height);
                c.DrawRectangle(fill, pen, head, head.Width * 0.6, head.Height / 2);
                c.DrawRectangle(fill, pen, shell);
                c.DrawRectangle(Pal.Shade, null, new Rect(shell.X, shell.Y + shell.Height * 0.7, shell.Width, shell.Height * 0.3));
                c.DrawRectangle(Pal.Glint, null, new Rect(shell.X, shell.Y + shell.Height * 0.1, shell.Width, shell.Height * 0.12));
                c.DrawRectangle(fill, pen, chan);
                if (d > 0.05)
                    using (c.PushOpacity(d))
                    {
                        for (int i = 1; i <= 4; i++)
                        {
                            double ty = shell.Y + shell.Height * i / 5;
                            c.DrawLine(fine, new Point(shell.X, ty), new Point(shell.Right - shell.Width * 0.04, ty));
                        }
                        for (int i = 1; i <= 5; i++)
                        {
                            double bx = shell.X + shell.Width * i / 6;
                            bool up = i % 2 == 0;
                            c.DrawLine(thin, new Point(bx, up ? shell.Y : shell.Y + shell.Height * 0.3),
                                new Point(bx, up ? shell.Y + shell.Height * 0.7 : shell.Bottom));
                        }
                        c.DrawLine(fine, new Point(chan.X, chan.Center.Y), new Point(chan.Right, chan.Center.Y));
                    }
                // nozzles and saddles
                c.DrawRectangle(fill, thin, new Rect(shell.X + shell.Width * 0.2, y + h * 0.06, w * 0.06, h * 0.14));
                c.DrawRectangle(fill, thin, new Rect(shell.X + shell.Width * 0.72, shell.Bottom, w * 0.06, h * 0.12));
                foreach (double f in new[] { 0.25, 0.7 })
                {
                    double sx = shell.X + shell.Width * f;
                    c.DrawGeometry(Pal.IvoryDeep, thin, Poly(true, new Point(sx - w * 0.04, shell.Bottom), new Point(sx + w * 0.04, shell.Bottom),
                        new Point(sx + w * 0.06, r.Bottom), new Point(sx - w * 0.06, r.Bottom)));
                }
                break;
            }
            case EqType.Drum:
            case EqType.Desalter:
            {
                var body = new Rect(x, y + h * 0.08, w, h * 0.7);
                double cap = Math.Min(body.Height * 0.42, w * 0.18);
                c.DrawRectangle(fill, null, body, cap, body.Height / 2);
                var straight = new Rect(x + cap, body.Y, w - 2 * cap, body.Height);
                if (!double.IsNaN(a.Level))
                {
                    double lh = straight.Height * Math.Clamp(a.Level, 0.02, 0.98);
                    c.DrawRectangle(a.Liquid ?? Pal.BlueSoft, null, new Rect(straight.X, straight.Bottom - lh, straight.Width, lh));
                    c.DrawLine(thin, new Point(straight.X, straight.Bottom - lh), new Point(straight.Right, straight.Bottom - lh));
                }
                c.DrawRectangle(Pal.Glint, null, new Rect(straight.X, body.Y + body.Height * 0.1, straight.Width, body.Height * 0.1));
                c.DrawRectangle(Pal.Shade, null, new Rect(straight.X, body.Y + body.Height * 0.78, straight.Width, body.Height * 0.22));
                if (d > 0.05 && e.Type == EqType.Desalter)
                    using (c.PushOpacity(d))
                    {
                        var grid = new Pen(Pal.Ink2, Math.Max(0.9 * px, 0.4), new DashStyle(new double[] { 5, 3 }, 0));
                        c.DrawLine(grid, new Point(straight.X, body.Y + body.Height * 0.36), new Point(straight.Right, body.Y + body.Height * 0.36));
                        c.DrawLine(grid, new Point(straight.X, body.Y + body.Height * 0.48), new Point(straight.Right, body.Y + body.Height * 0.48));
                        for (int i = 0; i < 3; i++)
                        {
                            double ix = straight.X + straight.Width * (0.2 + 0.3 * i);
                            c.DrawLine(thin, new Point(ix, y), new Point(ix, body.Y + body.Height * 0.36));
                            c.DrawRectangle(Pal.IvoryDeep, thin, new Rect(ix - w * 0.012, y, w * 0.024, h * 0.1));
                        }
                    }
                c.DrawRectangle(null, pen, body, cap, body.Height / 2);
                foreach (double f in new[] { 0.24, 0.76 })
                {
                    double sx = x + w * f;
                    c.DrawGeometry(Pal.IvoryDeep, thin, Poly(true, new Point(sx - w * 0.035, body.Bottom - body.Height * 0.04),
                        new Point(sx + w * 0.035, body.Bottom - body.Height * 0.04), new Point(sx + w * 0.05, r.Bottom), new Point(sx - w * 0.05, r.Bottom)));
                }
                break;
            }
            case EqType.Pump:
            {
                double dia = Math.Min(w, h) * 0.74;
                var ctr = new Point(x + w * 0.44, y + h * 0.48);
                c.DrawRectangle(fill, pen, new Rect(ctr.X, ctr.Y - dia / 2, w - (ctr.X - x) - w * 0.02, dia * 0.24));
                c.DrawGeometry(Pal.IvoryDeep, thin, Poly(true, new Point(ctr.X - dia * 0.3, ctr.Y + dia * 0.3), new Point(ctr.X + dia * 0.3, ctr.Y + dia * 0.3),
                    new Point(ctr.X + dia * 0.52, r.Bottom), new Point(ctr.X - dia * 0.52, r.Bottom)));
                c.DrawEllipse(fill, pen, ctr, dia / 2, dia / 2);
                double ang = a.Time * 5.5 * a.Run;
                for (int i = 0; i < 3; i++)
                {
                    double t = ang + i * Math.PI * 2 / 3;
                    c.DrawLine(a.Run > 0.2 ? pen : thin, ctr, new Point(ctr.X + Math.Cos(t) * dia * 0.36, ctr.Y + Math.Sin(t) * dia * 0.36));
                }
                c.DrawEllipse(a.Run > 0.2 ? Pal.Blue : Pal.Ink3, null, ctr, dia * 0.09, dia * 0.09);
                break;
            }
            case EqType.Compressor:
            {
                var skid = new Rect(x, y + h * 0.84, w, h * 0.09);
                var casing = Poly(true, new Point(x + w * 0.04, y + h * 0.2), new Point(x + w * 0.56, y + h * 0.06),
                    new Point(x + w * 0.56, y + h * 0.8), new Point(x + w * 0.04, y + h * 0.66));
                var driver = new Rect(x + w * 0.68, y + h * 0.26, w * 0.3, h * 0.42);
                c.DrawLine(pen, new Point(x + w * 0.56, y + h * 0.46), new Point(driver.X, y + h * 0.46));
                c.DrawGeometry(fill, pen, casing);
                c.DrawRectangle(fill, pen, driver);
                c.DrawRectangle(Pal.Shade, null, new Rect(driver.X, driver.Y + driver.Height * 0.7, driver.Width, driver.Height * 0.3));
                if (d > 0.05)
                    using (c.PushOpacity(d))
                        for (int i = 1; i <= 4; i++)
                        {
                            double sx = x + w * (0.04 + 0.52 * i / 5);
                            double top = y + h * (0.2 - 0.14 * i / 5), bot = y + h * (0.66 + 0.14 * i / 5);
                            c.DrawLine(fine, new Point(sx, top), new Point(sx, bot));
                        }
                var hub = new Point(x + w * 0.62, y + h * 0.46);
                double rr = h * 0.1, ang = a.Time * 7 * a.Run;
                c.DrawEllipse(Pal.Ivory, thin, hub, rr, rr);
                c.DrawLine(thin, new Point(hub.X - Math.Cos(ang) * rr, hub.Y - Math.Sin(ang) * rr), new Point(hub.X + Math.Cos(ang) * rr, hub.Y + Math.Sin(ang) * rr));
                c.DrawRectangle(Pal.IvoryDeep, thin, skid);
                c.DrawLine(thin, new Point(x + w * 0.12, y + h * 0.68), new Point(x + w * 0.12, skid.Y));
                c.DrawLine(thin, new Point(driver.Center.X, driver.Bottom), new Point(driver.Center.X, skid.Y));
                break;
            }
            case EqType.AirCooler:
            {
                var bundle = new Rect(x, y, w, h * 0.28);
                c.DrawRectangle(fill, pen, bundle);
                if (d > 0.05)
                    using (c.PushOpacity(d))
                    {
                        int n = Math.Clamp((int)(w / Math.Max(6 * px, w / 60)), 12, 60);
                        for (int i = 1; i < n; i++)
                            c.DrawLine(fine, new Point(x + w * i / n, bundle.Y + bundle.Height * 0.15), new Point(x + w * i / n, bundle.Bottom - bundle.Height * 0.15));
                    }
                int fans = Math.Max(2, (int)Math.Round(w / (h * 1.25)));
                for (int i = 0; i < fans; i++)
                {
                    double fx = x + w * (i + 0.5) / fans, bw = w / fans * 0.42;
                    c.DrawGeometry(Pal.IvoryDim, thin, Poly(true, new Point(fx - bw, bundle.Bottom), new Point(fx + bw, bundle.Bottom),
                        new Point(fx + bw * 0.7, y + h * 0.5), new Point(fx - bw * 0.7, y + h * 0.5)));
                    double sweep = Math.Cos(a.Time * 8 * a.Run + i) * bw * 0.68;
                    c.DrawEllipse(null, thin, new Point(fx, y + h * 0.56), bw * 0.7, h * 0.05);
                    c.DrawLine(pen, new Point(fx - sweep, y + h * 0.56), new Point(fx + sweep, y + h * 0.56));
                }
                c.DrawLine(pen, new Point(x + w * 0.04, bundle.Bottom), new Point(x + w * 0.04, r.Bottom));
                c.DrawLine(pen, new Point(x + w * 0.96, bundle.Bottom), new Point(x + w * 0.96, r.Bottom));
                c.DrawLine(thin, new Point(x + w * 0.04, y + h * 0.78), new Point(x + w * 0.96, y + h * 0.78));
                break;
            }
            case EqType.CoolingTower:
            {
                int cells = 3;
                var basin = new Rect(x, y + h * 0.86, w, h * 0.14);
                c.DrawRectangle(fill, pen, basin);
                c.DrawRectangle(Pal.BlueSoft, null, new Rect(basin.X, basin.Y + basin.Height * 0.3, basin.Width, basin.Height * 0.7));
                for (int i = 0; i < cells; i++)
                {
                    var cell = new Rect(x + w * i / cells, y + h * 0.3, w / cells, h * 0.56);
                    c.DrawRectangle(fill, pen, cell);
                    c.DrawRectangle(Pal.Shade, null, new Rect(cell.X + cell.Width * 0.8, cell.Y, cell.Width * 0.2, cell.Height));
                    int lou = 7;
                    for (int k = 1; k < lou; k++)
                    {
                        double ly = cell.Y + cell.Height * k / lou;
                        c.DrawLine(fine, new Point(cell.X + cell.Width * 0.08, ly), new Point(cell.Right - cell.Width * 0.08, ly + cell.Height * 0.04));
                    }
                    double fx = cell.Center.X, fw = cell.Width * 0.3;
                    c.DrawGeometry(fill, pen, Poly(true, new Point(fx - fw, cell.Y), new Point(fx - fw * 0.78, y + h * 0.04),
                        new Point(fx + fw * 0.78, y + h * 0.04), new Point(fx + fw, cell.Y)));
                    double run = i == 2 && a.Aux > 0.5 ? 0 : a.Run;
                    double sweep = Math.Cos(a.Time * 6 * run + i * 1.3) * fw * 0.7;
                    c.DrawEllipse(null, thin, new Point(fx, y + h * 0.06), fw * 0.78, h * 0.035);
                    c.DrawLine(pen, new Point(fx - sweep, y + h * 0.06), new Point(fx + sweep, y + h * 0.06));
                    if (d > 0.3 && run > 0.2)
                    {
                        // falling water inside the fill
                        var drip = new Pen(Pal.Blue, Math.Max(0.9 * px, 0.4), new DashStyle(new double[] { 2, 5 }, -a.Time * 9));
                        for (int k = 1; k <= 3; k++)
                            c.DrawLine(drip, new Point(cell.X + cell.Width * k / 4, cell.Y + cell.Height * 0.55), new Point(cell.X + cell.Width * k / 4, cell.Bottom));
                    }
                }
                break;
            }
            case EqType.Tank:
            {
                double roof = h * 0.07, found = h * 0.035;
                var shell = new Rect(x, y + roof, w, h - roof - found);
                c.DrawRectangle(Pal.IvoryDeep, thin, new Rect(x - w * 0.03, shell.Bottom, w * 1.06, found));
                c.DrawRectangle(fill, null, shell);
                double lvl = double.IsNaN(a.Level) ? 0 : Math.Clamp(a.Level, 0, 1);
                double cut = a.Section ? 1.0 : 0.62;
                var liquid = new Rect(shell.X, shell.Bottom - shell.Height * lvl, shell.Width * cut, shell.Height * lvl);
                if (!double.IsNaN(a.Level))
                {
                    c.DrawRectangle(a.Liquid ?? Pal.BlueSoft, null, liquid);
                    c.DrawRectangle(Pal.Glint, null, new Rect(liquid.X, liquid.Y, liquid.Width, Math.Min(liquid.Height, shell.Height * 0.012)));
                    // floating roof with a faint moving surface line
                    var roofPen = new Pen(Pal.Ink, Math.Max(2.2 * px, w * 0.014));
                    c.DrawLine(roofPen, new Point(liquid.X + w * 0.02, liquid.Y), new Point(liquid.Right - w * 0.02, liquid.Y));
                    c.DrawLine(new Pen(Pal.Ink2, Math.Max(0.9 * px, 0.4), new DashStyle(new double[] { 6, 5 }, a.Time * 2.2)),
                        new Point(liquid.X, liquid.Y + shell.Height * 0.03), new Point(liquid.Right, liquid.Y + shell.Height * 0.03));
                }
                if (!a.Section)
                {
                    // the uncut part of the shell: strakes, shading and a spiral stair
                    var ext = new Rect(shell.X + shell.Width * cut, shell.Y, shell.Width * (1 - cut), shell.Height);
                    c.DrawRectangle(fill, null, ext);
                    c.DrawRectangle(Pal.Shade, null, new Rect(ext.X + ext.Width * 0.45, ext.Y, ext.Width * 0.55, ext.Height));
                    for (int i = 1; i < 6; i++)
                        c.DrawLine(fine, new Point(ext.X, ext.Y + ext.Height * i / 6), new Point(ext.Right, ext.Y + ext.Height * i / 6));
                    c.DrawLine(thin, new Point(ext.X + ext.Width * 0.1, ext.Bottom), new Point(ext.Right, ext.Y + ext.Height * 0.12));
                    // break line between section and elevation
                    var pts = new Point[9];
                    for (int i = 0; i < 9; i++)
                        pts[i] = new Point(ext.X + (i % 2 == 0 ? -1 : 1) * w * 0.012, shell.Y + shell.Height * i / 8);
                    c.DrawGeometry(null, thin, Poly(false, pts));
                }
                if (d > 0.05)
                    using (c.PushOpacity(d))
                        for (int i = 0; i <= 10; i++)
                        {
                            double ty = shell.Bottom - shell.Height * i / 10;
                            c.DrawLine(i % 5 == 0 ? thin : fine, new Point(shell.X, ty), new Point(shell.X + w * (i % 5 == 0 ? 0.07 : 0.04), ty));
                        }
                c.DrawRectangle(null, pen, shell);
                c.DrawGeometry(fill, pen, Poly(true, shell.TopLeft, new Point(x + w / 2, y), shell.TopRight));
                break;
            }
            case EqType.Sphere:
            {
                double rad = Math.Min(w, h * 0.86) / 2;
                var ctr = new Point(x + w / 2, y + rad);
                foreach (double f in new[] { -0.62, -0.22, 0.22, 0.62 })
                    c.DrawLine(pen, new Point(ctr.X + rad * f, ctr.Y + rad * Math.Sqrt(1 - f * f) * 0.9), new Point(ctr.X + rad * f, r.Bottom));
                c.DrawLine(thin, new Point(ctr.X - rad * 0.8, r.Bottom), new Point(ctr.X + rad * 0.8, r.Bottom));
                c.DrawEllipse(fill, null, ctr, rad, rad);
                if (!double.IsNaN(a.Level))
                {
                    double lvl = Math.Clamp(a.Level, 0, 1);
                    using (c.PushGeometryClip(new EllipseGeometry(new Rect(ctr.X - rad, ctr.Y - rad, rad * 2, rad * 2))))
                    {
                        double top = ctr.Y + rad - 2 * rad * lvl;
                        c.DrawRectangle(a.Liquid ?? Pal.BlueSoft, null, new Rect(ctr.X - rad, top, rad * 2, 2 * rad * lvl));
                        c.DrawLine(thin, new Point(ctr.X - rad, top), new Point(ctr.X + rad, top));
                        c.DrawRectangle(Pal.Shade, null, new Rect(ctr.X + rad * 0.45, ctr.Y - rad, rad * 0.55, rad * 2));
                        c.DrawRectangle(Pal.Glint, null, new Rect(ctr.X - rad * 0.7, ctr.Y - rad, rad * 0.16, rad * 2));
                    }
                }
                c.DrawEllipse(null, pen, ctr, rad, rad);
                c.DrawEllipse(null, fine, ctr, rad, rad * 0.16);
                break;
            }
            case EqType.Flare:
            {
                double cx = x + w / 2, sw = w * 0.2, tip = y + h * 0.1;
                c.DrawLine(fine, new Point(cx, y + h * 0.3), new Point(x - w * 0.5, r.Bottom));
                c.DrawLine(fine, new Point(cx, y + h * 0.3), new Point(x + w * 1.5, r.Bottom));
                c.DrawRectangle(fill, pen, new Rect(cx - sw / 2, tip, sw, r.Bottom - tip));
                c.DrawRectangle(Pal.Shade, null, new Rect(cx + sw * 0.1, tip, sw * 0.4, r.Bottom - tip));
                c.DrawRectangle(Pal.IvoryDeep, pen, new Rect(cx - sw * 0.9, tip - h * 0.012, sw * 1.8, h * 0.035));
                foreach (double f in new[] { 0.35, 0.62 })
                    c.DrawLine(pen, new Point(cx - sw * 1.3, y + h * f), new Point(cx + sw * 1.3, y + h * f));
                double inten = Math.Clamp(a.Aux, 0, 1);
                double fh = h * (0.03 + 0.085 * inten) * (1 + 0.12 * Math.Sin(a.Time * 11));
                double fw = sw * (0.5 + 0.9 * inten);
                double lean = sw * 0.5 * Math.Sin(a.Time * 3.1);
                c.DrawGeometry(inten > 0.35 ? Pal.AmberWash : Pal.BlueSoft, thin, Poly(true, new Point(cx - fw, tip - h * 0.012),
                    new Point(cx - fw * 0.5 + lean * 0.4, tip - fh * 0.55), new Point(cx + lean, tip - fh),
                    new Point(cx + fw * 0.6 + lean * 0.4, tip - fh * 0.5), new Point(cx + fw, tip - h * 0.012)));
                c.DrawLine(thin, new Point(x - w * 0.6, r.Bottom), new Point(x + w * 1.6, r.Bottom));
                break;
            }
            case EqType.Boiler:
            {
                var box = new Rect(x, y + h * 0.27, w * 0.8, h * 0.66);
                var drum = new Rect(x + w * 0.1, y + h * 0.07, w * 0.6, h * 0.2);
                var stack = new Rect(x + w * 0.85, y, w * 0.13, h * 0.93);
                c.DrawRectangle(fill, pen, stack);
                c.DrawRectangle(Pal.Shade, null, new Rect(stack.X + stack.Width * 0.55, stack.Y, stack.Width * 0.45, stack.Height));
                c.DrawLine(pen, new Point(box.Right, y + h * 0.75), new Point(stack.X, y + h * 0.75));
                c.DrawRectangle(fill, pen, box);
                c.DrawRectangle(Pal.Shade, null, new Rect(box.X + box.Width * 0.78, box.Y, box.Width * 0.22, box.Height));
                c.DrawRectangle(fill, pen, drum, drum.Height * 0.5, drum.Height / 2);
                if (!double.IsNaN(a.Level))
                    c.DrawRectangle(Pal.BlueSoft, null, new Rect(drum.X + drum.Height * 0.5, drum.Bottom - drum.Height * a.Level * 0.9, drum.Width - drum.Height, drum.Height * a.Level * 0.9 - drum.Height * 0.06));
                if (d > 0.05)
                    using (c.PushOpacity(d))
                    {
                        for (int i = 0; i < 8; i++)
                        {
                            double tx = box.X + box.Width * (0.2 + 0.07 * i);
                            c.DrawLine(fine, new Point(tx, drum.Bottom), new Point(tx, box.Bottom - box.Height * 0.12));
                        }
                        c.DrawRectangle(Pal.IvoryDeep, thin, new Rect(x - w * 0.05, box.Y + box.Height * 0.55, w * 0.1, box.Height * 0.22));
                        if (a.Run > 0.2)
                        {
                            double fl = box.Width * (0.14 + 0.02 * Math.Sin(a.Time * 10));
                            c.DrawGeometry(Pal.BlueSoft, fine, Poly(true, new Point(box.X + box.Width * 0.03, box.Y + box.Height * 0.6),
                                new Point(box.X + box.Width * 0.03 + fl, box.Y + box.Height * 0.66), new Point(box.X + box.Width * 0.03, box.Y + box.Height * 0.72)));
                        }
                    }
                c.DrawLine(thin, new Point(x - w * 0.03, r.Bottom), new Point(x + w * 1.03, r.Bottom));
                c.DrawLine(pen, new Point(box.X + box.Width * 0.1, box.Bottom), new Point(box.X + box.Width * 0.1, r.Bottom));
                c.DrawLine(pen, new Point(box.X + box.Width * 0.9, box.Bottom), new Point(box.X + box.Width * 0.9, r.Bottom));
                break;
            }
            case EqType.Ejector:
            {
                c.DrawGeometry(fill, pen, Poly(true, new Point(x, y + h * 0.28), new Point(x + w * 0.24, y + h * 0.28),
                    new Point(x + w * 0.42, y + h * 0.43), new Point(x + w, y + h * 0.2), new Point(x + w, y + h * 0.8),
                    new Point(x + w * 0.42, y + h * 0.57), new Point(x + w * 0.24, y + h * 0.72), new Point(x, y + h * 0.72)));
                c.DrawRectangle(fill, thin, new Rect(x + w * 0.1, y, w * 0.08, h * 0.28));
                if (d > 0.05)
                    using (c.PushOpacity(d))
                        c.DrawLine(new Pen(Pal.Ink3, Math.Max(0.8 * px, 0.4), new DashStyle(new double[] { 3, 3 }, -a.Time * 8 * a.Run)),
                            new Point(x + w * 0.05, y + h * 0.5), new Point(x + w * 0.95, y + h * 0.5));
                break;
            }
        }

        if (a.State == EqState.Maintenance)
        {
            // hatch over an item that is out of service
            var hp = new Pen(Pal.Ink2, Math.Max(0.9 * px, 0.4));
            double st = Math.Max(9 * px, Math.Min(w, h) * 0.12);
            using (c.PushClip(r))
            using (c.PushOpacity(0.55))
                for (double s = -h; s < w; s += st)
                    c.DrawLine(hp, new Point(x + s, r.Bottom), new Point(x + s + h, y));
        }
    }
}
