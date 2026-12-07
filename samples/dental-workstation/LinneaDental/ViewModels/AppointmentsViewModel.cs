using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LinneaDental.Controls;
using LinneaDental.Drawing;
using LinneaDental.Models;
using LinneaDental.Services;

namespace LinneaDental.ViewModels;

/// <summary>A practitioner in the diary's filter: switch a column on or off.</summary>
public sealed partial class DiaryPractitionerFilter : ObservableObject
{
    private readonly Action<DiaryPractitionerFilter> _changed;

    [ObservableProperty] private bool _isOn = true;

    public DiaryPractitionerFilter(Practitioner practitioner, Action<DiaryPractitionerFilter> changed)
    {
        Practitioner = practitioner;
        _changed = changed;
    }

    public Practitioner Practitioner { get; }
    public string Initials => Practitioner.Initials;
    public string Name => Practitioner.Name.StartsWith("Dr ", StringComparison.Ordinal) ? Practitioner.Name.Substring(3) : Practitioner.Name;
    public string Tip => Practitioner.Name + " · " + Practitioner.Room + " · " + Practitioner.Role;

    partial void OnIsOnChanged(bool value) => _changed(this);
}

/// <summary>An appointment type in the legend, which doubles as a filter.</summary>
public sealed partial class DiaryTypeFilter : ObservableObject
{
    private readonly Action _changed;

    [ObservableProperty] private bool _isOn = true;

    public DiaryTypeFilter(AppointmentType type, Action changed)
    {
        Type = type;
        _changed = changed;
        Brush = Palette.Brush(Palette.Of(type));
    }

    public AppointmentType Type { get; }
    public string Label => Labels.Of(Type);
    public string Botanical => Palette.BotanicalName(Type);
    public IBrush Brush { get; }
    public string Tip => "Show or hide " + Label.ToLowerInvariant() + " visits, drawn in " + Botanical.ToLowerInvariant();

    partial void OnIsOnChanged(bool value) => _changed();
}

public sealed record DiaryPractitionerOption(Practitioner Practitioner, string Name, string Detail)
{
    public override string ToString() => Name;
}

public sealed record DiaryTypeOption(AppointmentType Type, string Label, string Botanical, IBrush Brush)
{
    public override string ToString() => Label;
}

public sealed record DiaryStatusOption(AppointmentStatus Status, string Label, IBrush Brush);

public sealed record DiaryPatientOption(Patient Patient, string Name, string Reference)
{
    public override string ToString() => Name;
}

public sealed record DiaryDayRow(string Name, string Detail, string Count, IRelayCommand Open);

