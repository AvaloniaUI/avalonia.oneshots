using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Avalonia.Media;
using AtcSimulator.Simulation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtcSimulator.ViewModels;

/// <summary>
/// Owns the simulation and everything the panels show. The radar reads display settings and tracks
/// straight from here every frame; the panels are refreshed on slower timers.
/// </summary>
public sealed partial class MainViewModel : ViewModelBase
{
    public SimEngine Engine { get; } = new();
    public SurfaceSim Surface { get; } = new();

    private readonly World _world = World.Instance;
    private readonly List<Track> _current = new();
    private readonly HashSet<int> _pinnedIds = new();
    private readonly Dictionary<int, FlightStripViewModel> _strips = new();
    private double _speed = 8, _fast, _slow, _playbackValue;
    private int _playIndex, _detailFor = -2, _chartKey;

    /// <summary>Asks the view to bring a world position into view on the radar.</summary>
    public event Action<Vec2>? FocusRequested;

    /// <summary>Asks the view to scroll a strip into view on the strip board.</summary>
    public event Action<FlightStripViewModel>? StripRevealRequested;

    /// <summary>Raised after a scenario has been (re)loaded.</summary>
    public event Action? ScenarioLoaded;

    public MainViewModel()
    {
        Scenarios = new ObservableCollection<ChoiceViewModel>();
        foreach (var def in ScenarioDef.All)
        {
            var d = def;
            Scenarios.Add(new ChoiceViewModel(d.Name, () => LoadScenario(d), d.Blurb));
        }

        Speeds = Choices(("1×", () => SetSpeed(0, 1)), ("4×", () => SetSpeed(1, 4)), ("8×", () => SetSpeed(2, 8)),
            ("16×", () => SetSpeed(3, 16)), ("32×", () => SetSpeed(4, 32)));
        Modes = Choices(("RADAR", () => IsSurfaceMode = false), ("SURFACE", () => IsSurfaceMode = true));
        Tools = Choices(("SEL", () => SetTool(RadarTool.Select)), ("RBL", () => SetTool(RadarTool.Measure)), ("SEC", () => SetTool(RadarTool.Sector)));
        LeftTabs = Choices(("FLIGHT", () => LeftTab = 0), ("DISPLAY", () => LeftTab = 1), ("WEATHER", () => LeftTab = 2));
        AnalysisTabs = Choices(("PROFILE", () => AnalysisTab = 0), ("SECTORS", () => AnalysisTab = 1), ("EVENTS", () => AnalysisTab = 2));
        Densities = Choices(("MIN", () => SetDensity(0)), ("STD", () => SetDensity(1)), ("FULL", () => SetDensity(2)));
        RingSpacings = Choices(("10", () => SetRings(0, 10)), ("25", () => SetRings(1, 25)), ("50", () => SetRings(2, 50)));
        Units = Choices(("NM", () => SetUnits(false)), ("KM", () => SetUnits(true)));
        VectorTimes = Choices(("1", () => SetVector(0, 1)), ("2", () => SetVector(1, 2)), ("3", () => SetVector(2, 3)), ("5", () => SetVector(3, 5)));
        Activate(Speeds, 2);
        Activate(Modes, 0);
        Activate(Tools, 0);
        Activate(LeftTabs, 0);
        Activate(AnalysisTabs, 0);
        Activate(Densities, 2);
        Activate(RingSpacings, 2);
        Activate(Units, 0);
        Activate(VectorTimes, 0);

        foreach (var l in new[] { "LEVEL", "CLEARED", "GND SPEED", "HEADING", "VERT RATE", "SQUAWK", "NEXT FIX", "SECTOR" })
            StateFields.Add(new FieldViewModel(l));
        foreach (var l in new[] { "TYPE", "BUILDER", "WAKE CAT", "CRUISE", "CEILING", "SPAN", "LENGTH", "MTOW", "ENGINES", "SEATS" })
            AircraftFields.Add(new FieldViewModel(l));
        foreach (var l in new[] { "WIND", "OAT", "TURBULENCE", "PRECIP" })
            WeatherFields.Add(new FieldViewModel(l));
        foreach (var l in new[] { "SFC WIND", "CB CELLS", "RAIN CELLS", "MAX TOPS", "COVERAGE" })
            WxSummary.Add(new FieldViewModel(l));

        Engine.EventRaised += e => AddEvent(e);
        Engine.FlightAdded += OnFlightAdded;
        Engine.FlightRemoved += OnFlightRemoved;
        Engine.HubLanding += f => Surface.AddArrival(f.Callsign, f.Type.Code);
        Surface.TookOff += (callsign, type) => Engine.SpawnHubDeparture(callsign, type);
        Surface.Notice += text => AddEvent(new SimEvent(Engine.Time, Engine.Clock, EventKind.Info, "GND · " + text, -1));

        LoadScenario(ScenarioDef.All[1]);
    }

    private static ObservableCollection<ChoiceViewModel> Choices(params (string Label, Action Pick)[] items)
    {
        var set = new ObservableCollection<ChoiceViewModel>();
        foreach (var (label, pick) in items) set.Add(new ChoiceViewModel(label, pick));
        return set;
    }

    private static void Activate(ObservableCollection<ChoiceViewModel> set, int index)
    {
        for (var i = 0; i < set.Count; i++) set[i].IsActive = i == index;
    }

    // ───────────────────────────── simulation control ─────────────────────────────

    public ObservableCollection<ChoiceViewModel> Scenarios { get; }
    public ObservableCollection<ChoiceViewModel> Speeds { get; }
    public ObservableCollection<ChoiceViewModel> Modes { get; }

    [ObservableProperty] public partial string ScenarioName { get; set; } = "";
    [ObservableProperty] public partial string ScenarioBlurb { get; set; } = "";
    [ObservableProperty] public partial bool IsScenarioMenuOpen { get; set; }
    [ObservableProperty] public partial bool IsPaused { get; set; }
    [ObservableProperty] public partial string PauseText { get; set; } = "PAUSE";
    [ObservableProperty] public partial string ClockText { get; set; } = "00:00:00";
    [ObservableProperty] public partial string TrafficText { get; set; } = "";
    [ObservableProperty] public partial string AlertText { get; set; } = "NO ALERTS";
    [ObservableProperty] public partial IBrush AlertBrush { get; set; } = Ink.Slate;
    [ObservableProperty] public partial bool IsSurfaceMode { get; set; }

