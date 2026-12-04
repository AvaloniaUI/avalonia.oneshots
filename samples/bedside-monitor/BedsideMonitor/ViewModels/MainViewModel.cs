using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Avalonia.Media;
using BedsideMonitor.Controls;
using BedsideMonitor.Services;
using BedsideMonitor.Simulation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BedsideMonitor.ViewModels;

public sealed record LimitRow(string Label, string Range, string Critical, IBrush Brush);

public partial class MainViewModel : ViewModelBase
{
    private const int FreezeSeconds = 120;
    private const double AudioPauseSeconds = 120;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly AlarmManager _alarms = new();
    private readonly VitalsEngine _engine;
    private readonly DateTime _monitoringStart;

    private bool _fast = true, _slow = true;
    private double _lastQuarter = -1;
    private long _seconds;

    public MainViewModel()
    {
        var rng = new Random();
        var now = DateTime.Now;
        var seeded = 134 * 60 + rng.Next(0, 55);
        _monitoringStart = now.AddSeconds(-seeded);
        var history = HistorySeeder.Build(_monitoringStart, seeded, _alarms, rng);
        _engine = new VitalsEngine(now, history);

        // ---- fictional patient ------------------------------------------------
        string[] surnames = ["HALVORSEN", "LINDQVIST", "MARCHETTI", "ABERNATHY", "OKAFOR-REYES", "DRUMMOND", "VALCOURT", "ISHIKAWA-BELL"];
        string[] given = ["MIRA", "TOBIAS", "ELOISE", "CASPIAN", "INGRID", "RAFAEL", "JUNO", "EAMON"];
        BedNumber = rng.Next(1, 13).ToString("00", Inv);
        UnitName = "ICU-" + "ABC"[rng.Next(3)];
        PatientName = $"{surnames[rng.Next(surnames.Length)]}, {given[rng.Next(given.Length)]}";
        PatientDetail = $"SIM-{rng.Next(10000, 99999)}   {rng.Next(34, 82)} y   {rng.Next(54, 96)} kg   FICTIONAL PATIENT";

        // ---- channels -----------------------------------------------------------
        Ecg = new ChannelViewModel(this, "ecg", "ECG", VitalParam.Hr, Palette.Ecg, 1.55, 0)
        {
            NumericLabel = "HR", Unit = "bpm",
            LimitHigh = AlarmManager.HrHigh.ToString(Inv), LimitLow = AlarmManager.HrLow.ToString(Inv)
        };
        Spo2 = new ChannelViewModel(this, "spo2", "PLETH", VitalParam.Spo2, Palette.Spo2, 1.0, 1)
        {
            NumericLabel = "SpO2", Unit = "%",
            LimitHigh = "100", LimitLow = AlarmManager.Spo2Low.ToString(Inv)
        };
        Art = new ChannelViewModel(this, "art", "ART", VitalParam.Art, Palette.Art, 1.05, 2)
        {
            NumericLabel = "ART", Unit = "mmHg",
            LimitHigh = AlarmManager.SysHigh.ToString(Inv), LimitLow = AlarmManager.SysLow.ToString(Inv)
        };
        Resp = new ChannelViewModel(this, "resp", "RESP", VitalParam.Resp, Palette.Resp, 0.85, 3)
        {
            NumericLabel = "RR", Unit = "/min",
            LimitHigh = AlarmManager.RrHigh.ToString(Inv), LimitLow = AlarmManager.RrLow.ToString(Inv)
        };
        Temp = new ChannelViewModel(this, "temp", "TEMP", VitalParam.Temp, Palette.Temp, 0.62, 4)
        {
            NumericLabel = "TEMP", Unit = "°C",
            LimitHigh = AlarmManager.TempHigh.ToString("0.0", Inv), LimitLow = AlarmManager.TempLow.ToString("0.0", Inv)
        };
        Channels = [Ecg, Spo2, Art, Resp, Temp];

        Spo2.Traces = [new WaveTrace(_engine.Pleth, "PLETH", -0.12, 1.12, WaveScale.None, "0.00")];
        Art.Traces = [new WaveTrace(_engine.Art, "ART", 30, 180, WaveScale.Pressure, "0' mmHg'")];
        Resp.Traces = [new WaveTrace(_engine.Resp, "RESP", -0.15, 1.3, WaveScale.None, "0.00")];

        // ---- waveform options -----------------------------------------------------
        SpeedOptions =
        [
            new OptionViewModel("12.5", SelectSpeed) { Value = 12.5 },
            new OptionViewModel("25", SelectSpeed) { Value = 25, IsActive = true },
            new OptionViewModel("50", SelectSpeed) { Value = 50 }
        ];
        GainOptions =
        [
            new OptionViewModel("x0.5", SelectGain) { Value = 0.5 },
            new OptionViewModel("x1", SelectGain) { Value = 1, IsActive = true },
            new OptionViewModel("x2", SelectGain) { Value = 2 }
        ];
        LeadOptions =
        [
            new OptionViewModel("I", ToggleLead),
            new OptionViewModel("II", ToggleLead) { IsActive = true },
            new OptionViewModel("III", ToggleLead),
            new OptionViewModel("V1", ToggleLead) { IsActive = true }
        ];
        RangeOptions =
        [
            new OptionViewModel("5 MIN", SelectRange) { Value = 5 },
            new OptionViewModel("15 MIN", SelectRange) { Value = 15 },
            new OptionViewModel("30 MIN", SelectRange) { Value = 30, IsActive = true },
            new OptionViewModel("1 H", SelectRange) { Value = 60 },
            new OptionViewModel("2 H", SelectRange) { Value = 120 }
        ];
        RebuildEcgTraces();
        ApplySweep();

        // ---- scenarios ----------------------------------------------------------------
        Scenarios = Scenario.All.Select(s => new ScenarioViewModel(s)).ToList();
        Scenarios[0].IsActive = true;

        Limits =
        [
            new LimitRow("HR", $"{AlarmManager.HrLow} - {AlarmManager.HrHigh} bpm",
                $"< {AlarmManager.HrLowCritical}   > {AlarmManager.HrHighCritical}", Ecg.Brush),
            new LimitRow("SpO2", $">= {AlarmManager.Spo2Low} %", $"< {AlarmManager.Spo2LowCritical}", Spo2.Brush),
            new LimitRow("ART SYS", $"{AlarmManager.SysLow} - {AlarmManager.SysHigh} mmHg",
                $"< {AlarmManager.SysLowCritical}   > {AlarmManager.SysHighCritical}", Art.Brush),
            new LimitRow("ART MAP", "", $"< {AlarmManager.MapLowCritical}", Art.Brush),
            new LimitRow("RR", $"{AlarmManager.RrLow} - {AlarmManager.RrHigh} /min",
                $"< {AlarmManager.RrLow}   > {AlarmManager.RrHighCritical}", Resp.Brush),
            new LimitRow("TEMP", $"{AlarmManager.TempLow.ToString("0.0", Inv)} - {AlarmManager.TempHigh.ToString("0.0", Inv)} °C",
                "", Temp.Brush)
        ];

        // ---- trends ---------------------------------------------------------------------
        _hrRow = new TrendRowViewModel("HR", "bpm", Palette.Ecg, 30, 180, 30) { Root = this };
        _spo2Row = new TrendRowViewModel("SpO2", "%", Palette.Spo2, 80, 100, 5) { Root = this };
        _artRow = new TrendRowViewModel("ART", "mmHg", Palette.Art, 40, 200, 40) { Root = this };
        _rrRow = new TrendRowViewModel("RR", "/min", Palette.Resp, 0, 40, 10) { Root = this };
        _tempRow = new TrendRowViewModel("TEMP", "°C", Palette.Temp, 35, 40, 1) { IsLast = true, Root = this };
        TrendRows = [_hrRow, _spo2Row, _artRow, _rrRow, _tempRow];

        // ---- alarm history ----------------------------------------------------------------
        foreach (var entry in _alarms.Entries)
            LogItems.Insert(0, new LogItemViewModel(entry));
        _alarms.Logged += entry =>
        {
            LogItems.Insert(0, new LogItemViewModel(entry));
            while (LogItems.Count > 400) LogItems.RemoveAt(LogItems.Count - 1);
        };

        _engine.SecondElapsed += OnSecond;

        UpdateNumerics();
        UpdateHeader();
        UpdateSparks(false);
        UpdateAlarmVisuals();
        TempTrend = Sample(60, 120, s => s.Temp);
        RefreshTrends();
        UpdateAudioText();
    }

