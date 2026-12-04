using System;
using System.Collections.Generic;

namespace ExoplanetExplorer.Models;

/// <summary>
/// A host star and its worlds. Veyra is a fictional system: the inputs are invented,
/// but everything derived from them follows the usual relations.
/// </summary>
public sealed record StarSystem
{
    public const double EarthRadiusKm = 6371.0;
    public const double EarthGravity = 9.80665;
    public const double AuInMillionKm = 149.5979;
    public const double DaysPerYear = 365.25;

    public required string Name { get; init; }
    public required string SpectralType { get; init; }
    public required double MassSuns { get; init; }
    public required double LuminositySuns { get; init; }
    public required double DistanceLightYears { get; init; }
    public required IReadOnlyList<Planet> Planets { get; init; }

    /// <summary>Kepler's third law, in days.</summary>
    public double OrbitalPeriodDays(Planet p) =>
        Math.Sqrt(Math.Pow(p.SemiMajorAxisAu, 3) / MassSuns) * DaysPerYear;

    /// <summary>Surface gravity in units of Earth's.</summary>
    public static double SurfaceGravity(Planet p) =>
        p.MassEarths / (p.RadiusEarths * p.RadiusEarths);

    /// <summary>Equilibrium temperature in kelvin for a fast rotator with the world's albedo.</summary>
    public double EquilibriumTemperature(Planet p) =>
        278.5 * Math.Pow(LuminositySuns * (1 - p.Albedo), 0.25) / Math.Sqrt(p.SemiMajorAxisAu);

    public static StarSystem CreateVeyra() => new()
    {
        Name = "Veyra",
        SpectralType = "K2 dwarf",
        MassSuns = 0.82,
        LuminositySuns = 0.41,
        DistanceLightYears = 61,
        Planets =
        [
            new Planet
            {
                Name = "Cinder", Designation = "Veyra b", Classification = "Lava world",
                Note = "Tidally locked and close enough for its dayside to stay molten. The contrast between " +
                       "the two hemispheres shows up as a large swing in thermal emission over each orbit.",
                SemiMajorAxisAu = 0.045, Eccentricity = 0.02, MassEarths = 1.9, RadiusEarths = 1.18, Albedo = 0.10,
                DiscoveryYear = 2019, DiscoveryMethod = "Transit photometry",
                OrbitRadius = 62, PeriapsisAngle = 20, StartPhase = 0.4, DisplayRadius = 4.4,
                BaseColor = 0xFF5A2A22, FeatureColorA = 0xFFFF7A2E, FeatureColorB = 0xFFFFC257, AccentColor = 0xFFF0643A,
            },
            new Planet
            {
                Name = "Slate", Designation = "Veyra c", Classification = "Super-Earth",
                Note = "A dense super-Earth whose mass and radius point to an iron-rich interior under a thin, " +
                       "hot atmosphere. Its transits drift slightly in time, tugged by its inner neighbour.",
                SemiMajorAxisAu = 0.11, Eccentricity = 0.06, MassEarths = 4.6, RadiusEarths = 1.55, Albedo = 0.25,
                DiscoveryYear = 2019, DiscoveryMethod = "Transit photometry",
                OrbitRadius = 98, PeriapsisAngle = 140, StartPhase = 2.3, DisplayRadius = 5.6,
                BaseColor = 0xFF7C8794, FeatureColorA = 0xFF566070, FeatureColorB = 0xFFA9B4BF,
            },
            new Planet
            {
                Name = "Maris", Designation = "Veyra d", Classification = "Ocean world",
                Note = "Sits inside the star's habitable zone, with an equilibrium temperature close to Earth's. " +
                       "With a modest greenhouse effect, liquid water could persist on its surface.",
                SemiMajorAxisAu = 0.62, Eccentricity = 0.03, MassEarths = 1.3, RadiusEarths = 1.08, Albedo = 0.30,
                DiscoveryYear = 2021, DiscoveryMethod = "Transit timing variations",
                OrbitRadius = 140, PeriapsisAngle = 250, StartPhase = 4.4, DisplayRadius = 5.0,
                BaseColor = 0xFF2E7FD0, FeatureColorA = 0xFF4FA36B, FeatureColorB = 0xFFEAF6FF,
            },
            new Planet
            {
                Name = "Ochre", Designation = "Veyra e", Classification = "Cold desert",
                Note = "A small, cold world just past the outer edge of the habitable zone. Its low gravity makes " +
                       "a thick atmosphere hard to hold, so any water is probably locked up as ice.",
                SemiMajorAxisAu = 1.05, Eccentricity = 0.07, MassEarths = 0.4, RadiusEarths = 0.72, Albedo = 0.22,
                DiscoveryYear = 2023, DiscoveryMethod = "Transit photometry",
                OrbitRadius = 184, PeriapsisAngle = 75, StartPhase = 1.2, DisplayRadius = 4.0,
                BaseColor = 0xFFC8643C, FeatureColorA = 0xFF8E3F22, FeatureColorB = 0xFFE39A6A,
            },
            new Planet
            {
                Name = "Orrin", Designation = "Veyra f", Classification = "Ringed gas giant",
                Note = "The heavyweight of the system, at about two-thirds the mass of Jupiter. Its broad rings " +
                       "stay stable because it orbits far enough out for the star's tides to be weak.",
                SemiMajorAxisAu = 2.6, Eccentricity = 0.05, MassEarths = 210, RadiusEarths = 10.2, Albedo = 0.45,
                DiscoveryYear = 2014, DiscoveryMethod = "Radial velocity",
                OrbitRadius = 258, PeriapsisAngle = 310, StartPhase = 5.5, DisplayRadius = 13.5,
                BaseColor = 0xFFD9A066, FeatureColorA = 0xFFB0733F, FeatureColorB = 0xFFF2D6AC,
                IsBanded = true, HasRings = true, RingColor = 0xFFEBD7B0, AxisTilt = -18,
            },
            new Planet
            {
                Name = "Halden", Designation = "Veyra g", Classification = "Ringed gas giant",
                Note = "A low-density giant, lighter than Saturn yet nearly as wide. Its bright rings sit well " +
                       "beyond the snow line, where water ice can survive in orbit.",
                SemiMajorAxisAu = 5.1, Eccentricity = 0.08, MassEarths = 68, RadiusEarths = 8.1, Albedo = 0.50,
                DiscoveryYear = 2016, DiscoveryMethod = "Radial velocity",
                OrbitRadius = 340, PeriapsisAngle = 190, StartPhase = 3.1, DisplayRadius = 11.5,
                BaseColor = 0xFF9FC7B8, FeatureColorA = 0xFF74A593, FeatureColorB = 0xFFD5EBE2,
                IsBanded = true, HasRings = true, RingColor = 0xFFC9E8DE, AxisTilt = 24,
            },
            new Planet
            {
                Name = "Nivalis", Designation = "Veyra h", Classification = "Ice giant",
                Note = "An ice giant close to Neptune in size, on the most eccentric orbit in the system. It was " +
                       "the last world found, because a single orbit takes decades to complete.",
                SemiMajorAxisAu = 9.4, Eccentricity = 0.10, MassEarths = 15, RadiusEarths = 3.9, Albedo = 0.55,
                DiscoveryYear = 2025, DiscoveryMethod = "Astrometry",
                OrbitRadius = 420, PeriapsisAngle = 30, StartPhase = 0.9, DisplayRadius = 8.0,
                BaseColor = 0xFF5E8BE0, FeatureColorA = 0xFF4670C4, FeatureColorB = 0xFF8FB3F5,
                IsBanded = true, AxisTilt = 8,
            },
        ],
    };
}
