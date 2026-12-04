using System.Collections.Generic;

namespace HarborRadar.Models;

public enum VesselStatus
{
    Underway,
    Anchored,
    Moored,
    Distress,
}

public enum VesselKind
{
    Cargo,
    Tanker,
    Ferry,
    Tug,
    Pilot,
    Fishing,
    Yacht,
    Patrol,
}

/// <summary>What never changes about a vessel.</summary>
public sealed record VesselInfo(int Mmsi, string Name, string CallSign, VesselKind Kind, int LengthM);

/// <summary>One recorded fix. Positions are nautical miles east (X) and north (Y) of the radar station.</summary>
public sealed class TrackPoint
{
    /// <summary>Unix time in milliseconds.</summary>
    public long T { get; set; }

    public double X { get; set; }

    public double Y { get; set; }

    /// <summary>Speed over ground, knots.</summary>
    public double Sog { get; set; }

    /// <summary>Course over ground, degrees true.</summary>
    public double Cog { get; set; }
}

/// <summary>The stored state of one vessel, including where it is in its passage plan.</summary>
public sealed class VesselRecord
{
    public int Mmsi { get; set; }

    public double X { get; set; }

    public double Y { get; set; }

    public double Sog { get; set; }

    public double Cog { get; set; }

    public double Hdg { get; set; }

    public VesselStatus Status { get; set; }

    public int Leg { get; set; }

    public double LegClock { get; set; }

    public List<TrackPoint> Track { get; set; } = [];
}

/// <summary>Everything the backend persists about the harbour.</summary>
public sealed class HarborSnapshot
{
    public int Version { get; set; }

    /// <summary>Unix time in milliseconds when this snapshot was written.</summary>
    public long SavedAt { get; set; }

    public double SimSeconds { get; set; }

    public List<VesselRecord> Vessels { get; set; } = [];
}

/// <summary>Operator preferences, stored next to the snapshot.</summary>
public sealed class StationSettings
{
    public string Theme { get; set; } = "green";

    public double RangeNm { get; set; } = 6;
}

/// <summary>A live position report for one vessel. <see cref="Fix"/> is set when a new track point was recorded.</summary>
public readonly record struct VesselReport(
    int Mmsi,
    double X,
    double Y,
    double Sog,
    double Cog,
    double Hdg,
    VesselStatus Status,
    TrackPoint? Fix);
