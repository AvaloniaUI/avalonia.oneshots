using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LinneaDental.Drawing;
using LinneaDental.Models;
using LinneaDental.Services;

namespace LinneaDental.ViewModels;

/// <summary>An appointment type a practitioner takes, with its botanical colour.</summary>
public sealed record TypeMark(string Name, IBrush Mark);

/// <summary>One member of the team, with the room they work in. The room name can be edited in place.</summary>
public partial class TeamMember : ObservableObject
{
    private readonly Action<TeamMember, string> _renameRoom;

    [ObservableProperty] private string _room;

    public TeamMember(Practitioner practitioner, IReadOnlyList<TypeMark> types, string today, string week, string next, Action<TeamMember, string> renameRoom)
    {
        Practitioner = practitioner;
        Types = types;
        Today = today;
        Week = week;
        Next = next;
        _room = practitioner.Room;
        _renameRoom = renameRoom;
    }

    public Practitioner Practitioner { get; }
    public string Name => Practitioner.Name;
    public string Role => Practitioner.Role;
    public string Initials => Practitioner.Initials;
    public IReadOnlyList<TypeMark> Types { get; }
    public string Today { get; }
    public string Week { get; }
    public string Next { get; }

    partial void OnRoomChanged(string value) => _renameRoom(this, value);
}

/// <summary>A line of the week's summary: a colour mark, a name, an aside and a figure.</summary>
public sealed record TallyLine(IBrush Mark, string Name, string Aside, string Count, bool IsZero);

/// <summary>A patient to follow up. Choosing one focuses the patient and opens the workspace where it is dealt with.</summary>
public sealed record FollowUp(Patient Patient, string Name, string Detail, int Seed, int Presentation, int Age, IRelayCommand Open);

public sealed record ShortcutLine(string Keys, string What);

/// <summary>
/// Practice management: the team and their rooms, the week in figures, patients to follow up,
/// the state of the session's data and a statement of what this demonstration is.
/// </summary>
public partial class PracticeViewModel : ViewModelBase
{
    private const int Shown = 6;

    private readonly AppState _state;
    private bool _renaming;
    private List<FollowUp> _allRecalls = new();
    private List<FollowUp> _allProposals = new();

    [ObservableProperty] private IReadOnlyList<TeamMember> _team = Array.Empty<TeamMember>();
    [ObservableProperty] private string _weekTitle = "";
    [ObservableProperty] private string _weekTotal = "";
    [ObservableProperty] private IReadOnlyList<TallyLine> _byType = Array.Empty<TallyLine>();
    [ObservableProperty] private IReadOnlyList<TallyLine> _byStatus = Array.Empty<TallyLine>();
    [ObservableProperty] private string _valueCompleted = "";
    [ObservableProperty] private string _valueBooked = "";
    [ObservableProperty] private string _valueProposed = "";
    [ObservableProperty] private string _valueNote = "";

    [ObservableProperty] private IReadOnlyList<FollowUp> _recalls = Array.Empty<FollowUp>();
    [ObservableProperty] private IReadOnlyList<FollowUp> _proposals = Array.Empty<FollowUp>();
    [ObservableProperty] private string _recallsCaption = "";
    [ObservableProperty] private string _proposalsCaption = "";
    [ObservableProperty] private bool _hasRecalls;
    [ObservableProperty] private bool _hasProposals;
    [ObservableProperty] private bool _canExpandRecalls;
    [ObservableProperty] private bool _canExpandProposals;
    [ObservableProperty] private string _recallsToggle = "";
    [ObservableProperty] private string _proposalsToggle = "";
    [ObservableProperty] private bool _showAllRecalls;
    [ObservableProperty] private bool _showAllProposals;

    [ObservableProperty] private string _persistenceText = "";
    [ObservableProperty] private string _persistenceDetail = "";
    [ObservableProperty] private string _dataCounts = "";
    [ObservableProperty] private string _sessionStatus = "";
    [ObservableProperty] private bool _hasSessionStatus;
    [ObservableProperty] private bool _isResetOpen;

