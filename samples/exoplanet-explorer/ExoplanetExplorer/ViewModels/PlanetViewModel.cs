using System.Collections.Generic;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using ExoplanetExplorer.Models;

namespace ExoplanetExplorer.ViewModels;

public partial class PlanetViewModel : ViewModelBase
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public PlanetViewModel(Planet planet, StarSystem system, int index)
    {
        Planet = planet;
        Index = index;
        Tagline = $"{planet.Designation} · {planet.Classification}";
        Stats = BuildStats(planet, system);
    }

    public Planet Planet { get; }
    public int Index { get; }
    public string Name => Planet.Name;
    public string Classification => Planet.Classification;
    public string Tagline { get; }
    public string Note => Planet.Note;
    public uint Color => Planet.AccentColor != 0 ? Planet.AccentColor : Planet.BaseColor;
    public IReadOnlyList<StatCard> Stats { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial bool IsHovered { get; set; }

    private static IReadOnlyList<StatCard> BuildStats(Planet p, StarSystem system)
    {
        var periodDays = system.OrbitalPeriodDays(p);
        var gravity = StarSystem.SurfaceGravity(p);
        var kelvin = system.EquilibriumTemperature(p);
        var distanceMillionKm = p.SemiMajorAxisAu * StarSystem.AuInMillionKm;

        var period = periodDays < 1000
            ? new StatCard("Orbital period", Trim(periodDays), "days",
                (periodDays / StarSystem.DaysPerYear).ToString("0.###", Inv) + " Earth years")
            : new StatCard("Orbital period", Trim(periodDays / StarSystem.DaysPerYear), "years",
                periodDays.ToString("N0", Inv) + " days");

        return
        [
            new StatCard("Radius", p.RadiusEarths.ToString("0.00", Inv), "× Earth",
                (p.RadiusEarths * StarSystem.EarthRadiusKm).ToString("N0", Inv) + " km"),
            period,
            new StatCard("Surface gravity", gravity.ToString("0.00", Inv), "g",
                (gravity * StarSystem.EarthGravity).ToString("0.0", Inv) + " m/s²"),
            new StatCard("Equilibrium temp.", kelvin.ToString("N0", Inv), "K",
                (kelvin - 273.15).ToString("N0", Inv).Replace('-', '−') + " °C"),
            new StatCard("Distance from star", p.SemiMajorAxisAu.ToString("0.###", Inv), "AU",
                Trim(distanceMillionKm) + " million km"),
            new StatCard("Discovered", p.DiscoveryYear.ToString(Inv), "", p.DiscoveryMethod),
        ];
    }

    /// <summary>Three significant figures or so, without trailing noise.</summary>
    private static string Trim(double value) => value switch
    {
        < 10 => value.ToString("0.00", Inv),
        < 100 => value.ToString("0.0", Inv),
        _ => value.ToString("N0", Inv),
    };
}
