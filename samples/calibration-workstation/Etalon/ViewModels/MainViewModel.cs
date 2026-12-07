using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Etalon.Core;

namespace Etalon.ViewModels;

public enum Workspace { Calibrate, Bench, Uncertainty, Hysteresis, Compare, History, Report }

public sealed record WorkspaceTab(Workspace Id, string Number, string Title, string Hint);

public partial class MainViewModel : ViewModelBase
{
    private readonly DispatcherTimer _timer;
    private DateTime _last = DateTime.UtcNow;
    private double _secondAcc;
    private readonly Rng _envRng = new(9);
    private readonly Dictionary<SensorSession, HistoryModel> _history = [];

    public MainViewModel()
    {
        var seed = 100;
        foreach (var spec in SensorSpec.All)
            Sessions.Add(new SensorSession(spec, seed += 17, () => ElapsedSeconds / 3600));
        Session = Sessions[0];
        Bench = new BenchSim(Session);
        Demo = new HysteresisDemo(Session.Spec);
        Compare = new CompareModel(Sessions);
        History = HistoryFor(Session);
        foreach (var s in Sessions)
        {
            s.ReferenceMoved += x => { if (s == Session) Bench.Setpoint = x; };
            s.Changed += _ => { if (s == Session) RaiseReport(); };
            s.PropertyChanged += (_, e) =>
            {
                if (s == Session && e.PropertyName is nameof(SensorSession.CapturedSteps) or nameof(SensorSession.Progress) or nameof(SensorSession.IsRunning) or nameof(SensorSession.ActiveStep))
                    RaiseHeader();
            };
        }

        Tabs =
        [
            new(Workspace.Calibrate, "I", "Calibration", "Curve, residuals, worksheet and measurements"),
            new(Workspace.Bench, "II", "Instrument bench", "Reference source and device under test"),
            new(Workspace.Uncertainty, "III", "Uncertainty", "Budget, distributions and coverage"),
            new(Workspace.Hysteresis, "IV", "Hysteresis", "Ascending and descending sequences"),
            new(Workspace.Compare, "V", "Comparison", "Six instruments against one reference"),
            new(Workspace.History, "VI", "History", "Previous sessions and long-term drift"),
            new(Workspace.Report, "VII", "Certificate", "Typeset report and export"),
        ];
        SelectedTab = Tabs[0];

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Background, (_, _) => Tick());
        _timer.Start();
    }

    public ObservableCollection<SensorSession> Sessions { get; } = [];
    public IReadOnlyList<WorkspaceTab> Tabs { get; }
    public BenchSim Bench { get; }
    public HysteresisDemo Demo { get; }
    public CompareModel Compare { get; }

    [ObservableProperty] public partial SensorSession Session { get; set; }
    [ObservableProperty] public partial WorkspaceTab? SelectedTab { get; set; }
    [ObservableProperty] public partial HistoryModel History { get; set; }

    public HistoryModel HistoryFor(SensorSession s)
    {
        if (!_history.TryGetValue(s, out var h)) _history[s] = h = new HistoryModel(s);
        return h;
    }

    partial void OnSessionChanged(SensorSession value)
    {
        if (Bench != null) Bench.Session = value;
        Demo?.SetSpec(value.Spec);
        if (Compare != null) History = HistoryFor(value);
        RaiseHeader();
        OnPropertyChanged(nameof(DutText));
        OnPropertyChanged(nameof(ReferenceText));
        OnPropertyChanged(nameof(CertificateNumber));
        RaiseReport();
    }

    public Workspace Current => SelectedTab?.Id ?? Workspace.Calibrate;
    public bool IsCalibrate => Current == Workspace.Calibrate;
    public bool IsBench => Current == Workspace.Bench;
    public bool IsUncertainty => Current == Workspace.Uncertainty;
    public bool IsHysteresis => Current == Workspace.Hysteresis;
    public bool IsCompare => Current == Workspace.Compare;
    public bool IsHistory => Current == Workspace.History;
    public bool IsReport => Current == Workspace.Report;

    partial void OnSelectedTabChanged(WorkspaceTab? value)
    {
        OnPropertyChanged(nameof(Current));
        OnPropertyChanged(nameof(IsCalibrate));
        OnPropertyChanged(nameof(IsBench));
        OnPropertyChanged(nameof(IsUncertainty));
        OnPropertyChanged(nameof(IsHysteresis));
        OnPropertyChanged(nameof(IsCompare));
        OnPropertyChanged(nameof(IsHistory));
        OnPropertyChanged(nameof(IsReport));
    }

    [RelayCommand]
    private void Go(string name)
    {
        if (Enum.TryParse<Workspace>(name, out var w)) SelectedTab = Tabs.First(t => t.Id == w);
    }

    // ----- Instrument header -----

    public string SessionId => "CAL-2026-1207-04";
    public string LabName => "Haldenwyl Metrology Laboratory";
    public string LabId => "Lab HML-0417 · Bench 3 · Aarwil";
    public string Operator => "M. Vuilleumier";
    public string DutText => $"{Session.Spec.Code} · S/N {Session.Spec.Serial}";
    public string ReferenceText => Session.Spec.ReferenceShort;
    public string CertificateNumber => $"HML-{Session.Spec.Code}-26-1207";

    public double ElapsedSeconds { get; private set; } = 4357;
    public string ElapsedText
    {
        get
        {
            var t = TimeSpan.FromSeconds(ElapsedSeconds);
            return $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
        }
    }

    [ObservableProperty] public partial double AmbientT { get; set; } = 23.04;
    [ObservableProperty] public partial double AmbientRh { get; set; } = 44.6;
    [ObservableProperty] public partial double AmbientP { get; set; } = 962.4;
    public string AmbientTText => AmbientT.ToString("F2", Palette.Inv);
    public string AmbientRhText => AmbientRh.ToString("F1", Palette.Inv);
    public string AmbientPText => AmbientP.ToString("F1", Palette.Inv);
    public string AmbientDeltaText => "Δ " + Palette.Signed(AmbientT - 23.0, 2) + " °C from 23.00";

    public bool ReferenceBusy => Session.IsRunning || Session.ActiveStep != null || (IsBench && !Bench.Settled);
    public string ReferenceState => ReferenceBusy ? "SETTLING" : "STABLE · IN CAL";
    public string ReferenceDue => "Cal. due 14 Mar 2027";
    public double Progress => Session.Progress;
    public string ProgressText => (Session.Progress * 100).ToString("F1", Palette.Inv) + " %";
    public string ProgressDetail => Session.ProgressText;

    private void RaiseHeader()
    {
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(ProgressDetail));
        OnPropertyChanged(nameof(ReferenceBusy));
        OnPropertyChanged(nameof(ReferenceState));
    }

    private void Tick()
    {
        var now = DateTime.UtcNow;
        var dt = Math.Clamp((now - _last).TotalSeconds, 0, 0.1);
        _last = now;
        if (IsBench) Bench.Tick(dt);
        if (IsHysteresis) Demo.Tick(dt);
        _secondAcc += dt;
        ElapsedSeconds += dt;
        if (_secondAcc >= 1)
        {
            _secondAcc = 0;
            var t = ElapsedSeconds;
            AmbientT = 23.0 + 0.05 * Math.Sin(t / 310) + 0.012 * Math.Sin(t / 47) + _envRng.Gauss() * 0.003;
            AmbientRh = 44.6 + 0.6 * Math.Sin(t / 520 + 1) + _envRng.Gauss() * 0.04;
            AmbientP = 962.4 + 0.3 * Math.Sin(t / 900 + 2) + _envRng.Gauss() * 0.02;
            OnPropertyChanged(nameof(ElapsedText));
            OnPropertyChanged(nameof(AmbientTText));
            OnPropertyChanged(nameof(AmbientRhText));
            OnPropertyChanged(nameof(AmbientPText));
            OnPropertyChanged(nameof(AmbientDeltaText));
            RaiseHeader();
        }
    }

    // ----- Report -----

    [ObservableProperty] public partial bool ShowEnvironment { get; set; } = true;
    [ObservableProperty] public partial bool ShowTable { get; set; } = true;
    [ObservableProperty] public partial bool ShowCurve { get; set; } = true;
    [ObservableProperty] public partial bool ShowUncertainty { get; set; } = true;
    [ObservableProperty] public partial bool ShowCoefficients { get; set; } = true;
    [ObservableProperty] public partial bool ShowApproval { get; set; } = true;
    [ObservableProperty] public partial bool ShowExcluded { get; set; }
    [ObservableProperty] public partial string Customer { get; set; } = "Rheinfeld Process Instruments AG (fictional)";
    [ObservableProperty] public partial string Remarks { get; set; } = "Observations made after a 30 min stabilisation period. Values are synthetic.";
    [ObservableProperty] public partial string ExportStatus { get; set; } = "";
}
