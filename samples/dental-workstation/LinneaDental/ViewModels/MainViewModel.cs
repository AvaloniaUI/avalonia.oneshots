using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LinneaDental.Models;
using LinneaDental.Services;

namespace LinneaDental.ViewModels;

/// <summary>One destination on the navigation rail.</summary>
public sealed class NavItem
{
    public NavItem(Workspace workspace, string title, string shortTitle, string icon, ViewModelBase viewModel, bool patientCentric)
    {
        Workspace = workspace;
        Title = title;
        ShortTitle = shortTitle;
        Icon = icon;
        ViewModel = viewModel;
        PatientCentric = patientCentric;
    }

    public Workspace Workspace { get; }
    public string Title { get; }
    public string ShortTitle { get; }
    public string Icon { get; }
    public ViewModelBase ViewModel { get; }
    /// <summary>True when the workspace is about the patient in focus, so the patient header is shown above it.</summary>
    public bool PatientCentric { get; }
}

public partial class MainViewModel : ViewModelBase
{
    [ObservableProperty] private NavItem _selectedNav;
    [ObservableProperty] private ViewModelBase _current;
    [ObservableProperty] private bool _showPatientHeader;
    [ObservableProperty] private bool _isConsultationOpen;

    public MainViewModel() : this(new AppState())
    {
    }

    public MainViewModel(AppState state)
    {
        State = state;
        Header = new PatientHeaderViewModel(state);
        Consultation = new ConsultationViewModel(state);
        Consultation.Closed += () => IsConsultationOpen = false;

        Nav = new List<NavItem>
        {
            new(Workspace.Patients, "Patients", "Patients", "patients", new PatientsViewModel(state), false),
            new(Workspace.Examination, "Dental examinations", "Exam", "tooth", new ExaminationViewModel(state), true),
            new(Workspace.Appointments, "Appointments", "Diary", "calendar", new AppointmentsViewModel(state), false),
            new(Workspace.Treatment, "Treatment records", "Records", "records", new TreatmentViewModel(state), true),
            new(Workspace.Imaging, "Imaging", "Imaging", "imaging", new ImagingViewModel(state), true),
            new(Workspace.Practice, "Practice management", "Practice", "practice", new PracticeViewModel(state), false)
        };
        _selectedNav = Nav[1];
        _current = _selectedNav.ViewModel;
        _showPatientHeader = _selectedNav.PatientCentric;

        state.NavigationRequested += Go;
        state.ConsultationRequested += OpenConsultation;
    }

    public AppState State { get; }
    public IReadOnlyList<NavItem> Nav { get; }
    public PatientHeaderViewModel Header { get; }
    public ConsultationViewModel Consultation { get; }
    public string TodayText => State.Today.ToString("dddd d MMMM yyyy");

    partial void OnSelectedNavChanged(NavItem value)
    {
        // A list box clears its selection for a moment while its items change; keep the workspace.
        if (value is null) return;
        Current = value.ViewModel;
        ShowPatientHeader = value.PatientCentric;
        // Notes can be edited in the register while the header is out of sight.
        if (value.PatientCentric) Header.Reload();
    }

    public void Go(Workspace workspace) => SelectedNav = Nav.First(n => n.Workspace == workspace);

    [RelayCommand]
    private void GoTo(string index)
    {
        if (int.TryParse(index, out var i) && i >= 0 && i < Nav.Count) SelectedNav = Nav[i];
    }

    [RelayCommand]
    private void OpenConsultation()
    {
        Consultation.Begin();
        IsConsultationOpen = true;
    }

    [RelayCommand]
    private void CloseConsultation() => IsConsultationOpen = false;
}

/// <summary>The patient in focus: who they are, when they were last seen and what the team should know.</summary>
public partial class PatientHeaderViewModel : ViewModelBase
{
    private readonly AppState _state;
    private bool _loading;

    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _reference = "";
    [ObservableProperty] private string _meta = "";
    [ObservableProperty] private string _care = "";
    [ObservableProperty] private string _contact = "";
    [ObservableProperty] private int _seed;
    [ObservableProperty] private int _presentation;
    [ObservableProperty] private int _age;
    [ObservableProperty] private string _nextVisit = "";
    [ObservableProperty] private string _nextVisitDetail = "";
    [ObservableProperty] private string _notes = "";
    [ObservableProperty] private bool _isDetailsOpen;
    [ObservableProperty] private bool _hasAlerts;

