using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Etalon.Core;

namespace Etalon.ViewModels;

public enum ChangeKind { Data, Model, Selection, Params, Capture }

public enum SortField { Capture, Reference, Reading, Deviation, Residual, Uncertainty, Status, Direction }

public sealed record HysteresisPair(double Reference, double Ascending, double Descending, int Index)
{
    public double Width => Descending - Ascending;
}

public sealed record StatRow(string Label, string Value, string Note);

/// <summary>Shared view range and cursor of the calibration and residual plots.</summary>
public sealed class PlotView
{
    public double XMin, XMax, YMin, YMax;
    public double CursorX = double.NaN;
    public int HoverId = -1;
    public event Action? Changed;
    public void Raise() => Changed?.Invoke();
}

/// <summary>
/// The calibration of one device under test: observations, guided sequence, fitted curve,
/// uncertainty budget and acceptance results. Every edit funnels through <see cref="Recompute"/>
/// so that all plots, tables and the certificate stay consistent.
/// </summary>
public partial class SensorSession : ObservableObject
{
    private readonly Func<double> _hours;
    private readonly Rng _rng;
    private int _nextId = 1;
    private bool _batch;
    private CancellationTokenSource? _runCts;

    public SensorSession(SensorSpec spec, int seed, Func<double> hours)
    {
        Spec = spec;
        _hours = hours;
        _rng = new Rng(seed);
        Tolerance = spec.Tolerance;
        RefExpanded = spec.RefExpanded;
        EnvVariation = 0.5;
        Repeatability = spec.Noise;
        Resolution = spec.Resolution;
        Coverage = 0.9545;
        FitKind = spec.Kind == SensorKind.Encoder ? FitKind.Piecewise : FitKind.Polynomial;
        PolyDegree = 3;
        Segments = spec.Kind == SensorKind.Encoder ? 6 : 4;

        for (var i = 0; i <= 10; i++) Steps.Add(new SequenceStep(this, Steps.Count, spec.Min + spec.Span * i / 10, Direction.Up));
        for (var i = 9; i >= 0; i--) Steps.Add(new SequenceStep(this, Steps.Count, spec.Min + spec.Span * i / 10, Direction.Down));

        ResetView();
        Populate();
    }

    public SensorSpec Spec { get; }
    public string Title => Spec.Name;
    public string CodeText => Spec.Code;
    public string ShortName => Spec.ShortName;
    public string RangeText => $"{Trim(Spec.Format(Spec.Min))} … {Trim(Spec.Format(Spec.Max))} {Spec.Unit}";

    private static string Trim(string s) => s.Contains('.') ? s.TrimEnd('0').TrimEnd('.') : s;
    public string UnitText => Spec.Unit;

    public List<Measurement> Measurements { get; } = [];
    public ObservableCollection<Measurement> Rows { get; } = [];
    public ObservableCollection<SequenceStep> Steps { get; } = [];
    public ObservableCollection<StatRow> StatRows { get; } = [];
    public ObservableCollection<Coefficient> CoefRows { get; } = [];
    public ObservableCollection<BudgetItem> BudgetRows { get; } = [];
    public ObservableCollection<ChartPoint> BudgetShares { get; } = [];
    public List<HysteresisPair> Pairs { get; } = [];
    public PlotView View { get; } = new();

    public Fit? Fit { get; private set; }
    public Fit? LinearFit { get; private set; }
    public Budget? Budget { get; private set; }
    public double MaxHysteresis { get; private set; }
    public double ObservedRepeatability { get; private set; }
    public int PassCount { get; private set; }
    public int MarginalCount { get; private set; }
    public int FailCount { get; private set; }
    public int ExcludedCount { get; private set; }

    public event Action<ChangeKind>? Changed;
    /// <summary>Raised with the id of a measurement that has just been captured (for plot highlights).</summary>
    public event Action<int>? Captured;

