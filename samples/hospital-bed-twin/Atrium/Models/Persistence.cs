using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Atrium.Models;

/// <summary>Where the live session is kept: localStorage in the browser, a file on the desktop.</summary>
public interface IStateStore
{
    string? Load();
    void Save(string json);
    void Clear();
}

public static class AppServices
{
    public static IStateStore? Store { get; set; }
    /// <summary>Optional platform hook for real full-screen (the browser's Fullscreen API, or the desktop window state).</summary>
    public static Action<bool>? SetFullScreen { get; set; }
}

public sealed class SimSnapshot
{
    public int Version { get; set; } = 1;
    public string Scenario { get; set; } = "";
    public DateTime Now { get; set; }
    public double Speed { get; set; }
    public double Arrivals { get; set; }
    public double Discharge { get; set; }
    public double Housekeeping { get; set; }
    public bool AutoAssign { get; set; }
    public bool Paused { get; set; }
    public int PatientSerial { get; set; }
    public int TransferSerial { get; set; }
    public List<string> ClosedWards { get; set; } = new();
    public List<PatientDto> Patients { get; set; } = new();
    public List<BedDto> Beds { get; set; } = new();
    public List<TransferDto> Transfers { get; set; } = new();
    public List<TurnoverDto> Turnover { get; set; } = new();
    public List<int> HousekeeperCompleted { get; set; } = new();
    public List<ActivityDto> Activities { get; set; } = new();
    public List<LogDto> Log { get; set; } = new();
}

public sealed class PatientDto
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public string Dept { get; set; } = "";
    public string Team { get; set; } = "";
    public string Source { get; set; } = "";
    public string Kin { get; set; } = "";
    public int Transport { get; set; }
    public string Language { get; set; } = "";
    public int State { get; set; }
    public string? Bed { get; set; }
    public DateTime? Scheduled { get; set; }
    public DateTime? Admitted { get; set; }
    public DateTime? Expected { get; set; }
    public string? Destination { get; set; }
    public DateTime? Departed { get; set; }
    public string DepartureStatus { get; set; } = "";
    public string Notes { get; set; } = "";
    public DateTime? AdmitAt { get; set; }
}

public sealed class BedDto
{
    public string Code { get; set; } = "";
    public int Status { get; set; }
    public DateTime Since { get; set; }
    public int Patient { get; set; } = -1;
    public int Reserved { get; set; } = -1;
    public string? ReservationNote { get; set; }
    public DateTime? ExpectedFree { get; set; }
    public string? Note { get; set; }
}

public sealed class TransferDto
{
    public string Id { get; set; } = "";
    public int Patient { get; set; }
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public int State { get; set; }
    public DateTime Created { get; set; }
    public DateTime? Started { get; set; }
    public DateTime? Completed { get; set; }
    public double Progress { get; set; }
    public string Escort { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Reason { get; set; } = "";
    public double Duration { get; set; }
    public string HandoverFrom { get; set; } = "";
    public string HandoverTo { get; set; } = "";
}

public sealed class TurnoverDto
{
    public string Bed { get; set; } = "";
    public int Stage { get; set; }
    public DateTime Discharged { get; set; }
    public DateTime StageStarted { get; set; }
    public DateTime? CleanStarted { get; set; }
    public DateTime? InspectionStarted { get; set; }
    public DateTime? Ready { get; set; }
    public double CleanMinutes { get; set; }
    public double InspectMinutes { get; set; }
    public int Housekeeper { get; set; } = -1;
    public string PatientId { get; set; } = "";
}

public sealed class ActivityDto
{
    public DateTime Time { get; set; }
    public string Room { get; set; } = "";
    public string? Bed { get; set; }
    public string Kind { get; set; } = "";
    public string Text { get; set; } = "";
}

public sealed class LogDto
{
    public DateTime Time { get; set; }
    public int Kind { get; set; }
    public string Text { get; set; } = "";
    public string? Bed { get; set; }
}

/// <summary>Source-generated serializer, so saving and loading stay trimming-safe in the browser build.</summary>
[JsonSourceGenerationOptions(WriteIndented = false, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SimSnapshot))]
public sealed partial class SnapshotJson : JsonSerializerContext
{
    public static string Write(SimSnapshot s) => JsonSerializer.Serialize(s, Default.SimSnapshot);
    public static SimSnapshot? Read(string json)
    {
        try { return JsonSerializer.Deserialize(json, Default.SimSnapshot); }
        catch (JsonException) { return null; }
    }
}
