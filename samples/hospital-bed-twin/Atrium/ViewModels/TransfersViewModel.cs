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

public sealed class DestinationRow : RowBase
{
    public required Bed Bed { get; init; }
    public string Code => Bed.Code;
    public string Ward => Bed.Ward.Name;
    public string Department => Bed.Department.Name;
    public string Room => RoomNames.Describe(Bed.Room.Kind);
    public string Level => Bed.Floor.LevelName;
    public IBrush Tint => Bed.Department.TintBrush;
    public IBrush Deep => Bed.Department.DeepBrush;
}

/// <summary>
/// Moving an admitted patient to another bed: pick the patient, explore free beds, reserve one (by list or by
/// dragging on to the model), then start the simulated move. Placement is always the user's choice; the app
/// only lists beds that are free.
/// </summary>
public sealed partial class TransfersViewModel : ViewModelBase
{
    public MainViewModel Main { get; }
    public TransfersViewModel(MainViewModel main)
    {
        Main = main;
        foreach (var d in main.Hospital.Departments) DepartmentFilters.Add(new Choice<Department?> { Label = d.Name, Value = d });
        DepartmentFilters.Insert(0, new Choice<Department?> { Label = "All departments", Value = null });
        DestinationFilter = DepartmentFilters[0];
    }

    public ObservableCollection<PatientRow> Patients { get; } = new();
    public ObservableCollection<DestinationRow> Destinations { get; } = new();
    public ObservableCollection<TransferRow> Active { get; } = new();
    public ObservableCollection<Choice<Department?>> DepartmentFilters { get; } = new();
    public string[] Escorts { get; } = ["Porter", "Porter and nurse", "Nurse escort", "Transfer team"];
    public string[] Reasons { get; } = ["Step-down to ward care", "Move to specialist ward", "Single room requested", "Isolation room needed", "Ward capacity rebalance", "Closer to nursing station"];

    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial PatientRow? SelectedPatient { get; set; }
    [ObservableProperty] public partial DestinationRow? SelectedDestination { get; set; }
    [ObservableProperty] public partial Choice<Department?>? DestinationFilter { get; set; }
    [ObservableProperty] public partial string Escort { get; set; } = "Porter";
    [ObservableProperty] public partial string Reason { get; set; } = "Step-down to ward care";
    [ObservableProperty] public partial string HandoverNotes { get; set; } = "";
    [ObservableProperty] public partial TransferRow? SelectedTransfer { get; set; }
    [ObservableProperty] public partial string? Message { get; set; }

    /// <summary>Beds the model rings while a patient is selected.</summary>
    public IReadOnlySet<Bed>? Candidates { get; private set; }
    public event Action? CandidatesChanged;

    public bool HasPatient => SelectedPatient is not null;
    public bool HasDestination => SelectedDestination is not null && SelectedPatient is not null;
    public Bed? Origin => SelectedTransfer?.Transfer.From ?? SelectedPatient?.Patient.Bed;
    public Bed? Destination => SelectedTransfer?.Transfer.To ?? SelectedDestination?.Bed;
    public bool ShowConfirmation => Origin is not null && Destination is not null;
    public string OriginCode => Origin?.Code ?? "—";
    public string OriginPlace => Origin is null ? "" : $"{Origin.Ward.Name} · {Origin.Floor.LevelName}";
    public string DestinationCode => Destination?.Code ?? "—";
    public string DestinationPlace => Destination is null ? "" : $"{Destination.Ward.Name} · {Destination.Floor.LevelName}";
    public IBrush OriginTint => Origin?.Department.TintBrush ?? Palette.Brush(Palette.Facility);
    public IBrush DestinationTint => Destination?.Department.TintBrush ?? Palette.Brush(Palette.Facility);
    public string RouteText
    {
        get
        {
            if (Origin is null || Destination is null) return "";
            int floors = Math.Abs(Origin.Floor.Level - Destination.Floor.Level);
            return floors == 0 ? "Same floor · along the corridor" : $"Via the central lifts · {floors} floor{(floors == 1 ? "" : "s")} {(Destination.Floor.Level > Origin.Floor.Level ? "up" : "down")}";
        }
    }
    public string ReservationText => SelectedTransfer?.Transfer.State switch
    {
        TransferState.Reserved => $"Reserved {SelectedTransfer.Transfer.CreatedAt:HH:mm} · {SelectedTransfer.Transfer.Id}",
        TransferState.InTransit => $"Moving · {SelectedTransfer.Transfer.Progress:P0} · started {SelectedTransfer.Transfer.StartedAt:HH:mm}",
        TransferState.Completed => $"Completed {SelectedTransfer.Transfer.CompletedAt:HH:mm}",
        TransferState.Cancelled => "Cancelled",
        _ => SelectedDestination is not null ? "Not yet reserved" : "",
    };
    public string HandoverFrom => SelectedTransfer?.Transfer.HandoverFrom ?? (Origin is null ? "" : $"{Origin.Ward.Name} nurse in charge");
    public string HandoverTo => SelectedTransfer?.Transfer.HandoverTo ?? (Destination is null ? "" : $"{Destination.Ward.Name} nurse in charge");
    public string EscortText => SelectedTransfer?.Transfer.Escort ?? Escort;
    public string DurationText => Origin is null || Destination is null ? "" : $"About {10 + Math.Abs(Origin.Floor.Level - Destination.Floor.Level) * 2.5 + 5:0} min";
    public bool CanReserve => SelectedTransfer is null && SelectedPatient is not null && SelectedDestination is not null && SelectedDestination.Bed.Status == BedStatus.Available;
    public bool CanStart => SelectedTransfer?.CanStart == true;
    public bool CanCancel => SelectedTransfer?.CanCancel == true;
    public string PatientTitle => SelectedPatient is null ? "Select a patient" : $"{SelectedPatient.Name}";
    public string PatientLine => SelectedPatient is null ? "Choose a patient on the left, or drag an occupied bed on the model on to a free one." : $"{SelectedPatient.Id} · {SelectedPatient.AgeText} · {SelectedPatient.Department} · {SelectedPatient.Transport}";

