using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Atrium.Models;
using Atrium.Rendering;

namespace Atrium.ViewModels;

/// <summary>One bed in the room inspector, with the actions an administrator may take on it.</summary>
public sealed partial class InspectorBed : RowBase
{
    public required Bed Bed { get; init; }
    public required InspectorViewModel Owner { get; init; }
    public string Code => Bed.Code;
    public string StatusLabel => StatusText.Of(Bed.Status);
    public IBrush Marker => Palette.Brush(Palette.MarkerOf(Bed.Status));
    public IBrush Bedding => Palette.Brush(Bed.Status == BedStatus.Available ? Color.Parse("#FFFFFF") : Palette.BeddingOf(Bed.Status));
    public string Occupant => Bed.Patient is { } p ? $"{p.Name} · {p.Id}" : Bed.ReservedFor is { } r ? $"Reserved for {r.Id}" : Bed.Note ?? (Bed.Status == BedStatus.Available ? "Ready for a patient" : "—");
    public string Since => $"since {Bed.StatusSince:ddd HH:mm}";
    public string Expected => Bed.ExpectedFree is { } t && Bed.Status != BedStatus.Available ? $"expected free {t:HH:mm}" : "";
    public bool IsSelected => Owner.SelectedBed == Bed;
    public void Select() => Owner.Main.ShowBed(Bed, switchToModel: false);
    public Simulation Sim => Owner.Main.Sim;
    public IReadOnlyList<Episode> History => Owner.Main.Sim.History.For(Bed);
}

public sealed partial class InspectorViewModel : ViewModelBase
{
    public MainViewModel Main { get; }
    public InspectorViewModel(MainViewModel main) { Main = main; }

    [ObservableProperty] public partial Room? Room { get; set; }
    [ObservableProperty] public partial Bed? SelectedBed { get; set; }
    public ObservableCollection<InspectorBed> Beds { get; } = new();
    public ObservableCollection<InventoryRow> Inventory { get; } = new();
    public ObservableCollection<ActivityRow> Activity { get; } = new();
    public ObservableCollection<Choice<BedStatus>> StatusChoices { get; } = new();

    public string Title => Room is null ? "" : Room.HasBeds ? $"{Room.Code} · {Room.Name}" : Room.Name;
    public string Subtitle => Room is null ? "" : Room.Ward is { } w ? $"{w.Name} · {Room.Floor.LevelName}" : $"{Room.Floor.LevelName} · shared facility";
    public string Accommodation => Room is null ? "" : RoomNames.Accommodation(Room.Kind);
    public string DepartmentName => Room?.Department?.Name ?? "Facilities";
    public IBrush DeptTint => Room?.Department?.TintBrush ?? Palette.Brush(Palette.Facility);
    public IBrush DeptDeep => Room?.Department?.DeepBrush ?? Palette.Brush(Palette.Ink2);
    public bool HasBeds => Room?.HasBeds == true;
    public string AdminStatus => Room is null ? "" : Room.Ward?.IsClosed == true ? "Ward closed to admissions" : Room.Beds.Any(b => b.Status == BedStatus.Maintenance) ? "Open · maintenance in progress" : "Open to admissions";
    public string OccupancyLine => Room is null || !Room.HasBeds ? "" : $"{Room.Beds.Count(b => b.Status == BedStatus.Occupied)} of {Room.Beds.Count} beds occupied · {Room.Beds.Count(b => b.Status == BedStatus.Available)} available";
    public string StayStats
    {
        get
        {
            if (Room is null || !Room.HasBeds) return "";
            var since = Main.Sim.Now.AddDays(-7);
            var stays = Room.Beds.SelectMany(b => Main.Sim.History.For(b)).Where(e => e.Kind == EpisodeKind.Stay && e.End > since && e.End <= Main.Sim.Now).ToList();
            double occHours = Room.Beds.SelectMany(b => Main.Sim.History.For(b)).Where(e => e.Kind == EpisodeKind.Stay)
                .Sum(e => Math.Max(0, ((e.End > Main.Sim.Now ? Main.Sim.Now : e.End) - (e.Start < since ? since : e.Start)).TotalHours));
            double util = occHours / (Room.Beds.Count * 24 * 7);
            return $"Last 7 days: {stays.Count} discharges · {Math.Clamp(util, 0, 1):P0} utilisation";
        }
    }

