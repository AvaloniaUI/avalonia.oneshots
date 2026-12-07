using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TheatreOps.Models;

namespace TheatreOps.ViewModels;

public partial class ProcedureDetailViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private int _version = -1;

    public ProcedureDetailViewModel(MainViewModel main, Procedure p)
    {
        _main = main;
        Procedure = p;
        Stages = new ObservableCollection<StageViewModel>(new[]
        {
            "Admitted to ward", "Pre-operative checks", "Sent for", "Holding bay", "Anaesthetic room", "Procedure", "Recovery handover", "Theatre turnaround clean"
        }.Select(s => new StageViewModel(s)));
        Stages[0].IsFirst = true;
        Stages[^1].IsLast = true;
        Refresh(main.Now, force: true);
    }

    public Procedure Procedure { get; }
    public IRelayCommand CloseCommand => _main.CloseDrawerCommand;
    public string Id => Procedure.Id;
    public string Name => Procedure.Name;
    public Speciality Speciality => Procedure.Speciality;
    public IBrush SpecialityBrush => Procedure.Speciality.Brush;
    public IBrush SpecialityTint => Procedure.Speciality.Tint;
    public string SpecialityName => Procedure.Speciality.Name;
    public Patient Patient => Procedure.Patient;
    public string PatientLine => $"{Patient.Initials} · {Patient.Sex} · {Patient.Age} yrs";
    public string Mrn => Patient.Mrn;
    public string Asa => $"ASA {Patient.Asa}";
    public string Bmi => $"BMI {Patient.Bmi:0.0}";
    public string Ward => Patient.Ward;
    public string Allergies => Patient.Allergies;
    public string Admission => Patient.Admission;
    public string Priority => Procedure.Priority;
    public string Anaesthetic => Procedure.Anaesthetic;
    public string Side => Procedure.Side;
    public string TeamName => Procedure.Team.Name;

    public ObservableCollection<StageViewModel> Stages { get; }
    public ObservableCollection<MilestoneViewModel> Milestones { get; } = new();
    public ObservableCollection<EquipmentReservationViewModel> Reservations { get; } = new();
    public ObservableCollection<PersonViewModel> Personnel { get; } = new();
    public ObservableCollection<string> Conflicts { get; } = new();
    public ObservableCollection<EquipmentItem> AssignableEquipment { get; } = new();
    public List<Theatre> Theatres => _main.Hospital.Theatres;

    [ObservableProperty] private string _theatreName = "";
    [ObservableProperty] private string _timeWindow = "";
    [ObservableProperty] private string _durationText = "";
    [ObservableProperty] private string _plannedText = "";
    [ObservableProperty] private string _phaseText = "";
    [ObservableProperty] private string _slipText = "";
    [ObservableProperty] private bool _hasSlip;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private bool _hasConflicts;
    [ObservableProperty] private Theatre? _selectedTheatre;
    [ObservableProperty] private EquipmentItem? _equipmentToAssign;
    [ObservableProperty] private string _turnaroundText = "";

    private bool _syncing;

    partial void OnSelectedTheatreChanged(Theatre? value)
    {
        if (!_syncing && value != null && value != Procedure.Theatre)
            _main.MoveProcedure(Procedure, value, Procedure.Start);
    }

    public void Refresh(double now, bool force = false)
    {
        var p = Procedure;
        TheatreName = p.Theatre.Name;
        TimeWindow = $"{Clock.Format(p.EffectiveStart)} – {Clock.Format(p.EffectiveEnd)}";
        DurationText = Clock.Duration(p.DurationMinutes);
        PlannedText = $"Prep {Clock.Duration(p.PrepMinutes)} · surgery {Clock.Duration(p.DurationMinutes)} · handover {Clock.Duration(p.HandoverMinutes)} · clean {Clock.Duration(p.CleaningMinutes)}";
        Progress = p.Progress(now);
        PhaseText = p.PhaseAt(now) switch
        {
            CasePhase.Scheduled => $"Scheduled · starts {Clock.Format(p.EffectiveStart)}",
            CasePhase.Preparing => "Anaesthesia & preparation",
            CasePhase.InSurgery => p.VisibleOverrun(now) > 0 ? $"In surgery · {Clock.Duration(p.VisibleOverrun(now))} over estimate" : "In surgery",
            CasePhase.Handover => "Recovery handover",
            CasePhase.Cleaning => "Theatre cleaning",
            _ => "Complete"
        };
        var slip = p.SlipMinutes + p.VisibleOverrun(now);
        HasSlip = slip >= 5;
        SlipText = HasSlip ? $"{(p.PhaseAt(now) == CasePhase.Complete ? "Ran" : "Running")} {Clock.Duration(slip)} behind plan{(p.DelayReason != null ? $" · {p.DelayReason}" : "")}" : "On plan";
        var next = p.Theatre.Cases.FirstOrDefault(c => c.Start > p.Start);
        TurnaroundText = next == null ? "Last case on this list" : $"Next case {next.Id} at {Clock.Format(next.EffectiveStart)} · turnaround {Clock.Duration(Math.Max(0, next.EffectiveStart - p.SurgeryEnd))}";

        Stages[0].Set(p.EffectiveStart - 240, p.EffectiveStart - 150, now, $"{Patient.Ward} · {Patient.Admission}");
        Stages[1].Set(p.EffectiveStart - 150, p.EffectiveStart - 45, now, "Observations, consent, site marking");
        Stages[2].Set(p.EffectiveStart - 45, p.EffectiveStart - 25, now, "Porter dispatched from ward");
        Stages[3].Set(p.EffectiveStart - 25, p.EffectiveStart, now, "Identity & checklist confirmation");
        Stages[4].Set(p.EffectiveStart, p.SurgeryStart, now, $"{p.Anaesthetic} · {p.Anaesthetist.ShortName}");
        Stages[5].Set(p.SurgeryStart, p.SurgeryEnd, now, $"{p.Surgeon.ShortName} · est. {Clock.Duration(p.DurationMinutes)}");
        Stages[6].Set(p.SurgeryEnd, p.HandoverEnd, now, "Handed to recovery team");
        Stages[7].Set(p.HandoverEnd, p.EffectiveEnd, now, "Domestic & decontamination");

        if (force || Milestones.Count == 0 || _version != _main.Hospital.Version)
        {
            Milestones.Clear();
            var ms = new List<MilestoneViewModel>
            {
                new(-28 * 1440 + 600, "Referral accepted", "Booking office"),
                new(-12 * 1440 + 640, "Pre-assessment clinic", "Pre-op nursing"),
                new(-4 * 1440 + 690, "Consent recorded", p.Surgeon.ShortName),
                new(-2 * 1440 + 900, "Listed on theatre schedule", "Theatre scheduler"),
                new(-1 * 1440 + 960, p.Equipment.Count > 0 ? $"Equipment reserved ({string.Join(", ", p.Equipment.Select(e => e.Id))})" : "No specialist equipment required", "Equipment coordinator"),
                new(p.EffectiveStart - 180, "Admitted to ward", Patient.Ward),
                new(p.EffectiveStart - 45, "Sent for", "Theatre porter"),
                new(p.EffectiveStart + 5, "Sign-in complete", p.Anaesthetist.ShortName),
                new(p.SurgeryStart, "Time-out · knife to skin", p.Surgeon.ShortName),
                new(p.SurgeryEnd, "Sign-out complete", p.Scrub.ShortName),
                new(p.HandoverEnd, "Handed to recovery", p.Circulating.ShortName),
            };
            foreach (var m in ms) Milestones.Add(m);
        }
        foreach (var m in Milestones) m.IsDone = m.TimeValue < 0 || m.TimeValue <= now;

        if (force || _version != _main.Hospital.Version)
        {
            _version = _main.Hospital.Version;
            Reservations.Clear();
            foreach (var e in p.Equipment)
            {
                var conflict = p.ConflictNotes.Any(n => n.Contains(e.Id));
                Reservations.Add(new EquipmentReservationViewModel(e, p, Palette.EquipmentStateLabel(_main.Hospital.EquipmentStateAt(e, now, now)), conflict));
            }

            Personnel.Clear();
            Personnel.Add(new PersonViewModel(p.Surgeon, "Operating surgeon", ""));
            Personnel.Add(new PersonViewModel(p.Anaesthetist, "Anaesthetist", ""));
            Personnel.Add(new PersonViewModel(p.Scrub, "Scrub practitioner", ""));
            Personnel.Add(new PersonViewModel(p.Circulating, "Circulating / ODP", ""));

            Conflicts.Clear();
            foreach (var c in p.ConflictNotes.Distinct()) Conflicts.Add(c);
            HasConflicts = Conflicts.Count > 0;

            AssignableEquipment.Clear();
            foreach (var e in _main.Hospital.Equipment.Where(e => !p.Equipment.Contains(e)).OrderBy(e => p.RequiredKinds.Contains(e.Kind) ? 0 : 1).ThenBy(e => e.Id))
                AssignableEquipment.Add(e);
            _syncing = true;
            SelectedTheatre = p.Theatre;
            _syncing = false;
        }
    }

    [RelayCommand]
    private void LongerDuration() => _main.ResizeProcedure(Procedure, Procedure.DurationMinutes + 15);

    [RelayCommand]
    private void ShorterDuration() => _main.ResizeProcedure(Procedure, Math.Max(10, Procedure.DurationMinutes - 15));

    [RelayCommand]
    private void Earlier() => _main.MoveProcedure(Procedure, Procedure.Theatre, Procedure.Start - 15);

    [RelayCommand]
    private void Later() => _main.MoveProcedure(Procedure, Procedure.Theatre, Procedure.Start + 15);

    [RelayCommand]
    private void AssignEquipment()
    {
        if (EquipmentToAssign != null) _main.SetEquipment(Procedure, EquipmentToAssign, true);
        EquipmentToAssign = null;
    }

    [RelayCommand]
    private void ReleaseEquipment(EquipmentReservationViewModel? r)
    {
        if (r != null) _main.SetEquipment(Procedure, r.Item, false);
    }

    [RelayCommand]
    private void OpenEquipment(EquipmentReservationViewModel? r)
    {
        if (r != null) _main.ShowEquipment(r.Item);
    }

    [RelayCommand]
    private void OpenPerson(PersonViewModel? person)
    {
        if (person != null) _main.ShowStaff(person.Staff);
    }
}

