using System;
using System.Collections.Generic;
using Avalonia.Media;

namespace TheatreOps.Models;

public sealed class Speciality
{
    public Speciality(string code, string name, Color color)
    {
        Code = code;
        Name = name;
        Color = color;
        Brush = new SolidColorBrush(color);
        Tint = new SolidColorBrush(Palette.Mix(Palette.Chalk, color, 0.13));
        TintStrong = new SolidColorBrush(Palette.Mix(Palette.Chalk, color, 0.30));
    }

    public string Code { get; }
    public string Name { get; }
    public Color Color { get; }
    public IBrush Brush { get; }
    public IBrush Tint { get; }
    public IBrush TintStrong { get; }
    public override string ToString() => Name;
}

public enum StaffRole
{
    Surgeon,
    Anaesthetist,
    ScrubNurse,
    CirculatingNurse,
    Support
}

public sealed class StaffMember
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string ShortName { get; init; }
    public required StaffRole Role { get; init; }
    public required string Grade { get; init; }
    public Speciality? Speciality { get; init; }
    public required double ShiftStart { get; init; }
    public required double ShiftEnd { get; init; }
    public List<(double Start, double End, string Label)> Breaks { get; } = new();
    public string Team { get; set; } = "";

    public string Initials
    {
        get
        {
            var parts = Name.Replace("Mr ", "").Replace("Ms ", "").Replace("Dr ", "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 ? $"{parts[0][0]}{parts[^1][0]}" : Name[..2].ToUpperInvariant();
        }
    }

    public string RoleLabel => Role switch
    {
        StaffRole.Surgeon => "Surgeon",
        StaffRole.Anaesthetist => "Anaesthetist",
        StaffRole.ScrubNurse => "Scrub nurse",
        StaffRole.CirculatingNurse => "Circulating nurse / ODP",
        _ => "Theatre support"
    };

    public override string ToString() => $"{Name} · {RoleLabel}";
}

public sealed class SurgicalTeam
{
    public required string Name { get; init; }
    public required Speciality Speciality { get; init; }
    public required StaffMember Surgeon { get; init; }
    public required StaffMember Anaesthetist { get; init; }
    public required StaffMember Scrub { get; init; }
    public required StaffMember Circulating { get; init; }
    public IEnumerable<StaffMember> Members => new[] { Surgeon, Anaesthetist, Scrub, Circulating };
}

public sealed class Theatre
{
    public required int Number { get; init; }
    public required Speciality Speciality { get; init; }
    public required string Wing { get; init; }
    public string Code => Number.ToString("00");
    public string Name => $"Theatre {Code}";
    public List<Procedure> Cases { get; } = new();
    public override string ToString() => $"{Name} · {Speciality.Code}";
}

public enum EquipmentKind
{
    SurgicalLight,
    OperatingTable,
    Ultrasound,
    EndoscopyTower,
    CArm,
    Microscope,
    Robot,
    Electrosurgical,
    HeartLung,
    Navigation,
    Anaesthesia,
    Laser
}

public enum EquipmentState
{
    Available,
    Reserved,
    InUse,
    Cleaning,
    Maintenance
}

public sealed class EquipmentItem
{
    public required string Id { get; init; }
    public required EquipmentKind Kind { get; init; }
    public required string Model { get; init; }
    public required string HomeLocation { get; init; }
    public required string Serial { get; init; }
    public List<(double Start, double End, string Reason)> Outages { get; } = new();
    public List<Procedure> Reservations { get; } = new();
    public double ReprocessMinutes => Kind switch
    {
        EquipmentKind.EndoscopyTower => 40,
        EquipmentKind.Microscope => 25,
        EquipmentKind.Robot => 45,
        EquipmentKind.HeartLung => 50,
        EquipmentKind.Ultrasound => 15,
        _ => 20
    };

    public string KindLabel => EquipmentCatalog.Label(Kind);
    public override string ToString() => $"{Id} · {Model}";
}

public static class EquipmentCatalog
{
    public static string Label(EquipmentKind kind) => kind switch
    {
        EquipmentKind.SurgicalLight => "Surgical light",
        EquipmentKind.OperatingTable => "Operating table",
        EquipmentKind.Ultrasound => "Ultrasound",
        EquipmentKind.EndoscopyTower => "Endoscopy tower",
        EquipmentKind.CArm => "C-arm imaging",
        EquipmentKind.Microscope => "Surgical microscope",
        EquipmentKind.Robot => "Robotic system",
        EquipmentKind.Electrosurgical => "Electrosurgical unit",
        EquipmentKind.HeartLung => "Heart–lung machine",
        EquipmentKind.Navigation => "Navigation system",
        EquipmentKind.Anaesthesia => "Anaesthesia workstation",
        EquipmentKind.Laser => "Surgical laser",
        _ => kind.ToString()
    };

    public static string Prefix(EquipmentKind kind) => kind switch
    {
        EquipmentKind.SurgicalLight => "LUM",
        EquipmentKind.OperatingTable => "TBL",
        EquipmentKind.Ultrasound => "SON",
        EquipmentKind.EndoscopyTower => "END",
        EquipmentKind.CArm => "IMG",
        EquipmentKind.Microscope => "MIC",
        EquipmentKind.Robot => "ROB",
        EquipmentKind.Electrosurgical => "ESU",
        EquipmentKind.HeartLung => "PRF",
        EquipmentKind.Navigation => "NAV",
        EquipmentKind.Anaesthesia => "ANA",
        EquipmentKind.Laser => "LAS",
        _ => "EQP"
    };
}

