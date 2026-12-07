using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;

namespace Atrium.Models;

/// <summary>The six administrative bed states the model distinguishes.</summary>
public enum BedStatus
{
    Occupied,
    Available,
    Reserved,
    Cleaning,
    Maintenance,
    Unavailable,
}

/// <summary>Where a bed is in its turnover, from discharge to renewed availability.</summary>
public enum TurnoverStage
{
    DischargeDue,
    AwaitingClean,
    Cleaning,
    Inspection,
    Ready,
}

public enum RoomKind
{
    Private,
    Isolation,
    Shared2,
    Shared4,
    OpenWard,
    IcuBay,
    BirthSuite,
    PaedsBay,
    RecoveryBay,
    // Rooms without beds.
    Reception,
    Cafe,
    Pharmacy,
    Lounge,
    Treatment,
    Sluice,
    Store,
    Staff,
    PlayRoom,
    NurseStation,
    LiftCore,
    Utility,
}

public enum BedKind { Standard, Icu, Delivery, Cot, Trolley }

public sealed class Department
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required int Floor { get; init; }
    public required Color Tint { get; init; }
    public required Color Deep { get; init; }
    public string Wayfinding { get; init; } = "";
    public List<Ward> Wards { get; } = new();
    public IBrush TintBrush => field ??= new SolidColorBrush(Tint);
    public IBrush DeepBrush => field ??= new SolidColorBrush(Deep);
    public override string ToString() => Name;
}

public sealed class Ward
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required Department Department { get; init; }
    public required int Floor { get; init; }
    /// <summary>0 = west wing, 1 = east wing.</summary>
    public required int Wing { get; init; }
    public List<Room> Rooms { get; } = new();
    public List<Bed> Beds { get; } = new();
    public bool IsClosed { get; set; }
    public override string ToString() => Name;
}

public sealed class Floor
{
    public required int Level { get; init; }
    public required string Label { get; init; }
    public required string Title { get; init; }
    public List<Department> Departments { get; } = new();
    public List<Ward> Wards { get; } = new();
    public List<Room> Rooms { get; } = new();
    public List<Bed> Beds { get; } = new();
    public string LevelName => Level == 0 ? "Ground" : $"Level {Level}";
    public string Numeral => Level == 0 ? "G" : Level.ToString();
}

public sealed class Room
{
    public required string Code { get; init; }
    public required RoomKind Kind { get; init; }
    public required Floor Floor { get; init; }
    public Ward? Ward { get; init; }
    public Department? Department { get; init; }
    /// <summary>Footprint in floor units (metres): X along the building, Y across it.</summary>
    public required Rect Bounds { get; init; }
    /// <summary>True for rooms on the north side of the corridor: their window wall is at the top (low Y).</summary>
    public required bool North { get; init; }
    public double DoorX { get; set; }
    public List<Bed> Beds { get; } = new();
    public List<Fixture> Fixtures { get; } = new();
    public List<string> Equipment { get; } = new();
    public string Name => RoomNames.Describe(Kind);
    public bool HasBeds => Beds.Count > 0;
    public Point Center => Bounds.Center;
    /// <summary>The point in the corridor just outside the door.</summary>
    public Point DoorPoint => new(DoorX, North ? Bounds.Bottom + 0.9 : Bounds.Top - 0.9);
    public Point DoorInside => new(DoorX, North ? Bounds.Bottom - 0.8 : Bounds.Top + 0.8);
}

/// <summary>A piece of furniture or equipment inside a room, drawn as an extruded box with a colour role.</summary>
public readonly record struct Fixture(Rect Box, double Height, FixtureRole Role);

public enum FixtureRole { Furniture, Cabinet, Equipment, Bathroom, Plant, Desk, Soft, Glass, Lift, Stair, Counter }

public sealed class Bed
{
    public required string Code { get; init; }
    public required Room Room { get; init; }
    public required BedKind Kind { get; init; }
    /// <summary>Centre of the bed in floor units.</summary>
    public required Point Position { get; init; }
    /// <summary>Unit vector from the foot of the bed towards its head.</summary>
    public required Vector HeadDir { get; init; }
    public double Length => Kind switch { BedKind.Cot => 1.3, BedKind.Trolley => 1.95, BedKind.Delivery => 2.0, _ => 2.1 };
    public double Width => Kind switch { BedKind.Cot => 0.8, BedKind.Trolley => 0.8, BedKind.Icu => 1.05, _ => 1.0 };
    public int Index { get; set; }

