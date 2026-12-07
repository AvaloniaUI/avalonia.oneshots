using System;
using System.Globalization;

namespace Taktwerk.Sim;

/// <summary>Double precision vector used by the simulation (work coordinates, millimetres).</summary>
public readonly struct Vec3
{
    public readonly double X, Y, Z;

    public Vec3(double x, double y, double z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3 operator *(Vec3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);

    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

    public static Vec3 Lerp(Vec3 a, Vec3 b, double t) =>
        new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);

    public static double Dist(Vec3 a, Vec3 b) => (a - b).Length;

    public Vec3 WithZ(double z) => new(X, Y, z);
}

/// <summary>Colours that describe how a workpiece material looks, raw and freshly cut.</summary>
public sealed class MaterialLook
{
    public string Name { get; }
    public byte RawR { get; }
    public byte RawG { get; }
    public byte RawB { get; }
    public byte CutR { get; }
    public byte CutG { get; }
    public byte CutB { get; }
    public float Gloss { get; }

    public MaterialLook(string name, byte rawR, byte rawG, byte rawB, byte cutR, byte cutG, byte cutB, float gloss)
    {
        Name = name;
        RawR = rawR;
        RawG = rawG;
        RawB = rawB;
        CutR = cutR;
        CutG = cutG;
        CutB = cutB;
        Gloss = gloss;
    }

    public static readonly MaterialLook Aluminium = new("ALUMINIUM", 138, 144, 152, 212, 218, 226, 1.0f);
    public static readonly MaterialLook Brass = new("BRASS", 142, 110, 52, 232, 190, 98, 1.1f);
    public static readonly MaterialLook Titanium = new("TITANIUM", 112, 108, 104, 178, 171, 166, 0.8f);
    public static readonly MaterialLook Steel = new("STEEL", 84, 90, 100, 150, 160, 174, 0.9f);

    public static readonly MaterialLook[] All = { Aluminium, Brass, Titanium, Steel };
}

/// <summary>Small signed-distance and number helpers shared by the project definitions.</summary>
public static class Geo
{
    public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Signed distance to a rounded rectangle centred on (cx, cy).</summary>
    public static double Box(double x, double y, double cx, double cy, double hx, double hy, double r)
    {
        double qx = Math.Abs(x - cx) - hx + r;
        double qy = Math.Abs(y - cy) - hy + r;
        double ox = Math.Max(qx, 0), oy = Math.Max(qy, 0);
        return Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0) - r;
    }

    public static double Circle(double x, double y, double cx, double cy, double r)
    {
        double dx = x - cx, dy = y - cy;
        return Math.Sqrt(dx * dx + dy * dy) - r;
    }

    /// <summary>Distance from a point to a line segment.</summary>
    public static double Segment(double x, double y, double ax, double ay, double bx, double by)
    {
        double vx = bx - ax, vy = by - ay, wx = x - ax, wy = y - ay;
        double t = Math.Clamp((wx * vx + wy * vy) / (vx * vx + vy * vy), 0, 1);
        double dx = wx - vx * t, dy = wy - vy * t;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    public static double Smooth(double e0, double e1, double x)
    {
        double t = Math.Clamp((x - e0) / (e1 - e0), 0, 1);
        return t * t * (3 - 2 * t);
    }

    public static double Lerp(double a, double b, double t) => a + (b - a) * t;

    /// <summary>Deterministic pseudo random value in [0, 1) from an integer seed.</summary>
    public static double Hash(int n)
    {
        unchecked
        {
            uint h = (uint)n * 747796405u + 2891336453u;
            h = ((h >> (int)((h >> 28) + 4)) ^ h) * 277803737u;
            h ^= h >> 22;
            return (h & 0xFFFFFF) / 16777216.0;
        }
    }

    /// <summary>Formats a coordinate word the way a controller prints it: trailing dot for whole numbers.</summary>
    public static string Num(double v)
    {
        if (Math.Abs(v) < 0.0005) v = 0;
        string s = v.ToString("0.###", Inv);
        return s.Contains('.') ? s : s + ".";
    }

    public static string Clock(double seconds)
    {
        if (seconds < 0) seconds = 0;
        int s = (int)Math.Round(seconds);
        return string.Create(Inv, $"{s / 3600:00}:{s / 60 % 60:00}:{s % 60:00}");
    }
}