    [ObservableProperty] public partial FitKind FitKind { get; set; }
    [ObservableProperty] public partial int PolyDegree { get; set; }
    [ObservableProperty] public partial int Segments { get; set; }
    [ObservableProperty] public partial double Tolerance { get; set; }
    [ObservableProperty] public partial double RefExpanded { get; set; }
    [ObservableProperty] public partial double EnvVariation { get; set; }
    [ObservableProperty] public partial double Repeatability { get; set; }
    [ObservableProperty] public partial double Resolution { get; set; }
    [ObservableProperty] public partial double Coverage { get; set; }
    [ObservableProperty] public partial Measurement? Selected { get; set; }
    [ObservableProperty] public partial bool IsRunning { get; set; }
    [ObservableProperty] public partial SequenceStep? ActiveStep { get; set; }

    [ObservableProperty] public partial SortField SortPrimary { get; set; } = SortField.Reference;
    [ObservableProperty] public partial bool SortPrimaryAscending { get; set; } = true;
    [ObservableProperty] public partial SortField SortSecondary { get; set; } = SortField.Direction;
    [ObservableProperty] public partial bool SortSecondaryAscending { get; set; } = true;

    public static IReadOnlyList<SortField> SortFields { get; } = Enum.GetValues<SortField>();

    // ----- Model selection helpers for the view -----
    public bool IsLinear { get => FitKind == FitKind.Linear; set { if (value) FitKind = FitKind.Linear; } }
    public bool IsPolynomial { get => FitKind == FitKind.Polynomial; set { if (value) FitKind = FitKind.Polynomial; } }
    public bool IsPiecewise { get => FitKind == FitKind.Piecewise; set { if (value) FitKind = FitKind.Piecewise; } }
    public int Order => FitKind switch { FitKind.Polynomial => PolyDegree, FitKind.Piecewise => Segments, _ => 1 };
    public string ModelText => Core.Fit.Describe(FitKind, Order);
    public string OrderLabel => FitKind == FitKind.Piecewise ? "Segments" : "Degree";
    public bool HasOrder => FitKind != FitKind.Linear;
    public string OrderText => Order.ToString(Palette.Inv);

    public string ToleranceText => "±" + Spec.Format(Tolerance) + " " + Spec.Unit;
    public double ToleranceMin => Spec.Tolerance * 0.25;
    public double ToleranceMax => Spec.Tolerance * 3;
    public double K => Stats.KForCoverage(Coverage);
    public string KText => "k = " + K.ToString("F2", Palette.Inv);
    public string CoverageText => (Coverage * 100).ToString("F2", Palette.Inv) + " %";

    public int CapturedSteps => Steps.Count(s => s.State == StepState.Captured);
    public double Progress => Steps.Count == 0 ? 0 : (double)CapturedSteps / Steps.Count;
    public string ProgressText => $"{CapturedSteps} / {Steps.Count} stages";
    public string CountText => $"{Measurements.Count} observations · {Measurements.Count(m => m.Excluded)} excluded";

    public string VerdictText => FailCount > 0 ? "NON-CONFORMING" : MarginalCount > 0 ? "CONFORMING · MARGINAL" : "CONFORMING";
    public bool VerdictFail => FailCount > 0;
    public string SummaryText => $"{PassCount} pass · {MarginalCount} marginal · {FailCount} fail · {ExcludedCount} excluded";
    public string ExpandedText => Budget == null ? "—" : "±" + Spec.Format(Budget.Expanded) + " " + Spec.Unit;
    public string UcText => Budget == null ? "—" : Spec.Format(Budget.Uc) + " " + Spec.Unit;
    public string HysteresisText => Spec.Format(MaxHysteresis) + " " + Spec.Unit;
    public string HysteresisPctText => (MaxHysteresis / Spec.Span * 100).ToString("F3", Palette.Inv) + " % FS";
    public string FitSText => Fit is { Valid: true } f ? Spec.Format(f.S) + " " + Spec.Unit : "—";
    public string R2Text => Fit is { Valid: true } f ? f.R2.ToString("F7", Palette.Inv) : "—";
    public string MaxResidualText => Fit is { Valid: true } f ? Spec.Format(f.MaxAbs) + " " + Spec.Unit : "—";
    public bool FitInvalid => Fit is not { Valid: true };

    // ----- Population -----

