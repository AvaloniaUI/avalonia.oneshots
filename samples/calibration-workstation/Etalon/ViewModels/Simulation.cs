using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Etalon.Core;

namespace Etalon.ViewModels;

/// <summary>
/// Time-domain sensor model: first-order response lag, a rate-independent hysteresis state,
/// accumulated drift and Gaussian noise. Shared by the instrument bench and the hysteresis demonstration.
/// </summary>
public sealed class DynamicSensor(SensorSpec spec, int seed)
{
    private readonly Rng _rng = new(seed);
    private double _lastX = double.NaN;

    public SensorSpec Spec { get; } = spec;
    public double HystState { get; private set; } = -1;   // −1 ascending branch, +1 descending branch
    public double Lagged { get; private set; } = double.NaN;
    public double Drift { get; private set; }
    public double Target { get; private set; }

    public void Reset(double x)
    {
        _lastX = x;
        HystState = -1;
        Drift = 0;
        Target = Static(x, true);
        Lagged = Target;
    }

    private double Static(double x, bool hysteresis)
    {
        var y = Spec.Response(x, Direction.None, 0);
        if (hysteresis) y += Spec.Hysteresis * Spec.HysteresisShape((x - Spec.Min) / Spec.Span) * HystState;
        return y;
    }

    /// <summary>Advances the model by <paramref name="dt"/> seconds at input <paramref name="x"/> and returns the noise-free output.</summary>
    public double Step(double x, double dt, bool delay, bool hysteresis, bool drift, double driftScale = 1, double tauScale = 1)
    {
        if (double.IsNaN(_lastX)) Reset(x);
        var dx = x - _lastX;
        _lastX = x;
        // Rate-independent play: the state slides between branches as the input reverses.
        HystState = Math.Clamp(HystState - dx / (0.12 * Spec.Span), -1, 1);
        if (drift) Drift += Spec.DriftPerHour * dt / 3600 * driftScale;
        Target = Static(x, hysteresis) + Drift;
        var tau = Math.Max(1e-3, Spec.Tau * tauScale);
        Lagged = delay ? Lagged + (Target - Lagged) * (1 - Math.Exp(-dt / tau)) : Target;
        return Lagged;
    }

    public double Noise(double x, double sigma) => _rng.Gauss() * Spec.NoiseAt(x, sigma);
    public Direction Branch => HystState < 0 ? Direction.Up : Direction.Down;
}

public readonly record struct BenchSample(double T, double Ref, double Reading);

/// <summary>The live instrument bench: a reference source driving the device under test.</summary>
public partial class BenchSim : ObservableObject
{
    public const double DriftTimeLapse = 600;
    private DynamicSensor _dut;
    private readonly Rng _rng = new(77);
    private double _t;

    public BenchSim(SensorSession session)
    {
        Session = session;
        _dut = new DynamicSensor(session.Spec, 11);
        Setpoint = session.Spec.Min + session.Spec.Span * 0.5;
        RefOut = Setpoint;
        _dut.Reset(RefOut);
        Reading = _dut.Lagged;
    }

    [ObservableProperty] public partial SensorSession Session { get; set; }
    [ObservableProperty] public partial double Setpoint { get; set; }
    [ObservableProperty] public partial bool NoiseOn { get; set; } = true;
    [ObservableProperty] public partial bool DelayOn { get; set; } = true;
    [ObservableProperty] public partial bool DriftOn { get; set; } = true;
    [ObservableProperty] public partial bool HysteresisOn { get; set; } = true;
    [ObservableProperty] public partial bool FineMode { get; set; }

    public SensorSpec Spec => Session.Spec;
    public double RefOut { get; private set; }
    public double Reading { get; private set; }
    public double Error => Reading - RefOut;
    public bool Settled { get; private set; } = true;
    public double Activity { get; private set; }
    public Direction Branch => _dut.Branch;
    public double DriftValue => _dut.Drift;
    public List<BenchSample> History { get; } = [];
    public int LastDetent { get; private set; }
    public double DetentFlash { get; set; }

    public double CoarseStep => Spec.Span / 100;
    public double FineStep => Spec.Span / 4000;

    public string SetpointText => Spec.Format(Setpoint);
    public string RefText => Spec.Format(RefOut);
    public string ReadingText => Spec.Format(Reading);
    public string RawText => Spec.ToRaw(Reading).ToString("F" + Spec.RawDecimals, Palette.Inv);
    public string ErrorText => Palette.Signed(Error, Spec.Decimals);
    public string StateText => Settled ? "STABLE" : "SETTLING";
    public string BranchText => Branch == Direction.Up ? "▲ ascending branch" : "▼ descending branch";
    public string DriftText => Palette.Signed(_dut.Drift, Spec.Decimals) + " " + Spec.Unit;
    public double SetpointMin => Spec.Min;
    public double SetpointMax => Spec.Max;

    public event Action? Ticked;

    partial void OnSessionChanged(SensorSession value)
    {
        _dut = new DynamicSensor(value.Spec, 11 + (int)value.Spec.Kind);
        Setpoint = value.Spec.Min + value.Spec.Span * 0.5;
        RefOut = Setpoint;
        _dut.Reset(RefOut);
        Reading = _dut.Lagged;
        History.Clear();
        OnPropertyChanged(nameof(Spec));
        OnPropertyChanged(nameof(SetpointMin));
        OnPropertyChanged(nameof(SetpointMax));
        RaiseTexts();
    }

    partial void OnSetpointChanged(double value)
    {
        var clamped = Math.Clamp(value, Spec.Min, Spec.Max);
        if (clamped != value) { Setpoint = clamped; return; }
        OnPropertyChanged(nameof(SetpointText));
    }

