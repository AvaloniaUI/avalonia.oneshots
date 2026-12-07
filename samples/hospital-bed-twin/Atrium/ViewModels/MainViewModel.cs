using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Atrium.Models;

namespace Atrium.ViewModels;

public enum Workspace { Model, Transfers, Flow, Turnover, Board, Beds, Analysis, Wallboard }

/// <summary>
/// The shell: owns the one simulation every workspace reads, drives its clock, keeps the shared selection
/// (floor, room, bed, department) and persists the session.
/// </summary>
public sealed partial class MainViewModel : ViewModelBase
{
    public Simulation Sim { get; }
    public Hospital Hospital => Sim.Hospital;

    public ObservableCollection<FloorRow> Floors { get; } = new();
    public ObservableCollection<StatusCount> Statuses { get; } = new();
    public ObservableCollection<ScenarioCard> Scenarios { get; } = new();
    public ObservableCollection<LogRow> Feed { get; } = new();

    public InspectorViewModel Inspector { get; }
    public TransfersViewModel Transfers { get; }
    public FlowViewModel Flow { get; }
    public TurnoverViewModel Turnover { get; }
    public BoardViewModel Board { get; }
    public BedTableViewModel Beds { get; }
    public AnalysisViewModel Analysis { get; }
    public WallboardViewModel Wallboard { get; }

    readonly DispatcherTimer _timer;
    long _lastTick;
    double _uiAccum, _saveAccum;
    bool _dirty;

    /// <summary>Raised when the camera should fly to a bed or room (the view owns the model control).</summary>
    public event Action<Bed>? FlyToBed;
    public event Action<Room>? FlyToRoom;
    public event Action? ResetCamera;