    private void Populate()
    {
        _batch = true;
        var h = 0.0;
        for (var i = 0; i < 17; i++)
        {
            var st = Steps[i];
            var m = AddObservationCore(st.Target, st.Dir, i, h);
            st.Captured = m;
            st.State = StepState.Captured;
            h += 0.045;
            if (i is 0 or 5 or 10)
            {
                for (var r = 0; r < 2; r++)
                {
                    h += 0.01;
                    AddObservationCore(st.Target, st.Dir, i, h);
                }
            }
        }
        _batch = false;
        UpdateNext();
        RebuildRows();
        Recompute(ChangeKind.Data);
    }

    public double SimulateReading(double reference, Direction dir, double? hours = null)
    {
        var y = Spec.Response(reference, dir, hours ?? _hours());
        y += _rng.Gauss() * Spec.NoiseAt(reference, Repeatability);
        return Spec.Quantise(y, Resolution);
    }

    private Measurement AddObservationCore(double reference, Direction dir, int stepIndex, double? hours = null, double? reading = null)
    {
        var obs = 1 + Measurements.Count(m => m.Dir == dir && Math.Abs(m.Reference - reference) < Spec.Span * 1e-6);
        var m = new Measurement(this, _nextId++, stepIndex, dir, obs, reference, reading ?? SimulateReading(reference, dir, hours));
        Measurements.Add(m);
        return m;
    }

    /// <summary>Adds an observation recorded on the instrument bench.</summary>
    public Measurement AddBenchObservation(double reference, double reading, Direction dir)
    {
        var m = AddObservationCore(reference, dir, -1, null, Spec.Quantise(reading, Resolution));
        RebuildRows();
        Recompute(ChangeKind.Capture);
        Selected = m;
        Captured?.Invoke(m.Id);
        return m;
    }

    public void RepeatObservation(Measurement source)
    {
        var m = AddObservationCore(source.Reference, source.Dir, source.StepIndex);
        RebuildRows();
        Recompute(ChangeKind.Capture);
        Selected = m;
        Captured?.Invoke(m.Id);
    }

    public void RemoveMeasurement(Measurement m)
    {
        if (!Measurements.Remove(m)) return;
        foreach (var st in Steps.Where(s => s.Captured == m))
        {
            var replacement = Measurements.FirstOrDefault(x => x.StepIndex == st.Index);
            st.Captured = replacement;
            st.State = replacement != null ? StepState.Captured : StepState.Pending;
        }
        RenumberObservations();
        if (Selected == m) Selected = null;
        UpdateNext();
        RebuildRows();
        Recompute(ChangeKind.Data);
    }

    private void RenumberObservations()
    {
        foreach (var g in Measurements.GroupBy(m => (m.Dir, Math.Round(m.Reference / Spec.Span * 1e6))))
        {
            var n = 1;
            foreach (var m in g) { m.Observation = n++; m.RefreshObservation(); }
        }
    }

    internal void OnMeasurementEdited(Measurement m)
    {
        if (_batch) return;
        Recompute(ChangeKind.Data);
    }

    // ----- Guided sequence -----