    public Ward Ward => Room.Ward!;
    public Department Department => Room.Department!;
    public Floor Floor => Room.Floor;

    // ---- live state (owned by Simulation) ----
    public BedStatus Status { get; set; } = BedStatus.Available;
    public BedStatus PreviousStatus { get; set; } = BedStatus.Available;
    /// <summary>Real-time milliseconds (Environment.TickCount64) when Status last changed, for the change animation.</summary>
    public long ChangedTick { get; set; } = -100000;
    public DateTime StatusSince { get; set; }
    public Patient? Patient { get; set; }
    public Patient? ReservedFor { get; set; }
    public string? ReservationNote { get; set; }
    public DateTime? ExpectedFree { get; set; }
    public string? Note { get; set; }
    public int Revision { get; set; }

    public string Label => $"{Code}";
    public string Location => $"{Floor.LevelName} · {Ward.Name} · {Room.Code}";
    public override string ToString() => Code;
}

public enum PatientState { Expected, Arrived, AwaitingBed, Admitted, InTransit, Discharging, Departed, Cancelled }

public enum TransportNeed { Walking, Wheelchair, Stretcher, Cot }

public sealed class Patient
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required int Age { get; init; }
    public required Department Department { get; set; }
    public required string CareTeam { get; init; }
    public required string Source { get; init; }
    public string NextOfKin { get; init; } = "";
    public TransportNeed Transport { get; init; }
    public string Language { get; init; } = "English";
    public PatientState State { get; set; }
    public Bed? Bed { get; set; }
    public DateTime? ScheduledArrival { get; set; }
    public DateTime? AdmittedAt { get; set; }
    public DateTime? ExpectedDischarge { get; set; }
    public string? DischargeDestination { get; set; }
    public DateTime? DepartedAt { get; set; }
    public string DepartureStatus { get; set; } = "Planned";
    public string Notes { get; set; } = "";
    public int Revision { get; set; }
    public string Initials
    {
        get
        {
            var parts = Name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 ? $"{parts[0][0]}{parts[^1][0]}" : Name[..1];
        }
    }
    public override string ToString() => $"{Id} {Name}";
}

public enum TransferState { Proposed, Reserved, InTransit, Completed, Cancelled }