    public bool IsRadarMode => !IsSurfaceMode;

    partial void OnIsSurfaceModeChanged(bool value)
    {
        Activate(Modes, value ? 1 : 0);
        OnPropertyChanged(nameof(IsRadarMode));
    }

    partial void OnIsPausedChanged(bool value) => PauseText = value ? "RESUME" : "PAUSE";

    private void SetSpeed(int index, double speed)
    {
        _speed = speed;
        Activate(Speeds, index);
    }

    [RelayCommand]
    private void TogglePause() => IsPaused = !IsPaused;

    [RelayCommand]
    private void ToggleScenarioMenu() => IsScenarioMenuOpen = !IsScenarioMenuOpen;

    [RelayCommand]
    private void Reset() => LoadScenario(Engine.Scenario);

    private void LoadScenario(ScenarioDef def)
    {
        IsScenarioMenuOpen = false;
        Events.Clear();
        ArrivalStrips.Clear();
        DepartureStrips.Clear();
        TransitStrips.Clear();
        CompletedStrips.Clear();
        _strips.Clear();
        Pinned.Clear();
        _pinnedIds.Clear();
        HasPins = false;
        SelectedId = -1;
        _detailFor = -2;
        HasSelection = false;
        InspectedSector = null;
        InspectedZone = null;
        HasInspect = false;
        IsPlayback = false;
        IsPaused = false;
        WxOffsetMin = 0;

        Engine.Reset(def);
        Surface.Reset(def);
        DisplayTime = 0;

        ScenarioName = def.Name;
        ScenarioBlurb = def.Blurb;
        for (var i = 0; i < Scenarios.Count; i++) Scenarios[i].IsActive = ScenarioDef.All[i] == def;
        _chartKey = 0;
        RefreshFast();
        RefreshSlow();
        ScenarioLoaded?.Invoke();
    }

    /// <summary>Advances the simulation by one rendered frame.</summary>
    public void Tick(double dt)
    {
        if (!IsPaused)
        {
            var sim = dt * _speed;
            if (IsPlayback)
            {
                DisplayTime += sim;
                if (DisplayTime >= Engine.Time) GoLive();
            }
            else
            {
                Engine.Step(sim);
                Surface.Step(sim);
                DisplayTime = Engine.Time;
            }
        }

        _fast += dt;
        _slow += dt;
        if (_fast >= 0.25)
        {
            _fast = 0;
            RefreshFast();
        }
        if (_slow >= 1)
        {
            _slow = 0;
            RefreshSlow();
        }
    }

    // ───────────────────────────── time and playback ─────────────────────────────

    /// <summary>The simulation time shown on the radar: live, or a point on the playback timeline.</summary>
    public double DisplayTime { get; private set; }

    [ObservableProperty] public partial bool IsPlayback { get; set; }
    [ObservableProperty] public partial double PlaybackMin { get; set; }
    [ObservableProperty] public partial double PlaybackMax { get; set; } = 1;
    [ObservableProperty] public partial string PlaybackText { get; set; } = "TIMELINE";
    [ObservableProperty] public partial string HistoryText { get; set; } = "";

    public bool IsLive => !IsPlayback;

    partial void OnIsPlaybackChanged(bool value) => OnPropertyChanged(nameof(IsLive));

    public double PlaybackValue
    {
        get => _playbackValue;
        set
        {
            if (Math.Abs(value - _playbackValue) < 0.01) return;
            _playbackValue = value;
            if (value >= Engine.Time - 2.5) GoLive();
            else
            {
                IsPlayback = true;
                DisplayTime = Math.Max(value, Engine.HistoryStart);
            }
            OnPropertyChanged();
        }
    }

    [RelayCommand]
    private void GoLive()
    {
        IsPlayback = false;
        DisplayTime = Engine.Time;
    }

    public void FillTracks(List<Track> list)
    {
        list.Clear();
        if (!IsPlayback)
        {
            foreach (var f in Engine.Flights)
                list.Add(new Track { Id = f.Id, Info = f, Pos = f.Pos, Alt = f.AltFt, Gs = f.Gs, Hdg = f.Hdg, Vs = f.Vs, Alert = f.Alert, Live = true });
            return;
        }

        var snaps = Engine.Snapshots;
        if (snaps.Count == 0) return;
        var i = Engine.SnapshotIndex(DisplayTime);
        _playIndex = i;
        var a = snaps[i];
        var b = i + 1 < snaps.Count ? snaps[i + 1] : null;
        var u = b == null ? 0 : Geo.Clamp((DisplayTime - a.Time) / Math.Max(0.001, b.Time - a.Time), 0, 1);
        for (var k = 0; k < a.Ids.Length; k++)
        {
            var id = a.Ids[k];
            if (!Engine.Archive.TryGetValue(id, out var f)) continue;
            var t = new Track
            {
                Id = id, Info = f, Pos = new Vec2(a.X[k], a.Y[k]), Alt = a.Alt[k], Gs = a.Gs[k], Hdg = a.Hdg[k], Vs = a.Vs[k],
                Alert = (AlertLevel)a.Alert[k],
            };
            if (b != null && b.Index.TryGetValue(id, out var j))
            {
                t.Pos = new Vec2(Geo.Lerp(a.X[k], b.X[j], u), Geo.Lerp(a.Y[k], b.Y[j], u));
                t.Alt = Geo.Lerp(a.Alt[k], b.Alt[j], u);
                t.Gs = Geo.Lerp(a.Gs[k], b.Gs[j], u);
                t.Hdg = Geo.Norm360(a.Hdg[k] + Geo.AngleDiff(a.Hdg[k], b.Hdg[j]) * u);
            }
            list.Add(t);
        }
    }