    public PracticeViewModel(AppState state)
    {
        _state = state;
        state.Changed += OnStateChanged;
        Shortcuts = new List<ShortcutLine>
        {
            new("Ctrl + 1 to Ctrl + 6", "Switch between the six workspaces"),
            new("Arrow keys, Enter", "Move across the dental chart and select a tooth"),
            new("Shift", "Hold while selecting to choose several teeth"),
            new("M, D, O, B, L", "Toggle the mesial, distal, occlusal, buccal and lingual surfaces on the tooth illustration"),
            new("Escape", "Clear the selection, or close an overlay")
        };
        Rebuild();
    }

    public string PracticeName => "Linnea Dental Atelier";
    public string Address => "Strandveien 14, 4120 Saltvik";
    public string Hours => $"Reception +00 555 0100 · weekdays {AppState.DayStartHour:00}:00 to {AppState.DayEndHour:00}:00";
    public bool CanSave => _state.PersistenceAvailable;
    public IReadOnlyList<ShortcutLine> Shortcuts { get; }

    private void OnStateChanged(Change what)
    {
        // A room being renamed here changes no figure on this page, and rebuilding would take the text box away mid-edit.
        if (_renaming) return;
        Rebuild();
    }

    private void Rebuild()
    {
        BuildTeam();
        BuildWeek();
        BuildFollowUps();
        BuildSession();
    }

    // ───────────── The team and rooms ─────────────

    private (DateTime Start, DateTime End) Week()
    {
        var monday = _state.Today.AddDays(-(((int)_state.Today.DayOfWeek + 6) % 7));
        return (monday, monday.AddDays(7));
    }

    private static bool Counts(Appointment a) => a.Status is not (AppointmentStatus.Cancelled or AppointmentStatus.NoShow);

    private static string Span(int minutes)
    {
        if (minutes == 0) return "";
        var h = minutes / 60;
        var m = minutes % 60;
        return h == 0 ? $"{m} min" : m == 0 ? $"{h} h" : $"{h} h {m} min";
    }

    private static string Visits(int n) => n == 0 ? "no visits" : n == 1 ? "1 visit" : n + " visits";

    private void BuildTeam()
    {
        var today = _state.Today;
        var (start, end) = Week();
        var list = new List<TeamMember>();
        foreach (var p in _state.Data.Practitioners)
        {
            var mine = _state.Data.Appointments.Where(a => a.PractitionerId == p.Id && Counts(a)).ToList();
            var day = mine.Where(a => a.Start.Date == today).ToList();
            var week = mine.Where(a => a.Start >= start && a.Start < end).ToList();
            var dayText = Visits(day.Count) + (day.Count > 0 ? " · " + Span(day.Sum(a => a.Minutes)) + " booked" : "");
            var weekText = Visits(week.Count) + (week.Count > 0 ? " · " + Span(week.Sum(a => a.Minutes)) + " booked" : "");
            var next = mine.Where(a => a.Start >= today && a.Status is not AppointmentStatus.Completed).OrderBy(a => a.Start).FirstOrDefault();
            var nextText = next is null
                ? "Nothing further in the diary"
                : $"{(next.Start.Date == today ? "Today" : next.Start.ToString("ddd d MMM"))} at {next.Start:HH:mm} · {_state.PatientOf(next.PatientId).FullName} · {Labels.Of(next.Type)}";
            var types = p.Types.Select(t => new TypeMark(Labels.Of(t), Palette.Brush(Palette.Of(t)))).ToList();
            list.Add(new TeamMember(p, types, dayText, weekText, nextText, RenameRoom));
        }
        Team = list;
    }

    private void RenameRoom(TeamMember member, string value)
    {
        var name = (value ?? "").Trim();
        if (name.Length == 0)
        {
            // A room has to be called something: put the name back once the edit has settled.
            Dispatcher.UIThread.Post(() => member.Room = member.Practitioner.Room);
            return;
        }
        if (name == member.Practitioner.Room) return;
        member.Practitioner.Room = name;
        _renaming = true;
        try
        {
            _state.Notify(Change.Schedule | Change.Data);
        }
        finally
        {
            _renaming = false;
        }
        _state.MarkDirty();
        Report($"{member.Practitioner.Name} now works in {name}.");
    }

