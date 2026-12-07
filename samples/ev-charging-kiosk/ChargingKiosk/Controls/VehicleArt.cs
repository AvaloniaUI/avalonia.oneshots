using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ChargingKiosk.Simulation;

namespace ChargingKiosk.Controls;

/// <summary>
/// Draws the four vehicles from above, x-ray style: outline, glass, wheels and the
/// battery pack in the floor with one cell per segment.
/// </summary>
public static class VehicleArt
{
    private sealed record Spec(
        double Length, double HalfWidth, double Nose, double Tail, double Bulge,
        double FrontAxle, double RearAxle,
        double ScreenTop, double ScreenBottom, double RearTop, double RearBottom);

    private static readonly Dictionary<VehicleKind, Spec> Specs = new()
    {
        [VehicleKind.City] = new Spec(152, 39, 30, 20, 2.5, 31, 123, 37, 58, 116, 131),
        [VehicleKind.Saloon] = new Spec(210, 40, 50, 42, 2, 43, 168, 62, 90, 150, 176),
        [VehicleKind.Suv] = new Spec(198, 44, 32, 22, 1.5, 39, 160, 52, 76, 162, 176),
        [VehicleKind.Van] = new Spec(228, 44, 18, 6, 0, 35, 188, 20, 42, 0, 0),
    };

    private static readonly Dictionary<VehicleKind, StreamGeometry> Bodies = new();

    // Every kind is scaled against the same reference box so their sizes stay comparable.
    private const double RefWidth = 112;
    private const double RefLength = 236;

    private static StreamGeometry Body(VehicleKind kind, Spec s)
    {
        if (Bodies.TryGetValue(kind, out var cached))
            return cached;

        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            double w = s.HalfWidth, l = s.Length, n = s.Nose, t = s.Tail, b = s.Bulge;
            c.BeginFigure(new Point(0, 0), true);
            c.CubicBezierTo(new Point(w * 0.62, 0), new Point(w, n * 0.28), new Point(w, n));
            c.CubicBezierTo(new Point(w + b, l * 0.38), new Point(w + b, l * 0.62), new Point(w, l - t));
            c.CubicBezierTo(new Point(w, l - t * 0.22), new Point(w * 0.64, l), new Point(0, l));
            c.CubicBezierTo(new Point(-w * 0.64, l), new Point(-w, l - t * 0.22), new Point(-w, l - t));
            c.CubicBezierTo(new Point(-w - b, l * 0.62), new Point(-w - b, l * 0.38), new Point(-w, n));
            c.CubicBezierTo(new Point(-w, n * 0.28), new Point(-w * 0.62, 0), new Point(0, 0));
            c.EndFigure(true);
        }