    public PatientHeaderViewModel(AppState state)
    {
        _state = state;
        state.Changed += what =>
        {
            if ((what & (Change.Patient | Change.Schedule | Change.Data)) != 0) Load();
        };
        Load();
    }

    public ObservableCollection<string> Alerts { get; } = new();
    public ObservableCollection<VisitRow> Visits { get; } = new();

    public void Reload() => Load();

    private void Load()
    {
        _loading = true;
        var p = _state.CurrentPatient;
        var doctor = _state.PractitionerOf(p.PractitionerId);
        Name = p.FullName;
        Reference = p.Reference;
        Age = p.AgeOn(_state.Today);
        Meta = $"{Age} years · born {p.Born:d MMM yyyy} · {p.Occupation}";
        Care = $"{p.Plan} · with {doctor.Name} since {p.Since:yyyy}";
        Contact = $"{p.Phone} · {p.Email}";
        Seed = p.PortraitSeed;
        Presentation = p.Presentation;
        Alerts.Clear();
        foreach (var a in p.Alerts) Alerts.Add(a);
        HasAlerts = Alerts.Count > 0;

        var next = _state.NextAppointment(p.Id);
        if (next is null)
        {
            NextVisit = "Nothing booked";
            NextVisitDetail = "No forthcoming appointment";
        }
        else
        {
            NextVisit = next.Start.Date == _state.Today ? $"Today at {next.Start:HH:mm}" : next.Start.ToString("ddd d MMM 'at' HH:mm");
            var who = _state.PractitionerOf(next.PractitionerId);
            NextVisitDetail = $"{Labels.Of(next.Type)} · {who.Name} · {who.Room}";
        }

        Visits.Clear();
        // The diary only reaches back a few weeks; older visits come from the examinations and completed plan steps.
        var history = new List<(DateTime When, string Type, int Practitioner, string Status)>();
        foreach (var a in _state.AppointmentsFor(p.Id).Where(a => a.Start < DateTime.Now))
            history.Add((a.Start, Labels.Of(a.Type), a.PractitionerId, Labels.Of(a.Status)));
        foreach (var e in _state.ExamsFor(p.Id).Where(e => history.All(h => h.When.Date != e.Date.Date)))
            history.Add((e.Date, Labels.Of(AppointmentType.Examination), e.PractitionerId, Labels.Of(AppointmentStatus.Completed)));
        foreach (var step in _state.ProceduresFor(p.Id).Where(x => x.Status == ProcedureStatus.Completed && x.Date is not null))
            if (history.All(h => h.When.Date != step.Date!.Value.Date))
                history.Add((step.Date!.Value, Labels.Of(Labels.AppointmentFor(step.Kind)), step.PractitionerId, Labels.Of(AppointmentStatus.Completed)));
        foreach (var h in history.OrderByDescending(h => h.When).Take(3))
            Visits.Add(new VisitRow(h.When.ToString("d MMM yyyy"), h.Type, _state.PractitionerOf(h.Practitioner).Initials, h.Status));

        Notes = string.Join("\n", p.Notes);
        _loading = false;
    }

    partial void OnNotesChanged(string value)
    {
        if (_loading) return;
        var p = _state.CurrentPatient;
        p.Notes = (value ?? "").Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
        _state.MarkDirty();
    }

    [RelayCommand]
    private void Step(string direction)
    {
        var list = _state.Data.Patients;
        var i = list.IndexOf(_state.CurrentPatient);
        var n = list.Count;
        _state.CurrentPatient = list[((i + (direction == "next" ? 1 : -1)) % n + n) % n];
    }

    [RelayCommand]
    private void OpenDirectory() => _state.Navigate(Workspace.Patients);

    [RelayCommand]
    private void OpenDiary() => _state.Navigate(Workspace.Appointments);

    [RelayCommand]
    private void Consult() => _state.OpenConsultation();

    [RelayCommand]
    private void ToggleDetails() => IsDetailsOpen = !IsDetailsOpen;
}

public sealed record VisitRow(string Date, string Type, string With, string Status);

/// <summary>Treatment records: the plan and the clinical journal share one workspace.</summary>
public partial class TreatmentViewModel : ViewModelBase
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPlan), nameof(IsJournal))]
    private int _tabIndex;

    public TreatmentViewModel(AppState state)
    {
        State = state;
        Plan = new TreatmentPlanViewModel(state);
        Journal = new JournalViewModel(state);
    }

    public AppState State { get; }
    public TreatmentPlanViewModel Plan { get; }
    public JournalViewModel Journal { get; }
    public bool IsPlan => TabIndex == 0;
    public bool IsJournal => TabIndex == 1;
}
