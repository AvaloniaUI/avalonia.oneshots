using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using InfusionPumpSim.Services;
using InfusionPumpSim.Simulation;

namespace InfusionPumpSim.ViewModels;

/// <summary>Presents one simulated channel: live readings, status, and its editable delivery profile.</summary>
public partial class ChannelViewModel : ViewModelBase
{
    private readonly MainViewModel _owner;
    private bool _loading;

    public ChannelSim Sim { get; private set; }
    public string Name => Sim.Name;
    public string Title => "Channel " + Sim.Name;
    public IBrush Accent { get; }
    public IBrush AccentSoft { get; }
    public Color AccentColor { get; }
    public double MaxRate => ChannelSim.MaxRate;

    public ObservableCollection<SegmentViewModel> Segments { get; } = new();

    [ObservableProperty] private string _fluidId = "";
    [ObservableProperty] private string _profileName = "";
    [ObservableProperty] private string _profileKind = "";
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private string _stageText = "";
    [ObservableProperty] private string _etaClock = "";
    [ObservableProperty] private string _etaIn = "";
    [ObservableProperty] private string _totalVolumeText = "";
    [ObservableProperty] private string _totalDurationText = "";
    [ObservableProperty] private string _meanRateText = "";
    [ObservableProperty] private string _holdLabel = "Hold channel";
    [ObservableProperty] private string _selectedStageText = "";
    [ObservableProperty] private IBrush _statusBrush = Palette.Recess;
    [ObservableProperty] private IBrush _statusInk = Palette.InkSoft;
    [ObservableProperty] private double _rate;
    [ObservableProperty] private double _targetRate;
    [ObservableProperty] private double _delivered;
    [ObservableProperty] private double _remaining;
    [ObservableProperty] private double _level;
    [ObservableProperty] private double _capacity;
    [ObservableProperty] private double _pressure;
    [ObservableProperty] private double _pressureLimit;
    [ObservableProperty] private double _phase;
    [ObservableProperty] private double _rotorAngle;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private double _bagFill;
    [ObservableProperty] private bool _isFlowing;
    [ObservableProperty] private bool _held;
    [ObservableProperty] private bool _sensorOk = true;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private int _faultLevel;
    [ObservableProperty] private int _revision;
    [ObservableProperty] private int _selectedSegmentIndex;
    [ObservableProperty] private List<PreviewPoint> _previewPoints = new();

    public ChannelViewModel(MainViewModel owner, ChannelSim sim, Color accent, IBrush accentSoft)
    {
        _owner = owner;
        Sim = sim;
        AccentColor = accent;
        Accent = Palette.Solid(accent);
        AccentSoft = accentSoft;
        LoadSegments();
    }

    /// <summary>Points this view model at a fresh simulation channel after a session reset.</summary>
    public void Rebind(ChannelSim sim)
    {
        Sim = sim;
        Phase = 0;
        LoadSegments();
    }

    public void LoadSegments()
    {
        _loading = true;
        foreach (var s in Segments) s.PropertyChanged -= SegmentChanged;
        Segments.Clear();
        foreach (var s in Sim.Segments)
        {
            var vm = new SegmentViewModel(s.Minutes, s.Rate);
            vm.PropertyChanged += SegmentChanged;
            Segments.Add(vm);
        }
        _loading = false;
        SelectedSegmentIndex = Math.Clamp(SelectedSegmentIndex, 0, Math.Max(0, Segments.Count - 1));
        ProfileChanged();
    }

