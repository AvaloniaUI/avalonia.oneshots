using System;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Etalon.Core;

namespace Etalon.ViewModels;

public enum MeasureStatus { Pass, Marginal, Fail, Excluded }

/// <summary>One recorded observation: a reference value and the sensor's reading at that point.</summary>
public partial class Measurement : ObservableObject
{
    private readonly SensorSession _session;
    private bool _fromText;

    public Measurement(SensorSession session, int id, int stepIndex, Direction dir, int observation, double reference, double reading)
    {
        _session = session;
        Id = id;
        StepIndex = stepIndex;
        Dir = dir;
        Observation = observation;
        Reference = reference;
        Reading = reading;
    }

    public int Id { get; }
    public int StepIndex { get; }
    public Direction Dir { get; }
    public int Observation { get; set; }
    public SensorSpec Spec => _session.Spec;

    [ObservableProperty] public partial double Reference { get; set; }
    [ObservableProperty] public partial double Reading { get; set; }
    [ObservableProperty] public partial bool Excluded { get; set; }

    public double Residual { get; private set; }
    public double Deviation => Reading - Reference;
    public double Expanded { get; private set; }
    public MeasureStatus Status { get; private set; } = MeasureStatus.Pass;

    public string IdText => Id.ToString("00", Palette.Inv);
    public string SourceText => StepIndex >= 0 ? $"S{StepIndex + 1:00}" : "Bench";
    public string DirText => Dir switch { Direction.Up => "▲", Direction.Down => "▼", _ => "·" };
    public string ObsText => "#" + Observation.ToString(Palette.Inv);
    public string DeviationText => Palette.Signed(Deviation, Spec.Decimals);
    public string ResidualText => Palette.Signed(Residual, Spec.Decimals);
    public string UText => "±" + Expanded.ToString("F" + Spec.Decimals, Palette.Inv);
    public string CorrectionText => Palette.Signed(-Deviation, Spec.Decimals);

    public string FactorText
    {
        get
        {
            if (Math.Abs(Reading) < Spec.Span * 0.02) return "—";
            return (Reference / Reading).ToString("F5", Palette.Inv);
        }
    }

    public string StatusText => Status switch
    {
        MeasureStatus.Pass => "PASS",
        MeasureStatus.Marginal => "MARGINAL",
        MeasureStatus.Fail => "FAIL",
        _ => "EXCLUDED"
    };

    public bool IsPass => Status == MeasureStatus.Pass;
    public bool IsMarginal => Status == MeasureStatus.Marginal;
    public bool IsFail => Status == MeasureStatus.Fail;
    public bool IsExcluded => Status == MeasureStatus.Excluded;

    public bool Included
    {
        get => !Excluded;
        set => Excluded = !value;
    }

    public string ReferenceText
    {
        get => Spec.Format(Reference);
        set
        {
            if (!TryParse(value, out var v)) return;
            _fromText = true;
            Reference = v;
            _fromText = false;
        }
    }

    public string ReadingText
    {
        get => Spec.Format(Reading);
        set
        {
            if (!TryParse(value, out var v)) return;
            _fromText = true;
            Reading = v;
            _fromText = false;
        }
    }

    private static bool TryParse(string? s, out double v)
    {
        v = 0;
        if (string.IsNullOrWhiteSpace(s)) return false;
        s = s.Trim().Replace('−', '-').Replace(',', '.');
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);
    }

    partial void OnReferenceChanged(double value)
    {
        if (!_fromText) OnPropertyChanged(nameof(ReferenceText));
        OnPropertyChanged(nameof(DeviationText));
        OnPropertyChanged(nameof(CorrectionText));
        OnPropertyChanged(nameof(FactorText));
        _session.OnMeasurementEdited(this);
    }

    partial void OnReadingChanged(double value)
    {
        if (!_fromText) OnPropertyChanged(nameof(ReadingText));
        OnPropertyChanged(nameof(DeviationText));
        OnPropertyChanged(nameof(CorrectionText));
        OnPropertyChanged(nameof(FactorText));
        _session.OnMeasurementEdited(this);
    }

    partial void OnExcludedChanged(bool value)
    {
        OnPropertyChanged(nameof(Included));
        _session.OnMeasurementEdited(this);
    }

    internal void SetDerived(double residual, double expanded, MeasureStatus status)
    {
        var changed = residual != Residual || expanded != Expanded || status != Status;
        Residual = residual;
        Expanded = expanded;
        Status = status;
        if (!changed) return;
        OnPropertyChanged(nameof(ResidualText));
        OnPropertyChanged(nameof(UText));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(IsPass));
        OnPropertyChanged(nameof(IsMarginal));
        OnPropertyChanged(nameof(IsFail));
        OnPropertyChanged(nameof(IsExcluded));
    }

    internal void RefreshObservation() => OnPropertyChanged(nameof(ObsText));

    [RelayCommand]
    private void Repeat() => _session.RepeatObservation(this);

    [RelayCommand]
    private void Remove() => _session.RemoveMeasurement(this);

    [RelayCommand]
    private void ToggleExclude() => Excluded = !Excluded;
}