    // ───────────── This week at a glance ─────────────

    private void BuildWeek()
    {
        var (start, end) = Week();
        var week = _state.Data.Appointments.Where(a => a.Start >= start && a.Start < end).ToList();
        WeekTitle = $"{start:d MMMM} to {end.AddDays(-1):d MMMM}";
        var kept = week.Count(Counts);
        WeekTotal = $"{Visits(kept)} in the diary" + (week.Count > kept ? $", and {week.Count - kept} that did not take place" : "");

        ByType = Enum.GetValues<AppointmentType>().Select(t =>
        {
            var n = week.Count(a => a.Type == t && Counts(a));
            return new TallyLine(Palette.Brush(Palette.Of(t)), Labels.Of(t), Palette.BotanicalName(t), n.ToString(), n == 0);
        }).ToList();

        var statuses = new List<TallyLine>();
        void Status(string name, params AppointmentStatus[] set)
        {
            var n = week.Count(a => set.Contains(a.Status));
            statuses.Add(new TallyLine(Palette.Brush(Palette.Of(set[0])), name, "", n.ToString(), n == 0));
        }
        Status("Booked", AppointmentStatus.Booked);
        Status("Confirmed", AppointmentStatus.Confirmed);
        if (week.Any(a => a.Status is AppointmentStatus.Arrived or AppointmentStatus.InChair))
            Status("In the practice now", AppointmentStatus.Arrived, AppointmentStatus.InChair);
        Status("Completed", AppointmentStatus.Completed);
        Status("Cancelled", AppointmentStatus.Cancelled);
        Status("Did not attend", AppointmentStatus.NoShow);
        ByStatus = statuses;

        var procedures = _state.Data.Procedures;
        double Sum(ProcedureStatus s) => procedures.Where(p => p.Status == s).Sum(p => p.Cost);
        int Count(ProcedureStatus s) => procedures.Count(p => p.Status == s);
        ValueCompleted = $"{Sum(ProcedureStatus.Completed):N0} kr";
        ValueBooked = $"{Sum(ProcedureStatus.Scheduled):N0} kr";
        ValueProposed = $"{Sum(ProcedureStatus.Proposed):N0} kr";
        ValueNote = $"Across all patients: {Count(ProcedureStatus.Completed)} steps completed, {Count(ProcedureStatus.Scheduled)} booked and {Count(ProcedureStatus.Proposed)} proposed.";
    }

    // ───────────── Recalls and follow-ups ─────────────

    private void BuildFollowUps()
    {
        var today = _state.Today;
        var data = _state.Data;
        var recalls = new List<(FollowUp Row, DateTime Seen)>();
        var missed = new List<(FollowUp Row, DateTime When)>();
        var fortnight = today.AddDays(-14);
        var proposals = new List<(FollowUp Row, double Value)>();
        foreach (var p in data.Patients)
        {
            var age = p.AgeOn(today);
            if (_state.NextAppointment(p.Id) is null)
            {
                var seen = data.Appointments.Where(a => a.PatientId == p.Id && a.Start.Date <= today && a.Status == AppointmentStatus.Completed)
                    .Select(a => a.Start).DefaultIfEmpty(_state.ExamsFor(p.Id).LastOrDefault()?.Date ?? p.Since).Max();
                var captured = p;
                recalls.Add((new FollowUp(p, p.FullName, $"Last seen {seen:d MMM yyyy} · {_state.PractitionerOf(p.PractitionerId).Initials}",
                    p.PortraitSeed, p.Presentation, age, new RelayCommand(() => Open(captured, Workspace.Appointments))), seen));
            }
            else
            {
                // A visit that fell through in the last fortnight is worth a call even when another one is booked.
                var lapse = data.Appointments
                    .Where(a => a.PatientId == p.Id && a.Start.Date >= fortnight && a.Start.Date <= today
                                && a.Status is AppointmentStatus.NoShow or AppointmentStatus.Cancelled)
                    .OrderByDescending(a => a.Start).FirstOrDefault();
                if (lapse is not null)
                {
                    var captured = p;
                    missed.Add((new FollowUp(p, p.FullName, $"{Labels.Of(lapse.Status)} · {Labels.Of(lapse.Type)} · {lapse.Start:d MMM}",
                        p.PortraitSeed, p.Presentation, age, new RelayCommand(() => Open(captured, Workspace.Appointments))), lapse.Start));
                }
            }

            var open = data.Procedures.Where(x => x.PatientId == p.Id && x.Status == ProcedureStatus.Proposed).ToList();
            if (open.Count > 0)
            {
                var captured = p;
                var value = open.Sum(x => x.Cost);
                proposals.Add((new FollowUp(p, p.FullName, $"{(open.Count == 1 ? "1 step" : open.Count + " steps")} proposed · {value:N0} kr",
                    p.PortraitSeed, p.Presentation, age, new RelayCommand(() => Open(captured, Workspace.Treatment))), value));
            }
        }
        _allRecalls = recalls.OrderBy(r => r.Seen).Select(r => r.Row)
            .Concat(missed.OrderByDescending(r => r.When).Select(r => r.Row)).ToList();
        _allProposals = proposals.OrderByDescending(r => r.Value).Select(r => r.Row).ToList();
        ApplyFollowUps();
    }