    private void SegmentChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_loading) return;
        WriteBack();
        ProfileChanged();
    }

    private void WriteBack()
    {
        Sim.Segments = Segments.Select(s => new ProfileSegment(s.Minutes, s.Rate)).ToList();
        if (Sim.ProfileName != "Custom")
        {
            Sim.ProfileName = "Custom";
            _owner.RefreshDemoProfiles();
        }
    }

    partial void OnSelectedSegmentIndexChanged(int value)
    {
        UpdateSelectedStageText();
        _owner.OnSegmentSelectionChanged(this);
    }

    private void UpdateSelectedStageText()
    {
        int i = SelectedSegmentIndex;
        SelectedStageText = i >= 0 && i < Segments.Count
            ? $"Stage {i + 1}: {Fmt.Num(Segments[i].Rate, "0")} mL/h for {Fmt.Num(Segments[i].Minutes, "0")} min"
            : "";
    }

    private void ProfileChanged()
    {
        Revision++;
        ProfileName = Sim.ProfileName;
        bool rest = Sim.Segments.Any(s => s.Rate <= 0);
        ProfileKind = Sim.Segments.Count <= 1 ? "Constant rate" : rest ? "Intermittent" : "Multi-stage";

        double minutes = Sim.TotalSeconds / 60.0;
        double volume = Sim.PlannedVolume();
        TotalDurationText = Fmt.Duration(Sim.TotalSeconds);
        TotalVolumeText = Fmt.Num(volume) + " mL";
        MeanRateText = Fmt.Num(minutes > 0 ? volume / (minutes / 60.0) : 0) + " mL/h";

        // Sample the profile at even time steps so the preview keeps true proportions.
        double step = Math.Max(5, Math.Ceiling(minutes / 48 / 5) * 5);
        var points = new List<PreviewPoint>();
        for (double t = 0; t < minutes - 0.01; t += step)
            points.Add(new PreviewPoint { Label = Fmt.SessionShort(t * 60), Value = Sim.RateAt(t * 60 + 1, out _) });
        points.Add(new PreviewPoint
        {
            Label = Fmt.SessionShort(minutes * 60),
            Value = Sim.Segments.Count > 0 ? Sim.Segments[^1].Rate : 0,
        });
        PreviewPoints = points;
        UpdateSelectedStageText();
    }

    public void ApplyProfile(DemoProfile profile)
    {
        Sim.Segments = profile.Build();
        Sim.ProfileName = profile.Name;
        Sim.Elapsed = 0;
        SelectedSegmentIndex = 0;
        LoadSegments();
    }

    public bool AddStage()
    {
        if (Segments.Count >= ChannelSim.MaxSegments) return false;
        int i = Math.Clamp(SelectedSegmentIndex, 0, Segments.Count - 1);
        var vm = new SegmentViewModel(30, Segments[i].Rate);
        vm.PropertyChanged += SegmentChanged;
        Segments.Insert(i + 1, vm);
        WriteBack();
        SelectedSegmentIndex = i + 1;
        ProfileChanged();
        return true;
    }

    public bool RemoveStage()
    {
        if (Segments.Count <= 1) return false;
        int i = Math.Clamp(SelectedSegmentIndex, 0, Segments.Count - 1);
        Segments[i].PropertyChanged -= SegmentChanged;
        Segments.RemoveAt(i);
        WriteBack();
        SelectedSegmentIndex = Math.Min(i, Segments.Count - 1);
        ProfileChanged();
        return true;
    }

    [RelayCommand]
    private void Select() => _owner.OpenChannel(this);

    [RelayCommand]
    private void ToggleHold() => _owner.ToggleHold(this);

    /// <summary>Copies the simulation state into bindable properties. Called on every UI tick.</summary>
    public void Refresh(double realDt, PumpSimulation pump)
    {
        var s = Sim;
        bool delivering = s.IsDelivering(pump.Running);
        FluidId = s.FluidId;
        Rate = s.RateShown;
        TargetRate = s.TargetRate;
        Delivered = s.Delivered;
        Remaining = s.Remaining;
        Capacity = s.Capacity;
        Level = s.Capacity > 0 ? Math.Clamp(s.Remaining / s.Capacity, 0, 1) : 0;
        BagFill = Level * 94;
        Pressure = s.SensorConnected ? s.PressureShown : double.NaN;
        PressureLimit = s.PressureLimit;
        SensorOk = s.SensorConnected;
        Held = s.Held;
        HoldLabel = s.Held ? "Open clamp" : "Close clamp";
        IsFlowing = delivering && s.Rate > 0.3;
        Progress = s.TotalSeconds > 0 ? Math.Clamp(s.Elapsed / s.TotalSeconds, 0, 1) : 0;
        StageText = $"Stage {s.Stage + 1} of {Math.Max(1, s.Segments.Count)}";

        if (IsFlowing)
        {
            Phase += realDt * (0.8 + s.Rate / 45.0);
            RotorAngle += realDt * s.Rate * 0.045;
        }

        int fault = s.Faulted ? 2 : s.Held ? 1 : 0;
        if (fault == 0)
            foreach (var al in pump.Alarms)
                if (al.Channel == s.Index) fault = Math.Max(fault, al.Severity == Severity.Critical ? 2 : 1);
        FaultLevel = fault;

        var status = s.Status(pump.Running);
        switch (status)
        {
            case ChannelStatus.Running:
                SetStatus(s.Rate > 0.3 || s.TargetRate > 0 ? "Delivering" : "Resting", Palette.TealSoft, Palette.Ink);
                break;
            case ChannelStatus.Paused:
                SetStatus("Paused", Palette.Recess, Palette.InkSoft);
                break;
            case ChannelStatus.Held:
                SetStatus("Clamp closed", Palette.AmberSoft, Palette.AmberInk);
                break;
            case ChannelStatus.Complete:
                SetStatus("Complete", Palette.Recess, Palette.Ink);
                break;
            case ChannelStatus.Fault:
                SetStatus("Alarm", Palette.RedSoft, Palette.RedInk);
                break;
            default:
                SetStatus("Standby", Palette.Recess, Palette.InkSoft);
                break;
        }
        if (fault == 1 && status == ChannelStatus.Running) SetStatus("Check line", Palette.AmberSoft, Palette.AmberInk);

        if (s.Faulted)
        {
            EtaClock = "--:--";
            EtaIn = "held by alarm";
        }
        else if (s.Complete)
        {
            EtaClock = "Done";
            EtaIn = "profile complete";
        }
        else
        {
            double secs = s.SecondsToFinish();
            EtaClock = Fmt.Clock(pump.Time + secs);
            EtaIn = (delivering ? "in " : "after ") + Fmt.Duration(secs);
        }
    }

    private void SetStatus(string text, IBrush brush, IBrush ink)
    {
        StatusText = text;
        StatusBrush = brush;
        StatusInk = ink;
    }
}
