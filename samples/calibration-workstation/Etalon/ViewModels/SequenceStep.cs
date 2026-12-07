using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Etalon.Core;

namespace Etalon.ViewModels;

public enum StepState { Pending, Settling, Captured }

/// <summary>One numbered stage of the guided calibration worksheet.</summary>
public partial class SequenceStep : ObservableObject
{
    private readonly SensorSession _session;

    public SequenceStep(SensorSession session, int index, double target, Direction dir)
    {
        _session = session;
        Index = index;
        Target = target;
        Dir = dir;
    }

    public int Index { get; }
    public double Target { get; }
    public Direction Dir { get; }
    public SensorSpec Spec => _session.Spec;

    [ObservableProperty] public partial StepState State { get; set; }
    [ObservableProperty] public partial double Stability { get; set; }
    [ObservableProperty] public partial double? Live { get; set; }
    [ObservableProperty] public partial Measurement? Captured { get; set; }
    [ObservableProperty] public partial bool IsNext { get; set; }

    public string NumberText => (Index + 1).ToString("00", Palette.Inv);
    public string DirText => Dir == Direction.Up ? "▲ ascending" : "▼ descending";
    public string DirGlyph => Dir == Direction.Up ? "▲" : "▼";
    public string TargetText => Spec.Format(Target);
    public string PercentText => ((Target - Spec.Min) / Spec.Span * 100).ToString("F0", Palette.Inv) + " %";

    public string ReadingText => State switch
    {
        StepState.Captured when Captured != null => Spec.Format(Captured.Reading),
        StepState.Settling when Live is { } v => Spec.Format(v),
        _ => "—"
    };

    public string DeviationText => State == StepState.Captured && Captured != null
        ? Palette.Signed(Captured.Reading - Captured.Reference, Spec.Decimals)
        : "—";

    public string StateText => State switch
    {
        StepState.Pending => IsNext ? "READY" : "PENDING",
        StepState.Settling => Stability >= 0.98 ? "STABLE" : "SETTLING",
        _ => Captured?.IsFail == true ? "CAPTURED · OUT" : "CAPTURED"
    };

    public bool IsCaptured => State == StepState.Captured;
    public bool IsSettling => State == StepState.Settling;
    public bool IsPending => State == StepState.Pending;
    public bool CanCapture => State == StepState.Pending && !_session.IsRunning;
    public bool IsOut => State == StepState.Captured && Captured?.IsFail == true;

    public void Refresh()
    {
        OnPropertyChanged(nameof(ReadingText));
        OnPropertyChanged(nameof(DeviationText));
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(IsCaptured));
        OnPropertyChanged(nameof(IsSettling));
        OnPropertyChanged(nameof(IsPending));
        OnPropertyChanged(nameof(CanCapture));
        OnPropertyChanged(nameof(IsOut));
    }

    partial void OnStateChanged(StepState value) => Refresh();
    partial void OnLiveChanged(double? value) => OnPropertyChanged(nameof(ReadingText));
    partial void OnStabilityChanged(double value) => OnPropertyChanged(nameof(StateText));
    partial void OnIsNextChanged(bool value) => OnPropertyChanged(nameof(StateText));

    [RelayCommand]
    private void Capture() => _ = _session.CaptureStepAsync(this, single: true);
}
