using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LinneaDental.Drawing;
using LinneaDental.Models;
using LinneaDental.Services;

namespace LinneaDental.ViewModels;

/// <summary>One line of the patient register.</summary>
public sealed class PatientRow
{
    public PatientRow(Patient patient, int age, string initials, string practitioner, Appointment? next, string nextDay, string nextDetail, DateTime? lastSeen)
    {
        Patient = patient;
        Age = age;
        Initials = initials;
        Practitioner = practitioner;
        Next = next;
        NextDay = nextDay;
        NextDetail = nextDetail;
        LastSeen = lastSeen;
        Meta = $"{patient.Reference} · {age} years · {patient.Occupation}";
        MetaShort = $"{patient.Reference} · {age} · {initials}";
        LastSeenText = lastSeen is { } d ? $"Last seen {d:d MMM yyyy}" : "Not yet seen";
    }

    public Patient Patient { get; }
    public string First => Patient.First;
    public string Last => Patient.Last;
    public int Age { get; }
    public int Seed => Patient.PortraitSeed;
    public int Presentation => Patient.Presentation;
    public string Initials { get; }
    public string Practitioner { get; }
    public string Meta { get; }
    public string MetaShort { get; }
    public Appointment? Next { get; }
    public bool HasNext => Next is not null;
    public string NextDay { get; }
    public string NextDetail { get; }
    public DateTime? LastSeen { get; }
    public string LastSeenText { get; }
    public IReadOnlyList<string> Alerts => Patient.Alerts;
    public bool HasAlerts => Patient.Alerts.Count > 0;

    /// <summary>Type-to-search in the list matches the family name, which is how the register is ordered.</summary>
    public override string ToString() => Patient.Last + " " + Patient.First;
}

/// <summary>A practitioner chip above the register. A null id means everyone.</summary>
public sealed record PractitionerFilter(int? Id, string Label, string Hint);

/// <summary>One appointment in the profile's history.</summary>
public sealed record VisitLine(string Date, string Time, string Type, IBrush Mark, string With, string Status, bool IsUpcoming);

/// <summary>A label and a value in the profile's details.</summary>
public sealed record DetailLine(string Label, string Value);

/// <summary>
/// The patient directory: a searchable register on the left and the profile of the patient in focus beside it.
/// Selecting a row changes the patient in focus for the whole application.
/// </summary>
public partial class PatientsViewModel : ViewModelBase
{
    private readonly AppState _state;
    private bool _loading;

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private int _sortIndex;
    [ObservableProperty] private IReadOnlyList<PractitionerFilter> _filters = Array.Empty<PractitionerFilter>();
    [ObservableProperty] private PractitionerFilter? _selectedFilter;
    [ObservableProperty] private IReadOnlyList<PatientRow> _rows = Array.Empty<PatientRow>();
    [ObservableProperty] private PatientRow? _selectedRow;
    [ObservableProperty] private string _countText = "";
    [ObservableProperty] private bool _isEmpty;

    // The profile of the patient in focus.
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _reference = "";
    [ObservableProperty] private string _meta = "";
    [ObservableProperty] private int _seed;
    [ObservableProperty] private int _presentation;
    [ObservableProperty] private int _age;
    [ObservableProperty] private IReadOnlyList<DetailLine> _details = Array.Empty<DetailLine>();
    [ObservableProperty] private IReadOnlyList<string> _alerts = Array.Empty<string>();
    [ObservableProperty] private bool _hasAlerts;
    [ObservableProperty] private string _notes = "";
    [ObservableProperty] private IReadOnlyList<VisitLine> _visits = Array.Empty<VisitLine>();
    [ObservableProperty] private bool _hasVisits;
    [ObservableProperty] private bool _showAllVisits;
    [ObservableProperty] private bool _canExpandVisits;
    [ObservableProperty] private string _visitsToggle = "";
    [ObservableProperty] private string _visitsCaption = "";
    [ObservableProperty] private string _chartSummary = "";
    [ObservableProperty] private string _examCount = "";
    [ObservableProperty] private string _imageCount = "";
    [ObservableProperty] private string _planCount = "";
    [ObservableProperty] private string _examLabel = "";
    [ObservableProperty] private string _imageLabel = "";
    [ObservableProperty] private string _planLabel = "";

    public PatientsViewModel(AppState state)
    {
        _state = state;
        State = state;
        state.Changed += OnStateChanged;
        BuildFilters();
        BuildRows();
        LoadProfile();
    }

    public AppState State { get; }

    private void OnStateChanged(Change what)
    {
        if ((what & Change.Data) != 0) BuildFilters();
        if ((what & (Change.Data | Change.Schedule)) != 0) BuildRows();
        else if ((what & Change.Patient) != 0) SyncSelection();
        if ((what & (Change.Data | Change.Patient | Change.Schedule | Change.Chart | Change.Plan | Change.Imaging)) != 0) LoadProfile();
    }

