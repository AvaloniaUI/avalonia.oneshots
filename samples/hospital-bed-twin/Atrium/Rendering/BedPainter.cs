using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Atrium.Models;

namespace Atrium.Rendering;

/// <summary>Draws beds: the frame, bedding coloured by status, the bedside marker lamp and the status symbol.</summary>
public static class BedPainter
{
    public const double AnimMs = 1300;

    static readonly Color FrameSideX = Color.Parse("#B8BFCE");
    static readonly Color FrameSideY = Color.Parse("#CCD2DE");
    static readonly Color MattressC = Color.Parse("#FBFAF6");
    static readonly Color HeadC = Color.Parse("#C3CADB");
    static readonly Color HeadTopC = Color.Parse("#DDE2EC");

    static readonly Dictionary<uint, IBrush> _glows = new();

    /// <summary>A soft radial glow for the bedside lamp.</summary>
    public static IBrush Glow(Color c)
    {
        uint k = c.ToUInt32();
        if (_glows.TryGetValue(k, out var b)) return b;
        var rb = new RadialGradientBrush();
        rb.GradientStops.Add(new GradientStop(Palette.WithAlpha(c, 0.55), 0));
        rb.GradientStops.Add(new GradientStop(Palette.WithAlpha(c, 0.18), 0.45));
        rb.GradientStops.Add(new GradientStop(Palette.WithAlpha(c, 0), 1));
        b = rb.ToImmutable();
        _glows[k] = b;
        return b;
    }

    /// <summary>0..1 progress of the status-change animation, or 1 when settled.</summary>
    public static double ChangeProgress(Bed bed, long now)
    {
        double t = (now - bed.ChangedTick) / AnimMs;
        return t >= 1 || t < 0 ? 1 : t;
    }

    public static Color Bedding(Bed bed, double t) =>
        t >= 1 ? Palette.BeddingOf(bed.Status) : Palette.Lerp(Palette.BeddingOf(bed.PreviousStatus), Palette.BeddingOf(bed.Status), Ease(t * 1.6));

