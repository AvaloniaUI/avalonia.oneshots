using System;
using System.Collections.Generic;
using Avalonia.Media;

namespace Etalon.Core;

public enum SensorKind { Prt, Pressure, LoadCell, Humidity, Optical, Encoder }

public enum Direction { None, Up, Down }

/// <summary>
/// The physical identity and synthetic error model of one device under test.
/// Every error term is expressed in the measurand's own unit so that readings, fits,
/// uncertainty budgets and reports stay mutually consistent.
/// </summary>
public sealed class SensorSpec
{
    public required SensorKind Kind { get; init; }
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string ShortName { get; init; }
    public required string Model { get; init; }
    public required string Serial { get; init; }
    public required string Quantity { get; init; }
    public required string Unit { get; init; }
    public required double Min { get; init; }
    public required double Max { get; init; }
    public required int Decimals { get; init; }
    public required Color Color { get; init; }

    public required string RawUnit { get; init; }
    public required int RawDecimals { get; init; }
    public required Func<double, double> ToRaw { get; init; }

    public required string Reference { get; init; }
    public required string ReferenceShort { get; init; }
    public required string Fixture { get; init; }
    public required string Principle { get; init; }

    // Error model (measurand units).
    public double Offset { get; init; }
    public double Gain { get; init; }          // relative gain error over the span
    public double Bow { get; init; }           // quadratic bow, fraction of span, zero at range ends
    public double Twist { get; init; }         // cubic S-shaped term, fraction of span
    public double Ripple { get; init; }        // periodic error amplitude (encoder eccentricity)
    public double Ripple2 { get; init; }       // second harmonic
    public double Hysteresis { get; init; }    // half-width of the hysteresis loop at mid-range
    public double Noise { get; init; }         // repeatability, 1 sigma
    public double NoiseRel { get; init; }      // additional noise proportional to reading
    public double Tau { get; init; }           // first-order response time constant, seconds
    public double DriftPerHour { get; init; }
    public double Resolution { get; init; }
    public double RefExpanded { get; init; }   // reference standard expanded uncertainty, k = 2
    public double TempCoeff { get; init; }     // unit per degree C of ambient change
    public double Tolerance { get; init; }     // acceptance limit for corrected residuals

    public double Span => Max - Min;
    public double Mid => (Min + Max) / 2;
    public string Format(double v) => v.ToString("F" + Decimals, Palette.Inv);
    public string FormatU(double v) => Format(v) + " " + Unit;

    /// <summary>The static (settled) response of the sensor to a reference input.</summary>
    public double Response(double x, Direction dir, double hours = 0, double hystScale = 1)
    {
        var u = (x - Min) / Span;
        var e = Offset
                + Gain * Span * u
                + Bow * Span * 4 * (u * u - u)
                + Twist * Span * 20.78 * (u * u * u - 1.5 * u * u + 0.5 * u)
                + Ripple * Math.Sin(2 * Math.PI * u + 0.6)
                + Ripple2 * Math.Sin(4 * Math.PI * u + 1.9)
                + DriftPerHour * hours;
        e += HysteresisTerm(u, dir) * hystScale;
        return x + e;
    }

    public double HysteresisShape(double u) => Math.Sin(Math.PI * Math.Clamp(u, 0, 1));

    public double HysteresisTerm(double u, Direction dir)
        => dir switch
        {
            Direction.Up => -Hysteresis * HysteresisShape(u),
            Direction.Down => Hysteresis * HysteresisShape(u),
            _ => 0
        };

    public double NoiseAt(double x, double sigma) => sigma + NoiseRel * Math.Abs(x);

    public double Quantise(double v, double resolution)
        => resolution <= 0 ? v : Math.Round(v / resolution) * resolution;

    public static readonly IReadOnlyList<SensorSpec> All = Build();