public enum CasePhase
{
    Scheduled,
    Preparing,
    InSurgery,
    Handover,
    Cleaning,
    Complete
}

public sealed class Patient
{
    public required string Mrn { get; init; }
    public required string Initials { get; init; }
    public required int Age { get; init; }
    public required string Sex { get; init; }
    public required int Asa { get; init; }
    public required string Ward { get; init; }
    public required string Allergies { get; init; }
    public required string Admission { get; init; }
    public required double Bmi { get; init; }
}

public sealed class Procedure
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required Speciality Speciality { get; init; }
    public required Patient Patient { get; init; }
    public required SurgicalTeam Team { get; set; }
    public required Theatre Theatre { get; set; }

    /// <summary>Planned start of anaesthetic preparation, minutes from midnight.</summary>
    public required double Start { get; set; }
    public required double PrepMinutes { get; init; }
    public required double DurationMinutes { get; set; }
    public required double HandoverMinutes { get; init; }
    public required double CleaningMinutes { get; init; }

    /// <summary>Unplanned extra minutes of surgery (revealed only as time passes).</summary>
    public double OverrunMinutes { get; set; }
    /// <summary>Unplanned late arrival of the patient.</summary>
    public double LateStartMinutes { get; set; }
    public string? DelayReason { get; set; }

    public List<EquipmentKind> RequiredKinds { get; } = new();
    public List<EquipmentItem> Equipment { get; } = new();
    public string Priority { get; init; } = "Elective";
    public string Anaesthetic { get; init; } = "General";
    public string Side { get; init; } = "N/A";

    // --- Values computed by Hospital.Recompute ---
    public double EffectiveStart { get; internal set; }
    public double PlannedEnd => Start + PrepMinutes + DurationMinutes + HandoverMinutes + CleaningMinutes;
    public double TotalPlanned => PrepMinutes + DurationMinutes + HandoverMinutes + CleaningMinutes;
    /// <summary>Overrun and late arrival revealed so far at the model's current time.</summary>
    public double RevealedOverrun { get; internal set; }
    public double RevealedLate { get; internal set; }
    public double ActualDuration => DurationMinutes + RevealedOverrun;
    public double SurgeryStart => EffectiveStart + PrepMinutes;
    public double SurgeryEnd => SurgeryStart + ActualDuration;
    public double HandoverEnd => SurgeryEnd + HandoverMinutes;
    public double EffectiveEnd => HandoverEnd + CleaningMinutes;
    public double SlipMinutes => EffectiveStart - Start;

    public bool HasTheatreConflict { get; internal set; }
    public bool HasTeamConflict { get; internal set; }
    public bool HasEquipmentConflict { get; internal set; }
    public bool HasConflict => HasTheatreConflict || HasTeamConflict || HasEquipmentConflict;
    public List<string> ConflictNotes { get; } = new();

    public CasePhase PhaseAt(double t)
    {
        if (t < EffectiveStart) return CasePhase.Scheduled;
        if (t < SurgeryStart) return CasePhase.Preparing;
        if (t < SurgeryEnd) return CasePhase.InSurgery;
        if (t < HandoverEnd) return CasePhase.Handover;
        if (t < EffectiveEnd) return CasePhase.Cleaning;
        return CasePhase.Complete;
    }

    /// <summary>Overrun beyond the estimate that has become visible by <paramref name="now"/>.</summary>
    public double VisibleOverrun(double now) => RevealedOverrun;

    public double Progress(double now)
    {
        if (now <= EffectiveStart) return 0;
        if (now >= EffectiveEnd) return 1;
        return (now - EffectiveStart) / (EffectiveEnd - EffectiveStart);
    }

    public required StaffMember Surgeon { get; set; }
    public required StaffMember Anaesthetist { get; set; }
    public required StaffMember Scrub { get; set; }
    public required StaffMember Circulating { get; set; }
    public IEnumerable<StaffMember> Staff => new[] { Surgeon, Anaesthetist, Scrub, Circulating };
    public string TeamLine => $"{Surgeon.ShortName} · {Anaesthetist.ShortName}";

    public override string ToString() => $"{Id} · {Name}";
}

public enum TheatreStatus
{
    Available,
    Turnaround,
    Preparing,
    InSurgery,
    Handover,
    Cleaning,
    Closed
}

public enum FeedKind
{
    Theatre,
    Procedure,
    Equipment
}

public sealed class FeedEvent
{
    public required double Time { get; init; }
    public required FeedKind Kind { get; init; }
    public required string Category { get; init; }
    public required string Title { get; init; }
    public required string Detail { get; init; }
    public required string TargetId { get; init; }
    public Color Accent { get; init; } = Palette.Cobalt;
    public IBrush AccentBrush => new SolidColorBrush(Accent);
    public string TimeText => Clock.Format(Time);
    public string Key => $"{Time:0.00}|{Title}|{TargetId}";
}

public static class Clock
{
    public static string Format(double minutes)
    {
        var m = (int)Math.Floor(minutes);
        m = ((m % 1440) + 1440) % 1440;
        return $"{m / 60:00}:{m % 60:00}";
    }

    public static string Duration(double minutes)
    {
        var m = (int)Math.Round(minutes);
        if (m < 60) return $"{m}m";
        return m % 60 == 0 ? $"{m / 60}h" : $"{m / 60}h {m % 60:00}m";
    }
}