public partial class TheatreDetailViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public TheatreDetailViewModel(MainViewModel main, Theatre t)
    {
        _main = main;
        Theatre = t;
        Refresh(main.Now);
    }

    public Theatre Theatre { get; }
    public string Code => Theatre.Code;
    public string Name => Theatre.Name;
    public string SpecialityName => Theatre.Speciality.Name;
    public IBrush SpecialityBrush => Theatre.Speciality.Brush;
    public string Wing => Theatre.Wing;

    public ObservableCollection<PersonViewModel> Personnel { get; } = new();
    public ObservableCollection<EquipmentRowViewModel> Equipment { get; } = new();
    public ObservableCollection<AssignmentViewModel> Cases { get; } = new();

    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private IBrush _statusBrush = Brushes.White;
    [ObservableProperty] private IBrush _statusInk = Brushes.Blue;
    [ObservableProperty] private string _procedureText = "";
    [ObservableProperty] private string _procedureDetail = "";
    [ObservableProperty] private string _turnaroundText = "";
    [ObservableProperty] private string _availableText = "";
    [ObservableProperty] private double _progress;
    [ObservableProperty] private Procedure? _current;
    [ObservableProperty] private TheatreStatus _status;

    private string _key = "";

    public void Refresh(double now)
    {
        var s = _main.Hospital.Snapshot(Theatre, now);
        Status = s.Status;
        StatusText = Palette.StatusLabel(s.Status);
        StatusBrush = Palette.Brush(Palette.StatusColor(s.Status));
        StatusInk = Palette.Brush(Palette.StatusInk(s.Status));
        Current = s.Current;
        var focus = s.Current ?? s.Next;
        ProcedureText = focus?.Name ?? "No further cases today";
        ProcedureDetail = focus == null ? $"{s.Completed} cases completed" :
            $"{focus.Id} · {focus.Patient.Initials} {focus.Patient.Sex} {focus.Patient.Age} · {(s.Current != null ? "started " + Clock.Format(focus.EffectiveStart) : "starts " + Clock.Format(focus.EffectiveStart))}";
        Progress = s.Current?.Progress(now) ?? 0;
        AvailableText = s.Current != null ? $"Available from {Clock.Format(s.AvailableAt)}" : s.Status == TheatreStatus.Closed ? "Closed for the day" : "Available now";
        if (s.Current != null)
        {
            var remaining = s.Current.EffectiveEnd - now;
            TurnaroundText = s.Next != null
                ? $"{Clock.Duration(remaining)} until clean · next case {Clock.Format(s.Next.EffectiveStart)} ({Clock.Duration(Math.Max(0, s.Next.EffectiveStart - s.Current.SurgeryEnd))} turnaround)"
                : $"{Clock.Duration(remaining)} until clean · last case of the list";
        }
        else
        {
            TurnaroundText = s.Next != null ? $"Next case in {Clock.Duration(s.Next.EffectiveStart - now)}" : "No further turnaround required";
        }

        var key = $"{_main.Hospital.Version}|{focus?.Id}|{s.Status}";
        if (key == _key) return;
        _key = key;

        Personnel.Clear();
        if (focus != null)
        {
            Personnel.Add(new PersonViewModel(focus.Surgeon, "Surgeon · table side", _main.Hospital.StaffActivityAt(focus.Surgeon, now, out _)));
            Personnel.Add(new PersonViewModel(focus.Anaesthetist, "Anaesthetist · head end", _main.Hospital.StaffActivityAt(focus.Anaesthetist, now, out _)));
            Personnel.Add(new PersonViewModel(focus.Scrub, "Scrub · instrument trolley", _main.Hospital.StaffActivityAt(focus.Scrub, now, out _)));
            Personnel.Add(new PersonViewModel(focus.Circulating, "Circulating · floor", _main.Hospital.StaffActivityAt(focus.Circulating, now, out _)));
        }

        Equipment.Clear();
        if (focus != null)
            foreach (var e in focus.Equipment)
            {
                var st = _main.Hospital.EquipmentStateAt(e, now, now);
                Equipment.Add(new EquipmentRowViewModel(e, st, focus.ConflictNotes.Any(n => n.Contains(e.Id)), e.HomeLocation));
            }

        Cases.Clear();
        foreach (var c in Theatre.Cases.OrderBy(c => c.EffectiveStart))
            Cases.Add(new AssignmentViewModel(c, now, c.HasConflict));
    }

    [RelayCommand]
    private void OpenCase(AssignmentViewModel? a)
    {
        if (a != null) _main.OpenProcedure(a.Procedure, switchToSchedule: false);
    }

    [RelayCommand]
    private void ShowOnSchedule()
    {
        var c = Current ?? Theatre.Cases.FirstOrDefault(c => c.EffectiveEnd > _main.Now);
        if (c != null) _main.OpenProcedure(c, switchToSchedule: true);
    }

    [RelayCommand]
    private void OpenEquipment(EquipmentRowViewModel? r)
    {
        if (r != null) _main.ShowEquipment(r.Item);
    }
}