    /// <summary>History position n steps back for a track (20 seconds apart), live or from the recording.</summary>
    public bool TrailPoint(Track t, int n, out Vec2 p)
    {
        p = default;
        if (t.Live)
        {
            if (n >= t.Info.TrailCount) return false;
            p = t.Info.TrailAt(n);
            return true;
        }
        var idx = _playIndex - (n + 1) * 4;
        if (idx < 0 || idx >= Engine.Snapshots.Count) return false;
        var s = Engine.Snapshots[idx];
        if (!s.Index.TryGetValue(t.Id, out var k)) return false;
        p = new Vec2(s.X[k], s.Y[k]);
        return true;
    }

    private bool Find(int id, out Track track)
    {
        foreach (var t in _current)
        {
            if (t.Id != id) continue;
            track = t;
            return true;
        }
        track = default;
        return false;
    }

    // ───────────────────────────── selection, pins and detail ─────────────────────────────

    public int SelectedId { get; private set; } = -1;

    public ObservableCollection<FieldViewModel> StateFields { get; } = new();
    public ObservableCollection<FieldViewModel> AircraftFields { get; } = new();
    public ObservableCollection<FieldViewModel> WeatherFields { get; } = new();
    public ObservableCollection<PinnedViewModel> Pinned { get; } = new();

    [ObservableProperty] public partial bool HasSelection { get; set; }
    [ObservableProperty] public partial bool HasPins { get; set; }
    [ObservableProperty] public partial string SelCallsign { get; set; } = "";
    [ObservableProperty] public partial string SelOperator { get; set; } = "";
    [ObservableProperty] public partial string SelStatus { get; set; } = "";
    [ObservableProperty] public partial IBrush SelStatusBrush { get; set; } = Ink.Mint;
    [ObservableProperty] public partial string SelDepCode { get; set; } = "";
    [ObservableProperty] public partial string SelDepName { get; set; } = "";
    [ObservableProperty] public partial string SelArrCode { get; set; } = "";
    [ObservableProperty] public partial string SelArrName { get; set; } = "";
    [ObservableProperty] public partial string SelRoute { get; set; } = "";
    [ObservableProperty] public partial double SelProgress { get; set; }
    [ObservableProperty] public partial string SelProgressText { get; set; } = "";
    [ObservableProperty] public partial string SelDestReport { get; set; } = "";
    [ObservableProperty] public partial string PinText { get; set; } = "PIN";
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> AltHistory { get; set; } = Array.Empty<ChartPoint>();
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> SpeedHistory { get; set; } = Array.Empty<ChartPoint>();
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> ProfilePlanned { get; set; } = Array.Empty<ChartPoint>();
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> ProfileFlown { get; set; } = Array.Empty<ChartPoint>();
    [ObservableProperty] public partial string ProfileTitle { get; set; } = "VERTICAL PROFILE · FL";
    [ObservableProperty] public partial string ProfileReadout { get; set; } = "";

    public bool IsPinned(int id) => _pinnedIds.Contains(id);

    public void SelectFlight(int id)
    {
        if (id >= 0 && !Engine.Archive.ContainsKey(id)) id = -1;
        if (id == SelectedId) return;
        SelectedId = id;
        foreach (var s in _strips.Values) s.IsSelected = s.Id == id;
        if (id >= 0)
        {
            LeftTab = 0;
            if (_strips.TryGetValue(id, out var strip)) StripRevealRequested?.Invoke(strip);
        }
        FillTracks(_current);
        RefreshDetail();
        RefreshCharts(true);
    }

    /// <summary>Selects a flight from a strip, an event or a pin and brings it into view.</summary>
    public void SelectAndFocus(int id)
    {
        SelectFlight(id);
        if (id == SelectedId && Find(id, out var t)) FocusRequested?.Invoke(t.Pos);
    }

    [RelayCommand]
    private void ClearSelection() => SelectFlight(-1);

    [RelayCommand]
    private void CentreSelected()
    {
        if (Find(SelectedId, out var t)) FocusRequested?.Invoke(t.Pos);
    }

    [RelayCommand]
    private void TogglePin()
    {
        var id = SelectedId;
        if (id < 0 || !Engine.Archive.TryGetValue(id, out var f)) return;
        if (_pinnedIds.Contains(id)) Unpin(id);
        else
        {
            if (Pinned.Count >= 6) Unpin(Pinned[0].Id);
            _pinnedIds.Add(id);
            Pinned.Add(new PinnedViewModel(id, f.Callsign, SelectAndFocus, Unpin));
        }
        HasPins = Pinned.Count > 0;
        RefreshPins();
        PinText = _pinnedIds.Contains(id) ? "UNPIN" : "PIN";
    }

    private void Unpin(int id)
    {
        _pinnedIds.Remove(id);
        for (var i = Pinned.Count - 1; i >= 0; i--)
            if (Pinned[i].Id == id) Pinned.RemoveAt(i);
        HasPins = Pinned.Count > 0;
        if (id == SelectedId) PinText = "PIN";
    }

    private static string PhaseText(Flight f, double time)
    {
        if (f.Phase == FlightPhase.Landed) return "LANDED";
        if (f.Phase == FlightPhase.Transferred) return "TRANSFERRED";
        if (f.IsHolding(time)) return "HOLDING " + f.HoldFix;
        return f.Phase switch
        {
            FlightPhase.Departure => "DEPARTURE",
            FlightPhase.Climb => "CLIMB",
            FlightPhase.Descent => "DESCENT",
            FlightPhase.Approach => "APPROACH",
            FlightPhase.Holding => "HOLDING",
            _ => "CRUISE",
        };
    }

    private static string Trend(double vs) => vs > 300 ? "CLIMB" : vs < -300 ? "DESC" : "LEVEL";

