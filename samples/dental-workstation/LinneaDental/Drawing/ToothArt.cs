using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using LinneaDental.Models;

namespace LinneaDental.Drawing;

/// <summary>
/// Anatomical tooth illustrations, drawn procedurally.
///
/// Every tooth is drawn in a local frame measured in millimetres:
///   occlusal view: +x distal, +y buccal (outward), origin at the centre of the crown;
///   side view:     +x distal, -y towards the biting edge, +y towards the root apex, origin at the cervical line.
/// Callers push a transform (see <see cref="OcclusalMatrix"/> and <see cref="SideMatrix"/>) and pass the
/// scale in pixels per millimetre so pens keep a constant on-screen weight.
/// </summary>
public static class ToothArt
{
    public readonly record struct Dim(double Width, double Depth, double CrownHeight, double RootLength);

    private static readonly Dim[] UpperDims =
    {
        new(8.6, 7.0, 10.8, 13.0), new(6.6, 6.2, 9.6, 13.0), new(7.6, 8.0, 10.2, 16.5), new(7.0, 9.0, 8.4, 14.0),
        new(6.7, 9.0, 7.8, 14.0), new(10.2, 11.2, 7.4, 12.8), new(9.4, 11.0, 7.2, 12.0), new(8.6, 10.2, 6.6, 10.5)
    };

    private static readonly Dim[] LowerDims =
    {
        new(5.3, 6.0, 9.2, 12.5), new(5.8, 6.4, 9.4, 13.5), new(6.9, 7.4, 10.6, 15.5), new(7.0, 7.6, 8.4, 14.0),
        new(7.2, 8.0, 8.0, 14.4), new(11.0, 10.4, 7.4, 13.6), new(10.4, 10.0, 7.0, 12.8), new(9.8, 9.4, 6.6, 10.8)
    };

    public static Dim Dimensions(int fdi) => (Teeth.IsUpper(fdi) ? UpperDims : LowerDims)[(int)Teeth.Kind(fdi)];

    // ───────────────────────────── Transforms ─────────────────────────────

    /// <summary>Maps the occlusal local frame to the screen. <paramref name="distal"/> and <paramref name="buccal"/> are unit vectors.</summary>
    public static Matrix OcclusalMatrix(Point centre, Vector distal, Vector buccal, double scale) =>
        new(distal.X * scale, distal.Y * scale, buccal.X * scale, buccal.Y * scale, centre.X, centre.Y);

    /// <summary>
    /// Maps the side-view local frame to the screen with the cervical line at <paramref name="cervical"/>.
    /// Upper teeth are drawn roots-up, and teeth on the patient's right are mirrored so that mesial faces the midline.
    /// </summary>
    public static Matrix SideMatrix(int fdi, Point cervical, double scale, bool? rootsUp = null)
    {
        var up = rootsUp ?? Teeth.IsUpper(fdi);
        var sx = Teeth.IsPatientRight(fdi) ? -scale : scale;
        var sy = up ? -scale : scale;
        return new Matrix(sx, 0, 0, sy, cervical.X, cervical.Y);
    }

    // ───────────────────────────── Occlusal geometry ─────────────────────────────

    private const int N = 56;

    private sealed class OcclusalShape
    {
        public Point[] Outer = Array.Empty<Point>();
        public Point[] Inner = Array.Empty<Point>();
        public StreamGeometry OuterGeometry = null!;
        public StreamGeometry InnerGeometry = null!;
        public StreamGeometry[] Sector = new StreamGeometry[5];
        public Point[][] SectorPoints = new Point[5][];
    }

    private static readonly Dictionary<int, OcclusalShape> OcclusalCache = new();

    private static Point[] OcclusalPoints(int fdi, double inset)
    {
        var d = Dimensions(fdi);
        var a = d.Width / 2;
        var b = d.Depth / 2;
        var kind = Teeth.Kind(fdi);
        var upper = Teeth.IsUpper(fdi);
        var pts = new Point[N];
        var n = kind switch
        {
            ToothKind.CentralIncisor or ToothKind.LateralIncisor => 2.7,
            ToothKind.Canine => 2.2,
            ToothKind.FirstPremolar or ToothKind.SecondPremolar => 2.5,
            ToothKind.ThirdMolar => 2.8,
            _ => upper ? 3.3 : 3.6
        };
        for (var i = 0; i < N; i++)
        {
            var th = 2 * Math.PI * i / N;
            var c = Math.Cos(th);
            var s = Math.Sin(th);
            var r = Math.Pow(Math.Pow(Math.Abs(c) / a, n) + Math.Pow(Math.Abs(s) / b, n), -1 / n);
            // A little individuality per tooth so that no two outlines are identical.
            r *= 1 + 0.014 * Math.Sin(3 * th + fdi * 1.7) + 0.008 * Math.Sin(5 * th + fdi);
            if (kind is ToothKind.FirstMolar or ToothKind.SecondMolar) r *= 1 + 0.03 * Math.Cos(4 * (th - Math.PI / 4));
            if (kind == ToothKind.ThirdMolar) r *= 1 + 0.04 * Math.Sin(3 * th + 1);
            var x = r * c;
            var y = r * s;
            var ly = Math.Max(0, -y / b); // 0..1 towards the lingual side
            switch (kind)
            {
                case ToothKind.CentralIncisor:
                case ToothKind.LateralIncisor:
                    x *= 1 - 0.44 * Math.Pow(ly, 1.25);
                    if (x > 0 && y > 0) x *= 0.97;
                    break;
                case ToothKind.Canine:
                    x *= 1 - 0.3 * Math.Pow(ly, 1.2);
                    if (y > 0) y *= 1 + 0.09 * Math.Exp(-6 * (x / a) * (x / a));
                    break;
                case ToothKind.FirstPremolar:
                case ToothKind.SecondPremolar:
                    x *= 1 - (upper ? 0.12 : 0.2) * ly;
                    x *= 1 - 0.045 * (1 - (y / b) * (y / b));
                    break;
                default:
                    if (upper)
                    {
                        x += 0.1 * y;
                        if (x > 0) y *= 0.96;
                    }
                    else if (x > 0) y *= 1 - 0.07 * (x / a);
                    break;
            }
            pts[i] = new Point(x * inset, y * inset);
        }
        return pts;
    }

