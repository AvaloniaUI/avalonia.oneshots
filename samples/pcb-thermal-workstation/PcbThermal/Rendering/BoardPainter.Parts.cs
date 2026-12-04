using System;
using Avalonia;
using Avalonia.Media;
using PcbThermal.Models;

namespace PcbThermal.Rendering;

public sealed partial class BoardPainter
{
    private const uint Epoxy = 0xFF24272B, EpoxyTop = 0xFF2E3237, EpoxyEdge = 0xFF141619, Ink = 0xFFAEB5BD;
    private const uint Lead = 0xFFC5CAD0, LeadHi = 0xFFEEF1F4, LeadDark = 0xFF8B939C;
    private const uint Steel = 0xFFC6CBD0, SteelEdge = 0xFF8E969E, SteelInk = 0xFF59626C;

    private static void R(DrawingContext ctx, uint color, double x, double y, double w, double h, double radius = 0)
        => ctx.DrawRectangle(Theme.B(color), null, new Rect(x, y, w, h), radius, radius);

    private static void R(DrawingContext ctx, Color color, double x, double y, double w, double h, double radius = 0)
        => ctx.DrawRectangle(Theme.B(color), null, new Rect(x, y, w, h), radius, radius);

    private static void C(DrawingContext ctx, uint color, double x, double y, double r)
        => ctx.DrawEllipse(Theme.B(color), null, new Point(x, y), r, r);

    /// <summary>Rectangle along a pin: from <paramref name="inward"/> behind the lead tip to <paramref name="outward"/> beyond it.</summary>
    private static Rect PinRect(Footprint.Pin p, double inward, double outward, double width)
    {
        if (p.Dx != 0)
        {
            double a = p.X - p.Dx * inward, b = p.X + p.Dx * outward;
            return new Rect(Math.Min(a, b), p.Y - width / 2, Math.Abs(b - a), width);
        }
        double c = p.Y - p.Dy * inward, e = p.Y + p.Dy * outward;
        return new Rect(p.X - width / 2, Math.Min(c, e), width, Math.Abs(e - c));
    }

    private static void Shadow(DrawingContext ctx, PcbComponent c, double w, double h, double radius = 0.15)
    {
        double k = Math.Min(0.55, 0.07 + 0.075 * c.BodyHeight);
        var (sx, sy) = Footprint.Rotate(0.6 * k, k, 360 - c.Rotation);
        ctx.DrawRectangle(Theme.B(Color.FromArgb(78, 6, 10, 16)), null, new Rect(-w / 2 + sx, -h / 2 + sy, w, h), radius, radius);
    }

    private static void Body(DrawingContext ctx, double w, double h, double radius = 0.12)
    {
        R(ctx, EpoxyEdge, -w / 2, -h / 2, w, h, radius);
        double i = Math.Min(0.22, Math.Min(w, h) * 0.07);
        R(ctx, Epoxy, -w / 2 + i * 0.4, -h / 2 + i * 0.4, w - i * 0.8, h - i * 0.8, radius);
        R(ctx, EpoxyTop, -w / 2 + i, -h / 2 + i, w - 2 * i, h - 2 * i, radius * 0.6);
    }

    private static void Marking(DrawingContext ctx, PcbComponent c, double w, double h, uint color = Ink, double scale = 1, double dy = 0)
    {
        if (string.IsNullOrEmpty(c.Marking)) return;
        var lines = c.Marking.Split('\n');
        int longest = 1;
        foreach (var l in lines) longest = Math.Max(longest, l.Length);
        double size = Math.Min(Math.Min(w * 1.75 / longest, h * 0.62 / lines.Length), 1.5) * scale;
        if (size < 0.3) return;
        var col = Color.FromUInt32(color);
        for (int i = 0; i < lines.Length; i++)
            Theme.BoardText(ctx, lines[i], 0, dy + (i - (lines.Length - 1) / 2.0) * size * 1.05, size, col, i == 0 ? Theme.LabelBold : Theme.Label);
    }

    private void Pads(DrawingContext ctx, double w, double h, double beyond, double padW, double padH)
    {
        R(ctx, _pad, -w / 2 - beyond, -padH / 2, padW, padH, 0.06);
        R(ctx, _pad, w / 2 + beyond - padW, -padH / 2, padW, padH, 0.06);
    }