    public VitalsEngine Engine => _engine;

    // ======================================================================
    // Header
    // ======================================================================
    public string BedNumber { get; }
    public string UnitName { get; }
    public string PatientName { get; }
    public string PatientDetail { get; }

    [ObservableProperty] public partial string ClockText { get; set; } = "";
    [ObservableProperty] public partial string DateText { get; set; } = "";
    [ObservableProperty] public partial string DurationText { get; set; } = "";
    [ObservableProperty] public partial string ConnectionText { get; set; } = "LINK OK";
    [ObservableProperty] public partial IBrush ConnectionBrush { get; set; } = Palette.Ok;

    private void UpdateHeader()
    {
        var now = _engine.Now;
        ClockText = now.ToString("HH:mm:ss", Inv);
        DateText = now.ToString("dd MMM yyyy", Inv).ToUpperInvariant();
        var d = now - _monitoringStart;
        DurationText = $"{(int)d.TotalHours:00}:{d.Minutes:00}:{d.Seconds:00}";

        var fault = _alarms.Conditions.Any(c => c.Active && c.Priority == AlarmPriority.Technical);
        ConnectionText = fault ? "SENSOR FAULT" : "LINK OK";
        ConnectionBrush = fault ? Palette.AlarmTechnicalBrush : Palette.Ok;
    }

    // ======================================================================
    // Channels
    // ======================================================================
    public ChannelViewModel Ecg { get; }
    public ChannelViewModel Spo2 { get; }
    public ChannelViewModel Art { get; }
    public ChannelViewModel Resp { get; }
    public ChannelViewModel Temp { get; }