    private static OcclusalShape Occlusal(int fdi)
    {
        if (OcclusalCache.TryGetValue(fdi, out var shape)) return shape;
        shape = new OcclusalShape { Outer = OcclusalPoints(fdi, 1), Inner = OcclusalPoints(fdi, 0.5) };
        shape.OuterGeometry = SmoothClosed(shape.Outer);
        shape.InnerGeometry = SmoothClosed(shape.Inner);
        // Sector index ranges on the sampled outline: buccal 45..135°, mesial 135..225°, lingual 225..315°, distal 315..45°.
        var q = N / 8;
        (int from, int to)[] ranges =
        {
            (3 * q, 5 * q), // mesial  (-x)
            (7 * q, 9 * q), // distal  (+x)
            (0, 0),         // occlusal (inner outline)
            (q, 3 * q),     // buccal  (+y)
            (5 * q, 7 * q)  // lingual (-y)
        };
        for (var k = 0; k < 5; k++)
        {
            if (k == 2)
            {
                shape.Sector[k] = shape.InnerGeometry;
                shape.SectorPoints[k] = shape.Inner;
                continue;
            }
            var poly = new List<Point>();
            for (var i = ranges[k].from; i <= ranges[k].to; i++) poly.Add(shape.Outer[i % N]);
            for (var i = ranges[k].to; i >= ranges[k].from; i--) poly.Add(shape.Inner[i % N]);
            shape.SectorPoints[k] = poly.ToArray();
            shape.Sector[k] = Polygon(shape.SectorPoints[k]);
        }
        OcclusalCache[fdi] = shape;
        return shape;
    }

    /// <summary>Crown outline in the occlusal local frame.</summary>
    public static Geometry OcclusalOutline(int fdi) => Occlusal(fdi).OuterGeometry;

    /// <summary>Geometry of one surface in the occlusal local frame.</summary>
    public static Geometry SurfaceGeometry(int fdi, Surfaces surface) => Occlusal(fdi).Sector[Teeth.SurfaceIndex(surface)];

    /// <summary>True when the local point lies on the crown.</summary>
    public static bool HitOcclusal(int fdi, Point local) => Inside(Occlusal(fdi).Outer, local);

    /// <summary>The surface under a local point, or None when the point is off the crown.</summary>
    public static Surfaces HitSurface(int fdi, Point local)
    {
        var shape = Occlusal(fdi);
        if (!Inside(shape.Outer, local)) return Surfaces.None;
        if (Inside(shape.Inner, local)) return Surfaces.Occlusal;
        for (var k = 0; k < 5; k++)
            if (k != 2 && Inside(shape.SectorPoints[k], local))
                return Teeth.SurfaceOrder[k];
        // Seams between sectors: fall back to the angle.
        var th = Math.Atan2(local.Y, local.X) * 180 / Math.PI;
        if (th < 0) th += 360;
        return th is >= 45 and < 135 ? Surfaces.Buccal : th is >= 135 and < 225 ? Surfaces.Mesial : th is >= 225 and < 315 ? Surfaces.Lingual : Surfaces.Distal;
    }

    /// <summary>Centre of a surface in the occlusal local frame, for labels.</summary>
    public static Point SurfaceCentre(int fdi, Surfaces surface)
    {
        var d = Dimensions(fdi);
        return surface switch
        {
            Surfaces.Mesial => new Point(-d.Width * 0.36, 0),
            Surfaces.Distal => new Point(d.Width * 0.36, 0),
            Surfaces.Buccal => new Point(0, d.Depth * 0.36),
            Surfaces.Lingual => new Point(0, -d.Depth * 0.34),
            _ => new Point(0, 0)
        };
    }

    // ───────────────────────────── Occlusal drawing ─────────────────────────────