public sealed class Transfer
{
    public required string Id { get; init; }
    public required Patient Patient { get; init; }
    public required Bed From { get; init; }
    public required Bed To { get; init; }
    public TransferState State { get; set; } = TransferState.Reserved;
    public DateTime CreatedAt { get; init; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    /// <summary>0..1 along the route while in transit.</summary>
    public double Progress { get; set; }
    public string Escort { get; set; } = "Porter";
    public string HandoverFrom { get; set; } = "";
    public string HandoverTo { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Reason { get; set; } = "Administrative bed move";
    public double DurationMinutes { get; set; } = 18;
}

public sealed class TurnoverJob
{
    public required Bed Bed { get; init; }
    public TurnoverStage Stage { get; set; } = TurnoverStage.AwaitingClean;
    public DateTime DischargedAt { get; set; }
    public DateTime StageStarted { get; set; }
    public DateTime? CleanStarted { get; set; }
    public DateTime? InspectionStarted { get; set; }
    public DateTime? ReadyAt { get; set; }
    public double CleanMinutes { get; set; } = 45;
    public double InspectMinutes { get; set; } = 12;
    public Housekeeper? Housekeeper { get; set; }
    public DateTime EstimatedReady { get; set; }
    public string PatientId { get; set; } = "";
    /// <summary>Animated lane position for the turnover track (smoothed by the control).</summary>
    public double ShownX { get; set; } = double.NaN;
    public double ShownY { get; set; } = double.NaN;
}

public sealed class Housekeeper
{
    public required string Name { get; init; }
    public required string Zone { get; init; }
    public required string Initials { get; init; }
    public required Color Tint { get; init; }
    public TurnoverJob? Job { get; set; }
    public bool OnShift { get; set; } = true;
    public int Completed { get; set; }
    public string StatusText => !OnShift ? "Off shift" : Job is null ? "Available" : $"{Job.Stage switch { TurnoverStage.Cleaning => "Cleaning", TurnoverStage.Inspection => "Inspecting", _ => "Heading to" }} {Job.Bed.Code}";
}

public enum LogKind { Admission, Discharge, Transfer, Housekeeping, Maintenance, Reservation, Status, Arrival, System }

public sealed class LogEntry
{
    public required DateTime Time { get; init; }
    public required LogKind Kind { get; init; }
    public required string Text { get; init; }
    public string? BedCode { get; init; }
    public string? DepartmentCode { get; init; }
    public string TimeText => Time.ToString("HH:mm");
    public string KindText => Kind switch
    {
        LogKind.Admission => "ADMIT",
        LogKind.Discharge => "DISCH",
        LogKind.Transfer => "MOVE",
        LogKind.Housekeeping => "CLEAN",
        LogKind.Maintenance => "MAINT",
        LogKind.Reservation => "RSRV",
        LogKind.Status => "STAT",
        LogKind.Arrival => "ARRV",
        _ => "SYS",
    };
}

/// <summary>A past episode on one bed: a stay, a turnover, maintenance or a closure.</summary>
public enum EpisodeKind : byte { Stay, Turnover, Maintenance, Closed }

public sealed class Episode
{
    public required Bed Bed { get; init; }
    public required EpisodeKind Kind { get; init; }
    public required DateTime Start { get; init; }
    public DateTime End { get; set; }
    public string? PatientId { get; init; }
    public string? PatientName { get; init; }
    public int Source { get; init; }
    public int Destination { get; init; }
}

public static class RoomNames
{
    public static string Describe(RoomKind kind) => kind switch
    {
        RoomKind.Private => "Single room",
        RoomKind.Isolation => "Isolation room",
        RoomKind.Shared2 => "Two-bed room",
        RoomKind.Shared4 => "Four-bed bay",
        RoomKind.OpenWard => "Open ward",
        RoomKind.IcuBay => "Critical care bay",
        RoomKind.BirthSuite => "Birth suite",
        RoomKind.PaedsBay => "Children's bay",
        RoomKind.RecoveryBay => "Recovery bay",
        RoomKind.Reception => "Main reception",
        RoomKind.Cafe => "Courtyard café",
        RoomKind.Pharmacy => "Outpatient pharmacy",
        RoomKind.Lounge => "Discharge lounge",
        RoomKind.Treatment => "Treatment room",
        RoomKind.Sluice => "Sluice",
        RoomKind.Store => "Equipment store",
        RoomKind.Staff => "Staff base",
        RoomKind.PlayRoom => "Play room",
        RoomKind.NurseStation => "Nursing station",
        RoomKind.LiftCore => "Lifts & stairs",
        RoomKind.Utility => "Clean utility",
        _ => kind.ToString(),
    };

    public static string Accommodation(RoomKind kind) => kind switch
    {
        RoomKind.Private => "Private",
        RoomKind.Isolation => "Specialist · isolation",
        RoomKind.Shared2 => "Shared · 2",
        RoomKind.Shared4 => "Shared · 4",
        RoomKind.OpenWard => "Open ward",
        RoomKind.IcuBay => "Specialist · critical care",
        RoomKind.BirthSuite => "Specialist · birth suite",
        RoomKind.PaedsBay => "Shared · children",
        RoomKind.RecoveryBay => "Open recovery",
        _ => "Facility",
    };
}

public static class StatusText
{
    public static string Of(BedStatus s) => s switch
    {
        BedStatus.Occupied => "Occupied",
        BedStatus.Available => "Available",
        BedStatus.Reserved => "Reserved",
        BedStatus.Cleaning => "Awaiting cleaning",
        BedStatus.Maintenance => "Maintenance",
        BedStatus.Unavailable => "Unavailable",
        _ => s.ToString(),
    };

    public static string Of(TurnoverStage s) => s switch
    {
        TurnoverStage.DischargeDue => "Discharge due",
        TurnoverStage.AwaitingClean => "Awaiting clean",
        TurnoverStage.Cleaning => "Cleaning",
        TurnoverStage.Inspection => "Inspection",
        TurnoverStage.Ready => "Ready",
        _ => s.ToString(),
    };

    public static readonly BedStatus[] All =
    [
        BedStatus.Occupied, BedStatus.Available, BedStatus.Reserved,
        BedStatus.Cleaning, BedStatus.Maintenance, BedStatus.Unavailable,
    ];
}