    partial void OnSearchChanged(string value) => BuildRows();
    partial void OnSortIndexChanged(int value) => BuildRows();

    partial void OnSelectedFilterChanged(PractitionerFilter? value)
    {
        if (!_loading) BuildRows();
    }

    partial void OnSelectedRowChanged(PatientRow? value)
    {
        // The list clears its selection for a moment while its rows are replaced; only a real choice moves the focus.
        if (_loading || value is null) return;
        _state.CurrentPatient = value.Patient;
    }

    // ───────────── The register ─────────────

    private void BuildFilters()
    {
        _loading = true;
        var keep = SelectedFilter?.Id;
        var list = new List<PractitionerFilter> { new(null, "Everyone", "Every patient in the register") };
        foreach (var p in _state.Data.Practitioners)
            list.Add(new PractitionerFilter(p.Id, p.Name, $"Patients in the care of {p.Name}, or with a visit to {p.Room}"));
        Filters = list;
        SelectedFilter = list.FirstOrDefault(f => f.Id == keep) ?? list[0];
        _loading = false;
    }

    private void BuildRows()
    {
        var data = _state.Data;
        var today = _state.Today;
        var term = Fold(Search.Trim());
        var practitioner = SelectedFilter?.Id;

        // One pass over the diary rather than one per patient.
        var seenWith = new Dictionary<int, HashSet<int>>();
        var lastSeen = new Dictionary<int, DateTime>();
        foreach (var a in data.Appointments)
        {
            if (!seenWith.TryGetValue(a.PatientId, out var set)) seenWith[a.PatientId] = set = new HashSet<int>();
            if (a.Status != AppointmentStatus.Cancelled) set.Add(a.PractitionerId);
            if (a.Start.Date <= today && a.Status is AppointmentStatus.Completed or AppointmentStatus.Arrived or AppointmentStatus.InChair
                && (!lastSeen.TryGetValue(a.PatientId, out var seen) || a.Start > seen))
                lastSeen[a.PatientId] = a.Start;
        }

        var rows = new List<PatientRow>();
        foreach (var p in data.Patients)
        {
            if (practitioner is { } id && p.PractitionerId != id && !(seenWith.TryGetValue(p.Id, out var with) && with.Contains(id))) continue;
            if (term.Length > 0 && !Fold(p.FullName).Contains(term) && !Fold(p.Last + " " + p.First).Contains(term)
                && !Fold(p.Reference).Contains(term) && !Fold(p.Occupation).Contains(term)) continue;

            var doctor = _state.PractitionerOf(p.PractitionerId);
            var next = _state.NextAppointment(p.Id);
            DateTime? seen = lastSeen.TryGetValue(p.Id, out var s) ? s : _state.ExamsFor(p.Id).LastOrDefault()?.Date;
            var nextDay = next is null ? "Nothing booked" : next.Start.Date == today ? "Today" : next.Start.ToString("ddd d MMM");
            var nextDetail = next is null ? "" : $"{next.Start:HH:mm} · {Labels.Of(next.Type)}";
            rows.Add(new PatientRow(p, p.AgeOn(today), doctor.Initials, doctor.Name, next, nextDay, nextDetail, seen));
        }

        IEnumerable<PatientRow> ordered = SortIndex switch
        {
            1 => rows.OrderBy(r => r.Next is null).ThenBy(r => r.Next?.Start ?? DateTime.MaxValue).ThenBy(r => r.Last),
            2 => rows.OrderByDescending(r => r.LastSeen ?? DateTime.MinValue).ThenBy(r => r.Last),
            _ => rows.OrderBy(r => r.Last, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.First, StringComparer.CurrentCultureIgnoreCase)
        };

        _loading = true;
        Rows = ordered.ToList();
        IsEmpty = Rows.Count == 0;
        var total = data.Patients.Count;
        CountText = Rows.Count == total ? $"{total} people in the register" : $"{Rows.Count} of {total} people";
        _loading = false;
        SyncSelection();
    }

    private void SyncSelection()
    {
        _loading = true;
        SelectedRow = Rows.FirstOrDefault(r => ReferenceEquals(r.Patient, _state.CurrentPatient));
        _loading = false;
    }

    /// <summary>Lower-case and without the Nordic diacritics, so "bergstrom" finds Bergström.</summary>
    private static string Fold(string s)
    {
        if (s.Length == 0) return s;
        var chars = s.ToLowerInvariant().ToCharArray();
        for (var i = 0; i < chars.Length; i++)
            chars[i] = chars[i] switch
            {
                'å' or 'ä' or 'á' or 'à' => 'a',
                'ö' or 'ø' or 'ó' => 'o',
                'é' or 'è' => 'e',
                'ü' => 'u',
                'æ' => 'a',
                _ => chars[i]
            };
        return new string(chars);
    }

    // ───────────── The profile ─────────────

