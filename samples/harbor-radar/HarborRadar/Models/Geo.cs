using System;

namespace HarborRadar.Models;

/// <summary>Flat-earth helpers. Bearings are degrees true: 0 is north, 90 is east.</summary>
public static class Geo
{
    public static double Distance(double x, double y) => Math.Sqrt((x * x) + (y * y));

    public static double Bearing(double dx, double dy) => Normalize(Math.Atan2(dx, dy) * 180 / Math.PI);

    public static double Normalize(double degrees)
    {
        degrees %= 360;
        return degrees < 0 ? degrees + 360 : degrees;
    }

    /// <summary>Shortest signed turn from one bearing to another, in the range -180 to 180.</summary>
    public static double Turn(double from, double to)
    {
        var d = Normalize(to - from);
        return d > 180 ? d - 360 : d;
    }
}
