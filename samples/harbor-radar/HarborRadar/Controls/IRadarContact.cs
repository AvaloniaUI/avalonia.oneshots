using System.Collections.Generic;
using HarborRadar.Models;

namespace HarborRadar.Controls;

/// <summary>What the scope needs to know to draw one contact. Positions are nautical miles from the station.</summary>
public interface IRadarContact
{
    string Name { get; }

    double X { get; }

    double Y { get; }

    double SpeedKn { get; }

    double CourseDeg { get; }

    double HeadingDeg { get; }

    VesselStatus Status { get; }

    IReadOnlyList<TrackPoint> Track { get; }
}
