using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Atrium.Models;

namespace Atrium.ViewModels;

/// <summary>The arrivals and departures board: expected admissions and planned discharges, kept in step with the beds.</summary>
public sealed partial class BoardViewModel : ViewModelBase
{
    public MainViewModel Main { get; }
    public ObservableCollection<PatientRow> Arrivals { get; } = new();
    public ObservableCollection<PatientRow> Departures { get; } = new();
    public ObservableCollection<DestinationRow> PickerBeds { get; } = new();
    public ObservableCollection<Choice<Department?>> DepartmentFilters { get; } = new();
    public string[] ArrivalFilters { get; } = ["All", "Expected", "Awaiting bed", "Bed assigned", "Admitted"];
    public string[] DepartureFilters { get; } = ["All", "Planned", "Confirmed", "Transport booked", "Departed"];

    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial Choice<Department?>? Department { get; set; }
    [ObservableProperty] public partial string ArrivalFilter { get; set; } = "All";
    [ObservableProperty] public partial string DepartureFilter { get; set; } = "All";
    [ObservableProperty] public partial PatientRow? Selected { get; set; }
    [ObservableProperty] public partial bool PickerOpen { get; set; }
    [ObservableProperty] public partial bool PickerAllDepartments { get; set; }
    [ObservableProperty] public partial PatientRow? PickerFor { get; set; }
    [ObservableProperty] public partial bool ShowDepartures { get; set; }
    [ObservableProperty] public partial string ArrivalsCount { get; set; } = "";
    [ObservableProperty] public partial string DeparturesCount { get; set; } = "";

    public BoardViewModel(MainViewModel main)
    {
        Main = main;
        DepartmentFilters.Add(new Choice<Department?> { Label = "All departments", Value = null });
        foreach (var d in main.Hospital.Departments) DepartmentFilters.Add(new Choice<Department?> { Label = d.Name, Value = d });
        Department = DepartmentFilters[0];
    }

    partial void OnSearchChanged(string value) => Refresh(true);
    partial void OnDepartmentChanged(Choice<Department?>? value) => Refresh(true);
    partial void OnArrivalFilterChanged(string value) => Refresh(true);
    partial void OnDepartureFilterChanged(string value) => Refresh(true);
    partial void OnPickerAllDepartmentsChanged(bool value) => FillPicker();

    partial void OnSelectedChanged(PatientRow? value)
    {
        if (value?.Patient.Bed is { } b) { Main.SelectedBed = b; Main.FocusLevel = b.Floor.Level; }
        OnPropertyChanged(nameof(HasSelection));
    }

    public bool HasSelection => Selected is not null;

    bool Matches(Patient p)
    {
        var q = Search.Trim();
        if (q.Length > 0 && !(p.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Id.Contains(q, StringComparison.OrdinalIgnoreCase) || (p.Bed?.Code.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)))
            return false;
        return Department?.Value is not { } d || p.Department == d;
    }

    int _rev = -1;
    public void Refresh(bool force = false)
    {
        var sim = Main.Sim;
        if (!force && sim.Revision == _rev) return;
        _rev = sim.Revision;
        var arrivals = sim.Arrivals.Where(Matches).Where(p => ArrivalFilter switch
        {
            "Expected" => p.State == PatientState.Expected,
            "Awaiting bed" => p.State == PatientState.AwaitingBed,
            "Bed assigned" => p.Bed is not null && p.State is PatientState.Expected or PatientState.Arrived,
            "Admitted" => p.State == PatientState.Admitted,
            _ => true,
        }).OrderBy(p => p.State is PatientState.Admitted or PatientState.Cancelled ? 1 : 0).ThenBy(p => p.ScheduledArrival).ToList();
        var departures = sim.Departures.Where(Matches).Where(p => DepartureFilter switch
        {
            "Planned" => p.State == PatientState.Admitted && p.DepartureStatus == "Planned",
            "Confirmed" => p.DepartureStatus == "Confirmed",
            "Transport booked" => p.DepartureStatus == "Transport booked",
            "Departed" => p.State == PatientState.Departed,
            _ => true,
        }).OrderBy(p => p.State == PatientState.Departed ? 1 : 0).ThenBy(p => p.State == PatientState.Departed ? p.DepartedAt : p.ExpectedDischarge).ToList();
        ListSync.Sync(Arrivals, arrivals, r => r.Patient, p => new PatientRow { Patient = p, Sim = sim });
        ListSync.Sync(Departures, departures, r => r.Patient, p => new PatientRow { Patient = p, Sim = sim });
        foreach (var r in Arrivals) r.Refresh();
        foreach (var r in Departures) r.Refresh();
        ArrivalsCount = $"{arrivals.Count(p => p.State is not (PatientState.Admitted or PatientState.Cancelled))} pending";
        DeparturesCount = $"{departures.Count(p => p.State != PatientState.Departed)} due";
        if (PickerOpen) FillPicker();
    }