    private void SilkCorners(DrawingContext ctx, double w, double h)
    {
        var pen = Theme.P(_silk, 0.12, 1);
        double o = 0.28, l = Math.Min(0.9, w * 0.14);
        double x = w / 2 + o, y = h / 2 + o;
        for (int sx = -1; sx <= 1; sx += 2)
        for (int sy = -1; sy <= 1; sy += 2)
        {
            ctx.DrawLine(pen, new Point(sx * x, sy * y), new Point(sx * (x - l), sy * y));
            ctx.DrawLine(pen, new Point(sx * x, sy * y), new Point(sx * x, sy * (y - l)));
        }
        ctx.DrawEllipse(Theme.B(_silk), null, new Point(-x - 0.1, -y - 0.1), 0.2, 0.2);
    }

    private void DrawPart(DrawingContext ctx, PcbComponent c)
    {
        double w = c.W, h = c.H;
        using var _ = ctx.PushTransform(Matrix.CreateRotation(c.Rotation * Math.PI / 180) * Matrix.CreateTranslation(c.X, c.Y));
        switch (c.Style)
        {
            case PackageStyle.Qfp:
            case PackageStyle.Qfn:
            {
                bool qfp = c.Style == PackageStyle.Qfp;
                double lead = qfp ? Footprint.QfpLead : 0;
                double bw = w - 2 * lead - (qfp ? 0 : 0.1), bh = h - 2 * lead - (qfp ? 0 : 0.1);
                var pins = Footprint.Pins(c);
                foreach (var p in pins)
                    ctx.DrawRectangle(Theme.B(_pad), null, qfp ? PinRect(p, lead + 0.1, 0.22, p.Width + 0.1) : PinRect(p, 0.5, 0.2, p.Width + 0.06));
                Shadow(ctx, c, bw, bh);
                if (qfp)
                    foreach (var p in pins)
                    {
                        ctx.DrawRectangle(Theme.B(Lead), null, PinRect(p, lead + 0.05, 0, p.Width));
                        ctx.DrawRectangle(Theme.B(LeadHi), null, PinRect(p, lead * 0.55, -lead * 0.2, p.Width * 0.5));
                    }
                Body(ctx, bw, bh, qfp ? 0.3 : 0.1);
                C(ctx, 0xFF40454C, -bw / 2 + Math.Min(0.8, bw * 0.13), -bh / 2 + Math.Min(0.8, bh * 0.13), Math.Min(0.34, bw * 0.055));
                Marking(ctx, c, bw * 0.8, bh * 0.8);
                if (bw >= 4.5) SilkCorners(ctx, w, h);
                break;
            }
            case PackageStyle.Soic:
            case PackageStyle.Sot23:
            {
                double lead = c.Style == PackageStyle.Soic ? Footprint.SoicLead : Footprint.SotLead;
                double bw = w - 2 * lead;
                var pins = Footprint.Pins(c);
                foreach (var p in pins) ctx.DrawRectangle(Theme.B(_pad), null, PinRect(p, lead * 0.9, 0.2, p.Width + 0.14));
                Shadow(ctx, c, bw, h);
                foreach (var p in pins)
                {
                    ctx.DrawRectangle(Theme.B(Lead), null, PinRect(p, lead + 0.05, 0, p.Width));
                    ctx.DrawRectangle(Theme.B(LeadHi), null, PinRect(p, lead * 0.6, -lead * 0.25, p.Width * 0.5));
                }
                Body(ctx, bw, h);
                if (c.Style == PackageStyle.Soic)
                {
                    C(ctx, 0xFF3D4249, -bw / 2 + 0.6, -h / 2 + 0.6, 0.24);
                    Marking(ctx, c, bw * 0.84, h * 0.6, Ink, 1, 0.2);
                }
                else Marking(ctx, c, bw * 0.9, h * 0.5);
                break;
            }
            case PackageStyle.Bga:
            {
                Shadow(ctx, c, w, h);
                R(ctx, 0xFF1F2C27, -w / 2, -h / 2, w, h, 0.2);
                ctx.DrawRectangle(null, Theme.P(0xFF3A4A43, 0.08), new Rect(-w / 2 + 0.2, -h / 2 + 0.2, w - 0.4, h - 0.4));
                Body(ctx, w - 0.9, h - 0.9, 0.15);
                C(ctx, 0xFFCFA94E, -w / 2 + 0.95, -h / 2 + 0.95, 0.2);
                Marking(ctx, c, (w - 0.9) * 0.78, (h - 0.9) * 0.6);
                SilkCorners(ctx, w, h);
                break;
            }
            case PackageStyle.BgaLidded:
            {
                Shadow(ctx, c, w, h);
                R(ctx, 0xFF24382F, -w / 2, -h / 2, w, h, 0.25);
                ctx.DrawRectangle(null, Theme.P(0xFF3F5A4C, 0.08), new Rect(-w / 2 + 0.2, -h / 2 + 0.2, w - 0.4, h - 0.4));
                for (double t = -w / 2 + 1.6; t < w / 2 - 1.4; t += 1.15)
                {
                    R(ctx, 0xFFB79A6E, t, -h / 2 + 0.38, 0.6, 0.32);
                    R(ctx, 0xFFB79A6E, t, h / 2 - 0.7, 0.6, 0.32);
                }
                double lw = w - 2.4, lh = h - 2.4;
                R(ctx, 0x50060A10, -lw / 2 + 0.2, -lh / 2 + 0.3, lw, lh, 0.5);
                R(ctx, 0xFFAAB1B8, -lw / 2, -lh / 2, lw, lh, 0.5);
                R(ctx, Steel, -lw / 2 + 0.12, -lh / 2 + 0.12, lw - 0.24, lh - 0.24, 0.42);
                R(ctx, 0xFFD3D7DB, -lw / 2 + 0.75, -lh / 2 + 0.75, lw - 1.5, lh - 1.5, 0.3);
                var brush = Theme.P(0x16000000, 0.05);
                for (double y = -lh / 2 + 1.0; y < lh / 2 - 0.9; y += 0.32)
                    ctx.DrawLine(brush, new Point(-lw / 2 + 0.9, y), new Point(lw / 2 - 0.9, y));
                Marking(ctx, c, lw * 0.72, lh * 0.5, SteelInk);
                C(ctx, SteelEdge, -lw / 2 + 1.25, -lh / 2 + 1.25, 0.22);
                SilkCorners(ctx, w, h);
                break;
            }
            case PackageStyle.Sot223:
            {
                double bh = 3.5;
                R(ctx, _pad, -1.65, -h / 2 - 0.15, 3.3, 1.9, 0.08);
                for (int i = -1; i <= 1; i++) R(ctx, _pad, i * 2.3 - 0.5, h / 2 - 1.5, 1.0, 1.65, 0.08);
                Shadow(ctx, c, w - 0.5, bh);
                R(ctx, Lead, -1.5, -h / 2, 3.0, 1.7);
                R(ctx, LeadHi, -1.5, -h / 2 + 0.2, 3.0, 0.35);
                for (int i = -1; i <= 1; i++)
                {
                    R(ctx, Lead, i * 2.3 - 0.36, bh / 2 - 0.1, 0.72, h / 2 - bh / 2 + 0.05);
                    R(ctx, LeadHi, i * 2.3 - 0.18, bh / 2 + 0.3, 0.36, 0.5);
                }
                Body(ctx, w - 0.5, bh);
                Marking(ctx, c, (w - 0.5) * 0.8, bh * 0.75);
                break;
            }
            case PackageStyle.Dpak:
            {
                double x0 = -w / 2;
                R(ctx, _pad, x0 - 0.15, -h / 2 - 0.2, 6.9, h + 0.4, 0.1);
                R(ctx, _pad, w / 2 - 2.1, -2.28 - 0.6, 2.25, 1.2, 0.08);
                R(ctx, _pad, w / 2 - 2.1, 2.28 - 0.6, 2.25, 1.2, 0.08);
                R(ctx, 0x4E060A10, x0 + 1.3, -h / 2 + 0.35, 6.1, h, 0.15);
                R(ctx, Lead, x0, -2.7, 1.3, 5.4, 0.1);
                R(ctx, LeadHi, x0 + 0.2, -2.5, 0.35, 5.0);
                R(ctx, LeadDark, x0 + 0.95, -2.7, 0.2, 5.4);
                for (int s = -1; s <= 1; s += 2)
                {
                    R(ctx, Lead, 2.1, s * 2.28 - 0.4, w / 2 - 2.15, 0.8);
                    R(ctx, LeadHi, 2.6, s * 2.28 - 0.2, 1.4, 0.3);
                }
                R(ctx, Lead, 2.1, -0.4, 0.75, 0.8);
                using (ctx.PushTransform(Matrix.CreateTranslation(x0 + 1.05 + 3.05, 0)))
                {
                    Body(ctx, 6.1, h, 0.2);
                    C(ctx, 0xFF3D4249, -2.3, -2.5, 0.3);
                    Marking(ctx, c, 6.1 * 0.8, h * 0.62);
                }
                break;
            }
            case PackageStyle.ChipResistor:
            case PackageStyle.ChipCapacitor:
            {
                bool res = c.Style == PackageStyle.ChipResistor;
                double t = Math.Max(0.16, w * 0.2);
                Pads(ctx, w, h, 0.13, t + 0.22, h + 0.16);
                Shadow(ctx, c, w, h, 0.04);
                uint body = res ? 0xFFDAD9D2 : c.Kind == ComponentKind.Inductor ? 0xFF4A4D52 : 0xFFB79A6E;
                R(ctx, body, -w / 2, -h / 2, w, h, 0.04);
                if (res) R(ctx, 0xFF1D1F22, -w / 2 + t * 0.8, -h / 2 + h * 0.06, w - 1.6 * t, h * 0.88);
                else R(ctx, c.Kind == ComponentKind.Inductor ? 0xFF575B61 : 0xFFC7AB80, -w / 2 + t, -h / 2 + h * 0.14, w - 2 * t, h * 0.3);
                R(ctx, Lead, -w / 2, -h / 2, t, h, 0.04);
                R(ctx, Lead, w / 2 - t, -h / 2, t, h, 0.04);
                R(ctx, LeadHi, -w / 2 + t * 0.2, -h / 2 + h * 0.15, t * 0.35, h * 0.7);
                R(ctx, LeadHi, w / 2 - t * 0.8, -h / 2 + h * 0.15, t * 0.35, h * 0.7);
                if (res && w >= 1.5)
                    Theme.BoardText(ctx, ResistorCode(c.Marking), 0, 0, Math.Min(h * 0.62, 1.5), Color.FromUInt32(0xFFE6E8EA), Theme.Label);
                break;
            }
            case PackageStyle.Electrolytic:
            {
                double s = Math.Min(w, h), rad = s * 0.46;
                R(ctx, _pad, -w / 2 - 0.55, -s * 0.17, 1.5, s * 0.34, 0.08);
                R(ctx, _pad, w / 2 - 0.95, -s * 0.17, 1.5, s * 0.34, 0.08);
                Shadow(ctx, c, w, h, 0.5);
                R(ctx, 0xFF1B1D20, -w / 2, -h / 2, w, h, 0.55);
                C(ctx, 0xFF9DA5AD, 0, 0, rad);
                C(ctx, Steel, 0, 0, rad * 0.955);
                using (ctx.PushGeometryClip(new EllipseGeometry(new Rect(-rad * 0.955, -rad * 0.955, rad * 1.91, rad * 1.91))))
                    R(ctx, 0xFF22252A, -rad, -rad, rad * 0.62, rad * 2);
                ctx.DrawEllipse(null, Theme.P(0x38000000, 0.05), new Point(0, 0), rad * 0.72, rad * 0.72);
                ctx.DrawEllipse(null, Theme.P(0x50FFFFFF, 0.06), new Point(0, 0), rad * 0.9, rad * 0.9);
                using (ctx.PushTransform(Matrix.CreateTranslation(rad * 0.22, 0)))
                    Marking(ctx, c, rad * 0.95, rad * 1.0, 0xFF2B3138);
                break;
            }
            case PackageStyle.Tantalum:
            {
                Pads(ctx, w, h, 0.2, w * 0.3, h * 0.82);
                Shadow(ctx, c, w, h * 0.94);
                R(ctx, Lead, -w / 2, -h * 0.3, w, h * 0.6, 0.05);
                R(ctx, 0xFFC79530, -w / 2 + 0.12, -h * 0.47, w - 0.24, h * 0.94, 0.12);
                R(ctx, 0xFFD9A744, -w / 2 + 0.24, -h * 0.47 + 0.12, w - 0.48, h * 0.94 - 0.24, 0.1);
                R(ctx, 0xFF7D4F18, -w / 2 + w * 0.13, -h * 0.47, w * 0.1, h * 0.94);
                using (ctx.PushTransform(Matrix.CreateTranslation(w * 0.1, 0)))
                    Marking(ctx, c, w * 0.5, h * 0.6, 0xFF4B3310);
                break;
            }
            case PackageStyle.PowerInductor:
            {
                Pads(ctx, w, h, 0.28, 0.9, h * 0.62);
                Shadow(ctx, c, w, h, w * 0.1);
                R(ctx, 0xFF2B2E32, -w / 2, -h / 2, w, h, w * 0.1);
                R(ctx, 0xFF3B3F44, -w / 2 + 0.1, -h / 2 + 0.1, w - 0.2, h - 0.2, w * 0.09);
                R(ctx, 0xFF474B51, -w * 0.36, -h * 0.36, w * 0.72, h * 0.72, w * 0.07);
                ctx.DrawEllipse(null, Theme.P(0x30000000, 0.07), new Point(0, 0), w * 0.3, h * 0.3);
                Marking(ctx, c, w * 0.5, h * 0.5, 0xFFC9CED4);
                break;
            }
            case PackageStyle.Led:
            {
                Pads(ctx, w, h, 0.12, 0.5, h + 0.14);
                R(ctx, 0xFFE9E6DA, -w / 2, -h / 2, w, h, 0.05);
                R(ctx, Lead, -w / 2, -h / 2, w * 0.18, h);
                R(ctx, Lead, w / 2 - w * 0.18, -h / 2, w * 0.18, h);
                uint lens = (c.Index % 3) switch { 0 => 0xFF58B878u, 1 => 0xFFE3A63Cu, _ => 0xFFD65246u };
                R(ctx, lens, -w * 0.22, -h * 0.36, w * 0.44, h * 0.72, h * 0.3);
                R(ctx, 0x70FFFFFF, -w * 0.14, -h * 0.26, w * 0.14, h * 0.2, h * 0.1);
                break;
            }
            case PackageStyle.Diode:
            {
                Pads(ctx, w, h, 0.22, w * 0.24, h * 0.7);
                Shadow(ctx, c, w * 0.64, h);
                R(ctx, Lead, -w / 2, -h * 0.28, w, h * 0.56, 0.05);
                R(ctx, LeadHi, -w / 2 + 0.08, -h * 0.14, w - 0.16, h * 0.14);
                using (ctx.PushTransform(Matrix.CreateTranslation(0, 0)))
                    Body(ctx, w * 0.64, h, 0.1);
                R(ctx, 0xFFB8BEC5, -w * 0.32 + w * 0.07, -h / 2 + 0.06, w * 0.075, h - 0.12);
                break;
            }
            case PackageStyle.Crystal:
            {
                Shadow(ctx, c, w, h);
                R(ctx, 0xFFB5A67C, -w / 2, -h / 2, w, h, 0.14);
                R(ctx, _pad, -w / 2 - 0.08, -h / 2 + 0.1, 0.3, h - 0.2);
                R(ctx, _pad, w / 2 - 0.22, -h / 2 + 0.1, 0.3, h - 0.2);
                R(ctx, SteelEdge, -w / 2 + 0.14, -h / 2 + 0.14, w - 0.28, h - 0.28, 0.16);
                R(ctx, 0xFFD0D4D8, -w / 2 + 0.22, -h / 2 + 0.22, w - 0.44, h - 0.44, 0.12);
                Marking(ctx, c, w * 0.62, h * 0.62, SteelInk);
                break;
            }
            case PackageStyle.Header:
            {
                int rows = h > 2.0 ? 2 : 1, cols = Math.Max(1, c.Pins / rows);
                double px = w / cols, py = h / rows, side = Math.Min(px, py) * 0.34;
                Shadow(ctx, c, w, h, 0.1);
                R(ctx, 0xFF121315, -w / 2, -h / 2, w, h, 0.12);
                R(ctx, 0xFF1F2124, -w / 2 + 0.08, -h / 2 + 0.08, w - 0.16, h - 0.16, 0.1);
                for (int r = 0; r < rows; r++)
                for (int i = 0; i < cols; i++)
                {
                    double x = -w / 2 + (i + 0.5) * px, y = -h / 2 + (r + 0.5) * py;
                    R(ctx, 0xFF0A0B0C, x - side, y - side, side * 2, side * 2, side * 0.3);
                    R(ctx, 0xFFC9A63C, x - side * 0.62, y - side * 0.62, side * 1.24, side * 1.24);
                    R(ctx, 0xFFF4E19A, x - side * 0.3, y - side * 0.42, side * 0.5, side * 0.5);
                }
                break;
            }
            case PackageStyle.UsbC:
            {
                for (int i = 0; i < 12; i++) R(ctx, _pad, -2.75 + i * 0.5 - 0.14, -h / 2 - 0.3, 0.28, 1.1);
                for (int s = -1; s <= 1; s += 2)
                {
                    R(ctx, _pad, s * w / 2 - 0.55 + (s > 0 ? 0.3 : -0.2), -h / 2 + 1.0, 1.0, 1.7, 0.3);
                    R(ctx, _pad, s * w / 2 - 0.55 + (s > 0 ? 0.3 : -0.2), h / 2 - 2.9, 1.0, 1.9, 0.3);
                }
                R(ctx, 0x52060A10, -w / 2 + 0.3, -h / 2 + 0.9, w, h - 0.5, 0.6);
                R(ctx, SteelEdge, -w / 2, -h / 2 + 0.5, w, h - 0.5, 0.6);
                R(ctx, Steel, -w / 2 + 0.1, -h / 2 + 0.6, w - 0.2, h - 0.7, 0.55);
                R(ctx, 0xFFD9DDE1, -w / 2 + 0.5, -h / 2 + 1.1, w - 1.0, 1.1, 0.3);
                ctx.DrawLine(Theme.P(0x40000000, 0.06), new Point(0, -h / 2 + 0.8), new Point(0, h / 2 - 1.4));
                R(ctx, 0xFF30353B, -3.3, -0.3, 1.1, 0.5, 0.25);
                R(ctx, 0xFF30353B, 2.2, -0.3, 1.1, 0.5, 0.25);
                R(ctx, 0xFF101215, -w / 2 + 0.55, h / 2 - 1.15, w - 1.1, 0.95, 0.45);
                R(ctx, 0xFF4A5057, -w / 2 + 1.5, h / 2 - 0.82, w - 3.0, 0.3, 0.1);
                break;
            }
            case PackageStyle.TerminalBlock:
            {
                int poles = Math.Max(1, c.Pins);
                double pitch = w / poles;
                Shadow(ctx, c, w, h, 0.25);
                R(ctx, 0xFF262C35, -w / 2, -h / 2, w, h, 0.3);
                R(ctx, 0xFF3A4350, -w / 2 + 0.15, -h / 2 + 0.15, w - 0.3, h - 0.3, 0.25);
                R(ctx, 0xFF465060, -w / 2 + 0.15, -h * 0.12, w - 0.3, h * 0.5, 0.1);
                for (int i = 0; i < poles; i++)
                {
                    double cx = -w / 2 + (i + 0.5) * pitch;
                    if (i > 0) ctx.DrawLine(Theme.P(0xFF232830, 0.12), new Point(cx - pitch / 2, -h / 2 + 0.2), new Point(cx - pitch / 2, h / 2 - 0.2));
                    R(ctx, 0xFF15181D, cx - pitch * 0.31, -h / 2 + 0.25, pitch * 0.62, h * 0.27, 0.15);
                    R(ctx, 0xFF8F979F, cx - pitch * 0.2, -h / 2 + 0.25 + h * 0.13, pitch * 0.4, h * 0.11);
                    C(ctx, 0xFF1B1F25, cx, h * 0.13, pitch * 0.3);
                    C(ctx, Steel, cx, h * 0.13, pitch * 0.24);
                    C(ctx, LeadHi, cx - pitch * 0.05, h * 0.13 - pitch * 0.05, pitch * 0.13);
                    double a = 0.5 + i * 1.3;
                    ctx.DrawLine(Theme.P(0xFF4B525B, pitch * 0.07),
                        new Point(cx - Math.Cos(a) * pitch * 0.2, h * 0.13 - Math.Sin(a) * pitch * 0.2),
                        new Point(cx + Math.Cos(a) * pitch * 0.2, h * 0.13 + Math.Sin(a) * pitch * 0.2));
                }
                break;
            }
            case PackageStyle.WireToBoard:
            {
                int n = Math.Max(1, c.Pins);
                double pitch = (w - 2.0) / Math.Max(1, n - 1);
                if (n == 1) pitch = 0;
                R(ctx, _pad, -w / 2 - 0.5, h / 2 - 2.0, 1.2, 2.1, 0.1);
                R(ctx, _pad, w / 2 - 0.7, h / 2 - 2.0, 1.2, 2.1, 0.1);
                for (int i = 0; i < n; i++) R(ctx, _pad, -(n - 1) * pitch / 2 + i * pitch - 0.3, h / 2 - 0.5, 0.6, 1.0, 0.06);
                Shadow(ctx, c, w, h, 0.15);
                R(ctx, 0xFFB5AF9E, -w / 2, -h / 2, w, h, 0.18);
                R(ctx, 0xFFE4DFD0, -w / 2 + 0.1, -h / 2 + 0.1, w - 0.2, h - 0.2, 0.14);
                R(ctx, 0xFFC4BEAC, -w / 2 + 0.5, -h / 2 + 0.35, w - 1.0, h * 0.5, 0.1);
                for (int i = 0; i < n; i++)
                {
                    double x = -(n - 1) * pitch / 2 + i * pitch;
                    R(ctx, LeadDark, x - 0.28, -h / 2 + 0.5, 0.56, h * 0.42);
                    R(ctx, LeadHi, x - 0.12, -h / 2 + 0.6, 0.24, h * 0.34);
                }
                break;
            }
            case PackageStyle.ShieldedModule:
            {
                Shadow(ctx, c, w, h, 0.2);
                R(ctx, 0xFF1F2D27, -w / 2, -h / 2, w, h, 0.2);
                for (double y = -h / 2 + 2.9; y < h / 2 - 0.6; y += 1.0)
                {
                    R(ctx, _pad, -w / 2 - 0.05, y, 0.5, 0.55);
                    R(ctx, _pad, w / 2 - 0.45, y, 0.5, 0.55);
                }
                var ant = Theme.P(Theme.Mix(_pad, Color.FromUInt32(0xFF1F2D27), 0.35), 0.22, 1);
                double ay = -h / 2 + 0.55;
                for (double x = -w / 2 + 0.8; x < w / 2 - 1.6; x += 1.4)
                {
                    ctx.DrawLine(ant, new Point(x, ay), new Point(x, ay + 1.3));
                    ctx.DrawLine(ant, new Point(x, ay + 1.3), new Point(x + 0.7, ay + 1.3));
                    ctx.DrawLine(ant, new Point(x + 0.7, ay + 1.3), new Point(x + 0.7, ay));
                    ctx.DrawLine(ant, new Point(x + 0.7, ay), new Point(x + 1.4, ay));
                }
                double sy = -h / 2 + 2.5, sh = h - 3.0, sw = w - 1.0;
                R(ctx, 0x46060A10, -sw / 2 + 0.2, sy + 0.3, sw, sh, 0.25);
                R(ctx, SteelEdge, -sw / 2, sy, sw, sh, 0.25);
                R(ctx, Steel, -sw / 2 + 0.1, sy + 0.1, sw - 0.2, sh - 0.2, 0.2);
                ctx.DrawRectangle(null, Theme.P(0x30000000, 0.05), new Rect(-sw / 2 + 0.55, sy + 0.55, sw - 1.1, sh - 1.1), 0.15, 0.15);
                for (int sx = -1; sx <= 1; sx += 2)
                for (int q = -1; q <= 1; q += 2)
                    C(ctx, 0xFF7C848D, sx * (sw / 2 - 0.95), sy + sh / 2 + q * (sh / 2 - 0.95), 0.16);
                using (ctx.PushTransform(Matrix.CreateTranslation(0, sy + sh / 2)))
                    Marking(ctx, c, sw * 0.62, sh * 0.42, SteelInk);
                SilkCorners(ctx, w, h);
                break;
            }
            case PackageStyle.TactSwitch:
            {
                for (int sx = -1; sx <= 1; sx += 2)
                for (int q = -1; q <= 1; q += 2)
                {
                    R(ctx, _pad, sx * (w / 2 + 0.3) - 0.55, q * h * 0.32 - 0.35, 1.1, 0.7, 0.06);
                    R(ctx, Lead, sx * (w / 2 - 0.1) - 0.45, q * h * 0.32 - 0.22, 0.9, 0.44);
                }
                Shadow(ctx, c, w - 0.8, h, 0.2);
                R(ctx, SteelEdge, -w / 2 + 0.4, -h / 2, w - 0.8, h, 0.22);
                R(ctx, Steel, -w / 2 + 0.5, -h / 2 + 0.1, w - 1.0, h - 0.2, 0.18);
                C(ctx, 0xFF15171A, 0, 0, h * 0.34);
                C(ctx, 0xFF2B2F34, 0, 0, h * 0.27);
                C(ctx, 0xFF3A3F45, -h * 0.05, -h * 0.05, h * 0.14);
                break;
            }
            case PackageStyle.SensorLga:
            {
                double s = Math.Min(w, h);
                for (int i = 0; i < 3; i++)
                {
                    double y = -h / 2 + (i + 0.5) * h / 3;
                    R(ctx, _pad, -w / 2 - 0.1, y - 0.14, 0.32, 0.28);
                    R(ctx, _pad, w / 2 - 0.22, y - 0.14, 0.32, 0.28);
                }
                Shadow(ctx, c, w, h, 0.08);
                Body(ctx, w - 0.08, h - 0.08, 0.08);
                C(ctx, 0xFF5A616A, w * 0.16, -h * 0.16, s * 0.15);
                C(ctx, 0xFF0A0B0D, w * 0.16, -h * 0.16, s * 0.1);
                C(ctx, 0xFF464B52, -w / 2 + s * 0.2, h / 2 - s * 0.2, s * 0.07);
                break;
            }
            case PackageStyle.CoaxRf:
            {
                R(ctx, _pad, -w / 2 - 0.3, -0.45, 0.6, 0.9);
                R(ctx, _pad, w / 2 - 0.3, -0.45, 0.6, 0.9);
                Shadow(ctx, c, w, h, 0.2);
                R(ctx, 0xFFB8922F, -w / 2, -h / 2, w, h, 0.25);
                R(ctx, 0xFFD4AE4A, -w / 2 + 0.1, -h / 2 + 0.1, w - 0.2, h - 0.2, 0.2);
                C(ctx, 0xFFA07E26, 0, 0, w * 0.41);
                C(ctx, 0xFFE8C96A, 0, 0, w * 0.36);
                C(ctx, 0xFFEDE8DA, 0, 0, w * 0.27);
                C(ctx, 0xFFC09A32, 0, 0, w * 0.1);
                break;
            }
        }
    }

    private static string ResistorCode(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if (value.StartsWith("R0")) return value;
        double mult = 1;
        string v = value;
        if (v.EndsWith('k')) { mult = 1000; v = v[..^1]; }
        else if (v.EndsWith('R')) v = v[..^1];
        v = v.Replace('k', '.');
        if (!double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double ohms))
            return value.Length > 4 ? value[..4] : value;
        ohms *= mult;
        if (ohms < 10) return ohms == 0 ? "000" : value;
        int exp = 0;
        while (ohms >= 100) { ohms /= 10; exp++; }
        return $"{(int)Math.Round(ohms)}{exp}";
    }
}
