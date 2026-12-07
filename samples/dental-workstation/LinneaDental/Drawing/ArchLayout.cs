using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using LinneaDental.Models;

namespace LinneaDental.Drawing;

/// <summary>Where a tooth sits in an arch: its centre and the unit vectors of its local frame.</summary>
public readonly record struct ToothPose(Point Centre, Vector Distal, Vector Buccal);

public enum ArchArrangement
{
    /// <summary>Upper arch above the lower arch, as when looking into an open mouth.</summary>
    Stacked,
    /// <summary>Upper arch on the left, lower arch on the right. Used when the space is wide and short.</summary>
    SideBySide
}

/// <summary>
/// Places the 32 teeth along natural dental arches. Each arch is a half ellipse through the front teeth
/// that runs on into gently diverging straight segments for the molars. All coordinates are millimetres
/// with the origin at the top-left corner of the bounding box.
/// </summary>
public static class ArchLayout
{
    public sealed class Result
    {
        public Dictionary<int, ToothPose> Poses { get; } = new();
        public Size Size { get; init; }
        /// <summary>Centre of the open space inside each arch, for captions.</summary>
        public Point UpperInterior { get; init; }
        public Point LowerInterior { get; init; }
    }

    private const double Gap = 0.28;
    /// <summary>Space kept around the arches for FDI numbers.</summary>
    public const double LabelMargin = 5.2;

    private static readonly Dictionary<ArchArrangement, Result> Cache = new();

    public static Result Get(ArchArrangement arrangement)
    {
        if (Cache.TryGetValue(arrangement, out var r)) return r;
        var upper = Arch(true);
        var lower = Arch(false);
        var ub = Bounds(upper);
        var lb = Bounds(lower);

        Vector upperShift, lowerShift;
        Size size;
        if (arrangement == ArchArrangement.Stacked)
        {
            var width = Math.Max(ub.Width, lb.Width) + 2 * LabelMargin;
            upperShift = new Vector(width / 2, LabelMargin - ub.Top);
            var lowerTop = LabelMargin + ub.Height + 4.5;
            lowerShift = new Vector(width / 2, lowerTop - lb.Top);
            size = new Size(width, lowerTop + lb.Height + LabelMargin);
        }
        else
        {
            var height = Math.Max(ub.Height, lb.Height) + 2 * LabelMargin;
            var uw = ub.Width + 2 * LabelMargin;
            var lw = lb.Width + 2 * LabelMargin;
            upperShift = new Vector(uw / 2, LabelMargin + (height - 2 * LabelMargin - ub.Height) / 2 - ub.Top);
            lowerShift = new Vector(uw + 3 + lw / 2, LabelMargin + (height - 2 * LabelMargin - lb.Height) / 2 - lb.Top);
            size = new Size(uw + 3 + lw, height);
        }

        r = new Result
        {
            Size = size,
            UpperInterior = new Point(upperShift.X, upperShift.Y + ub.Top + ub.Height * 0.62),
            LowerInterior = new Point(lowerShift.X, lowerShift.Y + lb.Top + lb.Height * 0.38)
        };
        foreach (var (fdi, pose) in upper) r.Poses[fdi] = pose with { Centre = pose.Centre + upperShift };
        foreach (var (fdi, pose) in lower) r.Poses[fdi] = pose with { Centre = pose.Centre + lowerShift };
        Cache[arrangement] = r;
        return r;
    }