    private void RefreshDetail()
    {
        if (SelectedId < 0 || !Engine.Archive.TryGetValue(SelectedId, out var f))
        {
            HasSelection = false;
            return;
        }
        HasSelection = true;

        if (_detailFor != SelectedId)
        {
            _detailFor = SelectedId;
            SelCallsign = f.Callsign;
            SelOperator = $"{f.Airline.Name} · \"{f.Airline.Telephony} {f.Callsign[3..]}\"";
            SelDepCode = f.DepCode;
            SelDepName = f.DepName.ToUpperInvariant();
            SelArrCode = f.ArrCode;
            SelArrName = f.ArrName.ToUpperInvariant();
            var names = new List<string>();
            foreach (var rp in f.Route) names.Add(rp.Name);
            SelRoute = string.Join(" ", names);
            var t = f.Type;
            AircraftFields[0].Value = t.Name.ToUpperInvariant();
            AircraftFields[1].Value = t.Maker.ToUpperInvariant();
            AircraftFields[2].Value = t.Wake == 'H' ? "HEAVY" : "MEDIUM";
            AircraftFields[3].Value = $"{t.CruiseKt} KT TAS";
            AircraftFields[4].Value = $"FL{t.CeilingFl}";
            AircraftFields[5].Value = $"{t.SpanM:0.0} M";
            AircraftFields[6].Value = $"{t.LengthM:0.0} M";
            AircraftFields[7].Value = $"{t.MtowT} T";
            AircraftFields[8].Value = t.Engines.ToUpperInvariant();
            AircraftFields[9].Value = t.Seats > 0 ? t.Seats.ToString() : "CARGO";
            PinText = _pinnedIds.Contains(SelectedId) ? "UNPIN" : "PIN";
        }

        var has = Find(SelectedId, out var tr);
        var pos = has ? tr.Pos : f.Pos;
        var alt = has ? tr.Alt : f.AltFt;
        var gs = has ? tr.Gs : f.Gs;
        var along = has ? (tr.Live ? f.Flown : f.AlongOf(pos)) : f.RouteLength;
        var remaining = Math.Max(0, f.RouteLength - along);

        if (!has)
        {
            var done = f.Phase is FlightPhase.Landed or FlightPhase.Transferred;
            SelStatus = done ? PhaseText(f, DisplayTime) : "NOT YET IN AIRSPACE";
            SelStatusBrush = Ink.Slate;
            SelProgress = done ? 1 : 0;
            SelProgressText = done ? $"{f.RouteLength:0} NM · FLIGHT COMPLETE" : "";
            foreach (var s in StateFields) s.Value = "-";
            StateFields[5].Value = f.Squawk;
            foreach (var s in WeatherFields) s.Value = "-";
            SelDestReport = f.ArrAirport != null ? Engine.Weather.Report(f.ArrAirport, DisplayTime, Engine.ClockAt(DisplayTime)) : "";
            return;
        }

        SelStatus = tr.Alert switch
        {
            AlertLevel.Red => "SEPARATION ALERT",
            AlertLevel.Amber => "PREDICTED CONFLICT",
            _ => tr.Live ? PhaseText(f, DisplayTime) : tr.Vs > 300 ? "CLIMB" : tr.Vs < -300 ? "DESCENT" : "LEVEL FLIGHT",
        };
        SelStatusBrush = tr.Alert switch { AlertLevel.Red => Ink.Red, AlertLevel.Amber => Ink.Amber, _ => Ink.Mint };
        SelProgress = f.RouteLength <= 0 ? 0 : Geo.Clamp(along / f.RouteLength, 0, 1);
        var eta = DisplayTime + remaining / Math.Max(120, gs) * 3600 + (tr.Live ? Math.Max(0, f.HoldUntil - DisplayTime) : 0);
        SelProgressText = $"{along:0} NM FLOWN · {remaining:0} TO GO · ETA {SimEngine.Hm(Engine.ClockAt(eta))}";

        StateFields[0].Value = $"{Geo.Fl(alt)} {Trend(tr.Vs)}";
        StateFields[1].Value = tr.Live ? Geo.Fl(f.ClearedAlt(DisplayTime)) : Geo.Fl(f.CruiseAlt);
        StateFields[2].Value = $"{gs:0} KT";
        StateFields[3].Value = $"{Geo.Norm360(tr.Hdg):000}°";
        StateFields[4].Value = Math.Abs(tr.Vs) < 100 ? "0 FPM" : $"{tr.Vs:+0;-0} FPM";
        StateFields[5].Value = f.Squawk;
        var leg = 1;
        while (leg < f.Route.Count - 1 && f.CumDist[leg] <= along) leg++;
        StateFields[6].Value = f.Route.Count > 0 ? f.Route[Math.Min(leg, f.Route.Count - 1)].Name : "-";
        var sector = _world.SectorAt(pos);
        StateFields[7].Value = sector != null ? $"{sector.Name} {sector.Freq}" : "OUTSIDE FIR";

        var wx = Engine.Weather;
        var wind = wx.WindAt(pos, DisplayTime);
        var from = Geo.Norm360(Geo.Bearing(new Vec2(0, 0), wind) + 180);
        var windKt = wind.Length * Geo.Clamp(0.45 + alt / 36000 * 0.55, 0.45, 1);
        var precip = wx.PrecipAt(pos, DisplayTime);
        var storm = wx.StormNear(pos, DisplayTime, 12);
        WeatherFields[0].Value = $"{from:000}° / {windKt:0} KT";
        WeatherFields[1].Value = $"{Math.Max(-56.5, 15 - 1.98 * alt / 1000 - precip * 3):+0;-0} °C";
        WeatherFields[2].Value = WeatherModel.Turbulence(precip) switch { "SEV" => "SEVERE", "MOD" => "MODERATE", "LGT" => "LIGHT", _ => "NIL" };
        WeatherFields[3].Value = storm != null ? $"CB TOPS FL{storm.TopFl}" : precip > 0.5 ? "HEAVY" : precip > 0.25 ? "MODERATE" : precip > 0.05 ? "LIGHT" : "NIL";
        SelDestReport = f.ArrAirport != null
            ? Engine.Weather.Report(f.ArrAirport, DisplayTime, Engine.ClockAt(DisplayTime))
            : $"{f.ArrCode} OUTSIDE FIR · NO SYNTHETIC REPORT";
    }