/// <summary>
/// Appointments: the diary's toolbar and filters, the details of the selected appointment, the summary
/// of the day and the form for a new appointment. The calendar itself is drawn by <see cref="CalendarControl"/>.
/// </summary>
public partial class AppointmentsViewModel : ViewModelBase
{
    private bool _loading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ViewIndex))]
    private CalendarSpan _view = CalendarSpan.Week;

    [ObservableProperty] private DateTime _anchor;
    [ObservableProperty] private string _periodTitle = "";
    [ObservableProperty] private IReadOnlyList<int>? _visiblePractitioners;
    [ObservableProperty] private IReadOnlyList<AppointmentType>? _visibleTypes;
    [ObservableProperty] private bool _showFilters;
    [ObservableProperty] private string _filterSummary = "";
    [ObservableProperty] private int _revision;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    private Appointment? _selected;

    // The selected appointment
    [ObservableProperty] private string _selName = "";
    [ObservableProperty] private string _selMeta = "";
    [ObservableProperty] private int _selSeed;
    [ObservableProperty] private int _selPresentation;
    [ObservableProperty] private int _selAge = 40;
    [ObservableProperty] private string _selWhen = "";
    [ObservableProperty] private string _selDayText = "";
    [ObservableProperty] private string _selTimeText = "";
    [ObservableProperty] private string _selLengthText = "";
    [ObservableProperty] private string _selNote = "";
    [ObservableProperty] private DiaryTypeOption? _selType;
    [ObservableProperty] private DiaryStatusOption? _selStatus;
    [ObservableProperty] private DiaryPractitionerOption? _selPractitioner;

    // The day in summary
    [ObservableProperty] private string _summaryEyebrow = "";
    [ObservableProperty] private string _summaryTitle = "";
    [ObservableProperty] private string _summaryText = "";

    // A new appointment
    [ObservableProperty] private DiaryPatientOption? _formPatient;
    [ObservableProperty] private DiaryPractitionerOption? _formPractitioner;
    [ObservableProperty] private DiaryTypeOption? _formType;
    [ObservableProperty] private DateTime _formStart;
    [ObservableProperty] private int _formMinutes = 30;
    [ObservableProperty] private string _formDayText = "";
    [ObservableProperty] private string _formTimeText = "";
    [ObservableProperty] private string _formLengthText = "";
    [ObservableProperty] private string _formHint = "";
    [ObservableProperty] private bool _formClash;
    [ObservableProperty] private bool _draftVisible;
    [ObservableProperty] private DateTime? _draftStart;
    [ObservableProperty] private int _draftPractitionerId;

    public AppointmentsViewModel(AppState state)
    {
        State = state;
        Statuses = Enum.GetValues<AppointmentStatus>()
            .Select(s => new DiaryStatusOption(s, Labels.Of(s), Palette.Brush(Palette.Of(s)))).ToList();
        TypeOptions = Enum.GetValues<AppointmentType>()
            .Select(t => new DiaryTypeOption(t, Labels.Of(t), Palette.BotanicalName(t), Palette.Brush(Palette.Of(t)))).ToList();
        foreach (var t in Enum.GetValues<AppointmentType>()) Types.Add(new DiaryTypeFilter(t, OnTypeFilterChanged));
        BuildLists();
        ResetForm();
        Anchor = CalendarMath.WorkingDay(state.Today);
        UpdateFilterSummary();
        state.Changed += OnStateChanged;
    }

    public AppState State { get; }

    /// <summary>Set once the view has chosen its opening span for the width it was given.</summary>
    public bool OpeningSpanChosen { get; set; }

    public ObservableCollection<DiaryPractitionerFilter> Practitioners { get; } = new();
    public ObservableCollection<DiaryTypeFilter> Types { get; } = new();
    public ObservableCollection<DiaryPractitionerOption> PractitionerOptions { get; } = new();
    public ObservableCollection<DiaryPatientOption> PatientOptions { get; } = new();
    public ObservableCollection<DiaryDayRow> DayRows { get; } = new();
    public IReadOnlyList<DiaryTypeOption> TypeOptions { get; }
    public IReadOnlyList<DiaryStatusOption> Statuses { get; }

    public bool HasSelection => Selected is not null;

    public int ViewIndex
    {
        get => (int)View;
        set
        {
            if (value < 0 || value > 2) return;
            View = (CalendarSpan)value;
        }
    }

    // ------------- State -------------

    private void OnStateChanged(Change what)
    {
        if ((what & Change.Data) != 0)
        {
            Selected = null;
            BuildLists();
            ResetForm();
        }
        if ((what & (Change.Schedule | Change.Data)) != 0)
        {
            if (Selected is { } a && !State.Data.Appointments.Contains(a)) Selected = null;
            else LoadSelection();
            RebuildSummary();
            UpdateForm();
        }
        if ((what & Change.Patient) != 0 && !DraftVisible)
        {
            _loading = true;
            FormPatient = PatientOptions.FirstOrDefault(p => p.Patient.Id == State.CurrentPatient.Id) ?? FormPatient;
            _loading = false;
        }
    }

    private void BuildLists()
    {
        _loading = true;
        Practitioners.Clear();
        PractitionerOptions.Clear();
        foreach (var p in State.Data.Practitioners)
        {
            Practitioners.Add(new DiaryPractitionerFilter(p, OnPractitionerFilterChanged));
            PractitionerOptions.Add(new DiaryPractitionerOption(p, p.Name, p.Room));
        }
        PatientOptions.Clear();
        foreach (var p in State.Data.Patients.OrderBy(p => p.Last).ThenBy(p => p.First))
            PatientOptions.Add(new DiaryPatientOption(p, p.FullName, p.Reference));
        VisiblePractitioners = null;
        _loading = false;
    }

    partial void OnViewChanged(CalendarSpan value)
    {
        UpdateTitle();
        RebuildSummary();
    }

    partial void OnAnchorChanged(DateTime value)
    {
        UpdateTitle();
        RebuildSummary();
    }

    private void UpdateTitle() => PeriodTitle = CalendarMath.Title(View, Anchor);

    [RelayCommand]
    private void Step(string direction) => Anchor = CalendarMath.Step(View, Anchor, direction == "previous" ? -1 : 1);

    [RelayCommand]
    private void GoToday() => Anchor = CalendarMath.WorkingDay(State.Today);

    /// <summary>Moves the period on show, if need be, so that the date is in it.</summary>
    private void EnsureVisible(DateTime date)
    {
        date = CalendarMath.WorkingDay(date);
        var shown = View switch
        {
            CalendarSpan.Day => Anchor.Date == date,
            CalendarSpan.Week => CalendarMath.Monday(Anchor) == CalendarMath.Monday(date),
            _ => Anchor.Year == date.Year && Anchor.Month == date.Month
        };
        if (!shown) Anchor = date;
    }

    // ------------- Filters -------------

    private void OnPractitionerFilterChanged(DiaryPractitionerFilter changed)
    {
        if (_loading) return;
        if (Practitioners.All(p => !p.IsOn))
        {
            // The diary always shows somebody: switching the last column off brings everyone back.
            _loading = true;
            foreach (var p in Practitioners) p.IsOn = true;
            _loading = false;
        }
        VisiblePractitioners = Practitioners.All(p => p.IsOn) ? null : Practitioners.Where(p => p.IsOn).Select(p => p.Practitioner.Id).ToList();
        UpdateFilterSummary();
        RebuildSummary();
    }

    private void OnTypeFilterChanged()
    {
        if (_loading) return;
        if (Types.All(t => !t.IsOn))
        {
            _loading = true;
            foreach (var t in Types) t.IsOn = true;
            _loading = false;
        }
        VisibleTypes = Types.All(t => t.IsOn) ? null : Types.Where(t => t.IsOn).Select(t => t.Type).ToList();
        UpdateFilterSummary();
    }

    private void UpdateFilterSummary()
    {
        var people = Practitioners.Count(p => p.IsOn);
        var types = Types.Count(t => t.IsOn);
        FilterSummary = people == Practitioners.Count && types == Types.Count
            ? "Filters"
            : "Filters · " + people + " of " + Practitioners.Count + " · " + types + " of " + Types.Count;
    }

    // ------------- The selected appointment -------------

    partial void OnSelectedChanged(Appointment? value)
    {
        LoadSelection();
        UpdateDraft();
        if (value is not null) EnsureVisible(value.Start);
        else RebuildSummary();
    }

    private void LoadSelection()
    {
        if (Selected is not { } a) return;
        var patient = State.Data.Patients.FirstOrDefault(p => p.Id == a.PatientId);
        var pr = State.Data.Practitioners.FirstOrDefault(p => p.Id == a.PractitionerId);
        _loading = true;
        if (patient is not null)
        {
            SelName = patient.FullName;
            SelMeta = patient.Reference + " · " + patient.AgeOn(State.Today) + " years";
            SelSeed = patient.PortraitSeed;
            SelPresentation = patient.Presentation;
            SelAge = patient.AgeOn(State.Today);
        }
        SelWhen = CalendarMath.LongDay(a.Start) + " · " + CalendarMath.Range(a.Start, a.Minutes);
        SelDayText = CalendarMath.ShortDay(a.Start);
        SelTimeText = CalendarMath.Time(a.Start);
        SelLengthText = CalendarMath.Length(a.Minutes);
        SelType = TypeOptions.FirstOrDefault(t => t.Type == a.Type);
        SelStatus = Statuses.FirstOrDefault(s => s.Status == a.Status);
        SelPractitioner = PractitionerOptions.FirstOrDefault(p => p.Practitioner.Id == pr?.Id);
        if (SelNote != a.Note) SelNote = a.Note;
        _loading = false;
    }

    partial void OnSelTypeChanged(DiaryTypeOption? value)
    {
        if (_loading || Selected is not { } a || value is null || a.Type == value.Type) return;
        a.Type = value.Type;
        State.Notify(Change.Schedule);
        State.MarkDirty();
    }

    partial void OnSelStatusChanged(DiaryStatusOption? value)
    {
        if (_loading || Selected is not { } a || value is null || a.Status == value.Status) return;
        State.SetAppointmentStatus(a, value.Status);
    }

    partial void OnSelPractitionerChanged(DiaryPractitionerOption? value)
    {
        if (_loading || Selected is not { } a || value is null || a.PractitionerId == value.Practitioner.Id) return;
        ShowPractitioner(value.Practitioner.Id);
        State.MoveAppointment(a, a.Start, value.Practitioner.Id);
    }

    partial void OnSelNoteChanged(string value)
    {
        if (_loading || Selected is not { } a || a.Note == value) return;
        a.Note = value;
        State.MarkDirty();
        Revision++;
    }

    [RelayCommand]
    private void ClearSelection() => Selected = null;

    [RelayCommand]
    private void SelDayStep(string direction)
    {
        if (Selected is not { } a) return;
        var dir = direction == "-1" ? -1 : 1;
        var day = CalendarMath.WorkingDay(a.Start.Date.AddDays(dir), dir);
        var start = day + a.Start.TimeOfDay;
        EnsureVisible(start);
        State.MoveAppointment(a, start, a.PractitionerId);
    }

    [RelayCommand]
    private void SelTimeStep(string direction)
    {
        if (Selected is not { } a) return;
        var start = CalendarMath.ClampStart(a.Start.AddMinutes(direction == "-1" ? -CalendarMath.Snap : CalendarMath.Snap), a.Minutes);
        if (start != a.Start && start.Date == a.Start.Date) State.MoveAppointment(a, start, a.PractitionerId);
    }

    [RelayCommand]
    private void SelLengthStep(string direction)
    {
        if (Selected is not { } a) return;
        var room = CalendarMath.CloseMinute - CalendarMath.MinuteOfDay(a.Start);
        var minutes = Math.Clamp(a.Minutes + (direction == "-1" ? -CalendarMath.Snap : CalendarMath.Snap), CalendarMath.Snap, Math.Max(CalendarMath.Snap, Math.Min(240, room)));
        if (minutes != a.Minutes) State.ResizeAppointment(a, minutes);
    }

    [RelayCommand]
    private void OpenChart()
    {
        if (Selected is not { } a || State.Data.Patients.FirstOrDefault(p => p.Id == a.PatientId) is not { } patient) return;
        State.CurrentPatient = patient;
        State.Navigate(Workspace.Examination);
    }

    [RelayCommand]
    private void Remove()
    {
        if (Selected is not { } a) return;
        Selected = null;
        State.RemoveAppointment(a);
    }

    /// <summary>Switches a practitioner's column back on when something is moved or booked into it.</summary>
    private void ShowPractitioner(int id)
    {
        if (Practitioners.FirstOrDefault(p => p.Practitioner.Id == id) is { IsOn: false } filter) filter.IsOn = true;
    }

    // ------------- The day in summary -------------

    private void RebuildSummary()
    {
        var today = State.Today;
        DateTime day;
        if (View == CalendarSpan.Day)
        {
            day = Anchor.Date;
            SummaryEyebrow = day == today ? "TODAY" : "THE DAY ON SHOW";
        }
        else if (!CalendarMath.IsWeekend(today))
        {
            day = today;
            SummaryEyebrow = "TODAY";
        }
        else
        {
            day = CalendarMath.WorkingDay(today);
            SummaryEyebrow = "THE NEXT WORKING DAY";
        }
        SummaryTitle = CalendarMath.LongDay(day);

        var visits = State.AppointmentsOn(day).ToList();
        var live = visits.Where(a => a.Status != AppointmentStatus.Cancelled).ToList();
        var rooms = live.Select(a => a.PractitionerId).Distinct().Count();
        var parts = new List<string>();
        void Count(AppointmentStatus s, string word)
        {
            var n = visits.Count(a => a.Status == s);
            if (n > 0) parts.Add(n + " " + word);
        }
        Count(AppointmentStatus.Completed, "completed");
        Count(AppointmentStatus.InChair, "in the chair");
        Count(AppointmentStatus.Arrived, "arrived");
        Count(AppointmentStatus.Confirmed, "confirmed");
        Count(AppointmentStatus.Booked, "booked");
        Count(AppointmentStatus.Cancelled, "cancelled");
        Count(AppointmentStatus.NoShow, "not attended");
        SummaryText = live.Count == 0
            ? "Nothing is booked for this day."
            : (live.Count == 1 ? "1 visit" : live.Count + " visits") + " in " + (rooms == 1 ? "1 room" : rooms + " rooms") + ": " + string.Join(", ", parts) + ".";

        DayRows.Clear();
        foreach (var p in State.Data.Practitioners)
        {
            var mine = live.Count(a => a.PractitionerId == p.Id);
            var free = State.FirstFreeSlot(p.Id, today, 30);
            var id = p.Id;
            DayRows.Add(new DiaryDayRow(
                p.Name,
                p.Room + " · next free " + CalendarMath.ShortDay(free) + " at " + CalendarMath.Time(free),
                mine == 1 ? "1 visit" : mine + " visits",
                new RelayCommand(() =>
                {
                    PickSlot(State.FirstFreeSlot(id, State.Today, FormMinutes), id);
                    EnsureVisible(FormStart);
                })));
        }
    }

    // ------------- A new appointment -------------

    private static int TypicalMinutes(AppointmentType t) => t switch
    {
        AppointmentType.Hygiene => 45,
        AppointmentType.Restorative => 45,
        AppointmentType.Endodontic => 90,
        AppointmentType.Surgery => 60,
        _ => 30
    };

    private static string DefaultNote(AppointmentType t) => t switch
    {
        AppointmentType.Examination => "Routine examination",
        AppointmentType.Hygiene => "Scale and polish",
        AppointmentType.Restorative => "Restorative visit",
        AppointmentType.Endodontic => "Endodontic visit",
        AppointmentType.Surgery => "Minor oral surgery",
        AppointmentType.Orthodontic => "Aligner review",
        AppointmentType.Consultation => "Treatment discussion",
        _ => "Same-day visit"
    };

    private void ResetForm()
    {
        _loading = true;
        var patient = State.CurrentPatient;
        FormPatient = PatientOptions.FirstOrDefault(p => p.Patient.Id == patient.Id) ?? PatientOptions.FirstOrDefault();
        FormPractitioner = PractitionerOptions.FirstOrDefault(p => p.Practitioner.Id == patient.PractitionerId) ?? PractitionerOptions.FirstOrDefault();
        var type = FormPractitioner?.Practitioner.Types.FirstOrDefault() ?? AppointmentType.Examination;
        FormType = TypeOptions.FirstOrDefault(t => t.Type == type);
        FormMinutes = TypicalMinutes(type);
        FormStart = State.FirstFreeSlot(FormPractitioner?.Practitioner.Id ?? 1, State.Today, FormMinutes);
        DraftVisible = false;
        _loading = false;
        UpdateForm();
    }

    /// <summary>An empty slot was chosen in the calendar: start composing an appointment there.</summary>
    public void PickSlot(DateTime start, int practitionerId)
    {
        Selected = null;
        _loading = true;
        var option = PractitionerOptions.FirstOrDefault(p => p.Practitioner.Id == practitionerId);
        if (option is not null)
        {
            FormPractitioner = option;
            if (FormType is null || !option.Practitioner.Types.Contains(FormType.Type))
            {
                var type = option.Practitioner.Types.FirstOrDefault();
                FormType = TypeOptions.FirstOrDefault(t => t.Type == type);
                FormMinutes = TypicalMinutes(type);
            }
        }
        FormStart = CalendarMath.ClampStart(start, FormMinutes);
        DraftVisible = true;
        _loading = false;
        UpdateForm();
    }

    partial void OnFormPractitionerChanged(DiaryPractitionerOption? value)
    {
        if (_loading || value is null) return;
        _loading = true;
        if (FormType is null || !value.Practitioner.Types.Contains(FormType.Type))
        {
            var type = value.Practitioner.Types.FirstOrDefault();
            FormType = TypeOptions.FirstOrDefault(t => t.Type == type);
            FormMinutes = TypicalMinutes(type);
            FormStart = CalendarMath.ClampStart(FormStart, FormMinutes);
        }
        DraftVisible = true;
        _loading = false;
        ShowPractitioner(value.Practitioner.Id);
        UpdateForm();
    }

    partial void OnFormTypeChanged(DiaryTypeOption? value)
    {
        if (_loading || value is null) return;
        _loading = true;
        FormMinutes = TypicalMinutes(value.Type);
        FormStart = CalendarMath.ClampStart(FormStart, FormMinutes);
        _loading = false;
        UpdateForm();
    }

    [RelayCommand]
    private void FormDayStep(string direction)
    {
        var dir = direction == "-1" ? -1 : 1;
        var day = CalendarMath.WorkingDay(FormStart.Date.AddDays(dir), dir);
        FormStart = day + FormStart.TimeOfDay;
        DraftVisible = true;
        UpdateForm();
        EnsureVisible(FormStart);
    }

    [RelayCommand]
    private void FormTimeStep(string direction)
    {
        FormStart = CalendarMath.ClampStart(FormStart.AddMinutes(direction == "-1" ? -CalendarMath.Snap : CalendarMath.Snap), FormMinutes);
        DraftVisible = true;
        UpdateForm();
        EnsureVisible(FormStart);
    }

    [RelayCommand]
    private void FormLengthStep(string direction)
    {
        var room = CalendarMath.CloseMinute - CalendarMath.MinuteOfDay(FormStart);
        FormMinutes = Math.Clamp(FormMinutes + (direction == "-1" ? -CalendarMath.Snap : CalendarMath.Snap), CalendarMath.Snap, Math.Max(CalendarMath.Snap, Math.Min(240, room)));
        DraftVisible = true;
        UpdateForm();
    }

    [RelayCommand]
    private void FirstFree()
    {
        if (FormPractitioner is not { } pr) return;
        FormStart = State.FirstFreeSlot(pr.Practitioner.Id, State.Today, FormMinutes);
        DraftVisible = true;
        UpdateForm();
        EnsureVisible(FormStart);
    }

    [RelayCommand]
    private void Book()
    {
        if (FormPatient is not { } patient || FormPractitioner is not { } pr || FormType is not { } type) return;
        ShowPractitioner(pr.Practitioner.Id);
        if (Types.FirstOrDefault(t => t.Type == type.Type) is { IsOn: false } hidden) hidden.IsOn = true;
        var a = State.AddAppointment(patient.Patient.Id, pr.Practitioner.Id, FormStart, FormMinutes, type.Type, DefaultNote(type.Type));
        DraftVisible = false;
        EnsureVisible(a.Start);
        Selected = a;
        _loading = true;
        FormStart = State.FirstFreeSlot(pr.Practitioner.Id, State.Today, FormMinutes);
        _loading = false;
        UpdateForm();
    }

    private void UpdateForm()
    {
        FormDayText = CalendarMath.ShortDay(FormStart);
        FormTimeText = CalendarMath.Time(FormStart);
        FormLengthText = CalendarMath.Length(FormMinutes);
        if (FormPractitioner is { } pr)
        {
            var end = FormStart.AddMinutes(FormMinutes);
            var clash = State.AppointmentsOn(FormStart, pr.Practitioner.Id)
                .Any(a => a.Status != AppointmentStatus.Cancelled && a.Start < end && a.End > FormStart);
            FormClash = clash;
            FormHint = clash
                ? "This overlaps another visit in the " + pr.Practitioner.Room + "."
                : "The " + pr.Practitioner.Room + " is free from " + CalendarMath.Range(FormStart, FormMinutes) + ".";
        }
        UpdateDraft();
    }

    partial void OnDraftVisibleChanged(bool value) => UpdateDraft();

    private void UpdateDraft()
    {
        DraftPractitionerId = FormPractitioner?.Practitioner.Id ?? 0;
        DraftStart = DraftVisible && Selected is null ? FormStart : null;
    }
}