    static double Ease(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>
    /// Draws one bed. The caller has pushed the floor's unit-space transform; <paramref name="zoom"/> converts
    /// screen pixels to unit lengths for pens. Detail 0 draws only the bedding, 1 adds the frame and marker, 2 everything.
    /// </summary>
    public static void Draw(DrawingContext dc, BedArt art, double zoom, int detail, long now, double vertical, bool dim)
    {
        var bed = art.Bed;
        double t = ChangeProgress(bed, now);
        double px = 1 / zoom;
        var bedding = Bedding(bed, t);
        var outline = Palette.Pen(Palette.WithAlpha(Palette.Ink, dim ? 0.3 : 0.7), 0.7 * px);

        DrawingContext.PushedState? lift = null;
        if (t < 1)
        {
            // A small hop when the status changes, so changes are noticeable across the model.
            double hop = Math.Sin(Math.PI * Math.Min(1, t * 1.8)) * 0.35 * Math.Max(0.3, vertical);
            lift = dc.PushTransform(Matrix.CreateTranslation(0, -hop));
        }

        if (detail >= 1)
        {
            dc.DrawGeometry(Palette.Brush(FrameSideX), outline, art.FrameX);
            dc.DrawGeometry(Palette.Brush(FrameSideY), outline, art.FrameY);
        }
        dc.DrawGeometry(Palette.Brush(MattressC), outline, art.Mattress);
        dc.DrawGeometry(Palette.Brush(bedding), detail >= 1 ? outline : null, art.Blanket);
        if (detail >= 1)
        {
            dc.DrawGeometry(Palette.Brush(Colors.White), Palette.Pen(Palette.WithAlpha(Palette.Ink, 0.35), 0.5 * px), art.Pillow);
            if (bed.Status == BedStatus.Occupied && bed.Patient is { } p)
            {
                int hsh = Stable.Hash(p.Id);
                var skin = (hsh % 5) switch { 0 => Color.Parse("#E9C6A5"), 1 => Color.Parse("#C99B77"), 2 => Color.Parse("#8E6448"), 3 => Color.Parse("#F1D2B8"), _ => Color.Parse("#B07F5D") };
                var hair = (hsh / 5 % 4) switch { 0 => Color.Parse("#3B2A22"), 1 => Color.Parse("#8A6A4A"), 2 => Color.Parse("#C9C3BA"), _ => Color.Parse("#1F1B1A") };
                double r = bed.Kind == BedKind.Cot ? 0.13 : 0.17;
                dc.DrawEllipse(Palette.Brush(hair), null, art.HeadSpot + new Vector(0, -0.02), r * 1.06, r * 0.98);
                dc.DrawEllipse(Palette.Brush(skin), Palette.Pen(Palette.WithAlpha(Palette.Ink, 0.4), 0.4 * px), art.HeadSpot + new Vector(0, 0.03), r * 0.86, r * 0.84);
            }
            dc.DrawGeometry(Palette.Brush(HeadC), outline, art.HeadSides);
            dc.DrawGeometry(Palette.Brush(HeadTopC), outline, art.HeadTop);
        }
        lift?.Dispose();

        if (detail >= 1)
            DrawMarker(dc, art.Marker, bed.Status, zoom, now, t);
    }

    /// <summary>The bedside marker lamp: a lit dot with a glow, pulsing gently for transitional states.</summary>
    public static void DrawMarker(DrawingContext dc, Point at, BedStatus status, double zoom, long now, double changeT)
    {
        var c = Palette.MarkerOf(status);
        double px = 1 / zoom;
        double pulse = status switch
        {
            BedStatus.Reserved => 0.5 + 0.5 * Math.Sin(now / 420.0),
            BedStatus.Cleaning => 0.5 + 0.5 * Math.Sin(now / 650.0),
            BedStatus.Maintenance => (now / 600) % 2 == 0 ? 1 : 0.35,
            _ => 1,
        };
        double gr = Math.Max(0.45, 5 * px) * (0.8 + 0.4 * pulse);
        dc.DrawEllipse(Glow(c), null, at, gr, gr);
        double r = Math.Max(0.13, 2.1 * px);
        // A pale ring inside the dot gives it a lamp-like look.
        dc.DrawEllipse(Palette.Brush(c), Palette.Pen(Colors.White, 0.8 * px), at, r, r);
        if (changeT < 1)
        {
            double rr = r + (1.2 + 1.6 * changeT) * Math.Max(0.4, 6 * px) * changeT;
            dc.DrawEllipse(null, Palette.Pen(Palette.WithAlpha(c, 1 - changeT), 1.6 * px), at, rr, rr);
        }
    }

    /// <summary>A round status badge with a small symbol, drawn in screen space.</summary>
    public static void DrawBadge(DrawingContext dc, Point at, BedStatus status, double size, double alpha = 1)
    {
        var c = Palette.MarkerOf(status);
        double r = size / 2;
        dc.DrawEllipse(Palette.Brush(Colors.White, alpha), Palette.Pen(Palette.WithAlpha(c, alpha), 1.2), at, r, r);
        var pen = Palette.Pen(Palette.WithAlpha(c, alpha), Math.Max(1.1, size * 0.11));
        var fill = Palette.Brush(c, alpha);
        double s = size * 0.26;
        switch (status)
        {
            case BedStatus.Occupied: // person
                dc.DrawEllipse(fill, null, at + new Vector(0, -s * 0.55), s * 0.42, s * 0.42);
                var body = new StreamGeometry();
                using (var g = body.Open())
                {
                    g.BeginFigure(at + new Vector(-s * 0.85, s * 1.0), true);
                    g.ArcTo(at + new Vector(s * 0.85, s * 1.0), new Size(s * 0.85, s * 0.8), 0, false, SweepDirection.Clockwise);
                    g.EndFigure(true);
                }
                dc.DrawGeometry(fill, null, body);
                break;
            case BedStatus.Available: // check
                var ck = new StreamGeometry();
                using (var g = ck.Open())
                {
                    g.BeginFigure(at + new Vector(-s * 0.9, 0), false);
                    g.LineTo(at + new Vector(-s * 0.25, s * 0.65));
                    g.LineTo(at + new Vector(s * 0.95, -s * 0.7));
                    g.EndFigure(false);
                }
                dc.DrawGeometry(null, pen, ck);
                break;
            case BedStatus.Reserved: // bookmark
                var bm = new StreamGeometry();
                using (var g = bm.Open())
                {
                    g.BeginFigure(at + new Vector(-s * 0.6, -s), true);
                    g.LineTo(at + new Vector(s * 0.6, -s));
                    g.LineTo(at + new Vector(s * 0.6, s));
                    g.LineTo(at + new Vector(0, s * 0.45));
                    g.LineTo(at + new Vector(-s * 0.6, s));
                    g.EndFigure(true);
                }
                dc.DrawGeometry(fill, null, bm);
                break;
            case BedStatus.Cleaning: // droplet
                var dp = new StreamGeometry();
                using (var g = dp.Open())
                {
                    g.BeginFigure(at + new Vector(0, -s * 1.05), true);
                    g.QuadraticBezierTo(at + new Vector(s * 0.85, s * 0.1), at + new Vector(s * 0.55, s * 0.6));
                    g.ArcTo(at + new Vector(-s * 0.55, s * 0.6), new Size(s * 0.62, s * 0.62), 0, false, SweepDirection.Clockwise);
                    g.QuadraticBezierTo(at + new Vector(-s * 0.85, s * 0.1), at + new Vector(0, -s * 1.05));
                    g.EndFigure(true);
                }
                dc.DrawGeometry(fill, null, dp);
                break;
            case BedStatus.Maintenance: // wrench
                dc.DrawLine(pen, at + new Vector(-s * 0.75, s * 0.75), at + new Vector(s * 0.3, -s * 0.3));
                dc.DrawEllipse(null, pen, at + new Vector(s * 0.45, -s * 0.45), s * 0.42, s * 0.42);
                break;
            default: // cross
                dc.DrawLine(pen, at + new Vector(-s * 0.7, -s * 0.7), at + new Vector(s * 0.7, s * 0.7));
                dc.DrawLine(pen, at + new Vector(-s * 0.7, s * 0.7), at + new Vector(s * 0.7, -s * 0.7));
                break;
        }
    }
}