    private void UpdateNext()
    {
        var next = Steps.FirstOrDefault(s => s.State == StepState.Pending);
        foreach (var s in Steps) s.IsNext = s == next;
        OnPropertyChanged(nameof(CapturedSteps));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(ProgressText));
    }

    public event Action<double>? ReferenceMoved;

    public async Task CaptureStepAsync(SequenceStep step, bool single)
    {
        if (step.State != StepState.Pending) return;
        if (single && IsRunning) return;
        ActiveStep = step;
        step.State = StepState.Settling;
        ReferenceMoved?.Invoke(step.Target);

        var final = SimulateReading(step.Target, step.Dir);
        var prev = Measurements.LastOrDefault()?.Reading ?? Spec.Min;
        var duration = Math.Clamp(0.7 + 0.09 * Spec.Tau, 0.8, 1.7);
        var tau = duration / 4.2;
        var t0 = DateTime.UtcNow;
        while (true)
        {
            var t = (DateTime.UtcNow - t0).TotalSeconds;
            var decay = Math.Exp(-t / tau);
            var live = final + (prev - final) * decay + _rng.Gauss() * Spec.NoiseAt(step.Target, Repeatability) * 0.6;
            step.Live = Spec.Quantise(live, Resolution);
            step.Stability = Math.Clamp(1 - decay * 1.05, 0, 1);
            if (t >= duration) break;
            await Task.Delay(33);
        }
        step.Stability = 1;
        await Task.Delay(120);

        var m = AddObservationCore(step.Target, step.Dir, step.Index, null, final);
        step.Captured = m;
        step.State = StepState.Captured;
        step.Live = null;
        if (ActiveStep == step) ActiveStep = null;
        UpdateNext();
        RebuildRows();
        Recompute(ChangeKind.Capture);
        Selected = m;
        Captured?.Invoke(m.Id);
    }

    [RelayCommand]
    private async Task RunSequence()
    {
        if (IsRunning) { _runCts?.Cancel(); return; }
        _runCts = new CancellationTokenSource();
        var token = _runCts.Token;
        IsRunning = true;
        foreach (var s in Steps) s.Refresh();
        try
        {
            while (!token.IsCancellationRequested)
            {
                var next = Steps.FirstOrDefault(s => s.State == StepState.Pending);
                if (next == null) break;
                await CaptureStepAsync(next, single: false);
                await Task.Delay(140);
            }
        }
        finally
        {
            IsRunning = false;
            foreach (var s in Steps) s.Refresh();
        }
    }

    [RelayCommand]
    private void CaptureNext()
    {
        var next = Steps.FirstOrDefault(s => s.State == StepState.Pending);
        if (next != null) _ = CaptureStepAsync(next, single: true);
    }

    [RelayCommand]
    private void ResetSequence()
    {
        if (IsRunning) _runCts?.Cancel();
        Measurements.RemoveAll(m => m.StepIndex >= 0);
        foreach (var s in Steps) { s.Captured = null; s.State = StepState.Pending; s.Stability = 0; s.Live = null; }
        Selected = null;
        RenumberObservations();
        UpdateNext();
        RebuildRows();
        Recompute(ChangeKind.Data);
    }

    // ----- Sorting -----

    public string RunLabel => IsRunning ? "Pause sequence" : (CapturedSteps == Steps.Count ? "Sequence complete" : "Run automatic sequence");

    partial void OnIsRunningChanged(bool value)
    {
        OnPropertyChanged(nameof(RunLabel));
        foreach (var s in Steps) s.Refresh();
    }

    partial void OnSortPrimaryChanged(SortField value) => RebuildRows();
    partial void OnSortPrimaryAscendingChanged(bool value) => RebuildRows();
    partial void OnSortSecondaryChanged(SortField value) => RebuildRows();
    partial void OnSortSecondaryAscendingChanged(bool value) => RebuildRows();

    [RelayCommand] private void FlipPrimary() => SortPrimaryAscending = !SortPrimaryAscending;
    [RelayCommand] private void FlipSecondary() => SortSecondaryAscending = !SortSecondaryAscending;
    [RelayCommand] private void ResortRows() => RebuildRows();

    public static string SortName(SortField f) => f switch
    {
        SortField.Capture => "Capture order",
        SortField.Reference => "Reference",
        SortField.Reading => "Reading",
        SortField.Deviation => "Deviation",
        SortField.Residual => "Residual",
        SortField.Uncertainty => "Uncertainty",
        SortField.Status => "Status",
        _ => "Direction"
    };

    private static IComparable Key(Measurement m, SortField f) => f switch
    {
        SortField.Capture => m.Id,
        SortField.Reference => m.Reference,
        SortField.Reading => m.Reading,
        SortField.Deviation => m.Deviation,
        SortField.Residual => Math.Abs(m.Residual),
        SortField.Uncertainty => m.Expanded,
        SortField.Status => (int)m.Status,
        _ => (int)m.Dir
    };

    public void RebuildRows()
    {
        var selected = Selected;
        var sorted = Measurements.ToList();
        sorted.Sort((a, b) =>
        {
            var c = Key(a, SortPrimary).CompareTo(Key(b, SortPrimary)) * (SortPrimaryAscending ? 1 : -1);
            if (c != 0) return c;
            c = Key(a, SortSecondary).CompareTo(Key(b, SortSecondary)) * (SortSecondaryAscending ? 1 : -1);
            return c != 0 ? c : a.Id.CompareTo(b.Id);
        });
        Rows.Clear();
        foreach (var m in sorted) Rows.Add(m);
        if (selected != null && Measurements.Contains(selected)) Selected = selected;
        OnPropertyChanged(nameof(CountText));
    }

    // ----- Fit, uncertainty, acceptance -----

    partial void OnFitKindChanged(FitKind value)
    {
        OnPropertyChanged(nameof(IsLinear));
        OnPropertyChanged(nameof(IsPolynomial));
        OnPropertyChanged(nameof(IsPiecewise));
        OnPropertyChanged(nameof(OrderLabel));
        OnPropertyChanged(nameof(HasOrder));
        Recompute(ChangeKind.Model);
    }

    partial void OnPolyDegreeChanged(int value) => Recompute(ChangeKind.Model);
    partial void OnSegmentsChanged(int value) => Recompute(ChangeKind.Model);
    partial void OnToleranceChanged(double value) { OnPropertyChanged(nameof(ToleranceText)); Recompute(ChangeKind.Params); }
    partial void OnRefExpandedChanged(double value) { OnPropertyChanged(nameof(RefExpandedText)); Recompute(ChangeKind.Params); }
    partial void OnEnvVariationChanged(double value) { OnPropertyChanged(nameof(EnvVariationText)); Recompute(ChangeKind.Params); }
    partial void OnRepeatabilityChanged(double value) { OnPropertyChanged(nameof(RepeatabilityText)); Recompute(ChangeKind.Params); }
    partial void OnResolutionChanged(double value) { OnPropertyChanged(nameof(ResolutionText)); Recompute(ChangeKind.Params); }

    // ----- Uncertainty input ranges and labels -----
    public double RefExpandedMin => Spec.RefExpanded * 0.2;
    public double RefExpandedMax => Spec.RefExpanded * 5;
    public double RepeatabilityMin => Spec.Noise * 0.1;
    public double RepeatabilityMax => Spec.Noise * 5;
    public double ResolutionMin => Spec.Resolution * 0.25;
    public double ResolutionMax => Spec.Resolution * 25;
    public string RefExpandedText => "±" + Spec.Format(RefExpanded) + " " + Spec.Unit;
    public string EnvVariationText => "±" + EnvVariation.ToString("F2", Palette.Inv) + " °C";
    public string RepeatabilityText => Spec.Format(Repeatability) + " " + Spec.Unit;
    public string ResolutionText => Spec.Format(Resolution) + " " + Spec.Unit;
    public string ToleranceNote => $"Acceptance limit for residuals; adjustable {Spec.Format(ToleranceMin)} … {Spec.Format(ToleranceMax)} {Spec.Unit}";
    partial void OnCoverageChanged(double value)
    {
        OnPropertyChanged(nameof(K));
        OnPropertyChanged(nameof(KText));
        OnPropertyChanged(nameof(CoverageText));
        Recompute(ChangeKind.Params);
    }

    partial void OnSelectedChanged(Measurement? value) => Changed?.Invoke(ChangeKind.Selection);

    [RelayCommand]
    private void IncreaseOrder()
    {
        if (FitKind == FitKind.Polynomial) PolyDegree = Math.Min(5, PolyDegree + 1);
        else if (FitKind == FitKind.Piecewise) Segments = Math.Min(8, Segments + 1);
    }

    [RelayCommand]
    private void DecreaseOrder()
    {
        if (FitKind == FitKind.Polynomial) PolyDegree = Math.Max(2, PolyDegree - 1);
        else if (FitKind == FitKind.Piecewise) Segments = Math.Max(2, Segments - 1);
    }

    [RelayCommand]
    private void SetModel(string kind) => FitKind = kind switch { "Linear" => FitKind.Linear, "Piecewise" => FitKind.Piecewise, _ => FitKind.Polynomial };

    [RelayCommand]
    private void IncludeAll()
    {
        _batch = true;
        foreach (var m in Measurements) m.Excluded = false;
        _batch = false;
        Recompute(ChangeKind.Data);
    }

    public void Recompute(ChangeKind kind)
    {
        if (_batch) return;
        var pts = Measurements.Where(m => !m.Excluded).Select(m => (m.Reference, m.Reading)).ToList();
        Fit = Core.Fit.Compute(FitKind, Order, pts, Spec.Min, Spec.Max);
        LinearFit = Core.Fit.Compute(FitKind.Linear, 1, pts, Spec.Min, Spec.Max);

        // Hysteresis pairs: mean ascending and descending readings at each common reference.
        Pairs.Clear();
        var groups = Measurements.Where(m => !m.Excluded && m.Dir != Direction.None)
            .GroupBy(m => Math.Round((m.Reference - Spec.Min) / Spec.Span * 1000));
        var idx = 0;
        foreach (var g in groups.OrderBy(g => g.Key))
        {
            var up = g.Where(m => m.Dir == Direction.Up).ToList();
            var dn = g.Where(m => m.Dir == Direction.Down).ToList();
            if (up.Count == 0 || dn.Count == 0) continue;
            Pairs.Add(new HysteresisPair(g.Average(m => m.Reference), up.Average(m => m.Reading - m.Reference),
                dn.Average(m => m.Reading - m.Reference), idx++));
        }
        MaxHysteresis = Pairs.Count == 0 ? 0 : Pairs.Max(p => Math.Abs(p.Width));

        // Observed repeatability: pooled standard deviation of repeated observations.
        double ss = 0; var dof = 0;
        foreach (var g in Measurements.Where(m => !m.Excluded).GroupBy(m => (m.Dir, Math.Round((m.Reference - Spec.Min) / Spec.Span * 1e6))))
        {
            var list = g.Select(m => m.Reading).ToList();
            if (list.Count < 2) continue;
            var mean = list.Average();
            ss += list.Sum(v => (v - mean) * (v - mean));
            dof += list.Count - 1;
        }
        ObservedRepeatability = dof > 0 ? Math.Sqrt(ss / dof) : 0;

        // Uncertainty budget.
        var fit = Fit;
        var uFit = fit is { Valid: true } && fit.N > 0 ? fit.S * Math.Sqrt((double)fit.P / fit.N) : 0;
        var items = new List<BudgetItem>
        {
            new() { Symbol = "u(ref)", Source = "Reference standard", Type = "B", Shape = Shape.Normal, Estimate = RefExpanded, Divisor = 2, Sensitivity = 1,
                    Basis = $"{Spec.ReferenceShort}, certificate U (k = 2)" },
            new() { Symbol = "u(env)", Source = "Environmental variation", Type = "B", Shape = Shape.Rectangular, Estimate = EnvVariation, Divisor = Math.Sqrt(3), Sensitivity = Spec.TempCoeff,
                    Basis = $"±{EnvVariation.ToString("F2", Palette.Inv)} °C ambient × {Spec.TempCoeff.ToString("G3", Palette.Inv)} {Spec.Unit}/°C" },
            new() { Symbol = "u(rep)", Source = "Sensor repeatability", Type = "A", Shape = Shape.Normal, Estimate = Repeatability, Divisor = 1, Sensitivity = 1,
                    Basis = "Standard deviation of a single reading" },
            new() { Symbol = "u(res)", Source = "Measurement resolution", Type = "B", Shape = Shape.Rectangular, Estimate = Resolution / 2, Divisor = Math.Sqrt(3), Sensitivity = 1,
                    Basis = $"Half of the {Spec.Format(Resolution)} {Spec.Unit} digit" },
            new() { Symbol = "u(fit)", Source = "Calibration curve", Type = "A", Shape = Shape.Normal, Estimate = uFit, Divisor = 1, Sensitivity = 1,
                    Basis = "Residual standard error × √(p/n)" },
            new() { Symbol = "u(hys)", Source = "Hysteresis", Type = "B", Shape = Shape.Rectangular, Estimate = MaxHysteresis / 2, Divisor = Math.Sqrt(3), Sensitivity = 1,
                    Basis = "Half the largest ascending/descending difference" },
        };
        var uc2 = items.Sum(i => i.U * i.U);
        foreach (var i in items) i.Share = uc2 > 0 ? i.U * i.U / uc2 : 0;
        var uc = Math.Sqrt(uc2);
        var ucNoFit = Math.Sqrt(Math.Max(0, uc2 - uFit * uFit));
        Budget = new Budget { Items = items, Uc = uc, K = K, Coverage = Coverage, UcNoFit = ucNoFit };
        BudgetRows.Clear();
        foreach (var i in items) BudgetRows.Add(i);
        BudgetShares.Clear();
        foreach (var i in items.OrderByDescending(i => i.Share))
            BudgetShares.Add(new ChartPoint(i.Symbol, Math.Round(i.Share * 100, 2)));

        // Acceptance of each observation against the fitted curve.
        int pass = 0, marg = 0, fail = 0, excl = 0;
        foreach (var m in Measurements)
        {
            var res = fit is { Valid: true } ? m.Reading - fit.Eval(m.Reference) : m.Reading - m.Reference;
            var uPoint = fit is { Valid: true } ? fit.MeanStdErr(m.Reference) : 0;
            var expanded = K * Math.Sqrt(ucNoFit * ucNoFit + uPoint * uPoint);
            MeasureStatus st;
            if (m.Excluded) { st = MeasureStatus.Excluded; excl++; }
            else if (Math.Abs(res) > Tolerance) { st = MeasureStatus.Fail; fail++; }
            else if (Math.Abs(res) > 0.8 * Tolerance) { st = MeasureStatus.Marginal; marg++; }
            else { st = MeasureStatus.Pass; pass++; }
            m.SetDerived(res, expanded, st);
        }
        PassCount = pass; MarginalCount = marg; FailCount = fail; ExcludedCount = excl;

        // Coefficient and statistics tables.
        CoefRows.Clear();
        if (fit is { Valid: true })
            foreach (var c in fit.Coefficients) CoefRows.Add(c);

        StatRows.Clear();
        if (fit is { Valid: true })
        {
            StatRows.Add(new StatRow("Observations n", fit.N.ToString(Palette.Inv), $"{fit.P} parameters, {fit.N - fit.P} dof"));
            StatRows.Add(new StatRow("R²", fit.R2.ToString("F7", Palette.Inv), "coefficient of determination"));
            StatRows.Add(new StatRow("Adjusted R²", fit.AdjR2.ToString("F7", Palette.Inv), "penalised for parameters"));
            StatRows.Add(new StatRow("Std. error s", Spec.Format(fit.S), Spec.Unit + ", residual standard error"));
            StatRows.Add(new StatRow("RMS residual", Spec.Format(fit.Rms), Spec.Unit));
            StatRows.Add(new StatRow("Max |residual|", Spec.Format(fit.MaxAbs), $"{Spec.Unit} · limit ±{Spec.Format(Tolerance)}"));
        }
        if (LinearFit is { Valid: true } lf)
            StatRows.Add(new StatRow("Non-linearity", (lf.MaxAbs / Spec.Span * 100).ToString("F4", Palette.Inv), "% FS, terminal-free linear"));
        StatRows.Add(new StatRow("Hysteresis", Spec.Format(MaxHysteresis), $"{Spec.Unit} · {(MaxHysteresis / Spec.Span * 100).ToString("F4", Palette.Inv)} % FS"));
        StatRows.Add(new StatRow("Repeatability sᵣ", ObservedRepeatability > 0 ? Spec.Format(ObservedRepeatability) : "—", Spec.Unit + ", pooled repeats"));

        foreach (var s in Steps) s.Refresh();

        OnPropertyChanged(nameof(ModelText));
        OnPropertyChanged(nameof(OrderText));
        OnPropertyChanged(nameof(VerdictText));
        OnPropertyChanged(nameof(VerdictFail));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(ExpandedText));
        OnPropertyChanged(nameof(UcText));
        OnPropertyChanged(nameof(HysteresisText));
        OnPropertyChanged(nameof(HysteresisPctText));
        OnPropertyChanged(nameof(FitSText));
        OnPropertyChanged(nameof(R2Text));
        OnPropertyChanged(nameof(MaxResidualText));
        OnPropertyChanged(nameof(FitInvalid));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(RunLabel));
        Changed?.Invoke(kind);
    }

    // ----- Plot view -----

    public void ResetView()
    {
        var pad = Spec.Span * 0.04;
        View.XMin = Spec.Min - pad;
        View.XMax = Spec.Max + pad;
        View.YMin = Spec.Min - pad;
        View.YMax = Spec.Max + pad;
        View.Raise();
    }

    [RelayCommand]
    private void FitView() => ResetView();

    public void ClearSelection() => Selected = null;
}