    private void RefreshPins()
    {
        foreach (var p in Pinned)
        {
            if (!Engine.Archive.TryGetValue(p.Id, out var f)) continue;
            if (Find(p.Id, out var t))
            {
                p.Line1 = $"{Geo.Fl(t.Alt)} {Trend(t.Vs)} {t.Gs:0}KT";
                var togo = Math.Max(0, f.RouteLength - (t.Live ? f.Flown : f.AlongOf(t.Pos)));
                p.Line2 = $"{f.Type.Code} {f.ArrCode} {togo:0}NM";
                p.Brush = t.Alert switch { AlertLevel.Red => Ink.Red, AlertLevel.Amber => Ink.Amber, _ => Ink.Ivory };
            }
            else
            {
                p.Line1 = f.Phase == FlightPhase.Landed ? "LANDED" : f.Phase == FlightPhase.Transferred ? "TRANSFERRED" : "NOT IN AIRSPACE";
                p.Line2 = $"{f.Type.Code} {f.ArrCode}";
                p.Brush = Ink.Slate;
            }
        }
    }

    private void RefreshCharts(bool force)
    {
        if (SelectedId < 0 || !Engine.Archive.TryGetValue(SelectedId, out var f))
        {
            if (AltHistory.Count > 0 || force)
            {
                AltHistory = Array.Empty<ChartPoint>();
                SpeedHistory = Array.Empty<ChartPoint>();
                ProfilePlanned = Array.Empty<ChartPoint>();
                ProfileFlown = Array.Empty<ChartPoint>();
                ProfileTitle = "VERTICAL PROFILE · FL";
                ProfileReadout = "";
                _chartKey = 0;
            }
            return;
        }

        var key = HashCode.Combine(SelectedId, f.History.Count, f.History.Count > 0 ? f.History[^1].Time : 0.0, (int)(DisplayTime / 30));
        if (!force && key == _chartKey) return;
        _chartKey = key;

        var has = Find(SelectedId, out var tr);
        var alts = new List<ChartPoint>();
        var speeds = new List<ChartPoint>();
        foreach (var h in f.History)
        {
            if (h.Time > DisplayTime + 0.5) break;
            var label = SimEngine.Hms(Engine.ClockAt(h.Time));
            alts.Add(new ChartPoint(label, Math.Round(h.AltFt / 100)));
            speeds.Add(new ChartPoint(label, Math.Round(h.Gs)));
        }
        if (has)
        {
            var label = SimEngine.Hms(Engine.ClockAt(DisplayTime));
            if (alts.Count == 0 || alts[^1].Label != label)
            {
                alts.Add(new ChartPoint(label, Math.Round(tr.Alt / 100)));
                speeds.Add(new ChartPoint(label, Math.Round(tr.Gs)));
            }
        }
        AltHistory = alts;
        SpeedHistory = speeds;

        // Vertical profile: the planned path over the whole route, and what has actually been flown.
        const int n = 40;
        var along = has ? (tr.Live ? f.Flown : f.AlongOf(tr.Pos)) : f.RouteLength;
        var nowAlt = has ? tr.Alt : f.AltFt;
        var planned = new List<ChartPoint>(n + 1);
        var flown = new List<ChartPoint>(n + 1);
        for (var i = 0; i <= n; i++)
        {
            var d = f.RouteLength * i / n;
            var label = d.ToString(f.RouteLength >= 80 ? "0" : "0.0");
            planned.Add(new ChartPoint(label, Math.Round(f.PlannedAlt(d) / 100)));
            flown.Add(new ChartPoint(label, FlownAlt(f, d, along, nowAlt)));
        }
        ProfilePlanned = planned;
        ProfileFlown = flown;
        ProfileTitle = $"VERTICAL PROFILE · FL · {f.Callsign} {f.DepCode} > {f.ArrCode} · {f.RouteLength:0} NM";
        ProfileReadout = has
            ? $"AT {along:0} NM · {Geo.Fl(nowAlt)} · PLAN {Geo.Fl(f.PlannedAlt(along))} · CLICK TO LOCATE"
            : "FLIGHT NOT IN AIRSPACE AT THIS TIME";
    }

    private double FlownAlt(Flight f, double d, double along, double nowAlt)
    {
        var limit = along + f.RouteLength / 80;
        if (d > limit) return double.NaN;
        HistSample? prev = null;
        foreach (var h in f.History)
        {
            if (h.Time > DisplayTime + 0.5) break;
            if (h.Dist >= d)
            {
                if (prev is not { } p) return h.Dist - d < f.RouteLength / 40 ? Math.Round(h.AltFt / 100) : double.NaN;
                var span = h.Dist - p.Dist;
                return Math.Round(Geo.Lerp(p.AltFt, h.AltFt, span <= 0 ? 0 : (d - p.Dist) / span) / 100);
            }
            prev = h;
        }
        if (prev is not { } last) return double.NaN;
        var rest = along - last.Dist;
        return Math.Round(Geo.Lerp(last.AltFt, nowAlt, rest <= 0 ? 1 : Geo.Clamp((d - last.Dist) / rest, 0, 1)) / 100);
    }

    /// <summary>Called when a point of the vertical profile is picked: locates it on the radar.</summary>
    public void ProfilePicked(int index)
    {
        if (SelectedId < 0 || !Engine.Archive.TryGetValue(SelectedId, out var f) || index < 0 || index >= ProfilePlanned.Count) return;
        var d = f.RouteLength * index / Math.Max(1, ProfilePlanned.Count - 1);
        var near = "-";
        var best = double.MaxValue;
        for (var i = 0; i < f.Route.Count; i++)
        {
            var gap = Math.Abs(f.CumDist[i] - d);
            if (gap >= best) continue;
            best = gap;
            near = f.Route[i].Name;
        }
        ProfileReadout = $"{d:0} NM · NEAR {near} · PLAN {Geo.Fl(f.PlannedAlt(d))} · {f.RouteLength - d:0} TO GO";
        IsSurfaceMode = false;
        FocusRequested?.Invoke(f.PointAt(d));
    }