    /// <summary>Turns a rotary control by whole detents.</summary>
    public void Turn(int detents, bool fine)
    {
        if (detents == 0) return;
        var step = fine ? FineStep : CoarseStep;
        var snapped = Math.Round(Setpoint / step) * step;
        Setpoint = Math.Clamp(snapped + detents * step, Spec.Min, Spec.Max);
        LastDetent += detents;
        DetentFlash = 1;
    }

    public void Tick(double dt)
    {
        _t += dt;
        var prevRef = RefOut;
        // Reference source: fast, well-damped approach to the setpoint plus a little source noise.
        RefOut += (Setpoint - RefOut) * (1 - Math.Exp(-dt / 0.35));
        if (Math.Abs(Setpoint - RefOut) < Spec.Span * 1e-7) RefOut = Setpoint;
        var y = _dut.Step(RefOut, dt, DelayOn, HysteresisOn, DriftOn, DriftTimeLapse);
        var noise = NoiseOn ? _dut.Noise(RefOut, Session.Repeatability) : 0;
        Reading = Spec.Quantise(y + noise, Session.Resolution);
        Settled = Math.Abs(_dut.Target - _dut.Lagged) < Math.Max(2 * Session.Repeatability, Spec.Span * 2e-4)
                  && Math.Abs(Setpoint - RefOut) < Spec.Span * 1e-4;
        Activity = Math.Clamp(Math.Abs(RefOut - prevRef) / dt / (Spec.Span * 0.05) + Math.Abs(_dut.Target - _dut.Lagged) / (Spec.Span * 0.01), 0, 1);
        DetentFlash = Math.Max(0, DetentFlash - dt * 4);

        History.Add(new BenchSample(_t, RefOut, Reading));
        while (History.Count > 0 && History[0].T < _t - 40) History.RemoveAt(0);
        RaiseTexts();
        Ticked?.Invoke();
    }

    public double Now => _t;

    private void RaiseTexts()
    {
        OnPropertyChanged(nameof(RefText));
        OnPropertyChanged(nameof(ReadingText));
        OnPropertyChanged(nameof(RawText));
        OnPropertyChanged(nameof(ErrorText));
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(Settled));
        OnPropertyChanged(nameof(BranchText));
        OnPropertyChanged(nameof(DriftText));
    }

    [RelayCommand]
    private void Record()
    {
        var reference = Math.Round(RefOut, Spec.Decimals);
        Session.AddBenchObservation(reference, Reading, Branch);
    }

    [RelayCommand] private void StepUp() => Turn(1, FineMode);
    [RelayCommand] private void StepDown() => Turn(-1, FineMode);
    [RelayCommand] private void ZeroDrift() => _dut.Reset(RefOut);

    [RelayCommand]
    private void GoTo(string pct)
    {
        if (double.TryParse(pct, System.Globalization.NumberStyles.Float, Palette.Inv, out var p))
            Setpoint = Spec.Min + Spec.Span * p / 100;
    }
}

/// <summary>Animated sweep that shows the sensor tracing its hysteresis loop.</summary>
public partial class HysteresisDemo : ObservableObject
{
    private DynamicSensor _dut;
    private double _phase;

    public HysteresisDemo(SensorSpec spec)
    {
        _dut = new DynamicSensor(spec, 5);
        Spec = spec;
        Restart();
    }

    public SensorSpec Spec { get; private set; }
    [ObservableProperty] public partial bool Playing { get; set; } = true;
    [ObservableProperty] public partial double Speed { get; set; } = 1;
    public double Input { get; private set; }
    public double Output { get; private set; }
    public double Phase => _phase;
    public bool Rising => _phase % 2 < 1;
    public List<(double X, double E, bool Up)> Trail { get; } = [];
    public string InputText => Spec.Format(Input) + " " + Spec.Unit;
    public string ErrorText => Palette.Signed(Output - Input, Spec.Decimals) + " " + Spec.Unit;
    public string DirectionText => Rising ? "▲ input increasing" : "▼ input decreasing";
    public string PlayLabel => Playing ? "Pause demonstration" : "Play demonstration";

    public event Action? Ticked;

    public void SetSpec(SensorSpec spec)
    {
        Spec = spec;
        _dut = new DynamicSensor(spec, 5);
        Restart();
    }

    partial void OnPlayingChanged(bool value) => OnPropertyChanged(nameof(PlayLabel));

    [RelayCommand] private void TogglePlay() => Playing = !Playing;

    [RelayCommand]
    private void Restart()
    {
        _phase = 0;
        Trail.Clear();
        Input = Spec.Min;
        _dut.Reset(Input);
        _dut.Step(Spec.Min - Spec.Span, 0.001, false, true, false);
        _dut.Step(Spec.Min, 0.001, false, true, false);
        Output = _dut.Lagged;
        Ticked?.Invoke();
    }

    public void Tick(double dt)
    {
        if (!Playing) return;
        const double period = 7.0;          // seconds per sweep
        _phase = (_phase + dt * Speed / period) % 4;
        var p = _phase % 2;
        var u = p < 1 ? p : 2 - p;
        // Ease the turn-arounds so the reversal is legible.
        u = 0.5 - 0.5 * Math.Cos(Math.PI * u);
        Input = Spec.Min + Spec.Span * u;
        // No response lag here: hysteresis is rate-independent, and lag at this sweep rate would swamp it.
        Output = _dut.Step(Input, dt * Speed, false, true, false);
        Trail.Add((Input, Output - Input, Rising));
        if (Trail.Count > 900) Trail.RemoveAt(0);
        OnPropertyChanged(nameof(InputText));
        OnPropertyChanged(nameof(ErrorText));
        OnPropertyChanged(nameof(DirectionText));
        Ticked?.Invoke();
    }
}
