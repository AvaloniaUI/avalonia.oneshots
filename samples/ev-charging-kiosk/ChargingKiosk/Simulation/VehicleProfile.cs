using System;
using System.Collections.Generic;

namespace ChargingKiosk.Simulation;

public enum VehicleKind
{
    City,
    Saloon,
    Suv,
    Van
}

/// <summary>
/// A simulated vehicle: pack size, how hard it can charge and how its charging power
/// tapers as the battery fills.
/// </summary>
public sealed record VehicleProfile(
    VehicleKind Kind,
    string Name,
    string Model,
    string Blurb,
    double CapacityKwh,
    double PeakKw,
    double KneeSoc,
    double TaperFloor,
    double TaperPower,
    double KwhPer100Km,
    int BatteryColumns,
    int BatteryRows)
{
    public static IReadOnlyList<VehicleProfile> All { get; } =
    [
        new(VehicleKind.City, "Compact city car", "Mio 42", "Small pack, quick sips", 42, 85, 0.46, 0.08, 1.30, 14.2, 2, 6),
        new(VehicleKind.Saloon, "Luxury saloon", "Aurel S 105", "800 V, very high peak", 105, 270, 0.30, 0.07, 1.15, 17.8, 3, 8),
        new(VehicleKind.Suv, "Electric SUV", "Tind X 82", "Steady mid-range curve", 82, 175, 0.40, 0.08, 1.25, 20.6, 3, 7),
        new(VehicleKind.Van, "Delivery van", "Lasta Cargo 77", "Long plateau, hard taper", 77, 115, 0.56, 0.10, 1.55, 27.5, 3, 8),
    ];

    public static VehicleProfile For(VehicleKind kind)
    {
        foreach (var p in All)
            if (p.Kind == kind)
                return p;
        return All[0];
    }

    /// <summary>Fraction of peak power the pack accepts at a given state of charge (0..1).</summary>
    public double CurveFactor(double soc)
    {
        soc = Math.Clamp(soc, 0, 1);
        const double ramp = 0.08;
        if (soc < ramp)
            return 0.62 + (1 - 0.62) * (soc / ramp);
        if (soc <= KneeSoc)
            return 1;
        var t = (soc - KneeSoc) / (1 - KneeSoc);
        return TaperFloor + (1 - TaperFloor) * Math.Pow(1 - t, TaperPower);
    }
}