public partial class EquipmentDetailViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public EquipmentDetailViewModel(MainViewModel main, EquipmentItem item)
    {
        _main = main;
        Item = item;
        Refresh(main.Now);
    }

    public EquipmentItem Item { get; }
    public EquipmentKind Kind => Item.Kind;
    public string Id => Item.Id;
    public string Model => Item.Model;
    public string KindLabel => Item.KindLabel;
    public string Serial => Item.Serial;
    public string Home => Item.HomeLocation;
    public string Reprocess => $"{Item.ReprocessMinutes:0} min reprocessing between uses";

    public ObservableCollection<EquipmentReservationViewModel> Reservations { get; } = new();
    public ObservableCollection<ProcedureOption> Assignable { get; } = new();
    public ObservableCollection<string> Outages { get; } = new();

    [ObservableProperty] private string _stateText = "";
    [ObservableProperty] private IBrush _stateBrush = Brushes.White;
    [ObservableProperty] private string _locationText = "";
    [ObservableProperty] private bool _isOut;
    [ObservableProperty] private bool _hasConflict;
    [ObservableProperty] private ProcedureOption? _assignTarget;
    [ObservableProperty] private string _nextText = "";
    [ObservableProperty] private Avalonia.Media.IBrush _stateInk = Avalonia.Media.Brushes.Black;

    private int _version = -1;

    public void Refresh(double now)
    {
        var h = _main.Hospital;
        var st = h.EquipmentStateAt(Item, now, now);
        StateText = Palette.EquipmentStateLabel(st);
        StateBrush = Palette.Brush(Palette.EquipmentStateColor(st));
        StateInk = st is EquipmentState.InUse or EquipmentState.Maintenance ? Avalonia.Media.Brushes.White : Palette.Brush(Palette.Ink);
        IsOut = Item.Outages.Any(o => now >= o.Start && now < o.End);
        var current = Item.Reservations.FirstOrDefault(r => now >= r.EffectiveStart && now < r.SurgeryEnd);
        LocationText = current != null ? $"In {current.Theatre.Name} with {current.Id}" : IsOut ? "Clinical engineering" : Item.HomeLocation;
        var next = Item.Reservations.Where(r => r.EffectiveStart > now).OrderBy(r => r.EffectiveStart).FirstOrDefault();
        NextText = next == null ? "No further reservations today" : $"Next: {next.Id} in {next.Theatre.Name} at {Clock.Format(next.EffectiveStart)}";

        if (_version == h.Version) return;
        _version = h.Version;
        HasConflict = h.EquipmentConflicted(Item) || Item.Reservations.Any(r => r.ConflictNotes.Any(n => n.Contains(Item.Id)));
        Reservations.Clear();
        foreach (var r in Item.Reservations.OrderBy(r => r.EffectiveStart))
            Reservations.Add(new EquipmentReservationViewModel(Item, r, r.PhaseAt(now).ToString(), r.ConflictNotes.Any(n => n.Contains(Item.Id))));
        Outages.Clear();
        foreach (var o in Item.Outages)
            Outages.Add($"{Clock.Format(o.Start)}–{Clock.Format(o.End)} · {o.Reason}");
        Assignable.Clear();
        foreach (var p in h.Procedures.Where(p => p.SurgeryEnd > now && !p.Equipment.Contains(Item)).OrderBy(p => p.RequiredKinds.Contains(Item.Kind) ? 0 : 1).ThenBy(p => p.EffectiveStart))
            Assignable.Add(new ProcedureOption(p));
    }

    [RelayCommand]
    private void Assign()
    {
        if (AssignTarget != null) _main.SetEquipment(AssignTarget.Procedure, Item, true);
        AssignTarget = null;
    }

    [RelayCommand]
    private void Release(EquipmentReservationViewModel? r)
    {
        if (r != null) _main.SetEquipment(r.Procedure, Item, false);
    }

    [RelayCommand]
    private void OpenProcedure(EquipmentReservationViewModel? r)
    {
        if (r != null) _main.OpenProcedure(r.Procedure, switchToSchedule: false);
    }

    [RelayCommand]
    private void ToggleOutage()
    {
        var now = _main.Now;
        var active = Item.Outages.FirstOrDefault(o => now >= o.Start && now < o.End);
        if (active != default)
            _main.SetOutage(Item, null, active);
        else
            _main.SetOutage(Item, (Math.Floor(now / 5) * 5, Math.Floor(now / 5) * 5 + 120, "Withdrawn by coordinator · 2 h"), null);
    }
}