    private static readonly IBrush EnamelBrush = new RadialGradientBrush
    {
        Center = new RelativePoint(0.42, 0.4, RelativeUnit.Relative),
        GradientOrigin = new RelativePoint(0.38, 0.36, RelativeUnit.Relative),
        RadiusX = new RelativeScalar(0.7, RelativeUnit.Relative),
        RadiusY = new RelativeScalar(0.7, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Palette.Enamel, 0), new GradientStop(Palette.Enamel, 0.42),
            new GradientStop(Palette.EnamelShade, 0.84), new GradientStop(Palette.EnamelEdge, 1)
        }
    }.ToImmutable();

    private static readonly IBrush CrownTintBrush = new RadialGradientBrush
    {
        Center = new RelativePoint(0.42, 0.4, RelativeUnit.Relative),
        GradientOrigin = new RelativePoint(0.38, 0.36, RelativeUnit.Relative),
        RadiusX = new RelativeScalar(0.7, RelativeUnit.Relative),
        RadiusY = new RelativeScalar(0.7, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#FFF8E6"), 0), new GradientStop(Color.Parse("#F3E2B8"), 0.6),
            new GradientStop(Color.Parse("#E2C587"), 1)
        }
    }.ToImmutable();

    private static readonly IBrush ShadowBrush = Palette.Brush(Palette.Forest, 0.10);
    private static readonly IBrush HighlightBrush = Palette.Brush(Colors.White, 0.55);

    private static Pen P(Color c, double px, double scale, double opacity = 1, bool dashed = false) =>
        new(Palette.Brush(c, opacity), px / scale, dashed ? new DashStyle(new[] { 3.2, 2.6 }, 0) : null, PenLineCap.Round, PenLineJoin.Round);

    /// <summary>Draws the crown from above with its recorded conditions. Call inside an occlusal transform.</summary>
    public static void DrawOcclusal(DrawingContext dc, int fdi, ToothState st, double scale, bool shadow = true, double overlayOpacity = 1)
    {
        var shape = Occlusal(fdi);
        var d = Dimensions(fdi);
        var a = d.Width / 2;
        var b = d.Depth / 2;

        if (st.Missing && !st.Implant)
        {
            dc.DrawGeometry(Palette.Brush(Palette.PaperDeep, 0.45), P(Palette.Of(Condition.Missing), 1.1, scale, 0.9, true), shape.OuterGeometry);
            var cross = P(Palette.Of(Condition.Missing), 1.0, scale, 0.7);
            dc.DrawLine(cross, new Point(-a * 0.28, -b * 0.28), new Point(a * 0.28, b * 0.28));
            dc.DrawLine(cross, new Point(-a * 0.28, b * 0.28), new Point(a * 0.28, -b * 0.28));
            return;
        }

        if (shadow)
            using (dc.PushTransform(Matrix.CreateTranslation(0.0, 0.0) * Matrix.CreateScale(1.06, 1.06)))
                dc.DrawGeometry(ShadowBrush, null, shape.OuterGeometry);

        var prosthetic = st.Crown || st.Implant;
        dc.DrawGeometry(prosthetic ? CrownTintBrush : EnamelBrush, null, shape.OuterGeometry);
        DrawOcclusalAnatomy(dc, fdi, a, b, scale);

        if (overlayOpacity > 0.01)
        {
            using var _ = dc.PushOpacity(overlayOpacity);
            for (var k = 0; k < 5; k++)
                if (st.Surface[k] is { } cond)
                    FillPattern(dc, shape.Sector[k], cond, scale);

            if (prosthetic)
            {
                using (dc.PushTransform(Matrix.CreateScale(0.86, 0.86)))
                    dc.DrawGeometry(null, P(Palette.Of(Condition.Crown), 1.7 / 0.86, scale), shape.OuterGeometry);
            }
            if (st.Implant)
            {
                var steel = Palette.Of(Condition.Implant);
                dc.DrawEllipse(Palette.Brush(Color.Parse("#D5DBE0")), P(steel, 1.1, scale), new Point(0, 0), a * 0.3, a * 0.3);
                dc.DrawGeometry(Palette.Brush(steel), null, RegularPolygon(6, a * 0.16));
            }
            if (st.RootCanal)
            {
                var coral = Palette.Brush(Palette.Of(Condition.RootCanal));
                var count = Teeth.IsMolar(fdi) ? 3 : Teeth.IsPremolar(fdi) ? 2 : 1;
                var r = Math.Min(a, b) * 0.11;
                if (count == 1) dc.DrawEllipse(coral, null, new Point(0, 0), r * 1.2, r * 1.2);
                else if (count == 2)
                {
                    dc.DrawEllipse(coral, null, new Point(0, b * 0.2), r, r);
                    dc.DrawEllipse(coral, null, new Point(0, -b * 0.2), r, r);
                }
                else
                {
                    dc.DrawEllipse(coral, null, new Point(-a * 0.2, b * 0.17), r, r);
                    dc.DrawEllipse(coral, null, new Point(a * 0.2, b * 0.17), r, r);
                    dc.DrawEllipse(coral, null, new Point(0, -b * 0.2), r * 1.15, r * 1.15);
                }
            }
            if (st.Veneer)
            {
                var arc = OpenCurve(shape.Outer, N / 8, 3 * N / 8, 0.93);
                dc.DrawGeometry(null, P(Palette.Of(Condition.Veneer), 2.6, scale), arc);
            }
            if (st.Fracture)
            {
                var pen = P(Palette.Of(Condition.Fracture), 1.5, scale);
                var z = new[]
                {
                    new Point(-a * 0.62, b * 0.34), new Point(-a * 0.25, b * 0.08), new Point(-a * 0.08, b * 0.22),
                    new Point(a * 0.2, -b * 0.1), new Point(a * 0.34, b * 0.02), new Point(a * 0.6, -b * 0.36)
                };
                dc.DrawGeometry(null, pen, Polyline(z));
            }
            if (st.Watch)
            {
                var ochre = Palette.Of(Condition.Watch);
                var c = new Point(a * 0.5, -b * 0.5);
                dc.DrawEllipse(Palette.Brush(ochre, 0.25), P(ochre, 1.3, scale), c, a * 0.2, a * 0.2);
                dc.DrawEllipse(Palette.Brush(ochre), null, c, a * 0.07, a * 0.07);
            }
        }

        dc.DrawGeometry(null, P(Palette.EnamelLine, 1.0, scale), shape.OuterGeometry);
    }

    /// <summary>Draws what is planned for the tooth as copper dashed marks over the occlusal view.</summary>
    public static void DrawOcclusalPlan(DrawingContext dc, int fdi, ToothState now, ToothState planned, double scale)
    {
        var shape = Occlusal(fdi);
        var d = Dimensions(fdi);
        var a = d.Width / 2;
        var copper = P(Palette.Copper, 1.5, scale, 1, true);
        using (dc.PushTransform(Matrix.CreateScale(1.13, 1.13)))
            dc.DrawGeometry(null, P(Palette.Copper, 1.3 / 1.13, scale, 0.95, true), shape.OuterGeometry);
        for (var k = 0; k < 5; k++)
        {
            if (planned.Surface[k] == now.Surface[k] || planned.Surface[k] is null) continue;
            using (dc.PushGeometryClip(shape.Sector[k]))
                Hatch(dc, shape.Sector[k].Bounds, P(Palette.Copper, 1.2, scale, 0.9), 0.85, false);
            dc.DrawGeometry(null, P(Palette.Copper, 1.0, scale), shape.Sector[k]);
        }
        if (planned.Crown && !now.Crown && !planned.Implant)
            using (dc.PushTransform(Matrix.CreateScale(0.8, 0.8)))
                dc.DrawGeometry(null, P(Palette.Copper, 1.6 / 0.8, scale, 1, true), shape.OuterGeometry);
        if (planned.Implant && !now.Implant)
        {
            dc.DrawEllipse(Palette.Brush(Palette.CopperPale, 0.8), copper, new Point(0, 0), a * 0.34, a * 0.34);
            dc.DrawGeometry(Palette.CopperBrush, null, RegularPolygon(6, a * 0.15));
        }
        if (planned.Missing && !now.Missing)
        {
            dc.DrawLine(copper, new Point(-a * 0.5, -a * 0.5), new Point(a * 0.5, a * 0.5));
            dc.DrawLine(copper, new Point(-a * 0.5, a * 0.5), new Point(a * 0.5, -a * 0.5));
        }
        if (planned.RootCanal && !now.RootCanal)
            dc.DrawEllipse(null, P(Palette.Copper, 1.4, scale), new Point(0, 0), a * 0.16, a * 0.16);
        if (planned.Veneer && !now.Veneer)
            dc.DrawGeometry(null, P(Palette.Copper, 2.2, scale, 1, true), OpenCurve(shape.Outer, N / 8, 3 * N / 8, 0.93));
    }

    private static void DrawOcclusalAnatomy(DrawingContext dc, int fdi, double a, double b, double scale)
    {
        var line = P(Palette.EnamelLine, 0.9, scale, 0.6);
        var faint = P(Palette.EnamelLine, 0.8, scale, 0.35);
        var kind = Teeth.Kind(fdi);
        var upper = Teeth.IsUpper(fdi);
        switch (kind)
        {
            case ToothKind.CentralIncisor:
            case ToothKind.LateralIncisor:
                // Incisal edge and the lingual fossa behind it.
                dc.DrawGeometry(null, line, Curve(new Point(-a * 0.8, b * 0.3), new Point(0, b * 0.48), new Point(a * 0.78, b * 0.28)));
                dc.DrawGeometry(null, faint, Curve(new Point(-a * 0.42, -b * 0.1), new Point(0, -b * 0.62), new Point(a * 0.4, -b * 0.12)));
                dc.DrawEllipse(HighlightBrush, null, new Point(-a * 0.2, b * 0.62), a * 0.34, b * 0.12);
                break;
            case ToothKind.Canine:
                dc.DrawGeometry(null, line, Curve(new Point(-a * 0.7, b * 0.2), new Point(0, b * 0.62), new Point(a * 0.68, b * 0.16)));
                dc.DrawLine(faint, new Point(0, b * 0.4), new Point(0, -b * 0.45));
                dc.DrawEllipse(HighlightBrush, null, new Point(-a * 0.22, b * 0.5), a * 0.2, b * 0.16);
                break;
            case ToothKind.FirstPremolar:
            case ToothKind.SecondPremolar:
                dc.DrawGeometry(null, line, Curve(new Point(-a * 0.5, -b * 0.03), new Point(0, b * 0.08), new Point(a * 0.5, -b * 0.03)));
                dc.DrawEllipse(Palette.Brush(Palette.EnamelLine, 0.65), null, new Point(-a * 0.5, -b * 0.03), 0.22, 0.22);
                dc.DrawEllipse(Palette.Brush(Palette.EnamelLine, 0.65), null, new Point(a * 0.5, -b * 0.03), 0.22, 0.22);
                dc.DrawGeometry(null, faint, Curve(new Point(-a * 0.5, -b * 0.03), new Point(-a * 0.62, b * 0.2), new Point(-a * 0.56, b * 0.34)));
                dc.DrawGeometry(null, faint, Curve(new Point(a * 0.5, -b * 0.03), new Point(a * 0.62, b * 0.2), new Point(a * 0.56, b * 0.34)));
                dc.DrawEllipse(HighlightBrush, null, new Point(-a * 0.1, b * 0.5), a * 0.36, b * 0.17);
                dc.DrawEllipse(Palette.Brush(Colors.White, 0.35), null, new Point(-a * 0.05, -b * 0.5), a * 0.3, b * 0.14);
                break;
            default:
                if (upper)
                {
                    // Upper molar: H-shaped fissure with the oblique ridge.
                    dc.DrawGeometry(null, line, Curve(new Point(-a * 0.55, b * 0.05), new Point(-a * 0.2, -b * 0.08), new Point(a * 0.08, b * 0.1)));
                    dc.DrawGeometry(null, line, Curve(new Point(a * 0.08, b * 0.1), new Point(a * 0.3, -b * 0.05), new Point(a * 0.58, -b * 0.12)));
                    dc.DrawGeometry(null, line, Curve(new Point(-a * 0.18, -b * 0.02), new Point(-a * 0.1, b * 0.3), new Point(-a * 0.14, b * 0.66)));
                    dc.DrawGeometry(null, line, Curve(new Point(a * 0.22, 0), new Point(a * 0.2, -b * 0.34), new Point(a * 0.3, -b * 0.66)));
                    dc.DrawGeometry(null, faint, Curve(new Point(-a * 0.5, -b * 0.4), new Point(-a * 0.1, -b * 0.2), new Point(a * 0.1, b * 0.1)));
                }
                else
                {
                    // Lower molar: long central fissure with buccal and lingual grooves.
                    dc.DrawGeometry(null, line, Curve(new Point(-a * 0.62, 0), new Point(-a * 0.2, b * 0.1), new Point(a * 0.1, -b * 0.03)));
                    dc.DrawGeometry(null, line, Curve(new Point(a * 0.1, -b * 0.03), new Point(a * 0.36, b * 0.06), new Point(a * 0.64, 0)));
                    dc.DrawGeometry(null, line, Curve(new Point(-a * 0.12, b * 0.05), new Point(-a * 0.16, b * 0.36), new Point(-a * 0.12, b * 0.7)));
                    dc.DrawGeometry(null, line, Curve(new Point(a * 0.34, b * 0.03), new Point(a * 0.38, b * 0.36), new Point(a * 0.4, b * 0.66)));
                    dc.DrawGeometry(null, line, Curve(new Point(a * 0.06, -b * 0.03), new Point(a * 0.02, -b * 0.36), new Point(a * 0.06, -b * 0.7)));
                }
                foreach (var (cx, cy) in new[] { (-0.42, 0.46), (0.44, 0.44), (-0.44, -0.46), (0.42, -0.44) })
                    dc.DrawEllipse(Palette.Brush(Colors.White, 0.45), null, new Point(a * cx, b * cy), a * 0.2, b * 0.17);
                break;
        }
    }

    // ───────────────────────────── Side geometry ─────────────────────────────

    public sealed class SideShape
    {
        /// <summary>Crown outline. The cervical line sits at y = 0 and the biting edge at y = -CrownHeight.</summary>
        public StreamGeometry Crown = null!;
        /// <summary>Roots, drawn back to front. The first root of an upper molar is the palatal root behind the others.</summary>
        public List<StreamGeometry> Roots = new();
        /// <summary>Centre line of each root from the cervical line to the apex, for canal fillings.</summary>
        public List<Point[]> Canals = new();
        public Dim Dim;
        public double CervicalWidth;
    }

    private static readonly Dictionary<int, SideShape> SideCache = new();

    public static SideShape Side(int fdi)
    {
        if (SideCache.TryGetValue(fdi, out var shape)) return shape;
        var d = Dimensions(fdi);
        var kind = Teeth.Kind(fdi);
        var upper = Teeth.IsUpper(fdi);
        var w = d.Width;
        var h = d.CrownHeight;
        var molar = Teeth.IsMolar(fdi);
        var wc = w * (molar ? 0.8 : kind is ToothKind.FirstPremolar or ToothKind.SecondPremolar ? 0.7 : 0.66);
        shape = new SideShape { Dim = d, CervicalWidth = wc };

        Point[] crown = kind switch
        {
            ToothKind.CentralIncisor or ToothKind.LateralIncisor => new[]
            {
                new Point(-wc / 2, 0), new Point(-w * 0.46, -h * 0.4), new Point(-w * 0.5, -h * 0.76), new Point(-w * 0.45, -h * 0.97),
                new Point(0, -h), new Point(w * 0.4, -h * 0.95), new Point(w * 0.5, -h * 0.72), new Point(w * 0.46, -h * 0.38),
                new Point(wc / 2, 0), new Point(0, h * 0.07)
            },
            ToothKind.Canine => new[]
            {
                new Point(-wc / 2, 0), new Point(-w * 0.46, -h * 0.38), new Point(-w * 0.48, -h * 0.64), new Point(-w * 0.27, -h * 0.87),
                new Point(0, -h), new Point(w * 0.3, -h * 0.82), new Point(w * 0.5, -h * 0.6), new Point(w * 0.46, -h * 0.35),
                new Point(wc / 2, 0), new Point(0, h * 0.07)
            },
            ToothKind.FirstPremolar or ToothKind.SecondPremolar => new[]
            {
                new Point(-wc / 2, 0), new Point(-w * 0.47, -h * 0.4), new Point(-w * 0.48, -h * 0.72), new Point(-w * 0.26, -h * 0.91),
                new Point(0, -h), new Point(w * 0.27, -h * 0.89), new Point(w * 0.49, -h * 0.7), new Point(w * 0.46, -h * 0.38),
                new Point(wc / 2, 0), new Point(0, h * 0.05)
            },
            _ => new[]
            {
                new Point(-wc / 2, 0), new Point(-w * 0.48, -h * 0.38), new Point(-w * 0.48, -h * 0.76), new Point(-w * 0.3, -h * 0.99),
                new Point(-w * 0.12, -h * 0.93), new Point(0, -h * 0.84), new Point(w * 0.12, -h * 0.91), new Point(w * 0.3, -h * 0.96),
                new Point(w * 0.47, -h * 0.74), new Point(w * 0.48, -h * 0.38), new Point(wc / 2, 0), new Point(0, h * 0.04)
            }
        };
        shape.Crown = CatmullClosed(crown);

        void Root(double x0, double halfWidth, double apexX, double length)
        {
            var left = new List<Point>();
            var right = new List<Point>();
            var canal = new List<Point>();
            foreach (var f in new[] { 0.0, 0.18, 0.38, 0.58, 0.76, 0.9, 0.98 })
            {
                var cx = x0 + (apexX - x0) * Math.Pow(f, 1.5);
                var hw = halfWidth * (1 - 0.86 * Math.Pow(f, 1.55));
                var y = -0.35 + f * (length + 0.35);
                left.Add(new Point(cx - hw, y));
                right.Add(new Point(cx + hw, y));
                canal.Add(new Point(cx, Math.Max(y, 0)));
            }
            var pts = new List<Point>(left) { new(apexX, length) };
            right.Reverse();
            pts.AddRange(right);
            shape.Roots.Add(SmoothClosed(pts.ToArray()));
            canal.Add(new Point(apexX, length * 0.97));
            shape.Canals.Add(canal.ToArray());
        }

        var len = d.RootLength;
        if (!molar)
            Root(0, wc * 0.47, kind == ToothKind.Canine ? 0.9 : 0.6, len);
        else if (kind == ToothKind.ThirdMolar)
            Root(0, wc * 0.44, 0.9, len);
        else if (upper)
        {
            var spread = kind == ToothKind.FirstMolar ? 1.0 : 0.72;
            Root(0, wc * 0.2, 0.1, len * 0.96);                                  // palatal, behind
            Root(-wc * 0.27, wc * 0.2, -wc * 0.27 - 0.9 * spread, len);            // mesio-buccal
            Root(wc * 0.27, wc * 0.19, wc * 0.27 + 1.1 * spread, len * 0.92);      // disto-buccal
        }
        else
        {
            var spread = kind == ToothKind.FirstMolar ? 1.0 : 0.62;
            Root(-wc * 0.26, wc * 0.22, -wc * 0.26 - 0.5 * spread, len);
            Root(wc * 0.27, wc * 0.2, wc * 0.27 + 1.5 * spread, len * 0.93);
        }

        SideCache[fdi] = shape;
        return shape;
    }

    private static readonly IBrush CrownSideBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0.1, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.95, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Palette.Enamel, 0), new GradientStop(Palette.Enamel, 0.4), new GradientStop(Palette.EnamelShade, 1)
        }
    }.ToImmutable();

    private static readonly IBrush ProstheticSideBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0.1, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.95, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#FFF9EA"), 0), new GradientStop(Color.Parse("#F5E6C2"), 0.55), new GradientStop(Color.Parse("#E4C98F"), 1)
        }
    }.ToImmutable();

    private static readonly IBrush RootBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Palette.DentineShade, 0), new GradientStop(Palette.Dentine, 0.38), new GradientStop(Palette.DentineShade, 1)
        }
    }.ToImmutable();

    private static readonly IBrush BackRootBrush = Palette.Brush(Palette.Mix(Palette.DentineShade, Palette.DentineLine, 0.3));

    private static readonly IBrush SteelBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#8A96A1"), 0), new GradientStop(Color.Parse("#DDE2E6"), 0.4), new GradientStop(Color.Parse("#7F8B96"), 1)
        }
    }.ToImmutable();

    /// <summary>
    /// Draws the tooth from the side with crown, roots and recorded conditions. Call inside a side transform.
    /// </summary>
    public static void DrawSide(DrawingContext dc, int fdi, ToothState st, double scale, double overlayOpacity = 1, bool drawRoots = true)
    {
        var shape = Side(fdi);
        var d = shape.Dim;
        var w = d.Width;
        var h = d.CrownHeight;
        var molar = Teeth.IsMolar(fdi);

        if (st.Missing && !st.Implant)
        {
            var ghost = P(Palette.Of(Condition.Missing), 1.0, scale, 0.85, true);
            if (drawRoots)
                foreach (var r in shape.Roots) dc.DrawGeometry(null, ghost, r);
            dc.DrawGeometry(Palette.Brush(Palette.PaperDeep, 0.35), ghost, shape.Crown);
            return;
        }

        var rootPen = P(Palette.DentineLine, 0.9, scale);
        if (st.Implant)
        {
            if (drawRoots)
            {
                var top = 0.5;
                var bottom = d.RootLength * 0.8;
                var hwTop = molar ? 2.3 : 1.9;
                var hwBottom = hwTop * 0.68;
                var body = Polygon(new[]
                {
                    new Point(-hwTop, top), new Point(hwTop, top), new Point(hwBottom, bottom - 0.8),
                    new Point(hwBottom * 0.6, bottom), new Point(-hwBottom * 0.6, bottom), new Point(-hwBottom, bottom - 0.8)
                });
                dc.DrawGeometry(SteelBrush, P(Palette.Of(Condition.Implant), 0.9, scale), body);
                var thread = P(Color.Parse("#66727C"), 0.9, scale, 0.8);
                for (var y = top + 1.0; y < bottom - 0.8; y += 1.15)
                {
                    var f = (y - top) / (bottom - top);
                    var hw = hwTop + (hwBottom - hwTop) * f;
                    dc.DrawLine(thread, new Point(-hw - 0.25, y + 0.3), new Point(hw + 0.25, y - 0.3));
                }
                var abutment = Polygon(new[] { new Point(-1.2, -1.9), new Point(1.2, -1.9), new Point(1.75, 0.5), new Point(-1.75, 0.5) });
                dc.DrawGeometry(Palette.Brush(Color.Parse("#9AA5AF")), P(Color.Parse("#66727C"), 0.8, scale), abutment);
            }
        }
        else if (drawRoots)
        {
            for (var i = 0; i < shape.Roots.Count; i++)
            {
                var behind = shape.Roots.Count == 3 && i == 0;
                dc.DrawGeometry(behind ? BackRootBrush : RootBrush, rootPen, shape.Roots[i]);
            }
            if (st.RootCanal && overlayOpacity > 0.01)
            {
                using var _ = dc.PushOpacity(overlayOpacity);
                var gutta = new Pen(Palette.Brush(Palette.Of(Condition.RootCanal)), 2.2 / scale, null, PenLineCap.Round, PenLineJoin.Round);
                foreach (var canal in shape.Canals)
                {
                    var pts = new List<Point> { new(canal[0].X * 0.5, -h * 0.3) };
                    pts.AddRange(canal);
                    pts.RemoveAt(pts.Count - 1);
                    dc.DrawGeometry(null, gutta, Polyline(pts.ToArray()));
                }
            }
        }

        var prosthetic = st.Crown || st.Implant;
        dc.DrawGeometry(prosthetic ? ProstheticSideBrush : CrownSideBrush, null, shape.Crown);

        using (dc.PushGeometryClip(shape.Crown))
        {
            // Soft highlight and developmental grooves.
            dc.DrawEllipse(Palette.Brush(Colors.White, 0.5), null, new Point(-w * 0.16, -h * 0.58), w * 0.13, h * 0.26);
            var groove = P(Palette.EnamelLine, 0.8, scale, 0.42);
            if (molar)
                dc.DrawGeometry(null, groove, Curve(new Point(0, -h * 0.86), new Point(w * 0.03, -h * 0.6), new Point(-w * 0.01, -h * 0.36)));
            else if (Teeth.IsAnterior(fdi) && Teeth.Kind(fdi) != ToothKind.Canine)
            {
                dc.DrawLine(groove, new Point(-w * 0.16, -h * 0.97), new Point(-w * 0.13, -h * 0.62));
                dc.DrawLine(groove, new Point(w * 0.15, -h * 0.96), new Point(w * 0.12, -h * 0.62));
            }
            else
                dc.DrawGeometry(null, groove, Curve(new Point(0, -h * 0.94), new Point(w * 0.03, -h * 0.6), new Point(0, -h * 0.26)));
            // Shading towards the neck of the tooth.
            dc.DrawEllipse(Palette.Brush(Palette.EnamelEdge, 0.5), null, new Point(0, h * 0.02), w * 0.5, h * 0.14);

            if (overlayOpacity > 0.01)
            {
                using var _ = dc.PushOpacity(overlayOpacity);
                for (var k = 0; k < 5; k++)
                {
                    if (st.Surface[k] is not { } cond) continue;
                    var region = SideSurfaceRegion(k, w, h);
                    if (k == 4)
                    {
                        // Lingual surfaces face away: suggest them with a dashed outline.
                        using (dc.PushOpacity(0.4)) FillPattern(dc, region, cond, scale);
                        dc.DrawGeometry(null, P(Palette.Of(cond), 1.1, scale, 1, true), region);
                    }
                    else FillPattern(dc, region, cond, scale);
                }
                if (st.Veneer)
                {
                    var veneer = new RectangleGeometry(new Rect(-w, -h * 1.2, w * 2, h * 1.08));
                    dc.DrawGeometry(Palette.Brush(Palette.Of(Condition.Veneer), 0.3), null, veneer);
                    dc.DrawLine(P(Palette.Of(Condition.Veneer), 1.4, scale), new Point(-w, -h * 0.12), new Point(w, -h * 0.12));
                }
                if (prosthetic)
                    dc.DrawLine(P(Palette.Of(Condition.Crown), 2.4, scale), new Point(-w, -h * 0.07), new Point(w, -h * 0.07));
            }
        }

        var outline = prosthetic && overlayOpacity > 0.5 ? P(Palette.Of(Condition.Crown), 1.6, scale) : P(Palette.EnamelLine, 1.0, scale);
        dc.DrawGeometry(null, outline, shape.Crown);

        if (overlayOpacity > 0.01)
        {
            using var _ = dc.PushOpacity(overlayOpacity);
            if (st.Fracture)
            {
                var z = new[]
                {
                    new Point(-w * 0.12, -h * 0.98), new Point(w * 0.02, -h * 0.72), new Point(-w * 0.06, -h * 0.56),
                    new Point(w * 0.12, -h * 0.34), new Point(w * 0.06, -h * 0.2), new Point(w * 0.2, -h * 0.04)
                };
                dc.DrawGeometry(null, P(Palette.Of(Condition.Fracture), 1.5, scale), Polyline(z));
            }
            if (st.Watch)
            {
                var ochre = Palette.Of(Condition.Watch);
                var c = new Point(w * 0.6, -h * 1.02);
                dc.DrawEllipse(Palette.Brush(ochre, 0.22), P(ochre, 1.3, scale), c, 1.15, 1.15);
                dc.DrawEllipse(Palette.Brush(ochre), null, c, 0.42, 0.42);
            }
        }
    }

    /// <summary>Draws what is planned for the tooth as copper dashed marks over the side view.</summary>
    public static void DrawSidePlan(DrawingContext dc, int fdi, ToothState now, ToothState planned, double scale)
    {
        var shape = Side(fdi);
        var w = shape.Dim.Width;
        var h = shape.Dim.CrownHeight;
        var copper = P(Palette.Copper, 1.4, scale, 1, true);
        using (dc.PushGeometryClip(shape.Crown))
        {
            for (var k = 0; k < 5; k++)
            {
                if (planned.Surface[k] == now.Surface[k] || planned.Surface[k] is null) continue;
                var region = SideSurfaceRegion(k, w, h);
                using (dc.PushGeometryClip(region))
                    Hatch(dc, region.Bounds, P(Palette.Copper, 1.2, scale, 0.9), 0.85, false);
                dc.DrawGeometry(null, P(Palette.Copper, 1.0, scale), region);
            }
        }
        if ((planned.Crown && !now.Crown) || (planned.Veneer && !now.Veneer))
            dc.DrawGeometry(Palette.Brush(Palette.CopperPale, 0.35), copper, shape.Crown);
        if (planned.Implant && !now.Implant)
        {
            dc.DrawGeometry(Palette.Brush(Palette.CopperPale, 0.3), copper, shape.Crown);
            dc.DrawRectangle(Palette.Brush(Palette.CopperPale, 0.5), copper, new Rect(-1.9, 0.5, 3.8, shape.Dim.RootLength * 0.78), 0.8, 0.8);
        }
        if (planned.Missing && !now.Missing)
        {
            dc.DrawLine(copper, new Point(-w * 0.45, -h * 0.9), new Point(w * 0.45, -h * 0.1));
            dc.DrawLine(copper, new Point(-w * 0.45, -h * 0.1), new Point(w * 0.45, -h * 0.9));
        }
        if (planned.RootCanal && !now.RootCanal)
            foreach (var canal in shape.Canals)
                dc.DrawGeometry(null, copper, Polyline(canal));
    }

    private static Geometry SideSurfaceRegion(int surfaceIndex, double w, double h) => surfaceIndex switch
    {
        0 => new EllipseGeometry(new Rect(-w * 0.66, -h * 0.9, w * 0.42, h * 0.56)),
        1 => new EllipseGeometry(new Rect(w * 0.24, -h * 0.9, w * 0.42, h * 0.56)),
        2 => new RectangleGeometry(new Rect(-w, -h * 1.3, w * 2, h * 0.55)),
        3 => new EllipseGeometry(new Rect(-w * 0.2, -h * 0.62, w * 0.4, h * 0.4)),
        _ => new EllipseGeometry(new Rect(-w * 0.3, -h * 0.5, w * 0.6, h * 0.36))
    };

    // ───────────────────────────── Condition patterns ─────────────────────────────

    /// <summary>
    /// Fills a region with the pattern that stands for a surface condition: stippled terracotta for caries,
    /// hatched blue for composite, cross-hatched slate for amalgam, dotted green for sealant.
    /// </summary>
    public static void FillPattern(DrawingContext dc, Geometry region, Condition cond, double scale)
    {
        var colour = Palette.Of(cond);
        var bounds = region.Bounds;
        using var clip = dc.PushGeometryClip(region);
        switch (cond)
        {
            case Condition.Caries:
                dc.DrawGeometry(Palette.Brush(colour, 0.86), null, region);
                Dots(dc, bounds, Palette.Brush(Palette.Mix(colour, Colors.Black, 0.45), 0.75), 0.75, 0.17);
                break;
            case Condition.Composite:
                dc.DrawGeometry(Palette.Brush(colour, 0.62), null, region);
                Hatch(dc, bounds, new Pen(Palette.Brush(Colors.White, 0.7), 0.9 / scale), 0.8, false);
                break;
            case Condition.Amalgam:
                dc.DrawGeometry(Palette.Brush(colour, 0.92), null, region);
                Hatch(dc, bounds, new Pen(Palette.Brush(Colors.White, 0.28), 0.8 / scale), 0.75, true);
                break;
            case Condition.Sealant:
                dc.DrawGeometry(Palette.Brush(colour, 0.42), null, region);
                Dots(dc, bounds, Palette.Brush(colour, 0.9), 0.8, 0.14);
                break;
            default:
                dc.DrawGeometry(Palette.Brush(colour, 0.7), null, region);
                break;
        }
    }

    /// <summary>Draws a legend swatch for any chartable condition inside <paramref name="rect"/> (screen units).</summary>
    public static void DrawSwatch(DrawingContext dc, Condition cond, Rect rect)
    {
        var colour = Palette.Of(cond);
        var shape = new RectangleGeometry(rect, 4, 4);
        var scale = rect.Width / 9.0;
        dc.DrawGeometry(Palette.Brush(Palette.Enamel), null, shape);
        using (dc.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            var local = new RectangleGeometry(new Rect(rect.X / scale, rect.Y / scale, rect.Width / scale, rect.Height / scale), 4 / scale, 4 / scale);
            var c = local.Rect.Center;
            switch (cond)
            {
                case Condition.Caries:
                case Condition.Composite:
                case Condition.Amalgam:
                case Condition.Sealant:
                    FillPattern(dc, local, cond, scale);
                    break;
                case Condition.Crown:
                    dc.DrawGeometry(Palette.Brush(Color.Parse("#F3E2B8")), null, local);
                    dc.DrawRectangle(null, new Pen(Palette.Brush(colour), 1.7 / scale), local.Rect.Deflate(1.6), 2.2, 2.2);
                    break;
                case Condition.Implant:
                    dc.DrawEllipse(Palette.Brush(Color.Parse("#D5DBE0")), new Pen(Palette.Brush(colour), 1.1 / scale), c, 2.6, 2.6);
                    using (dc.PushTransform(Matrix.CreateTranslation(c.X, c.Y)))
                        dc.DrawGeometry(Palette.Brush(colour), null, RegularPolygon(6, 1.4));
                    break;
                case Condition.Missing:
                    dc.DrawRectangle(null, new Pen(Palette.Brush(colour), 1.1 / scale, new DashStyle(new[] { 3.0, 2.4 }, 0)), local.Rect.Deflate(1.2), 2, 2);
                    dc.DrawLine(new Pen(Palette.Brush(colour), 1.0 / scale), c + new Vector(-1.5, -1.5), c + new Vector(1.5, 1.5));
                    dc.DrawLine(new Pen(Palette.Brush(colour), 1.0 / scale), c + new Vector(-1.5, 1.5), c + new Vector(1.5, -1.5));
                    break;
                case Condition.RootCanal:
                    dc.DrawLine(new Pen(Palette.Brush(colour), 2.2 / scale, null, PenLineCap.Round), c + new Vector(0, -2.8), c + new Vector(0.6, 2.8));
                    break;
                case Condition.Veneer:
                    dc.DrawGeometry(Palette.Brush(colour, 0.3), null, local);
                    dc.DrawLine(new Pen(Palette.Brush(colour), 2.4 / scale, null, PenLineCap.Round), c + new Vector(-2.8, 2.4), c + new Vector(2.8, 2.4));
                    break;
                case Condition.Fracture:
                    dc.DrawGeometry(null, new Pen(Palette.Brush(colour), 1.5 / scale, null, PenLineCap.Round, PenLineJoin.Round),
                        Polyline(new[] { c + new Vector(-2.8, -2.6), c + new Vector(-0.6, -0.6), c + new Vector(-1.2, 0.6), c + new Vector(2.6, 2.8) }));
                    break;
                default:
                    dc.DrawEllipse(Palette.Brush(colour, 0.25), new Pen(Palette.Brush(colour), 1.3 / scale), c, 2.4, 2.4);
                    dc.DrawEllipse(Palette.Brush(colour), null, c, 0.9, 0.9);
                    break;
            }
        }
        dc.DrawGeometry(null, new Pen(Palette.Brush(Palette.EnamelLine, 0.8), 1), shape);
    }

    private static void Hatch(DrawingContext dc, Rect b, IPen pen, double spacing, bool cross)
    {
        var span = b.Width + b.Height;
        for (var o = -b.Height; o < b.Width + spacing; o += spacing)
            dc.DrawLine(pen, new Point(b.X + o, b.Bottom), new Point(b.X + o + b.Height, b.Y));
        if (!cross) return;
        for (var o = 0.0; o < span + spacing; o += spacing)
            dc.DrawLine(pen, new Point(b.X + o - b.Height, b.Y), new Point(b.X + o, b.Bottom));
    }

    private static void Dots(DrawingContext dc, Rect b, IBrush brush, double spacing, double radius)
    {
        var row = 0;
        for (var y = b.Y + spacing / 2; y < b.Bottom; y += spacing * 0.86, row++)
            for (var x = b.X + (row % 2 == 0 ? spacing / 2 : spacing); x < b.Right; x += spacing)
                dc.DrawEllipse(brush, null, new Point(x, y), radius, radius);
    }

    // ───────────────────────────── Geometry helpers ─────────────────────────────

    /// <summary>Closed curve through densely sampled points, smoothed with quadratic segments.</summary>
    public static StreamGeometry SmoothClosed(Point[] pts)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        var n = pts.Length;
        ctx.BeginFigure(Mid(pts[n - 1], pts[0]), true);
        for (var i = 0; i < n; i++)
            ctx.QuadraticBezierTo(pts[i], Mid(pts[i], pts[(i + 1) % n]), true);
        ctx.EndFigure(true);
        return g;
    }

    /// <summary>Closed Catmull-Rom spline through a handful of control points.</summary>
    public static StreamGeometry CatmullClosed(Point[] p)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        var n = p.Length;
        ctx.BeginFigure(p[0], true);
        for (var i = 0; i < n; i++)
        {
            var p0 = p[(i - 1 + n) % n];
            var p1 = p[i];
            var p2 = p[(i + 1) % n];
            var p3 = p[(i + 2) % n];
            ctx.CubicBezierTo(p1 + (p2 - p0) / 6, p2 - (p3 - p1) / 6, p2, true);
        }
        ctx.EndFigure(true);
        return g;
    }

    public static StreamGeometry Polygon(Point[] pts)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        ctx.BeginFigure(pts[0], true);
        for (var i = 1; i < pts.Length; i++) ctx.LineTo(pts[i], true);
        ctx.EndFigure(true);
        return g;
    }

    public static StreamGeometry Polyline(Point[] pts)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        ctx.BeginFigure(pts[0], false);
        for (var i = 1; i < pts.Length; i++) ctx.LineTo(pts[i], true);
        ctx.EndFigure(false);
        return g;
    }

    /// <summary>A single quadratic curve from a to c bending towards b.</summary>
    public static StreamGeometry Curve(Point a, Point b, Point c)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        ctx.BeginFigure(a, false);
        ctx.QuadraticBezierTo(b, c, true);
        ctx.EndFigure(false);
        return g;
    }

    private static StreamGeometry OpenCurve(Point[] pts, int from, int to, double inset)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        ctx.BeginFigure(pts[from] * inset, false);
        for (var i = from + 1; i <= to; i++) ctx.LineTo(pts[i % pts.Length] * inset, true);
        ctx.EndFigure(false);
        return g;
    }

    public static StreamGeometry RegularPolygon(int sides, double radius)
    {
        var pts = new Point[sides];
        for (var i = 0; i < sides; i++)
            pts[i] = new Point(radius * Math.Cos(2 * Math.PI * i / sides), radius * Math.Sin(2 * Math.PI * i / sides));
        return Polygon(pts);
    }

    private static Point Mid(Point a, Point b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    private static bool Inside(Point[] poly, Point p)
    {
        var inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            if ((poly[i].Y > p.Y) != (poly[j].Y > p.Y) &&
                p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X)
                inside = !inside;
        }
        return inside;
    }
}