    // ---- actions

    [RelayCommand]
    void OpenPicker(PatientRow row)
    {
        PickerFor = row;
        PickerAllDepartments = false;
        PickerOpen = true;
        FillPicker();
    }

    void FillPicker()
    {
        if (PickerFor is null) return;
        var p = PickerFor.Patient;
        var beds = Main.Sim.Hospital.Beds
            .Where(b => (b.Status == BedStatus.Available || b.ReservedFor == p) && !b.Ward.IsClosed && (PickerAllDepartments || b.Department == p.Department))
            .OrderBy(b => b.Department == p.Department ? 0 : 1).ThenBy(b => b.Code).Take(60).ToList();
        ListSync.Sync(PickerBeds, beds, r => r.Bed, b => new DestinationRow { Bed = b });
    }

    [RelayCommand]
    void PickBed(DestinationRow row)
    {
        if (PickerFor is null) return;
        Main.Sim.AssignArrival(PickerFor.Patient, row.Bed);
        PickerOpen = false;
        Main.AfterAction($"{row.Code} assigned to {PickerFor.Id}");
        Refresh(true);
    }

    [RelayCommand] void ClosePicker() => PickerOpen = false;
    [RelayCommand] void Arrive(PatientRow r) { Main.Sim.MarkArrived(r.Patient); Main.AfterAction($"{r.Id} marked as arrived"); Refresh(true); }
    [RelayCommand] void Admit(PatientRow r) { Main.Sim.AdmitNow(r.Patient); Main.AfterAction($"{r.Id} admitted to {r.BedText}"); Refresh(true); }
    [RelayCommand] void Delay(PatientRow r) { Main.Sim.DelayArrival(r.Patient, 30); Main.AfterAction($"{r.Id} arrival moved 30 min later"); Refresh(true); }
    [RelayCommand] void CancelArrival(PatientRow r) { Main.Sim.CancelArrival(r.Patient); Main.AfterAction($"{r.Id} arrival cancelled"); Refresh(true); }
    [RelayCommand] void Confirm(PatientRow r) { Main.Sim.ConfirmDischarge(r.Patient); Main.AfterAction($"{r.Id} discharge confirmed"); Refresh(true); }
    [RelayCommand] void Book(PatientRow r) { Main.Sim.BookTransport(r.Patient); Main.AfterAction($"Transport booked for {r.Id}"); Refresh(true); }
    [RelayCommand] void Discharge(PatientRow r) { var b = r.Patient.Bed; Main.Sim.DischargeNow(r.Patient); Main.AfterAction($"{r.Id} discharged{(b is null ? "" : $"; {b.Code} sent for cleaning")}"); Refresh(true); }
    [RelayCommand] void Locate(PatientRow r) { if (r.Patient.Bed is { } b) Main.ShowBed(b); }
    [RelayCommand] void ShowArrivals() => ShowDepartures = false;
    [RelayCommand] void ShowDeparturesTab() => ShowDepartures = true;
}