    /// <summary>One arch around the origin: midline at x = 0, front teeth towards -y (upper) or +y (lower).</summary>
    public static Dictionary<int, ToothPose> Arch(bool upper)
    {
        var a = upper ? 26.5 : 24.5;
        var b = upper ? 37.0 : 33.5;
        var curve = new List<Point>();
        for (var i = 0; i <= 240; i++)
        {
            var t = Math.PI / 2 * i / 240;
            curve.Add(new Point(a * Math.Sin(t), -b * Math.Cos(t)));
        }
        var dir = new Vector(Math.Sin(5 * Math.PI / 180), Math.Cos(5 * Math.PI / 180));
        for (var i = 1; i <= 140; i++) curve.Add(new Point(a, 0) + dir * (i * 0.25));
        var cumulative = new double[curve.Count];
        for (var i = 1; i < curve.Count; i++)
            cumulative[i] = cumulative[i - 1] + Distance(curve[i - 1], curve[i]);

        var poses = new Dictionary<int, ToothPose>();
        var s = Gap / 2;
        for (var pos = 1; pos <= 8; pos++)
        {
            var leftFdi = (upper ? 10 : 40) + pos;   // patient's right, viewer's left
            var rightFdi = (upper ? 20 : 30) + pos;  // patient's left, viewer's right
            var w = ToothArt.Dimensions(rightFdi).Width;
            var at = s + w / 2;
            s += w + Gap;
            var k = Array.FindIndex(cumulative, c => c >= at);
            if (k <= 0) k = 1;
            var f = (at - cumulative[k - 1]) / Math.Max(1e-6, cumulative[k] - cumulative[k - 1]);
            var p = curve[k - 1] + (curve[k] - curve[k - 1]) * f;
            var tangent = Normalise(curve[k] - curve[k - 1]);
            var normal = new Vector(tangent.Y, -tangent.X);
            var flip = upper ? 1 : -1;
            poses[rightFdi] = new ToothPose(new Point(p.X, p.Y * flip), new Vector(tangent.X, tangent.Y * flip), new Vector(normal.X, normal.Y * flip));
            poses[leftFdi] = new ToothPose(new Point(-p.X, p.Y * flip), new Vector(-tangent.X, tangent.Y * flip), new Vector(-normal.X, normal.Y * flip));
        }
        return poses;
    }

    private static Rect Bounds(Dictionary<int, ToothPose> arch)
    {
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        foreach (var (fdi, pose) in arch)
        {
            var d = ToothArt.Dimensions(fdi);
            var half = Math.Max(d.Width, d.Depth) / 2;
            x0 = Math.Min(x0, pose.Centre.X - half);
            x1 = Math.Max(x1, pose.Centre.X + half);
            y0 = Math.Min(y0, pose.Centre.Y - half);
            y1 = Math.Max(y1, pose.Centre.Y + half);
        }
        return new Rect(x0, y0, x1 - x0, y1 - y0);
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static Vector Normalise(Point p)
    {
        var l = Math.Sqrt(p.X * p.X + p.Y * p.Y);
        return l < 1e-9 ? new Vector(1, 0) : new Vector(p.X / l, p.Y / l);
    }
}

/// <summary>
/// The agreed geometry of every synthetic image: where each tooth appears. The image synthesiser draws
/// teeth into these regions and the rest of the app (chart highlighting, seeded annotations, journal
/// thumbnails) relies on the same regions, so the two always line up.
/// </summary>
public static class ImageLayout
{
    /// <summary>Width divided by height.</summary>
    public static double Aspect(ImageKind kind) => kind switch
    {
        ImageKind.Panoramic => 2.0,
        ImageKind.IntraoralFrontal => 1.5,
        _ => 4.0 / 3.0
    };

    /// <summary>
    /// Vertical position (0..1) of the biting plane at a horizontal position (0..1) in the panoramic view.
    /// It rises towards the edges, giving the familiar gentle smile line.
    /// </summary>
    public static double PanoramicOcclusalY(double x)
    {
        var u = (x - 0.5) / 0.37;
        return 0.5 - 0.075 * u * u;
    }

    /// <summary>Teeth in a row of the image from the viewer's left to right.</summary>
    public static (int[] Upper, int[] Lower) Rows(ImageKind kind) => kind switch
    {
        ImageKind.Panoramic => (Teeth.Upper, Teeth.Lower),
        ImageKind.BitewingRight => (new[] { 17, 16, 15, 14 }, new[] { 47, 46, 45, 44 }),
        ImageKind.BitewingLeft => (new[] { 24, 25, 26, 27 }, new[] { 34, 35, 36, 37 }),
        ImageKind.IntraoralFrontal => (new[] { 13, 12, 11, 21, 22, 23 }, new[] { 43, 42, 41, 31, 32, 33 }),
        ImageKind.IntraoralUpper => (Teeth.Upper, Array.Empty<int>()),
        _ => (Array.Empty<int>(), Teeth.Lower)
    };