    public MainViewModel()
    {
        var h = Hospital.Build();
        Sim = new Simulation(h, Scenario.All[0]);
        if (AppServices.Store?.Load() is { } json && SnapshotJson.Read(json) is { } snap)
        {
            try { if (!Sim.Restore(snap)) Sim.Load(Scenario.All[0]); }
            catch { Sim.Load(Scenario.All[0]); }
        }

        foreach (var f in h.Floors.OrderByDescending(f => f.Level))
            Floors.Add(new FloorRow { Floor = f, Sim = Sim, Departments = f.Departments.Select(d => new DeptChip { Department = d }).ToList() });
        foreach (var s in StatusText.All) Statuses.Add(new StatusCount { Status = s });
        foreach (var sc in Scenario.All) Scenarios.Add(new ScenarioCard { Scenario = sc });

        Inspector = new InspectorViewModel(this);
        Transfers = new TransfersViewModel(this);
        Flow = new FlowViewModel(this);
        Turnover = new TurnoverViewModel(this);
        Board = new BoardViewModel(this);
        Beds = new BedTableViewModel(this);
        Analysis = new AnalysisViewModel(this);
        Wallboard = new WallboardViewModel(this);

        Sim.Changed += () => _dirty = true;
        Sim.Reloaded += OnReloaded;
        SyncSimControls();
        RefreshAll();

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, OnTick);
        _timer.Start();
    }

    void OnTick(object? sender, EventArgs e)
    {
        long now = Environment.TickCount64;
        double dt = _lastTick == 0 ? 0.1 : Math.Clamp((now - _lastTick) / 1000.0, 0, 0.5);
        _lastTick = now;
        Sim.Tick(dt);
        _uiAccum += dt;
        _saveAccum += dt;
        Wallboard.Tick(dt);
        Flow.Tick(dt);
        if (_uiAccum >= 0.5)
        {
            _uiAccum = 0;
            RefreshAll();
        }
        if (_saveAccum >= 10) Save();
    }

    void OnReloaded()
    {
        SelectedBed = null;
        SelectedRoom = null;
        HighlightDepartment = null;
        SyncSimControls();
        Analysis.Rebuild();
        Flow.Rebuild();
        RefreshAll();
        ResetCamera?.Invoke();
    }

    /// <summary>Refreshes the shell and whichever workspace is on screen.</summary>
    public void RefreshAll()
    {
        ClockText = Sim.Now.ToString("HH:mm");
        DateText = Sim.Now.ToString("dddd d MMMM");
        int occ = Sim.Count(BedStatus.Occupied), avail = Sim.Count(BedStatus.Available);
        OccupancyText = $"{Sim.Occupancy(Hospital.Beds):P0}";
        AvailableText = avail.ToString();
        OccupiedText = occ.ToString();
        WaitingText = Sim.Patients.Count(p => p.State is PatientState.AwaitingBed or PatientState.Arrived).ToString();
        MovesText = Sim.Transfers.Count(t => t.State is TransferState.Reserved or TransferState.InTransit).ToString();
        TotalBedsText = $"{Hospital.Beds.Count} beds";
        foreach (var s in Statuses) { s.Count = Sim.Count(s.Status); s.Refresh(); }
        foreach (var f in Floors) f.Update(FocusLevel);
        foreach (var sc in Scenarios) { sc.IsCurrent = sc.Scenario == Sim.Scenario; sc.Refresh(); }
        ScenarioTitle = Sim.Scenario.Title;
        SyncFeed();

        if (SelectedRoom is not null) Inspector.Refresh();
        switch (Section)
        {
            case Workspace.Transfers: Transfers.Refresh(); break;
            case Workspace.Turnover: Turnover.Refresh(); break;
            case Workspace.Board: Board.Refresh(); break;
            case Workspace.Beds: Beds.Refresh(); break;
            case Workspace.Flow: Flow.Refresh(); break;
            case Workspace.Analysis: Analysis.Refresh(); break;
            case Workspace.Wallboard: Wallboard.Refresh(); break;
        }
        if (_dirty && _saveAccum > 2) Save();
    }

    void SyncFeed()
    {
        var latest = Sim.Log.Take(14).ToList();
        ListSync.Sync(Feed, latest, r => r.Entry, e => new LogRow { Entry = e });
    }

    public void Save()
    {
        _saveAccum = 0;
        _dirty = false;
        try { AppServices.Store?.Save(SnapshotJson.Write(Sim.Snapshot())); }
        catch { /* storage full or blocked: the session simply is not kept */ }
    }

    /// <summary>Called after every administrative action so the change shows everywhere at once.</summary>
    public void AfterAction(string? toast = null)
    {
        _dirty = true;
        if (toast is not null) ShowToast(toast);
        RefreshAll();
        Save();
    }

    // ------------------------------------------------------------------ header and navigation

    [ObservableProperty] public partial string ClockText { get; set; } = "";
    [ObservableProperty] public partial string DateText { get; set; } = "";
    [ObservableProperty] public partial string OccupancyText { get; set; } = "";
    [ObservableProperty] public partial string AvailableText { get; set; } = "";
    [ObservableProperty] public partial string OccupiedText { get; set; } = "";
    [ObservableProperty] public partial string WaitingText { get; set; } = "";
    [ObservableProperty] public partial string MovesText { get; set; } = "";
    [ObservableProperty] public partial string TotalBedsText { get; set; } = "";
    [ObservableProperty] public partial string ScenarioTitle { get; set; } = "";
    [ObservableProperty] public partial string? Toast { get; set; }

    [ObservableProperty] public partial Workspace Section { get; set; } = Workspace.Model;
    public bool IsModel => Section == Workspace.Model;
    public bool IsTransfers => Section == Workspace.Transfers;
    public bool IsFlow => Section == Workspace.Flow;
    public bool IsTurnover => Section == Workspace.Turnover;
    public bool IsBoard => Section == Workspace.Board;
    public bool IsBeds => Section == Workspace.Beds;
    public bool IsAnalysis => Section == Workspace.Analysis;
    public bool IsWallboard => Section == Workspace.Wallboard;
    public bool ShowNavigator => Section is Workspace.Model or Workspace.Transfers;

    partial void OnSectionChanged(Workspace value)
    {
        OnPropertyChanged(nameof(IsModel)); OnPropertyChanged(nameof(IsTransfers)); OnPropertyChanged(nameof(IsFlow));
        OnPropertyChanged(nameof(IsTurnover)); OnPropertyChanged(nameof(IsBoard)); OnPropertyChanged(nameof(IsBeds));
        OnPropertyChanged(nameof(IsAnalysis)); OnPropertyChanged(nameof(IsWallboard)); OnPropertyChanged(nameof(ShowNavigator)); OnPropertyChanged(nameof(ShowInspector));
        NavOpen = false;
        if (value != Workspace.Wallboard) AppServices.SetFullScreen?.Invoke(false);
        RefreshAll();
    }

    [RelayCommand] void Go(Workspace w) => Section = w;

    [ObservableProperty] public partial bool NavOpen { get; set; }
    [RelayCommand] void ToggleNav() => NavOpen = !NavOpen;

    // ------------------------------------------------------------------ shared selection

    [ObservableProperty] public partial int FocusLevel { get; set; } = -1;
    [ObservableProperty] public partial bool PlanView { get; set; }
    [ObservableProperty] public partial Bed? SelectedBed { get; set; }
    [ObservableProperty] public partial Room? SelectedRoom { get; set; }
    [ObservableProperty] public partial Department? HighlightDepartment { get; set; }

    public bool HasSelection => SelectedRoom is not null;
    /// <summary>The room inspector shows beside the model only.</summary>
    public bool ShowInspector => SelectedRoom is not null && Section == Workspace.Model;
    public string FocusText => FocusLevel < 0 ? "Whole building" : Hospital.Floors[FocusLevel].LevelName + " · " + Hospital.Floors[FocusLevel].Title;
    public bool IsOverview => FocusLevel < 0;

    partial void OnFocusLevelChanged(int value)
    {
        OnPropertyChanged(nameof(FocusText)); OnPropertyChanged(nameof(IsOverview));
        if (value < 0 && PlanView) PlanView = false;
        foreach (var f in Floors) f.Update(value);
    }

    partial void OnSelectedRoomChanged(Room? value)
    {
        OnPropertyChanged(nameof(HasSelection)); OnPropertyChanged(nameof(ShowInspector));
        Inspector.Load(value, SelectedBed);
    }

    partial void OnSelectedBedChanged(Bed? value)
    {
        if (value is not null && SelectedRoom != value.Room) SelectedRoom = value.Room;
        Inspector.Load(SelectedRoom, value);
    }

    [RelayCommand]
    void SelectFloor(FloorRow row)
    {
        if (Section is not (Workspace.Model or Workspace.Transfers)) Section = Workspace.Model;
        FocusLevel = FocusLevel == row.Floor.Level ? -1 : row.Floor.Level;
        HighlightDepartment = null;
        NavOpen = false;
    }

    [RelayCommand]
    void SelectDepartment(DeptChip chip)
    {
        ShowDepartment(chip.Department);
        NavOpen = false;
    }

    public void ShowDepartment(Department d)
    {
        if (Section is not (Workspace.Model or Workspace.Transfers)) Section = Workspace.Model;
        HighlightDepartment = HighlightDepartment == d ? null : d;
        FocusLevel = d.Floor;
        foreach (var f in Floors) foreach (var c in f.Departments) { c.IsSelected = c.Department == HighlightDepartment; c.Refresh(); }
    }

    /// <summary>Takes the user to a bed's location in the model.</summary>
    public void ShowBed(Bed bed, bool switchToModel = true)
    {
        if (switchToModel) Section = Workspace.Model;
        FocusLevel = bed.Floor.Level;
        SelectedRoom = bed.Room;
        SelectedBed = bed;
        FlyToBed?.Invoke(bed);
    }

    public void ShowRoom(Room room)
    {
        FocusLevel = room.Floor.Level;
        SelectedBed = null;
        SelectedRoom = room;
        FlyToRoom?.Invoke(room);
    }

    [RelayCommand] void Overview() { FocusLevel = -1; HighlightDepartment = null; PlanView = false; ResetCamera?.Invoke(); }
    [RelayCommand] void TogglePlan() { if (FocusLevel < 0) FocusLevel = SelectedRoom?.Floor.Level ?? 0; PlanView = !PlanView; }
    [RelayCommand] public void ClearSelection() { SelectedBed = null; SelectedRoom = null; }
    [RelayCommand] void FloorUp() { FocusLevel = FocusLevel < 0 ? 0 : Math.Min(6, FocusLevel + 1); }
    [RelayCommand] void FloorDown() { FocusLevel = FocusLevel < 0 ? 6 : Math.Max(0, FocusLevel - 1); }

    // ------------------------------------------------------------------ simulation controls

    [ObservableProperty] public partial bool SimPanelOpen { get; set; }
    [ObservableProperty] public partial bool Paused { get; set; }
    [ObservableProperty] public partial double Speed { get; set; }
    [ObservableProperty] public partial double ArrivalsPerHour { get; set; }
    [ObservableProperty] public partial double DischargeActivity { get; set; }
    [ObservableProperty] public partial double HousekeepingMinutes { get; set; }
    [ObservableProperty] public partial bool AutoAssign { get; set; }

    bool _syncing;
    void SyncSimControls()
    {
        _syncing = true;
        Paused = Sim.Paused; Speed = Sim.Speed; ArrivalsPerHour = Sim.ArrivalsPerHour;
        DischargeActivity = Sim.DischargeActivity; HousekeepingMinutes = Sim.HousekeepingMinutes; AutoAssign = Sim.AutoAssign;
        _syncing = false;
    }

    partial void OnPausedChanged(bool value) { if (!_syncing) { Sim.Paused = value; _dirty = true; } OnPropertyChanged(nameof(PlayGlyph)); }
    partial void OnSpeedChanged(double value) { if (!_syncing) { Sim.Speed = value; _dirty = true; } OnPropertyChanged(nameof(SpeedText)); }
    partial void OnArrivalsPerHourChanged(double value) { if (!_syncing) { Sim.ArrivalsPerHour = value; _dirty = true; } OnPropertyChanged(nameof(ArrivalsText)); }
    partial void OnDischargeActivityChanged(double value) { if (!_syncing) { Sim.DischargeActivity = value; _dirty = true; } OnPropertyChanged(nameof(DischargeText)); }
    partial void OnHousekeepingMinutesChanged(double value) { if (!_syncing) { Sim.HousekeepingMinutes = value; _dirty = true; } OnPropertyChanged(nameof(HousekeepingText)); }
    partial void OnAutoAssignChanged(bool value) { if (!_syncing) { Sim.AutoAssign = value; _dirty = true; } }

    public string PlayGlyph => Paused ? "▶" : "❚❚";
    public string SpeedText => Speed < 60 ? $"{Speed:0}× · 1 s = {Speed:0} s" : $"{Speed:0}× · 1 s = {Speed / 60:0.#} min";
    public string ArrivalsText => $"{ArrivalsPerHour:0.#} per hour";
    public string DischargeText => DischargeActivity switch { < 0.3 => "Very low", < 0.8 => "Low", < 1.3 => "Normal", < 2 => "High", _ => "Very high" } + $" · ×{DischargeActivity:0.0}";
    public string HousekeepingText => $"{HousekeepingMinutes:0} min per bed";

    [RelayCommand] void TogglePause() => Paused = !Paused;
    [RelayCommand] void ToggleSimPanel() => SimPanelOpen = !SimPanelOpen;

    [RelayCommand]
    void LoadScenario(ScenarioCard card)
    {
        Sim.Load(card.Scenario);
        ShowToast($"Scenario loaded: {card.Title}");
        Save();
    }

    [RelayCommand]
    void ResetScenario()
    {
        Sim.Load(Sim.Scenario);
        ShowToast("Scenario reset to its starting state");
        Save();
    }

    // ------------------------------------------------------------------ toast

    DispatcherTimer? _toastTimer;
    public void ShowToast(string text)
    {
        Toast = text;
        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer(TimeSpan.FromSeconds(3.2), DispatcherPriority.Background, (_, _) => { Toast = null; _toastTimer?.Stop(); });
        _toastTimer.Start();
    }
}
