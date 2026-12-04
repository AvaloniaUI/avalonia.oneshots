using System.Collections.Generic;
using HarborRadar.Models;

namespace HarborRadar.Services;

internal enum LegKind
{
    Sail,
    Moor,
    Anchor,
    Drift,
}

/// <summary>One step of a passage plan: sail to a point, or hold at one for a while.</summary>
internal readonly record struct Leg(LegKind Kind, double X, double Y, double Speed, double Seconds, double Heading)
{
    public static Leg Sail(double x, double y, double knots) => new(LegKind.Sail, x, y, knots, 0, 0);

    public static Leg Moor(double x, double y, double heading, double seconds) =>
        new(LegKind.Moor, x, y, 0, seconds, heading);

    public static Leg Anchor(double x, double y, double seconds) => new(LegKind.Anchor, x, y, 0, seconds, 0);

    /// <summary>Not under command: drifts around a point until help arrives, which it never does.</summary>
    public static Leg Drift(double x, double y) => new(LegKind.Drift, x, y, 0, double.MaxValue, 0);
}

internal sealed record FleetEntry(VesselInfo Info, Leg[] Plan);

/// <summary>The vessels that work this harbour and the looping passage plan each one follows.</summary>
internal static class FleetCatalog
{
    private const double Forever = double.MaxValue;