    // ───────────────────────────── strips ─────────────────────────────

    public ObservableCollection<FlightStripViewModel> ArrivalStrips { get; } = new();
    public ObservableCollection<FlightStripViewModel> DepartureStrips { get; } = new();
    public ObservableCollection<FlightStripViewModel> TransitStrips { get; } = new();
    public ObservableCollection<FlightStripViewModel> CompletedStrips { get; } = new();

    public ObservableCollection<FlightStripViewModel> BayOf(StripBay bay) => bay switch
    {
        StripBay.Arrival => ArrivalStrips,
        StripBay.Departure => DepartureStrips,
        StripBay.Transit => TransitStrips,
        _ => CompletedStrips,
    };

    private void OnFlightAdded(Flight f)
    {
        var bay = f.Kind switch { FlightKind.Arrival => StripBay.Arrival, FlightKind.Departure => StripBay.Departure, _ => StripBay.Transit };
        var s = new FlightStripViewModel(f, bay);
        _strips[f.Id] = s;
        RefreshStrip(s);
        BayOf(bay).Add(s);
    }

    private void OnFlightRemoved(Flight f)
    {
        if (!_strips.TryGetValue(f.Id, out var s)) return;
        s.IsDone = true;
        RefreshStrip(s);
        if (s.Bay == StripBay.Completed) return;
        BayOf(s.Bay).Remove(s);
        s.Bay = StripBay.Completed;
        s.MarkerBrush = Ink.BayDone;
        CompletedStrips.Insert(0, s);
        while (CompletedStrips.Count > 40)
        {
            var last = CompletedStrips[^1];
            CompletedStrips.RemoveAt(CompletedStrips.Count - 1);
            _strips.Remove(last.Id);
        }
    }

    /// <summary>Moves a strip to a bay at the given position. Used by drag and drop on the strip board.</summary>
    public void MoveStrip(FlightStripViewModel s, StripBay bay, int index)
    {
        var from = BayOf(s.Bay);
        var to = BayOf(bay);
        var old = from.IndexOf(s);
        if (old < 0) return;
        if (from == to)
        {
            if (index > old) index--;
            index = Math.Clamp(index, 0, from.Count - 1);
            if (index != old) from.Move(old, index);
            return;
        }
        from.RemoveAt(old);
        s.Bay = bay;
        to.Insert(Math.Clamp(index, 0, to.Count), s);
        RefreshStrip(s);
    }

    private void RefreshStrip(FlightStripViewModel s)
    {
        var f = s.Flight;
        var time = Engine.Time;
        s.Level = Geo.Fl(f.CruiseAlt);
        if (s.IsDone)
        {
            s.Status = f.Phase == FlightPhase.Landed ? "LND" : "XFR";
            s.Cleared = "";
            s.Fix = f.Route.Count > 0 ? f.Route[^1].Name : "";
            if (s.Note.Length == 0 || !s.Note.StartsWith("ld", StringComparison.Ordinal) && !s.Note.StartsWith("xfer", StringComparison.Ordinal))
            {
                var at = SimEngine.Hm(Engine.Clock).Replace(":", "");
                s.Eta = at;
                s.Note = f.Phase == FlightPhase.Landed ? $"ld {f.Runway} {at}" : $"xfer {at}";
            }
            s.MarkerBrush = Ink.Bay(s.Bay);
            return;
        }

        var cleared = f.ClearedAlt(time);
        s.Cleared = Math.Abs(cleared - f.AltFt) > 400 ? Geo.Fl(cleared) : "";
        s.Fix = f.NextFix;
        var eta = time + f.Remaining / Math.Max(120, f.Gs) * 3600 + Math.Max(0, f.HoldUntil - time);
        s.Eta = SimEngine.Hm(Engine.ClockAt(eta)).Replace(":", "");
        s.Status = f.IsHolding(time) ? "HLD" : f.Phase switch
        {
            FlightPhase.Departure => "DEP",
            FlightPhase.Climb => "CLB",
            FlightPhase.Descent => "DES",
            FlightPhase.Approach => "APP",
            FlightPhase.Holding => "HLD",
            _ => f.Vs > 300 ? "CLB" : f.Vs < -300 ? "DES" : "CRZ",
        };
        s.Note = f.Alert != AlertLevel.None ? "tfc!"
            : f.IsHolding(time) ? $"hold {f.HoldFix}"
            : f.Deviating ? "wx dev"
            : f.Phase == FlightPhase.Approach ? $"rwy {f.Runway}"
            : f.Phase == FlightPhase.Departure ? $"dep {f.Runway}"
            : "";
        s.MarkerBrush = f.Alert switch { AlertLevel.Red => Ink.Red, AlertLevel.Amber => Ink.Amber, _ => Ink.Bay(s.Bay) };
    }

    // ───────────────────────────── events ─────────────────────────────

    public ObservableCollection<EventViewModel> Events { get; } = new();

    private void AddEvent(SimEvent e)
    {
        Events.Insert(0, new EventViewModel(e, SelectAndFocus));
        while (Events.Count > 140) Events.RemoveAt(Events.Count - 1);
    }

    // ───────────────────────────── sectors and inspection ─────────────────────────────

    [ObservableProperty] public partial IReadOnlyList<ChartPoint> SectorLoad { get; set; } = Array.Empty<ChartPoint>();
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> SectorCapacity { get; set; } = Array.Empty<ChartPoint>();
    [ObservableProperty] public partial string SectorSummary { get; set; } = "";
    [ObservableProperty] public partial bool HasInspect { get; set; }
    [ObservableProperty] public partial string InspectTitle { get; set; } = "";
    [ObservableProperty] public partial string InspectText { get; set; } = "";

    public Sector? InspectedSector { get; private set; }
    public ControlZone? InspectedZone { get; private set; }