    partial void OnSearchChanged(string value) => Refresh(force: true);
    partial void OnDestinationFilterChanged(Choice<Department?>? value) => Refresh(force: true);

    partial void OnSelectedPatientChanged(PatientRow? value)
    {
        if (value is not null)
        {
            SelectedDestination = null;
            var active = Main.Sim.ActiveTransfer(value.Patient);
            SelectedTransfer = active is null ? null : Active.FirstOrDefault(r => r.Transfer == active);
            if (value.Patient.Bed is { } b) { Main.FocusLevel = b.Floor.Level; Main.SelectedBed = b; }
        }
        Message = null;
        Refresh(force: true);
    }

    partial void OnSelectedDestinationChanged(DestinationRow? value)
    {
        if (value is not null) { SelectedTransfer = null; }
        Announce();
    }

    partial void OnSelectedTransferChanged(TransferRow? value)
    {
        if (value is not null)
        {
            Main.FocusLevel = value.Transfer.To.Floor.Level;
        }
        Announce();
    }

    partial void OnEscortChanged(string value) => OnPropertyChanged(nameof(EscortText));

    void Announce()
    {
        foreach (var n in new[] { nameof(HasPatient), nameof(HasDestination), nameof(Origin), nameof(Destination), nameof(ShowConfirmation), nameof(OriginCode), nameof(OriginPlace),
            nameof(DestinationCode), nameof(DestinationPlace), nameof(OriginTint), nameof(DestinationTint), nameof(RouteText), nameof(ReservationText), nameof(HandoverFrom),
            nameof(HandoverTo), nameof(EscortText), nameof(DurationText), nameof(CanReserve), nameof(CanStart), nameof(CanCancel), nameof(PatientTitle), nameof(PatientLine) })
            OnPropertyChanged(n);
        PreviewChanged?.Invoke();
    }

    /// <summary>Raised when the route preview on the model should change.</summary>
    public event Action? PreviewChanged;
    public (Bed From, Bed To)? Preview => SelectedTransfer is null && Origin is { } o && Destination is { } d ? (o, d) : null;

    int _rev = -1;
    public void Refresh(bool force = false)
    {
        var sim = Main.Sim;
        if (!force && sim.Revision == _rev) { foreach (var a in Active) a.Refresh(); OnPropertyChanged(nameof(ReservationText)); return; }
        _rev = sim.Revision;
        var q = Search.Trim();
        var patients = sim.InHouse
            .Where(p => q.Length == 0 || p.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Id.Contains(q, StringComparison.OrdinalIgnoreCase) || (p.Bed?.Code.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false))
            .OrderBy(p => p.Bed!.Floor.Level).ThenBy(p => p.Bed!.Code).Take(120).ToList();
        if (SelectedPatient is { } sp && !patients.Contains(sp.Patient) && sp.Patient.State is PatientState.Admitted or PatientState.InTransit) patients.Insert(0, sp.Patient);
        ListSync.Sync(Patients, patients, r => r.Patient, p => new PatientRow { Patient = p, Sim = sim });
        foreach (var r in Patients) r.Refresh();

        var dests = new List<Bed>();
        if (SelectedPatient is { } spr)
        {
            var dept = DestinationFilter?.Value;
            dests = sim.Hospital.Beds
                .Where(b => b.Status == BedStatus.Available && !b.Ward.IsClosed && b != spr.Patient.Bed && (dept is null || b.Department == dept))
                .OrderBy(b => b.Department == spr.Patient.Department ? 0 : 1).ThenBy(b => Math.Abs(b.Floor.Level - (spr.Patient.Bed?.Floor.Level ?? 0))).ThenBy(b => b.Code)
                .Take(80).ToList();
        }
        ListSync.Sync(Destinations, dests, r => r.Bed, b => new DestinationRow { Bed = b });
        if (SelectedDestination is { } sd && !Destinations.Contains(sd)) SelectedDestination = null;
        Candidates = dests.Count > 0 ? dests.ToHashSet() : null;
        CandidatesChanged?.Invoke();

        var transfers = sim.Transfers.Where(t => t.State is TransferState.Reserved or TransferState.InTransit || (t.CompletedAt is { } c && c > sim.Now.AddHours(-2))).OrderByDescending(t => t.CreatedAt).ToList();
        ListSync.Sync(Active, transfers, r => r.Transfer, t => new TransferRow { Transfer = t });
        foreach (var a in Active) a.Refresh();
        ActiveCount = transfers.Count(t => t.State is TransferState.Reserved or TransferState.InTransit);
        OnPropertyChanged(nameof(NoMoves));
        Announce();
    }