    private void LoadProfile()
    {
        _loading = true;
        var p = _state.CurrentPatient;
        var today = _state.Today;
        var doctor = _state.PractitionerOf(p.PractitionerId);
        Name = p.FullName;
        Reference = p.Reference;
        Age = p.AgeOn(today);
        Seed = p.PortraitSeed;
        Presentation = p.Presentation;
        Meta = $"{Age} years · born {p.Born:d MMMM yyyy}";
        Details = new List<DetailLine>
        {
            new("TELEPHONE", p.Phone),
            new("EMAIL", p.Email),
            new("ADDRESS", p.Address),
            new("OCCUPATION", p.Occupation),
            new("PLAN", p.Plan),
            new("PRACTITIONER", $"{doctor.Name} · {doctor.Role}"),
            new("PATIENT SINCE", p.Since.ToString("MMMM yyyy"))
        };
        Alerts = p.Alerts.ToList();
        HasAlerts = Alerts.Count > 0;
        Notes = string.Join("\n", p.Notes);

        // Soonest visit first for what is to come, then the past with the most recent first.
        var all = _state.AppointmentsFor(p.Id).ToList();
        bool IsToCome(Appointment a) => a.Start.Date >= today && a.Status is not (AppointmentStatus.Completed or AppointmentStatus.Cancelled or AppointmentStatus.NoShow);
        VisitLine Line(Appointment a, bool toCome) => new(a.Start.ToString("d MMM yyyy"), a.Start.ToString("HH:mm"), Labels.Of(a.Type),
            Palette.Brush(Palette.Of(a.Type)), _state.PractitionerOf(a.PractitionerId).Initials, Labels.Of(a.Status), toCome);
        var toCome = all.Where(IsToCome).OrderBy(a => a.Start).Select(a => Line(a, true)).ToList();
        var past = all.Where(a => !IsToCome(a)).OrderByDescending(a => a.Start).Select(a => Line(a, false)).ToList();
        _allVisits = toCome.Concat(past).ToList();
        _briefVisits = toCome.Take(BriefToCome).Concat(past.Take(BriefPast)).ToList();
        ShowAllVisits = false;
        CanExpandVisits = _allVisits.Count > _briefVisits.Count;
        HasVisits = _allVisits.Count > 0;
        VisitsCaption = _allVisits.Count == 0 ? "" : $"{toCome.Count} to come · {past.Count} past";
        ApplyVisits();

        var states = Teeth.All.Select(t => _state.StateOf(p.Id, t)).ToList();
        var present = states.Count(s => !s.Missing);
        var restored = states.Count(s => s.Crown || s.Implant || s.Veneer || s.RootCanal || s.HasSurface(Condition.Composite) || s.HasSurface(Condition.Amalgam) || s.HasSurface(Condition.Sealant));
        var open = states.Count(s => s.HasSurface(Condition.Caries) || s.Fracture || s.Watch);
        ChartSummary = $"{present} teeth present · {restored} restored · {(open == 0 ? "no open findings" : open == 1 ? "1 open finding" : open + " open findings")}";

        var exams = _state.ExamsFor(p.Id).Count();
        var images = _state.ImagesFor(p.Id).Count();
        var steps = _state.ProceduresFor(p.Id).Count(x => x.Status != ProcedureStatus.Completed);
        ExamCount = exams.ToString();
        ImageCount = images.ToString();
        PlanCount = steps.ToString();
        ExamLabel = exams == 1 ? "examination" : "examinations";
        ImageLabel = images == 1 ? "image" : "images";
        PlanLabel = steps == 1 ? "plan step to come" : "plan steps to come";
        _loading = false;
    }

    private const int BriefToCome = 4;
    private const int BriefPast = 6;
    private IReadOnlyList<VisitLine> _allVisits = Array.Empty<VisitLine>();
    private IReadOnlyList<VisitLine> _briefVisits = Array.Empty<VisitLine>();

    partial void OnShowAllVisitsChanged(bool value) => ApplyVisits();

    private void ApplyVisits()
    {
        Visits = ShowAllVisits ? _allVisits : _briefVisits;
        VisitsToggle = ShowAllVisits ? "Show fewer" : $"Show all {_allVisits.Count} appointments";
    }

    [RelayCommand]
    private void ToggleVisits() => ShowAllVisits = !ShowAllVisits;

    partial void OnNotesChanged(string value)
    {
        if (_loading) return;
        _state.CurrentPatient.Notes = (value ?? "").Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
        _state.MarkDirty();
    }

    [RelayCommand]
    private void ClearSearch()
    {
        Search = "";
        SelectedFilter = Filters.Count > 0 ? Filters[0] : null;
    }

    [RelayCommand]
    private void OpenChart() => _state.Navigate(Workspace.Examination);

    [RelayCommand]
    private void OpenRecords() => _state.Navigate(Workspace.Treatment);

    [RelayCommand]
    private void OpenImaging() => _state.Navigate(Workspace.Imaging);

    [RelayCommand]
    private void OpenConsultation() => _state.OpenConsultation();

    [RelayCommand]
    private void BookVisit() => _state.Navigate(Workspace.Appointments);
}