    private void ApplyFollowUps()
    {
        Recalls = ShowAllRecalls ? _allRecalls : _allRecalls.Take(Shown).ToList();
        Proposals = ShowAllProposals ? _allProposals : _allProposals.Take(Shown).ToList();
        HasRecalls = _allRecalls.Count > 0;
        HasProposals = _allProposals.Count > 0;
        RecallsCaption = _allRecalls.Count == 1 ? "1 patient" : _allRecalls.Count + " patients";
        ProposalsCaption = _allProposals.Count == 1 ? "1 patient" : _allProposals.Count + " patients";
        CanExpandRecalls = _allRecalls.Count > Shown;
        CanExpandProposals = _allProposals.Count > Shown;
        RecallsToggle = ShowAllRecalls ? "Show fewer" : $"Show all {_allRecalls.Count}";
        ProposalsToggle = ShowAllProposals ? "Show fewer" : $"Show all {_allProposals.Count}";
    }

    partial void OnShowAllRecallsChanged(bool value) => ApplyFollowUps();
    partial void OnShowAllProposalsChanged(bool value) => ApplyFollowUps();

    private void Open(Patient patient, Workspace workspace)
    {
        _state.CurrentPatient = patient;
        _state.Navigate(workspace);
    }

    // ───────────── Data and session ─────────────

    private void BuildSession()
    {
        var d = _state.Data;
        PersistenceText = _state.PersistenceAvailable ? "Changes are kept in this browser" : "Changes are kept for this session only";
        PersistenceDetail = _state.PersistenceAvailable
            ? "Everything you chart, book or note is saved to this browser's local storage a moment after you make it, and is there when you return. Nothing leaves this device."
            : "Local storage is not available here, so what you chart, book or note lasts until the application is closed. Nothing leaves this device.";
        DataCounts = $"{d.Patients.Count} patients · {d.Appointments.Count} appointments · {d.Records.Count} chart records · {d.Images.Count} images";
    }

    private void Report(string text)
    {
        SessionStatus = text;
        HasSessionStatus = text.Length > 0;
    }

    [RelayCommand]
    private void ShowDiary() => _state.Navigate(Workspace.Appointments);

    [RelayCommand]
    private void ToggleRecalls() => ShowAllRecalls = !ShowAllRecalls;

    [RelayCommand]
    private void ToggleProposals() => ShowAllProposals = !ShowAllProposals;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        _state.SaveNow();
        Report($"Saved to this browser at {DateTime.Now:HH:mm:ss}.");
    }

    [RelayCommand]
    private void AskReset() => IsResetOpen = true;

    [RelayCommand]
    private void CancelReset() => IsResetOpen = false;

    [RelayCommand]
    private void ConfirmReset()
    {
        IsResetOpen = false;
        ShowAllRecalls = false;
        ShowAllProposals = false;
        _state.ResetDemo();
        Report("The demonstration has been returned to its starting state.");
    }
}
