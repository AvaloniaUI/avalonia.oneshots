using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TheatreOps.Controls;
using TheatreOps.Models;

namespace TheatreOps.ViewModels;

public sealed record PractitionerOption(StaffMember? Staff, string Label)
{
    public override string ToString() => Label;
}

public sealed record RoleOption(StaffRole? Role, string Label)
{
    public override string ToString() => Label;
}

public sealed record KindOption(EquipmentKind? Kind, string Label)
{
    public override string ToString() => Label;
}

public partial class MainViewModel : ViewModelBase
{
    private readonly EditHistory _history = new();
    private double _cycleElapsed;
    private int _lastRefreshMinute = int.MinValue;

    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(ChartPoint))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(TheatreRing))]
    public MainViewModel()
    {
        Scenarios = Enum.GetValues<Scenario>().Select(s => new ScenarioOption(s, DataGenerator.ScenarioName(s), s switch
        {
            Scenario.QuietMorning => "Lists opening, three theatres starting late",
            Scenario.FullDepartment => "Every theatre running, urgent cases added",
            Scenario.Delays => "Overruns and late arrivals cascading",
            Scenario.EquipmentOutage => "Imaging, endoscopy and robotics withdrawn",
            Scenario.EndOfDay => "Lists closing, cleaning and handover",
            _ => ""
        }, Clock.Format(DataGenerator.ScenarioStart(s)))).ToList();

        Speeds = new List<SpeedOption>
        {
            new(1, "1×"), new(15, "15×"), new(60, "60×"), new(180, "180×"), new(600, "600×")
        };
        _selectedSpeed = Speeds[2];
        _selectedScenario = Scenarios[1];
        _hospital = DataGenerator.Build(_selectedScenario.Scenario, DateTime.Today);
        _analysis = new AnalysisViewModel(_hospital);
        StatusFilters = new List<string> { "All theatres", "In surgery", "Preparing", "Cleaning & turnaround", "Available", "With conflicts", "Delayed" };
        RoleOptions = new List<RoleOption>
        {
            new(null, "All roles"), new(StaffRole.Surgeon, "Surgeons"), new(StaffRole.Anaesthetist, "Anaesthetists"),
            new(StaffRole.ScrubNurse, "Scrub nurses"), new(StaffRole.CirculatingNurse, "Circulating & ODP"), new(StaffRole.Support, "Support")
        };
        _selectedRole = RoleOptions[0];
        KindOptions = new List<KindOption> { new(null, "All equipment") };
        KindOptions.AddRange(Enum.GetValues<EquipmentKind>().Select(k => new KindOption(k, EquipmentCatalog.Label(k))));
        _selectedKind = KindOptions[0];
        LoadHospital(_hospital);
    }

    // ----- Static option lists -----
    public List<ScenarioOption> Scenarios { get; }
    public List<SpeedOption> Speeds { get; }
    public List<string> StatusFilters { get; }
    public List<RoleOption> RoleOptions { get; }
    public List<KindOption> KindOptions { get; }

    public string HospitalName => "Linden Hill";
    public string HospitalSubtitle => "Private Hospital · Surgical Directorate";

    // ----- Model & clock -----
    [ObservableProperty] private Hospital _hospital;
    [ObservableProperty] private double _now;
    [ObservableProperty] private bool _isPlaying = true;
    [ObservableProperty] private SpeedOption _selectedSpeed;
    [ObservableProperty] private ScenarioOption _selectedScenario;
    [ObservableProperty] private string _nowText = "";
    [ObservableProperty] private string _nowSeconds = "";
    [ObservableProperty] private string _dateText = "";
    [ObservableProperty] private string _simLabel = "";
    [ObservableProperty] private bool _isLive = true;

    public double DayStart => Hospital.DayStart;
    public double DayEnd => Hospital.DayEnd;

    // ----- Layout -----
    [ObservableProperty] private bool _isNarrow;
    [ObservableProperty] private bool _isCompact;
    [ObservableProperty] private int _workspace;
    [ObservableProperty] private bool _isWallboard;
    [ObservableProperty] private bool _isFeedOpen;
    [ObservableProperty] private bool _isScenarioPanelOpen;
    [ObservableProperty] private bool _isConflictListOpen;
    [ObservableProperty] private bool _isAboutOpen;

    public bool IsSchedule => Workspace == 0;
    public bool IsOccupancy => Workspace == 1;
    public bool IsEquipment => Workspace == 2;
    public bool IsTeams => Workspace == 3;
    public bool IsAnalysis => Workspace == 4;

    // ----- Header stats -----
    [ObservableProperty] private string _activeTheatres = "";
    [ObservableProperty] private string _scheduledCount = "";
    [ObservableProperty] private string _completedCount = "";
    [ObservableProperty] private string _capacity = "";
    [ObservableProperty] private string _activeDetail = "";
    [ObservableProperty] private string _scheduledDetail = "";
    [ObservableProperty] private string _completedDetail = "";
    [ObservableProperty] private string _capacityDetail = "";
    [ObservableProperty] private string _departmentStatus = "";
    [ObservableProperty] private string _departmentDetail = "";
    [ObservableProperty] private bool _departmentAlert;
    [ObservableProperty] private int _conflictCount;
    [ObservableProperty] private string _conflictText = "";
    [ObservableProperty] private string _ticker = "";
    [ObservableProperty] private string _tickerTime = "";
    [ObservableProperty] private int _newFeedCount;

    public bool HasNewFeed => NewFeedCount > 0;
    public bool HasConflicts => ConflictCount > 0;

    partial void OnNewFeedCountChanged(int value) => OnPropertyChanged(nameof(HasNewFeed));
    partial void OnConflictCountChanged(int value) => OnPropertyChanged(nameof(HasConflicts));

    public ObservableCollection<TheatreTileViewModel> Tiles { get; } = new();
    public ObservableCollection<FeedItemViewModel> Feed { get; } = new();
    public ObservableCollection<ConflictInfo> Conflicts { get; } = new();
    public ObservableCollection<EquipmentKindSummary> KindSummaries { get; } = new();

    // ----- Schedule filters -----
    public ObservableCollection<SpecialityFilterItem> SpecialityFilters { get; } = new();
    public ObservableCollection<PractitionerOption> Practitioners { get; } = new();
    [ObservableProperty] private PractitionerOption? _selectedPractitioner;
    [ObservableProperty] private string _selectedStatusFilter = "All theatres";
    [ObservableProperty] private ScheduleFilter _filter = ScheduleFilter.All;
    [ObservableProperty] private bool _isFilterActive;
    [ObservableProperty] private FocusRequest? _boardFocus;
    [ObservableProperty] private double _zoom = 2.2;

    // ----- Selection -----
    [ObservableProperty] private ProcedureDetailViewModel? _detail;
    [ObservableProperty] private bool _isDrawerOpen;
    [ObservableProperty] private Procedure? _selectedProcedure;
    [ObservableProperty] private TheatreDetailViewModel? _theatreDetail;
    [ObservableProperty] private Theatre? _selectedTheatre;
    [ObservableProperty] private EquipmentDetailViewModel? _equipmentDetail;
    [ObservableProperty] private EquipmentItem? _selectedEquipment;
    [ObservableProperty] private KindOption _selectedKind;
    [ObservableProperty] private StaffDetailViewModel? _staffDetail;
    [ObservableProperty] private StaffMember? _selectedStaff;
    [ObservableProperty] private RoleOption _selectedRole;

    // ----- Edits -----
    [ObservableProperty] private bool _canUndo;
    [ObservableProperty] private bool _canRedo;
    [ObservableProperty] private string _undoText = "Nothing to undo";
    [ObservableProperty] private string _redoText = "Nothing to redo";
    [ObservableProperty] private string _lastAction = "";
    [ObservableProperty] private int _actionNonce;

    // ----- Analysis & wallboard -----
    [ObservableProperty] private AnalysisViewModel _analysis;
    [ObservableProperty] private int _wallboardScreen;
    [ObservableProperty] private bool _autoCycle = true;
    [ObservableProperty] private double _cycleProgress;

    public bool IsWallSchedule => WallboardScreen == 0;
    public bool IsWallOccupancy => WallboardScreen == 1;
    public bool IsWallEquipment => WallboardScreen == 2;
    public string WallboardTitle => WallboardScreen switch { 0 => "Theatre status", 1 => "Department occupancy", _ => "Equipment availability" };

    public const double CycleSeconds = 15;

    private void LoadHospital(Hospital h)
    {
        if (!ReferenceEquals(Hospital, h)) Hospital = h;
        h.Changed -= OnHospitalChanged;
        h.Changed += OnHospitalChanged;
        _history.Clear();
        UpdateUndo();
        Tiles.Clear();
        foreach (var t in h.Theatres) Tiles.Add(new TheatreTileViewModel(t));
        SpecialityFilters.Clear();
        foreach (var s in h.Specialities)
        {
            var item = new SpecialityFilterItem(s);
            item.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SpecialityFilterItem.IsSelected)) RebuildFilter(); };
            SpecialityFilters.Add(item);
        }
        Practitioners.Clear();
        Practitioners.Add(new PractitionerOption(null, "All practitioners"));
        foreach (var s in h.Staff.Where(s => s.Role != StaffRole.Support).OrderBy(s => s.Role).ThenBy(s => s.Name))
            Practitioners.Add(new PractitionerOption(s, $"{s.Name} · {s.RoleLabel}"));
        SelectedPractitioner = Practitioners[0];
        SelectedStatusFilter = "All theatres";
        Analysis = new AnalysisViewModel(h);
        CloseDrawer();
        SelectedTheatre = h.Theatres[2];
        SelectedEquipment = h.Equipment.FirstOrDefault(e => e.Kind == EquipmentKind.CArm);
        SelectedStaff = h.Staff.First();
        Feed.Clear();
        NewFeedCount = 0;
        _lastRefreshMinute = int.MinValue;
        DateText = h.Date.ToString("dddd d MMMM yyyy");
        Now = h.ScenarioStart;
        RebuildFilter();
        Refresh(force: true);
        BoardFocus = new FocusRequest(null, Now: true);
    }

    partial void OnSelectedScenarioChanged(ScenarioOption value)
    {
        LoadHospital(DataGenerator.Build(value.Scenario, DateTime.Today));
        IsScenarioPanelOpen = false;
        Flash($"Scenario loaded · {value.Name}");
    }

    partial void OnWorkspaceChanged(int value)
    {
        OnPropertyChanged(nameof(IsSchedule));
        OnPropertyChanged(nameof(IsOccupancy));
        OnPropertyChanged(nameof(IsEquipment));
        OnPropertyChanged(nameof(IsTeams));
        OnPropertyChanged(nameof(IsAnalysis));
        IsFeedOpen = false;
        IsConflictListOpen = false;
    }

    partial void OnWallboardScreenChanged(int value)
    {
        OnPropertyChanged(nameof(IsWallSchedule));
        OnPropertyChanged(nameof(IsWallOccupancy));
        OnPropertyChanged(nameof(IsWallEquipment));
        OnPropertyChanged(nameof(WallboardTitle));
    }

    partial void OnNowChanged(double value) => Refresh(force: false);
    partial void OnSelectedSpeedChanged(SpeedOption value) => UpdateSimLabel();
    partial void OnIsPlayingChanged(bool value) => UpdateSimLabel();

    partial void OnSelectedPractitionerChanged(PractitionerOption? value) => RebuildFilter();
    partial void OnSelectedStatusFilterChanged(string value) => RebuildFilter();

    partial void OnSelectedTheatreChanged(Theatre? value) => TheatreDetail = value == null ? null : new TheatreDetailViewModel(this, value);
    partial void OnSelectedEquipmentChanged(EquipmentItem? value) => EquipmentDetail = value == null ? null : new EquipmentDetailViewModel(this, value);
    partial void OnSelectedStaffChanged(StaffMember? value) => StaffDetail = value == null ? null : new StaffDetailViewModel(this, value);

    partial void OnSelectedProcedureChanged(Procedure? value)
    {
        if (value == null)
        {
            IsDrawerOpen = false;
            return;
        }
        Detail = new ProcedureDetailViewModel(this, value);
        IsDrawerOpen = true;
    }

    private void UpdateSimLabel()
    {
        SimLabel = IsPlaying ? $"SIMULATED · {SelectedSpeed.Label}" : "SIMULATION PAUSED";
    }

    private void RebuildFilter()
    {
        var specs = SpecialityFilters.Where(f => f.IsSelected).Select(f => f.Speciality).ToHashSet();
        Filter = new ScheduleFilter(specs.Count == 0 ? null : specs, SelectedPractitioner?.Staff, SelectedStatusFilter ?? "All theatres", Hospital, Now);
        IsFilterActive = Filter.IsActive;
    }

    private void OnHospitalChanged()
    {
        Detail?.Refresh(Now, force: true);
        Refresh(force: true);
    }

    /// <summary>Advance the simulated clock. Called by the view on a timer.</summary>
    public void Tick(double realSeconds)
    {
        if (IsPlaying)
        {
            var next = Now + realSeconds * SelectedSpeed.Factor / 60.0;
            if (next >= Hospital.DayEnd)
            {
                next = Hospital.DayEnd;
                IsPlaying = false;
            }
            Now = next;
        }

        if (IsWallboard && AutoCycle)
        {
            _cycleElapsed += realSeconds;
            if (_cycleElapsed >= CycleSeconds)
            {
                _cycleElapsed = 0;
                WallboardScreen = (WallboardScreen + 1) % 3;
            }
            CycleProgress = _cycleElapsed / CycleSeconds;
        }
    }

    private void Refresh(bool force)
    {
        var now = Now;
        var secs = (int)Math.Floor((now - Math.Floor(now)) * 60);
        NowText = Clock.Format(now);
        NowSeconds = $"{secs:00}";
        UpdateSimLabel();
        var minute = (int)Math.Floor(now);
        if (!force && minute == _lastRefreshMinute) return;
        var backwards = minute < _lastRefreshMinute;
        _lastRefreshMinute = minute;

        var h = Hospital;
        h.AdvanceTo(now);
        var snapshots = h.Theatres.Select(t => h.Snapshot(t, now)).ToList();
        for (var i = 0; i < snapshots.Count && i < Tiles.Count; i++) Tiles[i].Update(snapshots[i], now);

        var active = snapshots.Count(s => s.Status is TheatreStatus.InSurgery or TheatreStatus.Preparing or TheatreStatus.Handover);
        var inSurgery = snapshots.Count(s => s.Status == TheatreStatus.InSurgery);
        var cleaning = snapshots.Count(s => s.Status == TheatreStatus.Cleaning);
        ActiveTheatres = active.ToString("00");
        ActiveDetail = $"{inSurgery} in surgery · {cleaning} cleaning";
        ScheduledCount = h.Procedures.Count.ToString();
        var remaining = h.Procedures.Count(p => p.EffectiveStart > now);
        ScheduledDetail = $"{remaining} still to start";
        var completed = h.Procedures.Count(p => p.HandoverEnd <= now);
        CompletedCount = completed.ToString("00");
        CompletedDetail = $"{h.Procedures.Count(p => p.EffectiveStart <= now && p.HandoverEnd > now)} under way";

        // Free theatre-minutes between now and the end of the sessions.
        var horizon = Math.Max(now + 1, Hospital.SessionEnd);
        double booked = 0;
        foreach (var p in h.Procedures)
            booked += Math.Max(0, Math.Min(p.EffectiveEnd, horizon) - Math.Max(p.EffectiveStart, now));
        var total = h.Theatres.Count * (horizon - now);
        var free = Math.Max(0, total - booked);
        Capacity = now >= Hospital.SessionEnd ? "0" : $"{free / total * 100:0}";
        var freeNow = snapshots.Count(s => s.Status is TheatreStatus.Available);
        CapacityDetail = now >= Hospital.SessionEnd ? "sessions closed" : $"{Clock.Duration(free)} unbooked · {freeNow} free now";

        ConflictCount = h.Conflicts.Count;
        ConflictText = ConflictCount == 0 ? "No conflicts" : $"{h.ConflictedCaseCount} cases affected · {ConflictCount} issues";
        if (force || Conflicts.Count != h.Conflicts.Count)
        {
            Conflicts.Clear();
            foreach (var c in h.Conflicts) Conflicts.Add(c);
        }

        var delayed = h.Procedures.Count(p => p.EffectiveEnd > now && (p.SlipMinutes >= 10 || p.VisibleOverrun(now) >= 10));
        var outages = h.Equipment.Count(e => e.Outages.Any(o => now >= o.Start && now < o.End && !o.Reason.StartsWith("Annual")));
        if (now >= Hospital.SessionEnd)
        {
            DepartmentStatus = "Lists closed";
            DepartmentDetail = "Night team on call · Theatre 05";
        }
        else if (now < 7 * 60 + 45)
        {
            DepartmentStatus = "Opening";
            DepartmentDetail = "Team briefings under way";
        }
        else if (delayed > 0 || outages > 0)
        {
            DepartmentStatus = delayed > 2 || outages > 1 ? "Under pressure" : "Minor delays";
            DepartmentDetail = $"{delayed} delayed · {outages} equipment out · {ConflictCount} conflicts";
        }
        else
        {
            DepartmentStatus = now > 17 * 60 ? "Lists closing" : "Running to plan";
            DepartmentDetail = ConflictCount == 0 ? "No conflicts" : $"{ConflictCount} scheduling conflicts";
        }
        DepartmentAlert = delayed > 2 || outages > 1 || ConflictCount > 4;
        IsLive = IsPlaying;

        UpdateFeed(h.FeedUpTo(now, 50), backwards || force);
        UpdateKindSummaries();
        if (Filter.Status != "All theatres") RebuildFilter();

        Detail?.Refresh(now, force);
        TheatreDetail?.Refresh(now);
        EquipmentDetail?.Refresh(now);
        StaffDetail?.Refresh(now);
    }

    private void UpdateFeed(List<FeedEvent> events, bool rebuild)
    {
        if (events.Count > 0)
        {
            Ticker = $"{events[0].Title} · {events[0].Detail}";
            TickerTime = events[0].TimeText;
        }
        else
        {
            Ticker = "No coordination events yet today";
            TickerTime = "";
        }

        if (!rebuild && Feed.Count > 0)
        {
            var existing = Feed.Select(f => f.Event.Key).ToHashSet();
            var fresh = events.TakeWhile(e => !existing.Contains(e.Key)).ToList();
            var tail = events.Skip(fresh.Count).Select(e => e.Key).ToList();
            var prefix = Feed.Take(tail.Count).Select(f => f.Event.Key).ToList();
            if (tail.SequenceEqual(prefix))
            {
                foreach (var f in Feed) f.IsNew = false;
                for (var i = fresh.Count - 1; i >= 0; i--)
                    Feed.Insert(0, new FeedItemViewModel(fresh[i]) { IsNew = true });
                if (!IsFeedOpen) NewFeedCount += fresh.Count;
                while (Feed.Count > events.Count) Feed.RemoveAt(Feed.Count - 1);
                return;
            }
        }

        Feed.Clear();
        foreach (var e in events) Feed.Add(new FeedItemViewModel(e));
    }

    private void UpdateKindSummaries()
    {
        var h = Hospital;
        var now = Now;
        var list = Enum.GetValues<EquipmentKind>().Select(k =>
        {
            var items = h.Equipment.Where(e => e.Kind == k).ToList();
            var states = items.Select(e => h.EquipmentStateAt(e, now, now)).ToList();
            return new EquipmentKindSummary
            {
                Kind = k,
                Total = items.Count,
                Available = states.Count(s => s == EquipmentState.Available),
                InUse = states.Count(s => s == EquipmentState.InUse),
                Reserved = states.Count(s => s == EquipmentState.Reserved),
                Cleaning = states.Count(s => s == EquipmentState.Cleaning),
                Maintenance = states.Count(s => s == EquipmentState.Maintenance)
            };
        }).ToList();

        if (KindSummaries.Count == list.Count)
        {
            for (var i = 0; i < list.Count; i++)
            {
                var a = KindSummaries[i];
                var b = list[i];
                if (a.Available != b.Available || a.InUse != b.InUse || a.Reserved != b.Reserved || a.Cleaning != b.Cleaning || a.Maintenance != b.Maintenance)
                    KindSummaries[i] = b;
            }
        }
        else
        {
            KindSummaries.Clear();
            foreach (var k in list) KindSummaries.Add(k);
        }
    }

    private void UpdateUndo()
    {
        CanUndo = _history.CanUndo;
        CanRedo = _history.CanRedo;
        UndoText = _history.UndoLabel is { } u ? $"Undo · {u}" : "Nothing to undo";
        RedoText = _history.RedoLabel is { } r ? $"Redo · {r}" : "Nothing to redo";
    }

    private void Flash(string text)
    {
        LastAction = text;
        ActionNonce++;
    }

    // ----- Edits (all routed through the undo history) -----

    public void MoveProcedure(Procedure p, Theatre theatre, double start)
    {
        start = Math.Round(start / 5) * 5;
        start = Math.Clamp(start, Hospital.DayStart, Hospital.DayEnd - 30);
        if (p.Theatre == theatre && Math.Abs(p.Start - start) < 0.5) return;
        var edit = new MoveEdit(p, p.Theatre, p.Start, theatre, start);
        _history.Do(Hospital, edit);
        UpdateUndo();
        Flash(edit.Label + ConflictSuffix(p));
    }

    public void ResizeProcedure(Procedure p, double minutes)
    {
        minutes = Math.Max(10, Math.Round(minutes / 5) * 5);
        if (Math.Abs(minutes - p.DurationMinutes) < 0.5) return;
        var edit = new DurationEdit(p, p.DurationMinutes, minutes);
        _history.Do(Hospital, edit);
        UpdateUndo();
        Flash(edit.Label + ConflictSuffix(p));
    }

    public void SetEquipment(Procedure p, EquipmentItem item, bool assign)
    {
        var edit = new EquipmentEdit(p, item, assign);
        _history.Do(Hospital, edit);
        UpdateUndo();
        Flash(edit.Label + ConflictSuffix(p));
    }

    public void SetOutage(EquipmentItem item, (double, double, string)? add, (double, double, string)? remove)
    {
        var edit = new OutageEdit(item, add, remove);
        _history.Do(Hospital, edit);
        UpdateUndo();
        Flash(edit.Label);
    }

    private static string ConflictSuffix(Procedure p) => p.HasConflict ? " · conflict flagged" : "";

    [RelayCommand]
    private void Undo()
    {
        var e = _history.Undo(Hospital);
        UpdateUndo();
        if (e != null) Flash($"Undone · {e.Label}");
    }

    [RelayCommand]
    private void Redo()
    {
        var e = _history.Redo(Hospital);
        UpdateUndo();
        if (e != null) Flash($"Redone · {e.Label}");
    }

    // ----- Simulation controls -----

    [RelayCommand]
    private void TogglePlay()
    {
        if (!IsPlaying && Now >= Hospital.DayEnd - 0.01) Now = Hospital.DayStart;
        IsPlaying = !IsPlaying;
    }

    [RelayCommand]
    private void Reset()
    {
        LoadHospital(DataGenerator.Build(SelectedScenario.Scenario, DateTime.Today));
        IsPlaying = true;
        Flash($"Reset · {SelectedScenario.Name} from {Clock.Format(Hospital.ScenarioStart)}");
    }

    [RelayCommand]
    private void StepBack() => Now = Math.Max(Hospital.DayStart, Math.Ceiling(Now / 15 - 0.001) * 15 - 15);

    [RelayCommand]
    private void StepForward() => Now = Math.Min(Hospital.DayEnd, Math.Floor(Now / 15) * 15 + 15);

    [RelayCommand]
    private void ReplayDay()
    {
        Now = Hospital.DayStart;
        IsPlaying = true;
        SelectedSpeed = Speeds[4];
        Flash("Replaying today from 07:00 at 600×");
    }

    [RelayCommand]
    private void SetSpeed(SpeedOption? s)
    {
        if (s != null) SelectedSpeed = s;
    }

    [RelayCommand]
    private void ToggleScenarioPanel() => IsScenarioPanelOpen = !IsScenarioPanelOpen;

    [RelayCommand]
    private void ChooseScenario(ScenarioOption? s)
    {
        if (s == null) return;
        if (s == SelectedScenario) { Reset(); IsScenarioPanelOpen = false; return; }
        SelectedScenario = s;
    }

    // ----- Navigation -----

    [RelayCommand]
    private void ShowWorkspace(string? index)
    {
        if (int.TryParse(index, out var i)) Workspace = i;
    }

    [RelayCommand]
    private void ToggleWallboard()
    {
        IsWallboard = !IsWallboard;
        _cycleElapsed = 0;
        CycleProgress = 0;
        if (IsWallboard) { WallboardScreen = 0; CloseDrawer(); }
    }

    [RelayCommand]
    private void WallboardNext() { WallboardScreen = (WallboardScreen + 1) % 3; _cycleElapsed = 0; }

    [RelayCommand]
    private void WallboardPrevious() { WallboardScreen = (WallboardScreen + 2) % 3; _cycleElapsed = 0; }

    [RelayCommand]
    private void ShowWallScreen(string? index)
    {
        if (int.TryParse(index, out var i)) { WallboardScreen = i; _cycleElapsed = 0; }
    }

    [RelayCommand]
    private void ToggleFeed()
    {
        IsFeedOpen = !IsFeedOpen;
        if (IsFeedOpen) { NewFeedCount = 0; IsConflictListOpen = false; }
    }

    [RelayCommand]
    private void ToggleConflicts()
    {
        IsConflictListOpen = !IsConflictListOpen;
        if (IsConflictListOpen) IsFeedOpen = false;
    }

    [RelayCommand]
    private void ToggleAbout() => IsAboutOpen = !IsAboutOpen;

    [RelayCommand]
    private void CloseDrawer()
    {
        IsDrawerOpen = false;
        SelectedProcedure = null;
    }

    [RelayCommand]
    private void ClearFilters()
    {
        foreach (var f in SpecialityFilters) f.IsSelected = false;
        SelectedPractitioner = Practitioners.FirstOrDefault();
        SelectedStatusFilter = "All theatres";
        RebuildFilter();
    }

    [RelayCommand]
    private void FocusNow()
    {
        BoardFocus = new FocusRequest(null, Now: true);
    }

    [RelayCommand]
    private void ZoomIn() => Zoom = Math.Min(6, Zoom * 1.25);

    [RelayCommand]
    private void ZoomOut() => Zoom = Math.Max(0.9, Zoom / 1.25);

    [RelayCommand]
    private void OpenConflict(ConflictInfo? c)
    {
        if (c == null) return;
        IsConflictListOpen = false;
        OpenProcedure(c.Procedure, switchToSchedule: true);
    }

    [RelayCommand]
    private void OpenFeedItem(FeedItemViewModel? item)
    {
        if (item == null) return;
        IsFeedOpen = false;
        var e = item.Event;
        switch (e.Kind)
        {
            case FeedKind.Procedure:
                var p = Hospital.Find(e.TargetId);
                if (p != null) OpenProcedure(p, switchToSchedule: true);
                else if (int.TryParse(e.TargetId, out var tn) && Hospital.FindTheatre(tn) is { } th) ShowTheatre(th);
                break;
            case FeedKind.Theatre:
                if (int.TryParse(e.TargetId, out var n) && Hospital.FindTheatre(n) is { } t) ShowTheatre(t);
                break;
            case FeedKind.Equipment:
                if (Hospital.FindEquipment(e.TargetId) is { } eq) ShowEquipment(eq);
                break;
        }
    }

    [RelayCommand]
    private void SelectTheatre(Theatre? t)
    {
        if (t != null) SelectedTheatre = t;
    }

    [RelayCommand]
    private void OpenTile(TheatreTileViewModel? tile)
    {
        if (tile == null) return;
        IsWallboard = false;
        ShowTheatre(tile.Theatre);
    }

    [RelayCommand]
    private void OpenKind(EquipmentKindSummary? k)
    {
        if (k == null) return;
        SelectedKind = KindOptions.First(o => o.Kind == k.Kind);
        SelectedEquipment = Hospital.Equipment.First(e => e.Kind == k.Kind);
    }

    public void OpenProcedure(Procedure p, bool switchToSchedule)
    {
        if (switchToSchedule) Workspace = 0;
        SelectedProcedure = null;
        SelectedProcedure = p;
        if (switchToSchedule) BoardFocus = new FocusRequest(p);
    }

    public void ShowTheatre(Theatre t)
    {
        Workspace = 1;
        SelectedTheatre = t;
        CloseDrawer();
    }

    public void ShowEquipment(EquipmentItem item)
    {
        Workspace = 2;
        if (SelectedKind.Kind != null && SelectedKind.Kind != item.Kind) SelectedKind = KindOptions[0];
        SelectedEquipment = item;
        CloseDrawer();
    }

    public void ShowStaff(StaffMember s)
    {
        Workspace = 3;
        if (SelectedRole.Role != null && SelectedRole.Role != s.Role) SelectedRole = RoleOptions[0];
        SelectedStaff = s;
        CloseDrawer();
    }

    [RelayCommand]
    private void BoardSelect(Procedure? p) => SelectProcedureFromBoard(p);

    [RelayCommand]
    private void BoardMove(CaseMoveRequest? r)
    {
        if (r != null) MoveProcedure(r.Procedure, r.Theatre, r.Start);
    }

    [RelayCommand]
    private void BoardResize(CaseResizeRequest? r)
    {
        if (r != null) ResizeProcedure(r.Procedure, r.Minutes);
    }

    [RelayCommand]
    private void SelectEquipment(EquipmentItem? e)
    {
        if (e != null) SelectedEquipment = e;
    }

    [RelayCommand]
    private void SelectStaff(StaffMember? s)
    {
        if (s != null) SelectedStaff = s;
    }

    [RelayCommand]
    private void OpenProcedureDetail(Procedure? p)
    {
        if (p != null) OpenProcedure(p, switchToSchedule: false);
    }

    [RelayCommand]
    private void OpenTheatreCase(TheatreTileViewModel? tile)
    {
        if (tile == null) return;
        var s = Hospital.Snapshot(tile.Theatre, Now);
        var c = s.Current ?? s.Next;
        IsWallboard = false;
        if (c != null) OpenProcedure(c, switchToSchedule: true);
        else ShowTheatre(tile.Theatre);
    }

    public void SelectProcedureFromBoard(Procedure? p)
    {
        if (p == null) { CloseDrawer(); return; }
        SelectedProcedure = null;
        SelectedProcedure = p;
    }
}