public partial class StaffDetailViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public StaffDetailViewModel(MainViewModel main, StaffMember s)
    {
        _main = main;
        Staff = s;
        Refresh(main.Now);
    }

    public StaffMember Staff { get; }
    public string Initials => Staff.Initials;
    public string Name => Staff.Name;
    public string Role => Staff.RoleLabel;
    public string Grade => Staff.Grade;
    public string Team => Staff.Team;
    public string SpecialityName => Staff.Speciality?.Name ?? "All specialities";
    public IBrush SpecialityBrush => Staff.Speciality?.Brush ?? Palette.CobaltBrush;
    public string Shift => $"Shift {Clock.Format(Staff.ShiftStart)} – {Clock.Format(Staff.ShiftEnd)}";
    public string Breaks => string.Join(" · ", Staff.Breaks.Select(b => $"{b.Label} {Clock.Format(b.Start)}"));

    public ObservableCollection<AssignmentViewModel> Assignments { get; } = new();

    [ObservableProperty] private string _activity = "";
    [ObservableProperty] private string _loadText = "";
    [ObservableProperty] private string _nextText = "";
    [ObservableProperty] private bool _hasConflict;

    private string _key = "";

    public void Refresh(double now)
    {
        var h = _main.Hospital;
        Activity = h.StaffActivityAt(Staff, now, out _);
        var list = h.AssignmentsFor(Staff).ToList();
        var minutes = list.Sum(p => p.SurgeryEnd - p.EffectiveStart);
        LoadText = $"{list.Count} cases · {Clock.Duration(minutes)} assigned";
        var next = list.FirstOrDefault(p => p.EffectiveStart > now);
        NextText = next == null ? "No further cases today" : $"Next {Clock.Format(next.EffectiveStart)} · {next.Name} · {next.Theatre.Name}";
        HasConflict = list.Any(p => p.HasTeamConflict && p.ConflictNotes.Any(n => n.StartsWith(Staff.ShortName)));
        var key = $"{h.Version}|{(int)(now / 5)}";
        if (key == _key) return;
        _key = key;
        Assignments.Clear();
        foreach (var p in list)
            Assignments.Add(new AssignmentViewModel(p, now, p.HasTeamConflict && p.ConflictNotes.Any(n => n.StartsWith(Staff.ShortName))));
    }

    [RelayCommand]
    private void OpenAssignment(AssignmentViewModel? a)
    {
        if (a != null) _main.OpenProcedure(a.Procedure, switchToSchedule: false);
    }
}
