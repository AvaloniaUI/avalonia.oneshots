using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using TheatreOps.Models;

namespace TheatreOps.ViewModels;

public sealed record ScenarioOption(Scenario Scenario, string Name, string Description, string StartText);

public sealed record SpeedOption(double Factor, string Label);

/// <summary>One-shot request to scroll the board. A class, not a record, so that
/// every request is distinct and repeated "Now" presses are not dropped as equal.</summary>
public sealed class FocusRequest(Procedure? Procedure, bool Now = false)
{
    public Procedure? Procedure { get; } = Procedure;
    public bool Now { get; } = Now;
}

/// <summary>Immutable filter the schedule board and staff board read.</summary>
public sealed class ScheduleFilter
{
    public static readonly ScheduleFilter All = new(null, null, "All theatres", null, 0);

    public ScheduleFilter(HashSet<Speciality>? specs, StaffMember? practitioner, string status, Hospital? hospital, double now)
    {
        Specialities = specs;
        Practitioner = practitioner;
        Status = status;
        _hospital = hospital;
        _now = now;
    }

    private readonly Hospital? _hospital;
    private readonly double _now;
    public HashSet<Speciality>? Specialities { get; }
    public StaffMember? Practitioner { get; }
    public string Status { get; }

    public bool IsActive => Specialities != null || Practitioner != null || Status != "All theatres";

    public bool CaseMatches(Procedure p)
    {
        if (Specialities != null && !Specialities.Contains(p.Speciality)) return false;
        if (Practitioner != null && !p.Staff.Contains(Practitioner)) return false;
        if (Status == "With conflicts" && !p.HasConflict) return false;
        if (Status == "Delayed" && p.SlipMinutes < 5 && p.OverrunMinutes < 5) return false;
        return true;
    }

    public bool TheatreMatches(Theatre t, double now)
    {
        if (_hospital == null) return true;
        var status = _hospital.Snapshot(t, now).Status;
        return Status switch
        {
            "In surgery" => status is TheatreStatus.InSurgery,
            "Preparing" => status is TheatreStatus.Preparing,
            "Cleaning & turnaround" => status is TheatreStatus.Cleaning or TheatreStatus.Turnaround or TheatreStatus.Handover,
            "Available" => status is TheatreStatus.Available or TheatreStatus.Closed,
            "With conflicts" => t.Cases.Any(c => c.HasConflict),
            "Delayed" => t.Cases.Any(c => c.SlipMinutes >= 5 || c.OverrunMinutes >= 5),
            _ => true
        };
    }
}

public partial class SpecialityFilterItem(Speciality speciality) : ObservableObject
{
    public Speciality Speciality { get; } = speciality;
    public string Code => Speciality.Code;
    public string Name => Speciality.Name;
    public IBrush Brush => Speciality.Brush;
    public IBrush Tint => Speciality.Tint;

    [ObservableProperty] private bool _isSelected;
}

public partial class TheatreTileViewModel(Theatre theatre) : ObservableObject
{
    public Theatre Theatre { get; } = theatre;
    public string Code => Theatre.Code;
    public string SpecialityCode => Theatre.Speciality.Code;
    public string SpecialityName => Theatre.Speciality.Name;
    public IBrush SpecialityBrush => Theatre.Speciality.Brush;

    [ObservableProperty] private TheatreStatus _status;
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private IBrush _statusBrush = Brushes.White;
    [ObservableProperty] private IBrush _statusInk = Brushes.Blue;
    [ObservableProperty] private string _procedureText = "";
    [ObservableProperty] private string _detailText = "";
    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _progressText = "";
    [ObservableProperty] private string _availableText = "";
    [ObservableProperty] private string _nextText = "";
    [ObservableProperty] private bool _isAlert;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _casesText = "";
    [ObservableProperty] private IBrush _caseBrush = Brushes.Transparent;

    public void Update(TheatreSnapshot s, double now)
    {
        Status = s.Status;
        // Wallboard tiles are narrow at three columns: the badge uses the short form.
        StatusText = (s.Status == TheatreStatus.Handover ? "Handover" : Palette.StatusLabel(s.Status)).ToUpperInvariant();
        StatusBrush = Palette.Brush(Palette.StatusColor(s.Status));
        StatusInk = Palette.Brush(Palette.StatusInk(s.Status));
        IsBusy = s.Status is TheatreStatus.InSurgery or TheatreStatus.Preparing or TheatreStatus.Handover or TheatreStatus.Cleaning;
        var c = s.Current ?? s.Next;
        CaseBrush = c?.Speciality.Brush ?? Theatre.Speciality.Brush;
        if (s.Current != null)
        {
            ProcedureText = s.Current.Name;
            DetailText = $"{s.Current.Id} · {s.Current.Surgeon.ShortName}";
            Progress = s.Current.Progress(now);
            ProgressText = s.Current.PhaseAt(now) == CasePhase.InSurgery
                ? $"{Math.Round((now - s.Current.SurgeryStart) / s.Current.DurationMinutes * 100):0}% of estimate"
                : Palette.StatusLabel(s.Status);
            AvailableText = $"Free {Clock.Format(s.AvailableAt)}";
        }
        else
        {
            ProcedureText = s.Next != null ? s.Next.Name : s.Status == TheatreStatus.Closed ? "List complete" : "No further cases";
            DetailText = s.Next != null ? $"{s.Next.Id} · starts {Clock.Format(s.Next.EffectiveStart)}" : $"{s.Completed} completed today";
            Progress = 0;
            ProgressText = "";
            AvailableText = s.Status == TheatreStatus.Closed ? "Closed" : "Free now";
        }

        NextText = s.Next != null && s.Current != null ? $"Next {Clock.Format(s.Next.EffectiveStart)} · {s.Next.Name}" : s.Next == null ? "" : $"Next {Clock.Format(s.Next.EffectiveStart)}";
        IsAlert = s.Current != null && (s.Current.HasConflict || s.Current.VisibleOverrun(now) > 0) || (s.Next?.HasConflict ?? false);
        CasesText = $"{s.Completed}/{s.Completed + s.Remaining}";
    }
}

