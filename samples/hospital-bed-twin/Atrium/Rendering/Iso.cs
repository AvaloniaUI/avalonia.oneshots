using System;
using Avalonia;
using Avalonia.Media;
using Atrium.Models;

namespace Atrium.Rendering;

/// <summary>
/// An orthographic axonometric projection around the building's centre. Yaw turns the model on its turntable;
/// pitch tilts it from a low isometric angle (about 30°) up to a straight-down floor plan (90°).
/// Output is in "unit" space: world metres before the zoom and pan are applied.
/// </summary>
public readonly struct Proj
{
    public readonly double Cos, Sin, SinP, CosP;
    public const double Cx = Hospital.Width / 2, Cy = Hospital.Depth / 2;

    public Proj(double yawDeg, double pitchDeg)
    {
        double y = yawDeg * Math.PI / 180, p = Math.Clamp(pitchDeg, 5, 90) * Math.PI / 180;
        Cos = Math.Cos(y); Sin = Math.Sin(y);
        SinP = Math.Sin(p); CosP = Math.Cos(p);
        if (CosP < 1e-6) CosP = 0;
    }

    public Point P(double x, double y, double z)
    {
        double dx = x - Cx, dy = y - Cy;
        double xr = dx * Cos - dy * Sin;
        double yr = dx * Sin + dy * Cos;
        return new Point(xr, yr * SinP - z * CosP);
    }

    public Point P(Point p, double z) => P(p.X, p.Y, z);

    /// <summary>Larger values are nearer the viewer.</summary>
    public double Depth(double x, double y) => (x - Cx) * Sin + (y - Cy) * Cos;

    /// <summary>True if a vertical face with this outward plan normal faces the viewer.</summary>
    public bool Faces(Vector n) => n.X * Sin + n.Y * Cos > 1e-4;

    public double Facing(Vector n) => n.X * Sin + n.Y * Cos;

    /// <summary>Back-projects a unit-space point onto the horizontal plane at height z.</summary>
    public Point Inverse(Point u, double z)
    {
        double xr = u.X;
        double yr = SinP < 1e-6 ? 0 : (u.Y + z * CosP) / SinP;
        double dx = xr * Cos + yr * Sin;
        double dy = -xr * Sin + yr * Cos;
        return new Point(dx + Cx, dy + Cy);
    }

    /// <summary>Screen-space length of one world metre along the vertical axis.</summary>
    public double Vertical => CosP;
}

/// <summary>Helpers that write projected primitives into stream geometries.</summary>
public static class Geo
{
    public static void Poly(StreamGeometryContext g, Point a, Point b, Point c, Point d)
    {
        g.BeginFigure(a, true);
        g.LineTo(b); g.LineTo(c); g.LineTo(d);
        g.EndFigure(true);
    }

    public static void Poly(StreamGeometryContext g, ReadOnlySpan<Point> pts)
    {
        if (pts.Length < 2) return;
        g.BeginFigure(pts[0], true);
        for (int i = 1; i < pts.Length; i++) g.LineTo(pts[i]);
        g.EndFigure(true);
    }

    public static void Line(StreamGeometryContext g, Point a, Point b)
    {
        g.BeginFigure(a, false);
        g.LineTo(b);
        g.EndFigure(false);
    }

    /// <summary>Top face of an axis-aligned box.</summary>
    public static void Top(StreamGeometryContext g, Proj pr, Rect r, double z) =>
        Poly(g, pr.P(r.Left, r.Top, z), pr.P(r.Right, r.Top, z), pr.P(r.Right, r.Bottom, z), pr.P(r.Left, r.Bottom, z));

    /// <summary>The visible vertical faces of an axis-aligned box, split by orientation for two-tone shading.</summary>
    public static void Sides(StreamGeometryContext gx, StreamGeometryContext gy, Proj pr, Rect r, double z0, double z1)
    {
        if (pr.CosP <= 1e-4) return;
        if (pr.Faces(new Vector(0, -1))) Poly(gy, pr.P(r.Left, r.Top, z0), pr.P(r.Right, r.Top, z0), pr.P(r.Right, r.Top, z1), pr.P(r.Left, r.Top, z1));
        if (pr.Faces(new Vector(0, 1))) Poly(gy, pr.P(r.Left, r.Bottom, z0), pr.P(r.Right, r.Bottom, z0), pr.P(r.Right, r.Bottom, z1), pr.P(r.Left, r.Bottom, z1));
        if (pr.Faces(new Vector(-1, 0))) Poly(gx, pr.P(r.Left, r.Top, z0), pr.P(r.Left, r.Bottom, z0), pr.P(r.Left, r.Bottom, z1), pr.P(r.Left, r.Top, z1));
        if (pr.Faces(new Vector(1, 0))) Poly(gx, pr.P(r.Right, r.Top, z0), pr.P(r.Right, r.Bottom, z0), pr.P(r.Right, r.Bottom, z1), pr.P(r.Right, r.Top, z1));
    }

    /// <summary>A rotated box (a bed or trolley): centre, unit head direction, length along it and width across.</summary>
    public static (Point A, Point B, Point C, Point D) Corners(Point c, Vector h, double len, double wid, double inset = 0)
    {
        var p = new Vector(-h.Y, h.X);
        double l = len / 2 - inset, w = wid / 2 - inset;
        return (c + h * l + p * w, c + h * l - p * w, c - h * l - p * w, c - h * l + p * w);
    }
}