    public void Inspect(Vec2 p)
    {
        InspectedZone = _world.ZoneAt(p);
        InspectedSector = _world.SectorAt(p);
        HasInspect = InspectedSector != null || InspectedZone != null;
        RefreshInspect();
    }

    [RelayCommand]
    private void ClearInspect()
    {
        InspectedSector = null;
        InspectedZone = null;
        HasInspect = false;
    }

    private void RefreshInspect()
    {
        if (!HasInspect) return;
        var lines = new List<string>();
        if (InspectedSector is { } s)
        {
            InspectTitle = $"SECTOR {s.Code} · {s.Name}";
            lines.Add($"LEVELS    FL{s.FloorFl}-FL{s.CeilFl}");
            lines.Add($"FREQ      {s.Freq}");
            lines.Add($"TRAFFIC   {CountIn(s):00} / {s.Capacity}");
        }
        else InspectTitle = "CONTROLLED AIRSPACE";
        if (InspectedZone is { } z)
        {
            lines.Add($"ZONE      {z.Name}");
            lines.Add($"LIMITS    {z.Limits}");
            lines.Add($"FREQ      {z.Freq}");
        }
        InspectText = string.Join("\n", lines);
    }

    private int CountIn(Sector s)
    {
        var n = 0;
        foreach (var t in _current)
            if (s.Contains(t.Pos)) n++;
        return n;
    }

    private void RefreshSectors()
    {
        var load = new List<ChartPoint>();
        var cap = new List<ChartPoint>();
        var busiest = "";
        var worst = -1.0;
        foreach (var s in _world.Sectors)
        {
            var n = CountIn(s);
            load.Add(new ChartPoint(s.Code, n));
            cap.Add(new ChartPoint(s.Code, s.Capacity));
            var ratio = (double)n / Math.Max(1, s.Capacity);
            if (ratio > worst) { worst = ratio; busiest = $"{s.Name} {s.Code} AT {ratio * 100:0}% OF DECLARED CAPACITY"; }
        }
        SectorLoad = load;
        SectorCapacity = cap;
        SectorSummary = $"BUSIEST · {busiest}";
    }

    // ───────────────────────────── weather ─────────────────────────────

    public ObservableCollection<FieldViewModel> WxSummary { get; } = new();

    [ObservableProperty] public partial bool ShowPrecip { get; set; } = true;
    [ObservableProperty] public partial bool ShowStorms { get; set; } = true;
    [ObservableProperty] public partial bool ShowWind { get; set; } = true;
    [ObservableProperty] public partial double WxOpacityPct { get; set; } = 70;
    [ObservableProperty] public partial double WxOffsetMin { get; set; }
    [ObservableProperty] public partial string WxTimeText { get; set; } = "";
    [ObservableProperty] public partial string HubReport { get; set; } = "";

    public double WxOpacity => WxOpacityPct / 100;
    public double WeatherTime => DisplayTime + WxOffsetMin * 60;

    partial void OnWxOffsetMinChanged(double value) => RefreshWeather();

    [RelayCommand]
    private void WxNow() => WxOffsetMin = 0;

    private void RefreshWeather()
    {
        var t = WeatherTime;
        var clock = Engine.ClockAt(t);
        var off = Math.Round(WxOffsetMin);
        WxTimeText = off == 0 ? $"{SimEngine.Hm(clock)} · CURRENT"
            : off > 0 ? $"{SimEngine.Hm(clock)} · PROJECTED +{off:0} MIN"
            : $"{SimEngine.Hm(clock)} · HISTORICAL {off:0} MIN";
        var (storms, rain, top, cover) = Engine.Weather.Summary(t);
        WxSummary[0].Value = $"{Engine.Weather.WindFrom:000}° / {Engine.Weather.WindKt:0} KT";
        WxSummary[1].Value = storms.ToString("00");
        WxSummary[2].Value = rain.ToString("00");
        WxSummary[3].Value = top > 0 ? $"FL{top}" : "-";
        WxSummary[4].Value = $"{cover:0} %";
        HubReport = Engine.Weather.Report(_world.Hub, t, clock);
    }

    // ───────────────────────────── display settings ─────────────────────────────

    public ObservableCollection<ChoiceViewModel> Tools { get; }
    public ObservableCollection<ChoiceViewModel> Densities { get; }
    public ObservableCollection<ChoiceViewModel> RingSpacings { get; }
    public ObservableCollection<ChoiceViewModel> Units { get; }
    public ObservableCollection<ChoiceViewModel> VectorTimes { get; }

    [ObservableProperty] public partial bool ShowCoast { get; set; } = true;
    [ObservableProperty] public partial bool ShowWater { get; set; } = true;
    [ObservableProperty] public partial bool ShowAirports { get; set; } = true;
    [ObservableProperty] public partial bool ShowFixes { get; set; } = true;
    [ObservableProperty] public partial bool ShowAirways { get; set; } = true;
    [ObservableProperty] public partial bool ShowSectors { get; set; } = true;
    [ObservableProperty] public partial bool ShowZones { get; set; } = true;
    [ObservableProperty] public partial bool ShowRings { get; set; } = true;
    [ObservableProperty] public partial bool ShowGrid { get; set; } = true;
    [ObservableProperty] public partial bool ShowCompass { get; set; } = true;
    [ObservableProperty] public partial bool ShowVectors { get; set; } = true;
    [ObservableProperty] public partial bool ShowProjected { get; set; }
    [ObservableProperty] public partial bool ShowAllRoutes { get; set; }
    [ObservableProperty] public partial double TrailDots { get; set; } = 6;
    [ObservableProperty] public partial double BrightnessPct { get; set; } = 100;

    public RadarTool Tool { get; private set; } = RadarTool.Select;
    public int LabelDensity { get; private set; } = 2;
    public int RingSpacing { get; private set; } = 50;
    public bool UseKm { get; private set; }
    public int VectorMinutes { get; private set; } = 1;
    public int TrailLength => (int)Math.Round(TrailDots);
    public double Brightness => BrightnessPct / 100;