    [ObservableProperty] public partial int ActiveCount { get; set; }
    public bool NoMoves => Active.Count == 0;

    [RelayCommand]
    void SelectPatient(PatientRow row)
    {
        SelectedPatient = row;
        Pane = 2;
    }

    /// <summary>A bed picked on the model: a free bed becomes the destination, an occupied one the patient.</summary>
    public void PickOnModel(Bed bed)
    {
        if (SelectedPatient is not null && SelectedTransfer is null && bed.Status == BedStatus.Available && bed != SelectedPatient.Patient.Bed)
        {
            if (bed.Ward.IsClosed) { Message = $"{bed.Ward.Name} is closed to admissions."; return; }
            Begin(SelectedPatient.Patient, bed);
            return;
        }
        if (bed.Patient is { State: PatientState.Admitted } p) { Begin(p); return; }
        Main.ShowBed(bed, switchToModel: false);
    }

    /// <summary>On narrow screens one pane shows at a time: 0 patients, 1 model, 2 plan.</summary>
    [ObservableProperty] public partial int Pane { get; set; }
    public bool PaneOff0 => Pane != 0;
    public bool PaneOff1 => Pane != 1;
    public bool PaneOff2 => Pane != 2;
    partial void OnPaneChanged(int value) { OnPropertyChanged(nameof(PaneOff0)); OnPropertyChanged(nameof(PaneOff1)); OnPropertyChanged(nameof(PaneOff2)); }
    [RelayCommand] void ShowPane(string pane) => Pane = int.Parse(pane, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Opens the workspace with a patient already chosen (from the inspector or a drag on the model).</summary>
    public void Begin(Patient p, Bed? to = null)
    {
        Search = "";
        Refresh(force: true);
        SelectedPatient = Patients.FirstOrDefault(r => r.Patient == p) ?? new PatientRow { Patient = p, Sim = Main.Sim };
        if (to is not null)
        {
            Refresh(force: true);
            SelectedDestination = Destinations.FirstOrDefault(d => d.Bed == to);
            if (SelectedDestination is null && to.Status == BedStatus.Available)
            {
                var row = new DestinationRow { Bed = to };
                Destinations.Insert(0, row);
                SelectedDestination = row;
            }
        }
    }

    /// <summary>A drop on the model: an occupied bed dragged to a free one.</summary>
    public void Dropped(Bed from, Bed to)
    {
        if (from.Patient is not { } p) return;
        Begin(p, to);
        Message = $"Proposed: {from.Code} → {to.Code}. Check the details and reserve the bed.";
    }

    [RelayCommand]
    void Reserve()
    {
        if (!CanReserve || SelectedPatient is null || SelectedDestination is null) return;
        var t = Main.Sim.CreateTransfer(SelectedPatient.Patient, SelectedDestination.Bed, Escort, Reason);
        if (!string.IsNullOrWhiteSpace(HandoverNotes)) t.Notes = HandoverNotes.Trim();
        HandoverNotes = "";
        Refresh(force: true);
        SelectedTransfer = Active.FirstOrDefault(r => r.Transfer == t);
        Message = $"{t.Id}: {t.To.Code} reserved for {t.Patient.Id}";
        Main.AfterAction($"{t.To.Code} reserved for transfer {t.Id}");
    }

    [RelayCommand]
    void Start()
    {
        if (SelectedTransfer?.Transfer is not { } t) return;
        Main.Sim.StartTransfer(t);
        Message = $"{t.Id} under way with {t.Escort.ToLowerInvariant()}";
        Main.AfterAction();
    }

    [RelayCommand]
    void Cancel()
    {
        if (SelectedTransfer?.Transfer is not { } t) return;
        Main.Sim.CancelTransfer(t);
        Message = $"{t.Id} cancelled";
        Main.AfterAction();
    }

    [RelayCommand] void StartRow(TransferRow r) { SelectedTransfer = r; Start(); }
    [RelayCommand] void CancelRow(TransferRow r) { SelectedTransfer = r; Cancel(); }
    [RelayCommand] void ShowRow(TransferRow r) { SelectedTransfer = r; Main.ShowBed(r.Transfer.To, switchToModel: false); }
    [RelayCommand] void ClearPatient() { SelectedPatient = null; SelectedDestination = null; SelectedTransfer = null; Message = null; Refresh(force: true); }
}
