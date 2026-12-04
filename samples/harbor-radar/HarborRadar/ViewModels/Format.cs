using System;
using System.Globalization;
using HarborRadar.Models;

namespace HarborRadar.ViewModels;

/// <summary>How numbers are written on the display: fixed widths, no locale surprises.</summary>
public static class Format
{
    public static string Knots(double knots) => knots.ToString("0.0", CultureInfo.InvariantCulture);

    public static string Miles(double miles) => miles.ToString("0.00", CultureInfo.InvariantCulture);

    public static string Range(double miles) =>
        miles.ToString(miles < 1 ? "0.00" : "0.0", CultureInfo.InvariantCulture);

    /// <summary>Three digits, as a bearing is spoken: 045, not 45.</summary>
    public static string Degrees(double degrees)
    {
        var whole = (int)Math.Round(Geo.Normalize(degrees)) % 360;
        return whole.ToString("000", CultureInfo.InvariantCulture) + "°";
    }

    public static string Clock(DateTime utc) => utc.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "Z";

    public static string Clock(long unixMs) => Clock(DateTimeOffset.FromUnixTimeMilliseconds(unixMs).UtcDateTime);

    public static string Status(VesselStatus status) => status switch
    {
        VesselStatus.Underway => "UNDERWAY",
        VesselStatus.Anchored => "AT ANCHOR",
        VesselStatus.Moored => "MOORED",
        _ => "DISTRESS",
    };
}
