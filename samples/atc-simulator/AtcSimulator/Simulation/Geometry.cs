using System;
using System.Collections.Generic;

namespace AtcSimulator.Simulation;

/// <summary>World-space vector in nautical miles. X is east, Y is north.</summary>
public readonly record struct Vec2(double X, double Y)
{
    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec2 operator -(Vec2 a, Vec2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec2 operator *(Vec2 a, double k) => new(a.X * k, a.Y * k);
    public double Length => Math.Sqrt(X * X + Y * Y);
    public static double Dist(Vec2 a, Vec2 b) => (a - b).Length;
    public static double Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y;

    /// <summary>Unit vector for a compass bearing (0 = north, clockwise).</summary>
    public static Vec2 FromBearing(double deg, double len = 1)
    {
        var r = deg * Math.PI / 180.0;
        return new Vec2(Math.Sin(r) * len, Math.Cos(r) * len);
    }
}

public static class Geo
{
    // The fictional airspace sits in open ocean so that no coordinate maps to a real place on land.
    public const double OriginLat = 47.5;
    public const double OriginLon = -27.0;
    public const double NmPerDegLon = 60.0 * 0.67559; // cos(47.5 deg)

    public static double Norm360(double d)
    {
        d %= 360.0;
        return d < 0 ? d + 360.0 : d;
    }

    public static double Bearing(Vec2 from, Vec2 to) =>
        Norm360(Math.Atan2(to.X - from.X, to.Y - from.Y) * 180.0 / Math.PI);

    /// <summary>Signed shortest turn from a to b, in (-180, 180]. Positive is clockwise.</summary>
    public static double AngleDiff(double a, double b)
    {
        var d = (b - a) % 360.0;
        if (d > 180) d -= 360;
        if (d <= -180) d += 360;
        return d;
    }

    public static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
    public static double Lerp(double a, double b, double t) => a + (b - a) * t;

    public static bool PointInPoly(Vec2 p, IReadOnlyList<Vec2> poly)
    {
        var inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            var a = poly[i];
            var b = poly[j];
            if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        return inside;
    }

    public static double Lat(double y) => OriginLat + y / 60.0;
    public static double Lon(double x) => OriginLon + x / NmPerDegLon;

    public static string FormatLat(double y, bool minutes = true)
    {
        var v = Lat(y);
        var h = v >= 0 ? 'N' : 'S';
        v = Math.Abs(v);
        var d = (int)Math.Floor(v);
        return minutes ? $"{h}{d:00}°{(v - d) * 60:00.0}'" : $"{h}{d:00}°";
    }

    public static string FormatLon(double x, bool minutes = true)
    {
        var v = Lon(x);
        var h = v >= 0 ? 'E' : 'W';
        v = Math.Abs(v);
        var d = (int)Math.Floor(v);
        return minutes ? $"{h}{d:000}°{(v - d) * 60:00.0}'" : $"{h}{d:000}°";
    }

    public static string Fl(double altFt) =>
        altFt < 5500 ? $"A{Math.Round(altFt / 100.0):00}" : $"{Math.Round(altFt / 100.0):000}";
}