    /// <summary>All channels in display order.</summary>
    public ObservableCollection<ChannelViewModel> Channels { get; }

    public ObservableCollection<ChannelViewModel> HiddenChannels { get; } = [];

    [ObservableProperty] public partial bool HasHidden { get; set; }
    [ObservableProperty] public partial bool AllHidden { get; set; }
    [ObservableProperty] public partial IReadOnlyList<double> TempTrend { get; set; } = [];

    public void ToggleExpand(ChannelViewModel channel)
    {
        var expand = !channel.IsExpanded;
        foreach (var c in Channels) c.IsExpanded = false;
        channel.IsExpanded = expand;
        if (expand && !channel.IsShown) ToggleShown(channel);
    }

    public void Move(ChannelViewModel channel, int delta)
    {
        var index = Channels.IndexOf(channel);
        var target = index + delta;
        // Step over hidden neighbours so a move is always visible on the display.
        while (channel.IsShown && target >= 0 && target < Channels.Count && !Channels[target].IsShown)
            target += delta;
        if (target < 0 || target >= Channels.Count) return;
        Channels.Move(index, target);
        for (var i = 0; i < Channels.Count; i++) Channels[i].Order = i;
    }

    public void ToggleShown(ChannelViewModel channel)
    {
        channel.IsShown = !channel.IsShown;
        if (!channel.IsShown) channel.IsExpanded = false;
        HiddenChannels.Clear();
        foreach (var c in Channels.Where(c => !c.IsShown)) HiddenChannels.Add(c);
        HasHidden = HiddenChannels.Count > 0;
        AllHidden = HiddenChannels.Count == Channels.Count;
    }

    private void UpdateNumerics()
    {
        var s = _engine.Current;
        Ecg.Value1 = s.Hr.ToString(Inv);
        Ecg.Detail = _engine.RhythmLabel;
        Ecg.StatusText = s.V1LeadOff && LeadOptions[3].IsActive ? "LEAD V1 OFF" : "";

        Spo2.Value1 = s.Spo2Valid ? s.Spo2.ToString(Inv) : "--";
        Spo2.Value2 = s.Spo2Valid ? s.Hr.ToString(Inv) : "--";
        Spo2.Value3 = s.Spo2Valid ? _engine.PerfusionIndex.ToString("0.0", Inv) : "--";
        Spo2.StatusText = s.Spo2Valid ? "" : "SENSOR OFF";

        Art.Value1 = s.Sys.ToString(Inv);
        Art.Value2 = s.Dia.ToString(Inv);
        Art.Value3 = s.Map.ToString(Inv);

        Resp.Value1 = s.Rr.ToString(Inv);
        Temp.Value1 = s.Temp.ToString("0.0", Inv);
    }

    private void UpdateSparks(bool animate)
    {
        Ecg.SetSparkTarget(Sample(10, 72, s => s.Hr), animate);
        Spo2.SetSparkTarget(Sample(10, 72, s => s.Spo2Valid ? s.Spo2 : double.NaN), animate);
        Art.SetSparkTarget(Sample(10, 72, s => s.Map), animate);
        Resp.SetSparkTarget(Sample(10, 72, s => s.Rr), animate);
        Temp.SetSparkTarget(Sample(10, 72, s => s.Temp), animate);
    }

    /// <summary>The last <paramref name="minutes"/> of history, averaged into evenly spaced points.</summary>
    private double[] Sample(int minutes, int points, Func<VitalSnapshot, double> select)
    {
        var h = _engine.History;
        var n = h.Count;
        var result = new double[points];
        if (n == 0) return result;
        var i0 = Math.Max(0, n - minutes * 60);
        var last = double.NaN;
        for (var p = 0; p < points; p++)
        {
            var from = i0 + (int)((long)p * (n - i0) / points);
            var to = Math.Max(from + 1, i0 + (int)((long)(p + 1) * (n - i0) / points));
            double sum = 0;
            var count = 0;
            for (var i = from; i < to && i < n; i++)
            {
                var v = select(h[i]);
                if (double.IsNaN(v)) continue;
                sum += v;
                count++;
            }

            if (count > 0) last = sum / count;
            result[p] = last;
        }

        // Leading gaps (sensor was off at the start of the window) take the first real value.
        var firstReal = result.FirstOrDefault(v => !double.IsNaN(v));
        for (var p = 0; p < points; p++)
            if (double.IsNaN(result[p]))
                result[p] = double.IsNaN(firstReal) ? 0 : firstReal;
        return result;
    }

    // ======================================================================
    // Waveform configuration
    // ======================================================================
    public IReadOnlyList<OptionViewModel> SpeedOptions { get; }
    public IReadOnlyList<OptionViewModel> GainOptions { get; }
    public IReadOnlyList<OptionViewModel> LeadOptions { get; }

    [ObservableProperty] public partial double SweepSpeed { get; set; } = 25;
    [ObservableProperty] public partial double EcgGain { get; set; } = 1;
    [ObservableProperty] public partial bool ShowGrid { get; set; } = true;