    private static IReadOnlyList<SensorSpec> Build() =>
    [
        new SensorSpec
        {
            Kind = SensorKind.Prt, Code = "TS-100", ShortName = "PRT", Name = "Platinum resistance thermometer",
            Model = "Haldenwyl TS-100 · Pt100 Class A, 4-wire", Serial = "TS100-24-0871",
            Quantity = "Temperature", Unit = "°C", Min = -40, Max = 160, Decimals = 3,
            Color = Color.Parse("#8E2433"), RawUnit = "Ω", RawDecimals = 4,
            ToRaw = t => 100 * (1 + 3.9083e-3 * t - 5.775e-7 * t * t),
            Reference = "RS-900 dry-block calibrator with SPRT-25 reference probe", ReferenceShort = "RS-900 · SPRT",
            Fixture = "Dry-block insert, 6 mm bore", Principle = "Callendar–Van Dusen resistance",
            Offset = 0.32, Gain = 0.0052, Bow = 0.0011, Twist = 0.0002, Hysteresis = 0.035,
            Noise = 0.008, Tau = 3.4, DriftPerHour = 0.004, Resolution = 0.001,
            RefExpanded = 0.025, TempCoeff = 0.002, Tolerance = 0.080
        },
        new SensorSpec
        {
            Kind = SensorKind.Pressure, Code = "PT-40", ShortName = "PRESSURE", Name = "Pressure transducer",
            Model = "Haldenwyl PT-40 · piezoresistive, 4–20 mA", Serial = "PT40-23-1194",
            Quantity = "Gauge pressure", Unit = "bar", Min = 0, Max = 16, Decimals = 4,
            Color = Color.Parse("#2D5A78"), RawUnit = "mA", RawDecimals = 4,
            ToRaw = p => 4 + 16 * p / 16.0,
            Reference = "PC-60 pressure controller with quartz reference sensor", ReferenceShort = "PC-60 · quartz",
            Fixture = "G¼ manifold, oil medium", Principle = "Piezoresistive bridge",
            Offset = 0.042, Gain = 0.0031, Bow = 0.0016, Twist = 0.0009, Hysteresis = 0.006,
            Noise = 0.0018, Tau = 0.3, DriftPerHour = 0.0005, Resolution = 0.0001,
            RefExpanded = 0.0032, TempCoeff = 0.0006, Tolerance = 0.012
        },
        new SensorSpec
        {
            Kind = SensorKind.LoadCell, Code = "LC-5K", ShortName = "LOAD CELL", Name = "Strain gauge load cell",
            Model = "Haldenwyl LC-5K · S-beam, 2 mV/V", Serial = "LC5K-22-0316",
            Quantity = "Force", Unit = "N", Min = 0, Max = 5000, Decimals = 1,
            Color = Color.Parse("#7A6024"), RawUnit = "mV/V", RawDecimals = 5,
            ToRaw = f => 2.0 * f / 5000.0,
            Reference = "DW-5 deadweight force standard, class M1 weights", ReferenceShort = "DW-5 · deadweight",
            Fixture = "Tension yoke, M12 rod ends", Principle = "Full Wheatstone bridge",
            Offset = 2.4, Gain = -0.0036, Bow = -0.0009, Twist = 0.0003, Hysteresis = 2.2,
            Noise = 0.45, Tau = 0.7, DriftPerHour = 0.12, Resolution = 0.1,
            RefExpanded = 0.9, TempCoeff = 0.35, Tolerance = 3.0
        },
        new SensorSpec
        {
            Kind = SensorKind.Humidity, Code = "HS-90", ShortName = "HUMIDITY", Name = "Capacitive humidity sensor",
            Model = "Haldenwyl HS-90 · thin-film polymer", Serial = "HS90-24-2207",
            Quantity = "Relative humidity", Unit = "%RH", Min = 10, Max = 95, Decimals = 2,
            Color = Color.Parse("#2F6E62"), RawUnit = "pF", RawDecimals = 3,
            ToRaw = h => 180 + 0.31 * h,
            Reference = "HG-2 two-pressure humidity generator with chilled-mirror hygrometer", ReferenceShort = "HG-2 · dew point",
            Fixture = "Generator chamber, 25 mm port", Principle = "Polymer dielectric capacitance",
            Offset = -0.7, Gain = 0.018, Bow = 0.009, Twist = -0.002, Hysteresis = 0.55,
            Noise = 0.06, Tau = 9.0, DriftPerHour = 0.015, Resolution = 0.01,
            RefExpanded = 0.45, TempCoeff = 0.06, Tolerance = 0.70
        },
        new SensorSpec
        {
            Kind = SensorKind.Optical, Code = "OL-2K", ShortName = "OPTICAL", Name = "Optical light sensor",
            Model = "Haldenwyl OL-2K · silicon photodiode, V(λ) filter", Serial = "OL2K-25-0042",
            Quantity = "Illuminance", Unit = "lx", Min = 0, Max = 2000, Decimals = 1,
            Color = Color.Parse("#A86F16"), RawUnit = "µA", RawDecimals = 3,
            ToRaw = e => 0.0065 * e,
            Reference = "LS-3 integrating-sphere source with reference photometer", ReferenceShort = "LS-3 · photometer",
            Fixture = "Sphere exit port, 50 mm aperture", Principle = "Photocurrent, transimpedance",
            Offset = 2.8, Gain = 0.026, Bow = -0.012, Twist = -0.004, Hysteresis = 0.9,
            Noise = 0.6, NoiseRel = 0.0018, Tau = 0.08, DriftPerHour = 0.18, Resolution = 0.1,
            RefExpanded = 9.0, TempCoeff = 0.5, Tolerance = 8.0
        },
        new SensorSpec
        {
            Kind = SensorKind.Encoder, Code = "RE-14", ShortName = "ENCODER", Name = "Rotary position encoder",
            Model = "Haldenwyl RE-14 · optical absolute, 14-bit", Serial = "RE14-23-5530",
            Quantity = "Angle", Unit = "°", Min = 0, Max = 360, Decimals = 4,
            Color = Color.Parse("#4A3E72"), RawUnit = "counts", RawDecimals = 0,
            ToRaw = a => Math.Round(a / 360.0 * 16384) % 16384,
            Reference = "AX-1 air-bearing index table with angle encoder", ReferenceShort = "AX-1 · index table",
            Fixture = "Bellows coupling, ø6 mm shaft", Principle = "Absolute optical code disc",
            Offset = 0.06, Gain = 0.00018, Bow = 0, Twist = 0, Ripple = 0.034, Ripple2 = 0.011, Hysteresis = 0.006,
            Noise = 0.0035, Tau = 0.02, DriftPerHour = 0, Resolution = 360.0 / 16384,
            RefExpanded = 0.004, TempCoeff = 0.0004, Tolerance = 0.025
        },
    ];
}