    /// <summary>
    /// The normalised rectangle (0..1 in both axes) a tooth occupies in an image of the given kind,
    /// or an empty rectangle when the image does not show the tooth. For radiographs and the frontal
    /// photograph the rectangle spans the tooth from biting edge to root tip (or to the image edge).
    /// </summary>
    public static Rect ToothRegion(ImageKind kind, int fdi)
    {
        var (upperRow, lowerRow) = Rows(kind);
        var isUpper = Teeth.IsUpper(fdi);
        var row = isUpper ? upperRow : lowerRow;
        var index = Array.IndexOf(row, fdi);
        if (index < 0) return default;

        if (kind is ImageKind.IntraoralUpper or ImageKind.IntraoralLower)
        {
            var (centre, _, _, unitsPerMm) = OcclusalPlacement(kind, fdi);
            var d = ToothArt.Dimensions(fdi);
            var half = Math.Max(d.Width, d.Depth) / 2 * unitsPerMm;
            var aspect = Aspect(kind);
            return new Rect((centre.X - half) / aspect, centre.Y - half, 2 * half / aspect, 2 * half);
        }

        var (x0, x1) = kind switch
        {
            ImageKind.Panoramic => (0.13, 0.87),
            ImageKind.IntraoralFrontal => (0.2, 0.8),
            _ => (0.05, 0.95)
        };
        // The lower row is drawn at the same millimetre scale as the upper row and centred beneath it.
        var upperTotal = upperRow.Sum(t => ToothArt.Dimensions(t).Width);
        var rowTotal = row.Sum(t => ToothArt.Dimensions(t).Width);
        var perMm = kind == ImageKind.IntraoralFrontal ? (x1 - x0) / upperTotal : (x1 - x0) / rowTotal;
        var start = 0.5 - rowTotal * perMm / 2;
        var before = row.Take(index).Sum(t => ToothArt.Dimensions(t).Width);
        var w = ToothArt.Dimensions(fdi).Width * perMm;
        var left = start + before * perMm;

        switch (kind)
        {
            case ImageKind.Panoramic:
                var occ = PanoramicOcclusalY(left + w / 2);
                return isUpper ? new Rect(left, occ - 0.275, w, 0.271) : new Rect(left, occ + 0.004, w, 0.271);
            case ImageKind.IntraoralFrontal:
                return isUpper ? new Rect(left, 0.2, w, 0.335) : new Rect(left, 0.535, w, 0.265);
            default:
                return isUpper ? new Rect(left, 0.05, w, 0.445) : new Rect(left, 0.505, w, 0.445);
        }
    }

    /// <summary>
    /// For the two occlusal mirror photographs: the tooth's centre and local frame in frame units
    /// (x from 0 to <see cref="Aspect"/>, y from 0 to 1) and the number of frame units per millimetre.
    /// </summary>
    public static (Point Centre, Vector Distal, Vector Buccal, double UnitsPerMm) OcclusalPlacement(ImageKind kind, int fdi)
    {
        var upper = kind == ImageKind.IntraoralUpper;
        var arch = ArchLayout.Arch(upper);
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        foreach (var (t, pose) in arch)
        {
            var half = Math.Max(ToothArt.Dimensions(t).Width, ToothArt.Dimensions(t).Depth) / 2;
            x0 = Math.Min(x0, pose.Centre.X - half);
            x1 = Math.Max(x1, pose.Centre.X + half);
            y0 = Math.Min(y0, pose.Centre.Y - half);
            y1 = Math.Max(y1, pose.Centre.Y + half);
        }
        var aspect = Aspect(kind);
        var units = Math.Min(aspect * 0.8 / (x1 - x0), 0.86 / (y1 - y0));
        var p = arch[fdi];
        var centre = new Point(aspect / 2 + (p.Centre.X - (x0 + x1) / 2) * units, 0.5 + (p.Centre.Y - (y0 + y1) / 2) * units);
        return (centre, p.Distal, p.Buccal, units);
    }
}
