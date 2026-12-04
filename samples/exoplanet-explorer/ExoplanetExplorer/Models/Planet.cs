namespace ExoplanetExplorer.Models;

/// <summary>
/// One world in the system. The physical values are the inputs; period, gravity and
/// temperature are derived from them in <see cref="StarSystem"/>. The display values
/// only affect how the world is drawn.
/// </summary>
public sealed record Planet
{
    public required string Name { get; init; }
    public required string Designation { get; init; }
    public required string Classification { get; init; }
    public required string Note { get; init; }

    // Physical inputs
    public required double SemiMajorAxisAu { get; init; }
    public required double Eccentricity { get; init; }
    public required double MassEarths { get; init; }
    public required double RadiusEarths { get; init; }
    public required double Albedo { get; init; }
    public required int DiscoveryYear { get; init; }
    public required string DiscoveryMethod { get; init; }

    // Display (compressed so every orbit fits on screen)
    public required double OrbitRadius { get; init; }
    public required double PeriapsisAngle { get; init; }
    public required double StartPhase { get; init; }
    public required double DisplayRadius { get; init; }
    public required uint BaseColor { get; init; }

    /// <summary>Colour for dots, badges and orbit highlights. Zero means use the base colour.</summary>
    public uint AccentColor { get; init; }
    public required uint FeatureColorA { get; init; }
    public required uint FeatureColorB { get; init; }
    public bool IsBanded { get; init; }
    public bool HasRings { get; init; }
    public uint RingColor { get; init; }
    public double AxisTilt { get; init; }
}