    // ---- selected bed details
    public bool HasBed => SelectedBed is not null;
    public string BedTitle => SelectedBed?.Code ?? "";
    public string BedStatusText => SelectedBed is null ? "" : StatusText.Of(SelectedBed.Status);
    public IBrush BedMarker => Palette.Brush(Palette.MarkerOf(SelectedBed?.Status ?? BedStatus.Available));
    public Patient? Patient => SelectedBed?.Patient ?? SelectedBed?.ReservedFor;
    public bool HasPatient => Patient is not null;
    public bool CanTransfer => SelectedBed?.Patient is { State: PatientState.Admitted } p && Main.Sim.ActiveTransfer(p) is null;
    public bool CanReserve => SelectedBed?.Status == BedStatus.Available;
    public bool CanRelease => SelectedBed?.Status == BedStatus.Reserved;
    public bool CanDischarge => SelectedBed?.Patient is { State: PatientState.Admitted } p && Main.Sim.ActiveTransfer(p) is null;
    public string PatientName => Patient?.Name ?? "";
    public string PatientId => Patient?.Id ?? "";
    public string PatientAge => Patient is null ? "" : $"{Patient.Age} years";
    public string PatientTeam => Patient?.CareTeam ?? "";
    public string PatientSource => Patient?.Source ?? "";
    public string PatientKin => Patient?.NextOfKin ?? "";
    public string PatientLanguage => Patient?.Language ?? "";
    public string PatientTransport => Patient?.Transport.ToString() ?? "";
    public string PatientAdmitted => Patient?.AdmittedAt?.ToString("ddd d MMM HH:mm") ?? (Patient?.State == PatientState.Expected ? "Expected " + Patient.ScheduledArrival?.ToString("HH:mm") : "—");
    public string PatientDischarge => Patient?.ExpectedDischarge?.ToString("ddd d MMM HH:mm") ?? "—";
    public string PatientDestination => Patient?.DischargeDestination ?? "—";
    public string PatientDeparture => Patient?.DepartureStatus ?? "";
    public string ReservationNote => SelectedBed?.ReservationNote ?? "";

    // ---- forms
    [ObservableProperty] public partial Choice<BedStatus>? StatusChoice { get; set; }
    [ObservableProperty] public partial string StatusNote { get; set; } = "";
    [ObservableProperty] public partial string ReserveNote { get; set; } = "Held for expected admission";
    [ObservableProperty] public partial string ActivityKind { get; set; } = "Housekeeping";
    [ObservableProperty] public partial string? ActivityTask { get; set; }
    [ObservableProperty] public partial string ActivityNote { get; set; } = "";
    [ObservableProperty] public partial string? Message { get; set; }
    [ObservableProperty] public partial bool ShowRecord { get; set; }

    public string[] ActivityKinds { get; } = ["Housekeeping", "Maintenance"];
    public string[] ActivityTasks => ActivityKind == "Maintenance" ? Simulation.MaintenanceTasks : Simulation.HousekeepingTasks;
    partial void OnActivityKindChanged(string value) { OnPropertyChanged(nameof(ActivityTasks)); ActivityTask = ActivityTasks.FirstOrDefault(); }

    int _rev = -1;