    private void SelectSpeed(OptionViewModel option)
    {
        foreach (var o in SpeedOptions) o.IsActive = ReferenceEquals(o, option);
        SweepSpeed = option.Value;
        ApplySweep();
    }

    private void SelectGain(OptionViewModel option)
    {
        foreach (var o in GainOptions) o.IsActive = ReferenceEquals(o, option);
        EcgGain = option.Value;
        ApplySweep();
    }

    private void ToggleLead(OptionViewModel option)
    {
        // At least one lead always stays on screen.
        if (option.IsActive && LeadOptions.Count(o => o.IsActive) == 1) return;
        option.IsActive = !option.IsActive;
        RebuildEcgTraces();
        UpdateNumerics();
    }

    [RelayCommand]
    private void ToggleGrid() => ShowGrid = !ShowGrid;

    private void RebuildEcgTraces()
    {
        var traces = new List<WaveTrace>();
        if (LeadOptions[0].IsActive) traces.Add(new WaveTrace(_engine.EcgI, "I", -0.5, 1.0, WaveScale.Millivolt, "0.00' mV'"));
        if (LeadOptions[1].IsActive) traces.Add(new WaveTrace(_engine.EcgII, "II", -0.6, 1.6, WaveScale.Millivolt, "0.00' mV'"));
        if (LeadOptions[2].IsActive) traces.Add(new WaveTrace(_engine.EcgIII, "III", -0.6, 1.0, WaveScale.Millivolt, "0.00' mV'"));
        if (LeadOptions[3].IsActive) traces.Add(new WaveTrace(_engine.EcgV1, "V1", -1.4, 0.7, WaveScale.Millivolt, "0.00' mV'"));
        Ecg.Traces = traces;
    }

    private void ApplySweep()
    {
        var speed = SweepSpeed;
        Ecg.Speed = Spo2.Speed = Art.Speed = speed;
        Resp.Speed = speed / 4;
        var text = speed.ToString("0.##", Inv) + " mm/s";
        Ecg.Subtitle = $"{text}   {(10 * EcgGain).ToString("0.##", Inv)} mm/mV";
        Spo2.Subtitle = text;
        Art.Subtitle = "mmHg   " + text;
        Resp.Subtitle = (speed / 4).ToString("0.##", Inv) + " mm/s";
        Temp.Subtitle = "LAST 60 MIN";
    }