    private void SetTool(RadarTool tool)
    {
        Tool = tool;
        Activate(Tools, (int)tool);
    }

    private void SetDensity(int d)
    {
        LabelDensity = d;
        Activate(Densities, d);
    }

    private void SetRings(int index, int spacing)
    {
        RingSpacing = spacing;
        Activate(RingSpacings, index);
    }

    private void SetUnits(bool km)
    {
        UseKm = km;
        Activate(Units, km ? 1 : 0);
    }

    private void SetVector(int index, int minutes)
    {
        VectorMinutes = minutes;
        Activate(VectorTimes, index);
    }

    // ───────────────────────────── panel layout ─────────────────────────────

    public ObservableCollection<ChoiceViewModel> LeftTabs { get; }
    public ObservableCollection<ChoiceViewModel> AnalysisTabs { get; }

    [ObservableProperty] public partial int LeftTab { get; set; }
    [ObservableProperty] public partial int AnalysisTab { get; set; }
    [ObservableProperty] public partial bool IsLeftOpen { get; set; } = true;
    [ObservableProperty] public partial bool IsStripsOpen { get; set; } = true;
    [ObservableProperty] public partial bool IsAnalysisOpen { get; set; } = true;
    [ObservableProperty] public partial double AnalysisHeight { get; set; } = 208;

    public bool IsNarrow { get; private set; }
    public bool IsFlightTab => LeftTab == 0;
    public bool IsDisplayTab => LeftTab == 1;
    public bool IsWeatherTab => LeftTab == 2;
    public bool IsProfileTab => AnalysisTab == 0;
    public bool IsSectorsTab => AnalysisTab == 1;
    public bool IsEventsTab => AnalysisTab == 2;

    partial void OnLeftTabChanged(int value)
    {
        Activate(LeftTabs, value);
        OnPropertyChanged(nameof(IsFlightTab));
        OnPropertyChanged(nameof(IsDisplayTab));
        OnPropertyChanged(nameof(IsWeatherTab));
    }

    partial void OnAnalysisTabChanged(int value)
    {
        Activate(AnalysisTabs, value);
        OnPropertyChanged(nameof(IsProfileTab));
        OnPropertyChanged(nameof(IsSectorsTab));
        OnPropertyChanged(nameof(IsEventsTab));
    }

    /// <summary>Told by the view when the layout crosses the narrow breakpoint. Narrow shows one sheet at a time.</summary>
    private int _sizeClass = 2;

    /// <summary>
    /// Fits the panels to the width of the view: every panel on a wide screen, one side panel at a time on a
    /// medium one, and the radar alone on a phone, with the panels opened from the top bar.
    /// </summary>
    public void SetWidth(double width)
    {
        var cls = width < 1000 ? 0 : width < 1320 ? 1 : 2;
        if (cls == _sizeClass) return;
        _sizeClass = cls;
        IsNarrow = cls == 0;
        IsLeftOpen = cls == 2;
        IsStripsOpen = cls >= 1;
        IsAnalysisOpen = cls >= 1;
        // A phone-sized radar has no room for three-line data blocks.
        SetDensity(cls == 0 ? 1 : 2);
    }

    [RelayCommand]
    private void ToggleLeft()
    {
        IsLeftOpen = !IsLeftOpen;
        if (IsNarrow && IsLeftOpen) IsStripsOpen = IsAnalysisOpen = false;
        else if (_sizeClass == 1 && IsLeftOpen) IsStripsOpen = false;
    }

    [RelayCommand]
    private void ToggleStrips()
    {
        IsStripsOpen = !IsStripsOpen;
        if (IsNarrow && IsStripsOpen) IsLeftOpen = IsAnalysisOpen = false;
        else if (_sizeClass == 1 && IsStripsOpen) IsLeftOpen = false;
    }

    [RelayCommand]
    private void ToggleAnalysis()
    {
        IsAnalysisOpen = !IsAnalysisOpen;
        if (IsNarrow && IsAnalysisOpen) IsLeftOpen = IsStripsOpen = false;
    }

    // ───────────────────────────── periodic refresh ─────────────────────────────

    private void RefreshFast()
    {
        FillTracks(_current);
        ClockText = SimEngine.Hms(Engine.ClockAt(DisplayTime));

        PlaybackMin = Engine.HistoryStart;
        PlaybackMax = Math.Max(Engine.Time, PlaybackMin + 1);
        if (Math.Abs(_playbackValue - DisplayTime) > 0.01)
        {
            _playbackValue = DisplayTime;
            OnPropertyChanged(nameof(PlaybackValue));
        }
        var back = TimeSpan.FromSeconds(Math.Max(0, Engine.Time - DisplayTime));
        PlaybackText = IsPlayback ? $"REPLAY -{(int)back.TotalMinutes:00}:{back.Seconds:00}" : "TIMELINE";
        var span = TimeSpan.FromSeconds(Math.Max(0, Engine.Time - Engine.HistoryStart));
        HistoryText = $"{(int)span.TotalMinutes:00}:{span.Seconds:00} RECORDED";

        RefreshDetail();
        RefreshPins();
    }

    private void RefreshSlow()
    {
        if (!IsPlayback)
            foreach (var s in _strips.Values)
                if (!s.IsDone) RefreshStrip(s);

        int red = 0, amber = 0;
        foreach (var t in _current)
        {
            if (t.Alert == AlertLevel.Red) red++;
            else if (t.Alert == AlertLevel.Amber) amber++;
        }
        TrafficText = $"TFC {_current.Count:00} · HANDLED {Engine.HandledCount:00}";
        AlertText = red > 0 ? $"STCA {red:00}" + (amber > 0 ? $" · MTCD {amber:00}" : "") : amber > 0 ? $"MTCD {amber:00}" : "NO ALERTS";
        AlertBrush = red > 0 ? Ink.Red : amber > 0 ? Ink.Amber : Ink.Slate;

        RefreshSectors();
        RefreshInspect();
        RefreshWeather();
        RefreshCharts(false);
    }
}