    public void Load(Room? room, Bed? bed)
    {
        bool roomChanged = Room != room;
        Room = room;
        SelectedBed = bed ?? (roomChanged ? null : SelectedBed);
        if (SelectedBed is not null && SelectedBed.Room != room) SelectedBed = null;
        if (roomChanged)
        {
            Beds.Clear();
            if (room is not null) foreach (var b in room.Beds) Beds.Add(new InspectorBed { Bed = b, Owner = this });
            Inventory.Clear();
            if (room is not null)
                foreach (var (item, asset, state) in Hospital.Inventory(room))
                    Inventory.Add(new InventoryRow { Item = item, Asset = asset, State = state });
            ActivityTask ??= ActivityTasks.FirstOrDefault();
            Message = null;
            ShowRecord = false;
        }
        _rev = -1;
        Refresh();
    }

    public void Refresh()
    {
        if (Room is null) return;
        int rev = Main.Sim.Revision;
        if (rev == _rev) return;
        _rev = rev;
        foreach (var b in Beds) b.Refresh();
        var acts = Main.Sim.Activities.Where(a => a.RoomCode == Room.Code).Take(8).ToList();
        ListSync.Sync(Activity, acts, r => r.Activity, a => new ActivityRow { Activity = a });
        StatusChoices.Clear();
        if (SelectedBed is not null)
            foreach (var s in Simulation.AllowedStatuses(SelectedBed))
                StatusChoices.Add(new Choice<BedStatus> { Label = StatusText.Of(s), Value = s });
        StatusChoice = StatusChoices.FirstOrDefault(c => c.Value == SelectedBed?.Status);
        OnPropertyChanged(string.Empty);
    }

    partial void OnSelectedBedChanged(Bed? value) { _rev = -1; }

    [RelayCommand] void SelectBed(InspectorBed b) => b.Select();
    [RelayCommand] void Close() => Main.ClearSelection();
    [RelayCommand] void Locate() { if (SelectedBed is { } b) Main.ShowBed(b); else if (Room is { } r) { Main.Section = Workspace.Model; Main.ShowRoom(r); } }
    [RelayCommand] void ToggleRecord() => ShowRecord = !ShowRecord;

    [RelayCommand]
    void ApplyStatus()
    {
        if (SelectedBed is null || StatusChoice is null) return;
        var err = Main.Sim.SetBedStatus(SelectedBed, StatusChoice.Value, string.IsNullOrWhiteSpace(StatusNote) ? null : StatusNote.Trim());
        Message = err ?? $"{SelectedBed.Code} is now {StatusText.Of(SelectedBed.Status).ToLowerInvariant()}";
        StatusNote = "";
        _rev = -1;
        Main.AfterAction();
    }

    [RelayCommand]
    void Reserve()
    {
        if (SelectedBed is null) return;
        Main.Sim.Reserve(SelectedBed, null, string.IsNullOrWhiteSpace(ReserveNote) ? "Held by bed management" : ReserveNote.Trim());
        Main.Sim.Touch();
        Message = $"{SelectedBed.Code} reserved";
        _rev = -1;
        Main.AfterAction();
    }

    [RelayCommand]
    void Release()
    {
        if (SelectedBed is null) return;
        Main.Sim.ReleaseReservation(SelectedBed);
        Main.Sim.Touch();
        Message = $"Reservation on {SelectedBed.Code} released";
        _rev = -1;
        Main.AfterAction();
    }

    [RelayCommand]
    void RecordActivity()
    {
        if (Room is null || ActivityTask is null) return;
        Main.Sim.RecordActivity(Room, SelectedBed, ActivityKind, ActivityTask, ActivityNote);
        Message = $"{ActivityKind} recorded for {SelectedBed?.Code ?? Room.Code}";
        ActivityNote = "";
        _rev = -1;
        Main.AfterAction();
    }

    [RelayCommand]
    void StartTransfer()
    {
        if (SelectedBed?.Patient is not { } p) return;
        Main.Transfers.Begin(p);
        Main.Section = Workspace.Transfers;
    }

    [RelayCommand]
    void Discharge()
    {
        if (SelectedBed?.Patient is not { } p) return;
        Main.Sim.DischargeNow(p);
        Message = $"{p.Id} discharged; {SelectedBed.Code} sent for cleaning";
        _rev = -1;
        Main.AfterAction();
    }
}
