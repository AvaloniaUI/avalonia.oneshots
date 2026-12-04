namespace HarborRadar.Models;

/// <summary>
/// The fixed geography around the station, in nautical miles east and north of it.
/// The scope draws it and the simulated traffic steers by it.
/// </summary>
public static class HarborChart
{
    public const string StationName = "KESTREL POINT VTS";

    /// <summary>The radar loses a contact beyond this distance.</summary>
    public const double CoverageNm = 6;

    public static readonly double[] Ranges = [0.75, 1.5, 3, 6];

    /// <summary>Closed land outlines. The first is the mainland, the second the island.</summary>
    public static readonly (double X, double Y)[][] Land =
    [
        [
            (-9, 1.3), (-6.0, 1.15), (-4.2, 0.8), (-3.0, 1.0), (-2.1, 0.75), (-1.3, 0.85), (-0.7, 0.45),
            (-0.3, 0.2), (-0.12, -0.06), (0.08, -0.08), (0.22, 0.12), (0.3, 0.45), (0.22, 0.9), (0.4, 1.35),
            (0.85, 1.7), (1.5, 1.85), (2.15, 1.7), (2.6, 1.3), (2.7, 0.8), (2.95, 0.45), (3.6, 0.35),
            (4.4, 0.6), (5.3, 1.1), (6.5, 1.3), (9, 1.7), (9, 9), (-9, 9),
        ],
        [
            (-3.9, -1.2), (-3.6, -0.95), (-3.1, -1.0), (-2.85, -1.3), (-3.1, -1.65), (-3.6, -1.6),
        ],
    ];

    /// <summary>Breakwaters and piers: open lines of solid structure.</summary>
    public static readonly (double X, double Y)[][] Structures =
    [
        [(0.3, 0.42), (0.75, 0.3), (1.15, 0.28)],
        [(2.7, 0.75), (2.2, 0.4), (1.7, 0.3)],
        [(0.95, 1.72), (0.95, 1.3)],
        [(1.5, 1.85), (1.5, 1.4)],
        [(2.05, 1.72), (2.05, 1.3)],
    ];

    /// <summary>Fairway centre lines, drawn dashed.</summary>
    public static readonly (double X, double Y)[][] Fairways =
    [
        [(1.42, 0.6), (1.42, -0.1), (1.7, -1.0), (2.9, -2.8), (3.9, -4.2), (5.4, -6.0)],
        [(1.42, -0.1), (0.8, -0.9), (-0.6, -2.4), (-3.0, -4.0), (-5.5, -5.6)],
    ];

    public static readonly (double X, double Y)[] Buoys =
    [
        (1.22, -0.1), (1.62, -0.1), (1.7, -1.0), (2.9, -2.8), (3.9, -4.2), (0.8, -0.9), (-0.6, -2.4), (-3.0, -4.0),
    ];

    /// <summary>The anchorage, drawn as a dashed circle.</summary>
    public static readonly (double X, double Y, double Radius) Anchorage = (-1.5, -0.7, 0.85);
}
