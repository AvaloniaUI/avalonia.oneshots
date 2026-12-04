using System;
using System.Collections.Generic;

namespace ColdStorageMonitor.Models;

public sealed record ZoneReading(
    string ZoneId,
    double Temperature,
    double Humidity,
    bool Cooling,
    bool Defrosting,
    int OpenDoors);

public sealed record CompressorReading(
    string Id,
    CompressorStatus Status,
    double LoadPercent,
    double PowerKw,
    double SuctionBar,
    double DischargeBar,
    double DischargeTempC,
    double OilPressureBar,
    double VibrationMmS,
    double RunHours);

public sealed record DoorReading(
    string Id,
    bool IsOpen,
    double OpenSeconds,
    string? Trailer,
    bool SealEngaged);

public sealed record RackReading(string ZoneId, IReadOnlyList<int> UsedByAisle);

/// <summary>One sample of everything the site reports, taken at <see cref="Timestamp"/>.</summary>
public sealed record TelemetryFrame(
    DateTime Timestamp,
    IReadOnlyList<ZoneReading> Zones,
    IReadOnlyList<CompressorReading> Compressors,
    IReadOnlyList<DoorReading> Doors,
    IReadOnlyList<RackReading> Racks,
    double TotalPowerKw);