        Bodies[kind] = g;
        return g;
    }

    private static StreamGeometry Glass(double topY, double topHalf, double bottomY, double bottomHalf, double topCurve, double bottomCurve)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(new Point(-topHalf, topY), true);
        c.QuadraticBezierTo(new Point(0, topY - topCurve), new Point(topHalf, topY));
        c.LineTo(new Point(bottomHalf, bottomY));
        c.QuadraticBezierTo(new Point(0, bottomY - bottomCurve), new Point(-bottomHalf, bottomY));
        c.EndFigure(true);
        return g;
    }

    private static ImmutableSolidColorBrush A(Color c, double opacity) => new(c, opacity);

    /// <summary>Draws a vehicle inside <paramref name="box"/> and returns where its charge port is.</summary>
    public static Point Draw(DrawingContext ctx, Rect box, VehicleKind kind, double soc, bool charging, double time,
        Color line, Color body)
    {
        var s = Specs[kind];
        var profile = VehicleProfile.For(kind);
        var scale = Math.Min(box.Width / RefWidth, box.Height / RefLength);
        if (scale <= 0)
            return box.Center;

        var originX = box.Center.X;
        var originY = box.Center.Y - s.Length * scale / 2;
        var matrix = Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(originX, originY);
        var w = s.HalfWidth;

        var linePen = new Pen(A(line, 1), 1.9, lineJoin: PenLineJoin.Round);
        var softPen = new Pen(A(line, 0.55), 1.2, lineJoin: PenLineJoin.Round);
        var faintPen = new Pen(A(line, 0.28), 1);

        using (ctx.PushTransform(matrix))
        {
            // Wheels peek out from under the body.
            var tyre = A(line, 0.9);
            foreach (var axle in new[] { s.FrontAxle, s.RearAxle })
            {
                ctx.DrawRectangle(tyre, null, new Rect(-w - 3.5, axle - 14, 10, 28), 3.5, 3.5);
                ctx.DrawRectangle(tyre, null, new Rect(w - 6.5, axle - 14, 10, 28), 3.5, 3.5);
            }

            // Mirrors.
            if (kind != VehicleKind.Van)
            {
                ctx.DrawEllipse(A(body, 1), linePen, new Point(-w - 4, s.ScreenBottom - 3), 5.5, 3.2);
                ctx.DrawEllipse(A(body, 1), linePen, new Point(w + 4, s.ScreenBottom - 3), 5.5, 3.2);
            }
            else
            {
                ctx.DrawRectangle(A(body, 1), linePen, new Rect(-w - 9, s.ScreenBottom - 10, 8, 12), 2, 2);
                ctx.DrawRectangle(A(body, 1), linePen, new Rect(w + 1, s.ScreenBottom - 10, 8, 12), 2, 2);
            }

            ctx.DrawGeometry(A(body, 1), linePen, Body(kind, s));

            // Battery pack in the floor, between the axles.
            var packTop = s.FrontAxle + 17;
            var packBottom = s.RearAxle - 17;
            var packHalf = w * 0.60;
            var pack = new Rect(-packHalf, packTop, packHalf * 2, packBottom - packTop);
            ctx.DrawRectangle(A(line, 0.07), faintPen, pack.Inflate(2.5), 5, 5);

            int cols = profile.BatteryColumns, rows = profile.BatteryRows;
            const double gap = 2.2;
            var cellW = (pack.Width - gap * (cols - 1)) / cols;
            var cellH = (pack.Height - gap * (rows - 1)) / rows;
            var total = cols * rows;
            var lit = Math.Clamp(soc, 0, 1) * total;
            var pulse = charging ? 0.55 + 0.45 * Math.Sin(time * 5.5) : 1;
            for (var i = 0; i < total; i++)
            {
                // Cells fill from the rear of the pack towards the nose.
                var row = rows - 1 - i / cols;
                var col = i % cols;
                var cell = new Rect(pack.X + col * (cellW + gap), pack.Y + row * (cellH + gap), cellW, cellH);
                IBrush fill;
                if (i < Math.Floor(lit))
                    fill = Palette.Acid;
                else if (i < lit)
                    fill = A(Palette.AcidColor, (0.25 + 0.75 * (lit - Math.Floor(lit))) * pulse);
                else
                    fill = A(line, 0.11);
                ctx.DrawRectangle(fill, null, cell, 1.6, 1.6);
            }

            // Glass and roof.
            var glassFill = A(line, 0.2);
            ctx.DrawGeometry(glassFill, softPen, Glass(s.ScreenTop, w * 0.60, s.ScreenBottom, w * 0.78, 7, 4));
            if (kind != VehicleKind.Van)
            {
                ctx.DrawGeometry(glassFill, softPen, Glass(s.RearTop, w * 0.76, s.RearBottom, w * 0.60, -3, -6));
                ctx.DrawRectangle(null, softPen, new Rect(-w * 0.70, s.ScreenBottom + 4, w * 1.40, s.RearTop - s.ScreenBottom - 8), 9, 9);
            }

            // Bonnet creases.
            ctx.DrawLine(faintPen, new Point(-w * 0.42, s.Nose * 0.45), new Point(-w * 0.58, s.ScreenTop - 4));
            ctx.DrawLine(faintPen, new Point(w * 0.42, s.Nose * 0.45), new Point(w * 0.58, s.ScreenTop - 4));

            switch (kind)
            {
                case VehicleKind.City:
                    // Contrast roof and a stubby rear spoiler.
                    ctx.DrawRectangle(A(line, 0.16), null, new Rect(-w * 0.62, s.ScreenBottom + 8, w * 1.24, s.RearTop - s.ScreenBottom - 16), 7, 7);
                    ctx.DrawLine(softPen, new Point(-w * 0.5, s.Length - 9), new Point(w * 0.5, s.Length - 9));
                    break;
                case VehicleKind.Saloon:
                    // Long glass roof and a boot shut line.
                    ctx.DrawRectangle(A(line, 0.12), softPen, new Rect(-w * 0.46, s.ScreenBottom + 10, w * 0.92, s.RearTop - s.ScreenBottom - 22), 8, 8);
                    ctx.DrawLine(faintPen, new Point(-w * 0.7, s.RearBottom + 12), new Point(w * 0.7, s.RearBottom + 12));
                    ctx.DrawLine(faintPen, new Point(0, s.Nose * 0.3), new Point(0, s.ScreenTop - 6));
                    break;
                case VehicleKind.Suv:
                    // Roof rails and a spare-wheel bulge.
                    ctx.DrawLine(linePen, new Point(-w * 0.56, s.ScreenBottom + 12), new Point(-w * 0.56, s.RearTop - 10));
                    ctx.DrawLine(linePen, new Point(w * 0.56, s.ScreenBottom + 12), new Point(w * 0.56, s.RearTop - 10));
                    ctx.DrawLine(softPen, new Point(-w * 0.56, s.ScreenBottom + 34), new Point(w * 0.56, s.ScreenBottom + 34));
                    ctx.DrawLine(softPen, new Point(-w * 0.56, s.RearTop - 30), new Point(w * 0.56, s.RearTop - 30));
                    ctx.DrawRectangle(null, softPen, new Rect(-9, s.Length - 13, 18, 8), 3, 3);
                    break;
                case VehicleKind.Van:
                    // Cab bulkhead, ribbed cargo roof and a sliding-door rail.
                    ctx.DrawRectangle(null, softPen, new Rect(-w * 0.84, 58, w * 1.68, s.Length - 70), 4, 4);
                    for (var y = 76.0; y < s.Length - 22; y += 19)
                        ctx.DrawLine(faintPen, new Point(-w * 0.84, y), new Point(w * 0.84, y));
                    ctx.DrawLine(linePen, new Point(w - 1.5, 70), new Point(w - 1.5, 128));
                    ctx.DrawLine(softPen, new Point(0, s.Length - 6), new Point(0, s.Length - 16));
                    break;
            }

            // Lights.
            var head = A(Palette.CreamColor, 1);
            var hy = s.Nose * 0.42;
            ctx.DrawRectangle(head, null, new Rect(-w * 0.90, hy, w * 0.26, 4.5), 2, 2);
            ctx.DrawRectangle(head, null, new Rect(w * 0.64, hy, w * 0.26, 4.5), 2, 2);
            var ty = s.Length - Math.Max(7, s.Tail * 0.5);
            ctx.DrawRectangle(Palette.Coral, null, new Rect(-w * 0.90, ty, w * 0.28, 4), 2, 2);
            ctx.DrawRectangle(Palette.Coral, null, new Rect(w * 0.62, ty, w * 0.28, 4), 2, 2);

            // Charge port on the rear left quarter.
            var port = PortLocal(s);
            if (charging)
                ctx.DrawEllipse(null, new Pen(A(Palette.AcidColor, 0.5 * (1 - (time * 0.9) % 1)), 1.5), port, 5 + 12 * ((time * 0.9) % 1), 5 + 12 * ((time * 0.9) % 1));
            ctx.DrawEllipse(charging ? Palette.Acid : A(body, 1), linePen, port, 4.6, 4.6);
        }

        return PortLocal(s).Transform(matrix);
    }

    private static Point PortLocal(Spec s) => new(-s.HalfWidth + 1, s.RearAxle - 26);

    /// <summary>Where the charge port lands for a vehicle drawn inside <paramref name="box"/>.</summary>
    public static Point Port(Rect box, VehicleKind kind)
    {
        var s = Specs[kind];
        var scale = Math.Min(box.Width / RefWidth, box.Height / RefLength);
        var local = PortLocal(s);
        return new Point(box.Center.X + local.X * scale, box.Center.Y - s.Length * scale / 2 + local.Y * scale);
    }

    /// <summary>A small charger pillar pictogram, used as the source of the energy stream.</summary>
    public static void DrawCharger(DrawingContext ctx, Rect box, Color line, Color fill, bool live)
    {
        var u = box.Width / 10.0;
        var pen = new Pen(A(line, 1), Math.Max(1.5, u * 0.5), lineJoin: PenLineJoin.Round);
        var bodyRect = new Rect(box.X + u * 1.5, box.Y, u * 7, box.Height - u * 1.2);
        ctx.DrawRectangle(A(fill, 1), pen, bodyRect, u * 1.6, u * 1.6);
        ctx.DrawRectangle(A(line, 1), null, new Rect(box.X, box.Bottom - u * 1.4, box.Width, u * 1.4), u * 0.7, u * 0.7);
        ctx.DrawRectangle(live ? Palette.Acid : A(line, 0.3), null, new Rect(bodyRect.X + u * 1.4, bodyRect.Y + u * 1.4, u * 4.2, u * 3.4), u * 0.6, u * 0.6);
        var bolt = new StreamGeometry();
        using (var c = bolt.Open())
        {
            var cx = bodyRect.Center.X;
            var cy = bodyRect.Y + bodyRect.Height * 0.68;
            c.BeginFigure(new Point(cx + u * 0.6, cy - u * 2.2), true);
            c.LineTo(new Point(cx - u * 1.5, cy + u * 0.3));
            c.LineTo(new Point(cx - u * 0.1, cy + u * 0.3));
            c.LineTo(new Point(cx - u * 0.6, cy + u * 2.2));
            c.LineTo(new Point(cx + u * 1.5, cy - u * 0.3));
            c.LineTo(new Point(cx + u * 0.1, cy - u * 0.3));
            c.EndFigure(true);
        }

        ctx.DrawGeometry(A(line, 1), null, bolt);
    }
}