public partial class FeedItemViewModel(FeedEvent e) : ObservableObject
{
    public FeedEvent Event { get; } = e;
    public string Time => Event.TimeText;
    public string Category => Event.Category.ToUpperInvariant();
    public string Title => Event.Title;
    public string Detail => Event.Detail;
    public IBrush Accent => Event.AccentBrush;
    public string TargetLabel => Event.Kind switch
    {
        FeedKind.Theatre => "Open theatre",
        FeedKind.Procedure => "Open procedure",
        _ => "Open equipment"
    };

    [ObservableProperty] private bool _isNew;
}

public partial class StageViewModel(string label) : ObservableObject
{
    public string Label { get; } = label;
    [ObservableProperty] private string _detail = "";
    [ObservableProperty] private bool _isDone;
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private bool _isPending = true;
    [ObservableProperty] private bool _isLast;
    [ObservableProperty] private bool _isFirst;
    [ObservableProperty] private string _stateText = "Pending";

    public void Set(double start, double end, double now, string detail)
    {
        Detail = detail;
        IsDone = now >= end;
        IsActive = now >= start && now < end;
        IsPending = now < start;
        StateText = IsDone ? "Complete" : IsActive ? "In progress" : "Pending";
    }
}

public partial class MilestoneViewModel(double time, string label, string by) : ObservableObject
{
    public double TimeValue { get; } = time;
    public string Time => TimeValue < 0 ? $"D{Math.Floor(TimeValue / 1440):0}" : Clock.Format(TimeValue);
    public string Label { get; } = label;
    public string By { get; } = by;
    [ObservableProperty] private bool _isDone;
}

public sealed class EquipmentReservationViewModel(EquipmentItem item, Procedure procedure, string state, bool conflict)
{
    public EquipmentItem Item { get; } = item;
    public Procedure Procedure { get; } = procedure;
    public string Id => Item.Id;
    public string Model => Item.Model;
    public string Kind => Item.KindLabel;
    public string State { get; } = state;
    public bool IsConflict { get; } = conflict;
    public string Window => $"{Clock.Format(Procedure.EffectiveStart)}–{Clock.Format(Procedure.SurgeryEnd + Item.ReprocessMinutes)}";
    public string ProcedureLine => $"{Procedure.Id} · {Procedure.Name}";
    public string TheatreLine => $"{Procedure.Theatre.Name} · {Window}";
}

public sealed class PersonViewModel(StaffMember staff, string duty, string status)
{
    public StaffMember Staff { get; } = staff;
    public string Initials => Staff.Initials;
    public string Name => Staff.Name;
    public string Duty { get; } = duty;
    public string Status { get; } = status;
    public string Grade => Staff.Grade;
}

public sealed class AssignmentViewModel
{
    public AssignmentViewModel(Procedure p, double now, bool conflict)
    {
        Procedure = p;
        IsConflict = conflict;
        Time = $"{Clock.Format(p.EffectiveStart)}–{Clock.Format(p.SurgeryEnd)}";
        State = p.PhaseAt(now) switch
        {
            CasePhase.Scheduled => "Upcoming",
            CasePhase.Complete => "Complete",
            _ => "Now"
        };
    }

    public Procedure Procedure { get; }
    public string Time { get; }
    public string Title => Procedure.Name;
    public string Detail => $"{Procedure.Id} · {Procedure.Theatre.Name} · {Procedure.Speciality.Code}";
    public IBrush Brush => Procedure.Speciality.Brush;
    public bool IsConflict { get; }
    public string State { get; }
}

public sealed class EquipmentKindSummary
{
    public required EquipmentKind Kind { get; init; }
    public string Label => EquipmentCatalog.Label(Kind);
    public required int Total { get; init; }
    public required int Available { get; init; }
    public required int InUse { get; init; }
    public required int Reserved { get; init; }
    public required int Cleaning { get; init; }
    public required int Maintenance { get; init; }
    public string AvailableText => $"{Available}/{Total}";
    public string BreakdownText => $"{InUse} in use · {Reserved} reserved · {Cleaning} reprocessing · {Maintenance} maintenance";
    public bool HasMaintenance => Maintenance > 0;
}

public sealed class EquipmentRowViewModel(EquipmentItem item, EquipmentState state, bool conflict, string location)
{
    public EquipmentItem Item { get; } = item;
    public string Id => Item.Id;
    public string Model => Item.Model;
    public string StateText { get; } = Palette.EquipmentStateLabel(state);
    public IBrush StateBrush { get; } = Palette.Brush(Palette.EquipmentStateColor(state));
    public bool IsConflict { get; } = conflict;
    public string Location { get; } = location;
}

public sealed class ProcedureOption(Procedure procedure)
{
    public Procedure Procedure => procedure;
    public string Label => $"{Clock.Format(procedure.EffectiveStart)} · {procedure.Id} · {procedure.Name} ({procedure.Theatre.Name})";
    public override string ToString() => Label;
}
