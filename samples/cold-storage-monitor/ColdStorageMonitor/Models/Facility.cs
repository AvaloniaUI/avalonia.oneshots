using System;
using System.Collections.Generic;

namespace ColdStorageMonitor.Models;

public enum ZoneKind { Freezer, Chiller, Pharma, Dock }

/// <summary>Alert priority. P1 is the most urgent.</summary>
public enum Priority { None = 0, P3 = 1, P2 = 2, P1 = 3 }

public enum CompressorStatus { Running, Idle, Fault }

public enum AlertCategory { Temperature, Door, Equipment, Expiry }

public sealed record AisleSpec(string Name, int Capacity);

public sealed record ZoneSpec(
    string Id,
    string Name,
    ZoneKind Kind,
    double Setpoint,
    double LowLimit,
    double HighLimit,
    string CompressorId,
    IReadOnlyList<AisleSpec> Aisles);

public sealed record CompressorSpec(string Id, string Model, double RatedKw, IReadOnlyList<string> ZoneIds);

public sealed record DoorSpec(string Id, string LaneZoneId);

public sealed record BatchSpec(
    string Lot,
    string Product,
    string ZoneId,
    int Pallets,
    DateTime ExpiresAt);

public sealed record FacilitySpec(
    string Name,
    IReadOnlyList<ZoneSpec> Zones,
    IReadOnlyList<CompressorSpec> Compressors,
    IReadOnlyList<DoorSpec> Doors,
    IReadOnlyList<BatchSpec> Batches,
    double DemandLimitKw);