    public static IReadOnlyList<FleetEntry> Build() =>
    [
        new(new VesselInfo(232004510, "NORDIC TERN", "MKTN4", VesselKind.Cargo, 142),
        [
            Leg.Sail(5.4, -6.0, 13), Leg.Sail(3.9, -4.2, 12), Leg.Sail(2.9, -2.8, 12), Leg.Sail(1.7, -1.0, 10),
            Leg.Sail(1.42, -0.1, 7), Leg.Sail(1.42, 0.6, 5), Leg.Sail(1.57, 1.2, 4), Leg.Sail(1.57, 1.55, 2),
            Leg.Moor(1.57, 1.55, 0, 900),
            Leg.Sail(1.57, 1.2, 3), Leg.Sail(1.42, 0.6, 5), Leg.Sail(1.42, -0.1, 7), Leg.Sail(1.7, -1.0, 10),
            Leg.Sail(2.9, -2.8, 12), Leg.Sail(3.9, -4.2, 13), Leg.Sail(5.4, -6.0, 14), Leg.Sail(6.5, -7.5, 14),
        ]),

        new(new VesselInfo(232118840, "CALDER STRAIT", "MBQS7", VesselKind.Tanker, 183),
        [
            Leg.Anchor(-1.5, -1.0, 2400),
            Leg.Sail(0.2, -0.9, 8), Leg.Sail(1.42, -0.1, 6), Leg.Sail(1.42, 0.6, 4), Leg.Sail(2.12, 1.15, 3),
            Leg.Sail(2.12, 1.45, 2),
            Leg.Moor(2.12, 1.45, 0, 1500),
            Leg.Sail(2.12, 1.15, 3), Leg.Sail(1.42, 0.6, 4), Leg.Sail(1.42, -0.1, 6), Leg.Sail(0.2, -0.9, 8),
            Leg.Sail(-1.5, -1.0, 6),
        ]),

        new(new VesselInfo(232301275, "ISLA BREEZE", "MFRY2", VesselKind.Ferry, 78),
        [
            Leg.Moor(2.38, 1.3, 180, 500),
            Leg.Sail(1.9, 0.95, 5), Leg.Sail(1.42, 0.6, 8), Leg.Sail(1.42, -0.1, 10), Leg.Sail(0.4, -1.1, 16),
            Leg.Sail(-1.9, -1.9, 17), Leg.Sail(-2.75, -1.4, 8),
            Leg.Moor(-2.75, -1.4, 300, 500),
            Leg.Sail(-1.9, -1.9, 12), Leg.Sail(0.4, -1.1, 17), Leg.Sail(1.42, -0.1, 12), Leg.Sail(1.42, 0.6, 8),
            Leg.Sail(1.9, 0.95, 6), Leg.Sail(2.38, 1.3, 3),
        ]),

        new(new VesselInfo(232009913, "PV KESTREL", "MPLT9", VesselKind.Pilot, 16),
        [
            Leg.Moor(0.55, 0.6, 90, 300),
            Leg.Sail(1.1, 0.6, 8), Leg.Sail(1.42, 0.6, 8), Leg.Sail(1.42, -0.1, 14), Leg.Sail(1.7, -1.0, 20),
            Leg.Sail(2.9, -2.8, 22), Leg.Sail(3.9, -4.2, 22), Leg.Sail(3.7, -4.0, 3), Leg.Sail(3.9, -4.2, 3),
            Leg.Sail(2.9, -2.8, 22), Leg.Sail(1.7, -1.0, 22), Leg.Sail(1.42, -0.1, 16), Leg.Sail(1.42, 0.6, 10),
            Leg.Sail(1.1, 0.6, 8), Leg.Sail(0.55, 0.6, 4),
        ]),

        new(new VesselInfo(232009921, "TUG BRAMBLE", "MTGB3", VesselKind.Tug, 28),
        [
            Leg.Moor(2.45, 0.95, 180, 400),
            Leg.Sail(2.2, 0.95, 3), Leg.Sail(1.9, 1.1, 5), Leg.Sail(1.3, 1.0, 5), Leg.Sail(1.0, 0.9, 4),
            Leg.Sail(1.6, 0.75, 5), Leg.Sail(2.2, 0.95, 4), Leg.Sail(2.45, 0.95, 2),
        ]),

        new(new VesselInfo(232009934, "TUG HAWTHORN", "MTGH8", VesselKind.Tug, 31),
        [
            Leg.Moor(2.5, 1.12, 180, 2600),
            Leg.Sail(2.2, 1.0, 3), Leg.Sail(1.42, 0.6, 5), Leg.Sail(1.42, -0.1, 6), Leg.Sail(1.9, -0.7, 6),
            Leg.Sail(1.42, -0.1, 5), Leg.Sail(1.42, 0.6, 5), Leg.Sail(2.2, 1.0, 4), Leg.Sail(2.5, 1.12, 2),
        ]),

        new(new VesselInfo(232740166, "SEA LARK", "MFSL5", VesselKind.Fishing, 21),
        [
            Leg.Sail(-1.0, -4.4, 4.2), Leg.Sail(0.6, -5.2, 4.0), Leg.Sail(2.2, -4.9, 4.4), Leg.Sail(0.8, -4.1, 3.8),
        ]),

        new(new VesselInfo(232866402, "MARIGOLD", "MYMG1", VesselKind.Yacht, 14),
        [
            Leg.Sail(3.3, -0.5, 6.0), Leg.Sail(4.9, -1.2, 6.4), Leg.Sail(4.2, -2.4, 5.6), Leg.Sail(5.2, -0.4, 6.1),
        ]),

        new(new VesselInfo(232000417, "GREY HERON", "MPGH6", VesselKind.Patrol, 42),
        [
            Leg.Sail(0.9, -1.6, 15), Leg.Sail(3.2, -3.3, 16), Leg.Sail(1.0, -5.4, 15), Leg.Sail(-2.2, -4.2, 16),
            Leg.Sail(-2.6, -2.4, 14), Leg.Sail(-0.6, -1.5, 14),
        ]),

        new(new VesselInfo(232455098, "OSPREY STAR", "MCOS2", VesselKind.Cargo, 168),
        [
            Leg.Anchor(-2.1, -0.35, Forever),
        ]),

        new(new VesselInfo(232733021, "KITTIWAKE", "MFKW4", VesselKind.Fishing, 18),
        [
            Leg.Drift(0.9, -3.0),
        ]),

        new(new VesselInfo(232150663, "BALTIC ROWAN", "MCBR9", VesselKind.Cargo, 131),
        [
            Leg.Moor(1.02, 1.45, 0, 1200),
            Leg.Sail(1.02, 1.1, 3), Leg.Sail(1.42, 0.6, 5), Leg.Sail(1.42, -0.1, 7), Leg.Sail(0.8, -0.9, 10),
            Leg.Sail(-0.6, -2.4, 12), Leg.Sail(-3.0, -4.0, 13), Leg.Sail(-5.5, -5.6, 13), Leg.Sail(-6.6, -7.0, 13),
            Leg.Sail(-5.5, -5.6, 13), Leg.Sail(-3.0, -4.0, 12), Leg.Sail(-0.6, -2.4, 12), Leg.Sail(0.8, -0.9, 10),
            Leg.Sail(1.42, -0.1, 7), Leg.Sail(1.42, 0.6, 5), Leg.Sail(1.02, 1.1, 4), Leg.Sail(1.02, 1.45, 2),
        ]),

        new(new VesselInfo(232190254, "WESTRAY", "MTWY3", VesselKind.Tanker, 176),
        [
            Leg.Sail(-5.5, -5.6, 13), Leg.Sail(-3.0, -4.0, 12), Leg.Sail(-0.5, -1.7, 10), Leg.Sail(-0.9, -0.55, 5),
            Leg.Anchor(-0.9, -0.55, 1800),
            Leg.Sail(-0.5, -1.7, 8), Leg.Sail(-3.0, -4.0, 12), Leg.Sail(-5.5, -5.6, 13), Leg.Sail(-6.6, -7.0, 13),
        ]),

        new(new VesselInfo(232871530, "LUCY ANN", "MYLA7", VesselKind.Yacht, 11),
        [
            Leg.Moor(0.45, 1.1, 0, 1500),
            Leg.Sail(0.8, 0.8, 3), Leg.Sail(1.42, 0.6, 4), Leg.Sail(1.42, -0.1, 5), Leg.Sail(2.4, -0.6, 6),
            Leg.Sail(3.2, -1.4, 6.5), Leg.Sail(2.0, -1.6, 6), Leg.Sail(1.42, -0.1, 5), Leg.Sail(1.42, 0.6, 4),
            Leg.Sail(0.8, 0.8, 3), Leg.Sail(0.45, 1.1, 2),
        ]),
    ];
}