    // ======================================================================
    // Panels and modes
    // ======================================================================
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAnyPanelOpen))]
    public partial bool IsSimPanelOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAnyPanelOpen))]
    public partial bool IsWaveConfigOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAnyPanelOpen))]
    public partial bool IsHistoryOpen { get; set; }

    public bool IsAnyPanelOpen => IsSimPanelOpen || IsWaveConfigOpen || IsHistoryOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLiveMode))]
    public partial bool IsTrendsMode { get; set; }

    public bool IsLiveMode => !IsTrendsMode;

    [RelayCommand]
    private void ToggleSimPanel() => Open(!IsSimPanelOpen, false, false);

    [RelayCommand]
    private void ToggleWaveConfig() => Open(false, !IsWaveConfigOpen, false);

    [RelayCommand]
    private void ToggleHistory() => Open(false, false, !IsHistoryOpen);

    [RelayCommand]
    private void ClosePanels() => Open(false, false, false);

    private void Open(bool sim, bool wave, bool history)
    {
        IsSimPanelOpen = sim;
        IsWaveConfigOpen = wave;
        IsHistoryOpen = history;
    }

    [RelayCommand]
    private void ToggleTrends()
    {
        if (!IsTrendsMode && IsFrozen) ToggleFreeze();
        IsTrendsMode = !IsTrendsMode;
        if (IsTrendsMode) RefreshTrends();
    }

    [RelayCommand]
    private void ToggleFullScreen() => Host.Services.ToggleFullScreen();

    // ======================================================================
    // Scenarios
    // ======================================================================
    public IReadOnlyList<ScenarioViewModel> Scenarios { get; }
    public IReadOnlyList<LimitRow> Limits { get; }

    [ObservableProperty] public partial double ScenarioPercent { get; set; } = 100;
    [ObservableProperty] public partial string ScenarioStatus { get; set; } = "STEADY STATE";
    [ObservableProperty] public partial string ScenarioName { get; set; } = Scenario.Stable.Name;

    [RelayCommand]
    private void SelectScenario(ScenarioViewModel? scenario)
    {
        if (scenario is null || ReferenceEquals(scenario.Scenario, _engine.Scenario)) return;
        foreach (var s in Scenarios) s.IsActive = ReferenceEquals(s, scenario);
        _engine.SetScenario(scenario.Scenario);
        ScenarioName = scenario.Name;
        _alarms.Log(_engine.Now, AlarmPriority.None, LogKind.Scenario, "SCENARIO  " + scenario.Name);
        UpdateScenarioProgress();
    }

    private void UpdateScenarioProgress()
    {
        var p = Math.Clamp(_engine.ScenarioProgress, 0, 1);
        ScenarioPercent = p * 100;
        ScenarioStatus = p >= 0.985 ? "STEADY STATE" : $"TRANSITION  {p * 100:0} %";
    }

    // ======================================================================
    // Alarms
    // ======================================================================
    public ObservableCollection<LogItemViewModel> LogItems { get; } = [];

    [ObservableProperty] public partial string AlarmText { get; set; } = "NO ACTIVE ALARMS";
    [ObservableProperty] public partial string AlarmDetail { get; set; } = "";
    [ObservableProperty] public partial string AlarmCountText { get; set; } = "";
    [ObservableProperty] public partial IBrush AlarmBackground { get; set; } = Palette.Black;
    [ObservableProperty] public partial IBrush AlarmForeground { get; set; } = Palette.Ok;
    [ObservableProperty] public partial bool HasAlarm { get; set; }
    [ObservableProperty] public partial bool HasUnacknowledged { get; set; }
    [ObservableProperty] public partial bool AckAttention { get; set; }

    private static readonly IBrush AckedBackground = new SolidColorBrush(Color.Parse("#141414")).ToImmutable();

    private void UpdateAlarmVisuals()
    {
        var top = _alarms.Top;
        var count = _alarms.ActiveCount;
        HasAlarm = top is not null;
        HasUnacknowledged = _alarms.AnyUnacknowledged;
        AckAttention = HasUnacknowledged && _slow;

        if (top is null)
        {
            AlarmText = "NO ACTIVE ALARMS";
            AlarmDetail = "ALL PARAMETERS INSIDE DEMONSTRATION LIMITS";
            AlarmCountText = "";
            AlarmBackground = Palette.Black;
            AlarmForeground = Palette.Ok;
        }
        else
        {
            AlarmText = top.Text;
            AlarmCountText = count > 1 ? $"+{count - 1} MORE" : "";
            if (top.Acknowledged)
            {
                AlarmDetail = "ACKNOWLEDGED";
                AlarmBackground = AckedBackground;
                AlarmForeground = Palette.BrushFor(top.Priority);
            }
            else
            {
                AlarmDetail = "SINCE " + top.Since.ToString("HH:mm:ss", Inv);
                switch (top.Priority)
                {
                    case AlarmPriority.High:
                        AlarmBackground = _fast ? Palette.AlarmHighBrush : Palette.AlarmHighDimBrush;
                        AlarmForeground = Palette.White;
                        break;
                    case AlarmPriority.Medium:
                        AlarmBackground = _slow ? Palette.AlarmMediumBrush : Palette.AlarmMediumDimBrush;
                        AlarmForeground = Palette.Black;
                        break;
                    default:
                        AlarmBackground = Palette.AlarmTechnicalBrush;
                        AlarmForeground = Palette.Black;
                        break;
                }
            }
        }

        foreach (var channel in Channels)
        {
            var level = _alarms.LevelFor(channel.Param);
            var pending = _alarms.UnacknowledgedFor(channel.Param);
            channel.IsInAlarm = level != AlarmPriority.None;
            channel.FrameBrush = Palette.BrushFor(level);
            channel.FrameOpacity = pending ? 1 : 0.4;
            channel.FrameVisible = level != AlarmPriority.None &&
                                   (!pending || level == AlarmPriority.Technical ||
                                    (level == AlarmPriority.High ? _fast : _slow));
        }
    }

    [RelayCommand]
    private void Acknowledge()
    {
        if (_alarms.Acknowledge(_engine.Now) > 0) UpdateAlarmVisuals();
    }

    [RelayCommand]
    private void MarkEvent()
    {
        var s = _engine.Current;
        var spo2 = s.Spo2Valid ? s.Spo2.ToString(Inv) : "--";
        _alarms.Log(_engine.Now, AlarmPriority.None, LogKind.Mark,
            $"EVENT MARKED  HR {s.Hr}  SpO2 {spo2}  ART {s.Sys}/{s.Dia}  RR {s.Rr}");
        if (IsTrendsMode) RefreshTrends();
    }

    // ---- audio ------------------------------------------------------------------
    private double _audioPausedUntil = -1;
    private double _lastToneAt = -100;
    private AlarmPriority _lastTonePriority;
    private double _sounderUntil = -1;

    [ObservableProperty] public partial bool IsAudioPaused { get; set; }
    [ObservableProperty] public partial string AudioStateText { get; set; } = "AUDIO ON";
    [ObservableProperty] public partial string SilenceCountdown { get; set; } = "";
    [ObservableProperty] public partial string AudioButtonText { get; set; } = "AUDIO PAUSE";
    [ObservableProperty] public partial string AudioButtonShort { get; set; } = "AUDIO";
    [ObservableProperty] public partial bool IsSounding { get; set; }

    public bool HasAudio => Host.Services.HasAudio;

    [RelayCommand]
    private void ToggleAudioPause()
    {
        if (IsAudioPaused)
        {
            _audioPausedUntil = -1;
            IsAudioPaused = false;
            _alarms.Log(_engine.Now, AlarmPriority.None, LogKind.Audio, "AUDIO PAUSE CANCELLED");
        }
        else
        {
            _audioPausedUntil = _engine.Time + AudioPauseSeconds;
            IsAudioPaused = true;
            _alarms.Log(_engine.Now, AlarmPriority.None, LogKind.Audio, "AUDIO PAUSED  2 MIN");
        }

        UpdateAudioText();
    }

    private void UpdateAudio(double t)
    {
        if (IsAudioPaused && t >= _audioPausedUntil)
        {
            IsAudioPaused = false;
            _alarms.Log(_engine.Now, AlarmPriority.None, LogKind.Audio, "AUDIO PAUSE ENDED");
            UpdateAudioText();
        }

        var priority = IsAudioPaused ? AlarmPriority.None : _alarms.TopUnacknowledgedPriority;
        if (priority != AlarmPriority.None)
        {
            var interval = priority switch
            {
                AlarmPriority.High => 2.6,
                AlarmPriority.Medium => 5.5,
                _ => 14.0
            };
            if (priority > _lastTonePriority || t - _lastToneAt >= interval)
            {
                Host.Services.PlayAlarmTone((int)priority);
                _lastToneAt = t;
                _sounderUntil = t + (priority == AlarmPriority.High ? 1.3 : 0.8);
            }
        }

        _lastTonePriority = priority;
        IsSounding = t < _sounderUntil;
    }

    private void UpdateAudioText()
    {
        if (IsAudioPaused)
        {
            var left = Math.Max(0, (int)Math.Ceiling(_audioPausedUntil - _engine.Time));
            SilenceCountdown = $"{left / 60:00}:{left % 60:00}";
            AudioStateText = "AUDIO PAUSED";
            AudioButtonText = "RESUME " + SilenceCountdown;
            AudioButtonShort = SilenceCountdown;
        }
        else
        {
            SilenceCountdown = "";
            AudioStateText = HasAudio ? "AUDIO ON" : "AUDIO ON (VISUAL)";
            AudioButtonText = "AUDIO PAUSE";
            AudioButtonShort = "AUDIO";
        }
    }

    // ======================================================================
    // Freeze-frame
    // ======================================================================
    private DateTime _frozenAt;

    [ObservableProperty] public partial bool IsFrozen { get; set; }
    [ObservableProperty] public partial double FreezeOffset { get; set; }
    [ObservableProperty] public partial string FreezeTimeText { get; set; } = "";
    [ObservableProperty] public partial string FreezeCursorText { get; set; } = "";

    [RelayCommand]
    private void ToggleFreeze()
    {
        if (IsFrozen)
        {
            IsFrozen = false;
            foreach (var b in _engine.AllBuffers) b.Unfreeze();
            return;
        }

        IsTrendsMode = false;
        foreach (var b in _engine.AllBuffers) b.Freeze(VitalsEngine.Fs * FreezeSeconds);
        _frozenAt = _engine.Now;
        FreezeTimeText = _frozenAt.ToString("HH:mm:ss", Inv);
        FreezeOffset = 0;
        UpdateFreezeText();
        IsFrozen = true;
    }

    [RelayCommand]
    private void FreezeStep(string? seconds)
    {
        if (!IsFrozen || !double.TryParse(seconds, NumberStyles.Float, Inv, out var step)) return;
        var available = Math.Min(FreezeSeconds, _engine.EcgII.Frozen is { } f ? (f.End - f.First - 1) / (double)VitalsEngine.Fs : 0);
        FreezeOffset = Math.Clamp(FreezeOffset + step, 0, available);
    }

    partial void OnFreezeOffsetChanged(double value) => UpdateFreezeText();

    private void UpdateFreezeText()
    {
        var at = _frozenAt.AddSeconds(-FreezeOffset);
        var back = FreezeOffset < 0.05 ? "0.0" : "-" + FreezeOffset.ToString("0.0", Inv);
        FreezeCursorText = $"{at.ToString("HH:mm:ss.f", Inv)}   {back} s";
    }

    // ======================================================================
    // Historical trends
    // ======================================================================
    private readonly TrendRowViewModel _hrRow, _spo2Row, _artRow, _rrRow, _tempRow;
    private int _rangeMinutes = 30;
    private int _trendFirst, _trendSpan;
    private DateTime _trendStart, _trendEnd;
    private DateTime _cursorATime, _cursorBTime;
    private bool _cursorAPinned = true, _cursorBPinned;
    private bool _syncingCursors, _cursorsPlaced;
    private List<AlarmLogEntry> _events = [];

    public IReadOnlyList<TrendRowViewModel> TrendRows { get; }
    public IReadOnlyList<OptionViewModel> RangeOptions { get; }

    [ObservableProperty] public partial double CursorA { get; set; } = 1;
    [ObservableProperty] public partial double CursorB { get; set; } = 0.55;
    [ObservableProperty] public partial IReadOnlyList<TrendMarker> TrendMarkers { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<TrendTick> TrendTicks { get; set; } = [];
    [ObservableProperty] public partial string CursorAText { get; set; } = "";
    [ObservableProperty] public partial string CursorBText { get; set; } = "";
    [ObservableProperty] public partial string CursorDeltaText { get; set; } = "";
    [ObservableProperty] public partial string CursorEventText { get; set; } = "";
    [ObservableProperty] public partial string TrendRangeText { get; set; } = "";

    private void SelectRange(OptionViewModel option)
    {
        foreach (var o in RangeOptions) o.IsActive = ReferenceEquals(o, option);
        _rangeMinutes = (int)option.Value;
        RefreshTrends();
    }

    partial void OnCursorAChanged(double value)
    {
        if (_syncingCursors) return;
        _cursorAPinned = value >= 0.995;
        _cursorATime = TimeAt(value);
        UpdateCursorReadouts();
    }

    partial void OnCursorBChanged(double value)
    {
        if (_syncingCursors) return;
        _cursorBPinned = value >= 0.995;
        _cursorBTime = TimeAt(value);
        UpdateCursorReadouts();
    }

    private DateTime TimeAt(double fraction)
        => _trendStart.AddSeconds(Math.Clamp(fraction, 0, 1) * (_trendEnd - _trendStart).TotalSeconds);

    private double FractionAt(DateTime time)
    {
        var total = (_trendEnd - _trendStart).TotalSeconds;
        return total <= 0 ? 1 : Math.Clamp((time - _trendStart).TotalSeconds / total, 0, 1);
    }

    private void RefreshTrends()
    {
        var h = _engine.History;
        var n = h.Count;
        if (n < 3) return;

        _trendSpan = Math.Min(_rangeMinutes * 60, n - 1);
        _trendFirst = n - 1 - _trendSpan;
        _trendStart = h[_trendFirst].Time;
        _trendEnd = h[n - 1].Time;
        TrendRangeText = $"{_trendStart.ToString("HH:mm", Inv)} - {_trendEnd.ToString("HH:mm", Inv)}";

        var buckets = Math.Clamp(_trendSpan, 2, 200);
        TrendPoint[] hr = new TrendPoint[buckets], spo2 = new TrendPoint[buckets], sys = new TrendPoint[buckets],
            dia = new TrendPoint[buckets], map = new TrendPoint[buckets], rr = new TrendPoint[buckets],
            temp = new TrendPoint[buckets];
        for (var b = 0; b < buckets; b++)
        {
            var from = _trendFirst + (int)((long)b * (_trendSpan + 1) / buckets);
            var to = Math.Max(from + 1, _trendFirst + (int)((long)(b + 1) * (_trendSpan + 1) / buckets));
            double sHr = 0, sSpo2 = 0, sSys = 0, sDia = 0, sMap = 0, sRr = 0, sTemp = 0;
            int count = 0, valid = 0;
            for (var i = from; i < to && i < n; i++)
            {
                var s = h[i];
                sHr += s.Hr;
                sSys += s.Sys;
                sDia += s.Dia;
                sMap += s.Map;
                sRr += s.Rr;
                sTemp += s.Temp;
                count++;
                if (!s.Spo2Valid) continue;
                sSpo2 += s.Spo2;
                valid++;
            }

            if (count == 0) count = 1;
            var x = b / (double)(buckets - 1);
            hr[b] = new TrendPoint(x, sHr / count);
            spo2[b] = new TrendPoint(x, valid > 0 ? sSpo2 / valid : double.NaN);
            sys[b] = new TrendPoint(x, sSys / count);
            dia[b] = new TrendPoint(x, sDia / count);
            map[b] = new TrendPoint(x, sMap / count);
            rr[b] = new TrendPoint(x, sRr / count);
            temp[b] = new TrendPoint(x, sTemp / count);
        }

        _hrRow.Series1 = hr;
        _spo2Row.Series1 = spo2;
        _artRow.Series1 = sys;
        _artRow.Series2 = dia;
        _artRow.Series3 = map;
        _rrRow.Series1 = rr;
        _tempRow.Series1 = temp;

        // Recorded events inside the window.
        _events = _alarms.Entries
            .Where(e => e.Kind is LogKind.Alarm or LogKind.Mark or LogKind.Scenario &&
                        e.Time >= _trendStart && e.Time <= _trendEnd)
            .ToList();
        TrendMarkers = _events.Select(e => new TrendMarker(FractionAt(e.Time), e.Kind switch
        {
            LogKind.Alarm => Palette.ColorFor(e.Priority),
            LogKind.Mark => Colors.White,
            _ => Color.Parse("#7A8CA8")
        })).ToList();

        // Time divisions on round wall-clock minutes.
        var stepMinutes = _rangeMinutes switch { <= 5 => 1, <= 15 => 3, <= 30 => 5, <= 60 => 10, _ => 20 };
        var ticks = new List<TrendTick>();
        var tick = new DateTime(_trendStart.Year, _trendStart.Month, _trendStart.Day, _trendStart.Hour, 0, 0);
        while (tick <= _trendEnd)
        {
            if (tick >= _trendStart) ticks.Add(new TrendTick(FractionAt(tick), tick.ToString("HH:mm", Inv)));
            tick = tick.AddMinutes(stepMinutes);
        }

        TrendTicks = ticks;

        // The cursors stay on their moment in time while the window slides under them.
        if (!_cursorsPlaced)
        {
            _cursorsPlaced = true;
            _cursorATime = TimeAt(CursorA);
            _cursorBTime = TimeAt(CursorB);
        }

        _syncingCursors = true;
        if (_cursorAPinned) _cursorATime = _trendEnd;
        else if (_cursorATime < _trendStart) _cursorATime = _trendStart;
        if (_cursorBPinned) _cursorBTime = _trendEnd;
        else if (_cursorBTime < _trendStart) _cursorBTime = _trendStart;
        CursorA = _cursorAPinned ? 1 : FractionAt(_cursorATime);
        CursorB = _cursorBPinned ? 1 : FractionAt(_cursorBTime);
        _syncingCursors = false;
        UpdateCursorReadouts();
    }

    private VitalSnapshot SnapshotAt(double fraction)
    {
        var h = _engine.History;
        var index = _trendFirst + (int)Math.Round(Math.Clamp(fraction, 0, 1) * _trendSpan);
        return h[Math.Clamp(index, 0, h.Count - 1)];
    }

    private void UpdateCursorReadouts()
    {
        if (_engine.History.Count < 3) return;
        var a = SnapshotAt(CursorA);
        var b = SnapshotAt(CursorB);

        _hrRow.ValueA = a.Hr.ToString(Inv);
        _hrRow.ValueB = b.Hr.ToString(Inv);
        _spo2Row.ValueA = a.Spo2Valid ? a.Spo2.ToString(Inv) : "--";
        _spo2Row.ValueB = b.Spo2Valid ? b.Spo2.ToString(Inv) : "--";
        _artRow.ValueA = $"{a.Sys}/{a.Dia} ({a.Map})";
        _artRow.ValueB = $"{b.Sys}/{b.Dia} ({b.Map})";
        _rrRow.ValueA = a.Rr.ToString(Inv);
        _rrRow.ValueB = b.Rr.ToString(Inv);
        _tempRow.ValueA = a.Temp.ToString("0.0", Inv);
        _tempRow.ValueB = b.Temp.ToString("0.0", Inv);

        CursorAText = a.Time.ToString("HH:mm:ss", Inv);
        CursorBText = b.Time.ToString("HH:mm:ss", Inv);
        var delta = (a.Time - b.Time).Duration();
        CursorDeltaText = $"{(int)delta.TotalMinutes:00}:{delta.Seconds:00}";

        // Name the recorded event under cursor A, if it is sitting on one.
        var tolerance = Math.Max(4, _trendSpan / 90.0);
        var near = _events
            .Select(e => (Entry: e, Distance: Math.Abs((e.Time - a.Time).TotalSeconds)))
            .Where(x => x.Distance <= tolerance)
            .OrderBy(x => x.Distance)
            .Select(x => x.Entry)
            .FirstOrDefault();
        CursorEventText = near is null ? "" : $"{near.Time.ToString("HH:mm:ss", Inv)}  {near.Text}";
    }

    [RelayCommand]
    private void JumpEvent(string? direction)
    {
        if (_events.Count == 0) return;
        var forward = direction == "next";
        var from = SnapshotAt(CursorA).Time;
        var target = forward
            ? _events.Where(e => e.Time > from.AddSeconds(1.5)).OrderBy(e => e.Time).FirstOrDefault()
            : _events.Where(e => e.Time < from.AddSeconds(-1.5)).OrderByDescending(e => e.Time).FirstOrDefault();
        if (target is null) return;
        CursorA = FractionAt(target.Time);
    }

    // ======================================================================
    // Clock
    // ======================================================================

    /// <summary>Called by the view once per rendered frame with the time since the previous one.</summary>
    public void OnFrame(double seconds)
    {
        seconds = Math.Clamp(seconds, 0, 6 * 3600);
        _engine.Advance(seconds);
        var t = _engine.Time;

        var fast = ((long)(t * 4) & 1) == 0; // 2 Hz
        var slow = ((long)(t * 2) & 1) == 0; // 1 Hz
        if (fast != _fast || slow != _slow)
        {
            _fast = fast;
            _slow = slow;
            UpdateAlarmVisuals();
        }

        var step = Math.Min(seconds, 0.1);
        foreach (var channel in Channels) channel.StepSpark(step);

        UpdateAudio(t);

        if (t - _lastQuarter >= 0.25)
        {
            _lastQuarter = t;
            UpdateScenarioProgress();
            if (IsAudioPaused) UpdateAudioText();
        }
    }

    private void OnSecond()
    {
        _seconds++;
        _alarms.Evaluate(_engine.Current);
        UpdateNumerics();
        UpdateHeader();
        UpdateAlarmVisuals();
        if (_seconds % 2 == 0) UpdateSparks(true);
        if (_seconds % 10 == 1) TempTrend = Sample(60, 120, s => s.Temp);
        if (IsTrendsMode && _seconds % 2 == 0) RefreshTrends();
    }
}
