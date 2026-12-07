using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Etalon.Core;

namespace Etalon.ViewModels;

/// <summary>A point for the Pro charts. Its getters are read by property name, so keep them through trimming.</summary>
public sealed class ChartPoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(ChartPoint))]
    public ChartPoint(string label, double value, IBrush? brush = null)
    {
        Label = label;
        Value = value;
        Brush = brush ?? Palette.GraphiteBrush;
    }

    public string Label { get; }
    public double Value { get; }
    public IBrush Brush { get; }
}

// ---------------------------------------------------------------- History

public partial class HistoryEntry : ObservableObject
{
    public required DateTime Date { get; init; }
    public required string Id { get; init; }
    public required double[] Refs { get; init; }
    public required double[] Devs { get; init; }
    public required double ZeroError { get; init; }
    public required double Sensitivity { get; init; }
    public required double Repeatability { get; init; }
    public required double MaxDev { get; init; }
    public required string Result { get; init; }
    public required bool Adjusted { get; init; }
    public required bool IsCurrent { get; init; }
    public required string Operator { get; init; }
    public required double Ambient { get; init; }
    [ObservableProperty] public partial bool Selected { get; set; }
    public string DateText => Date.ToString("dd MMM yyyy", Palette.Inv);
    public string ShortDate => Date.ToString("MMM yy", Palette.Inv);
}

public partial class HistoryModel : ObservableObject
{
    public HistoryModel(SensorSession session)
    {
        Session = session;
        Build();
        session.Changed += k => { if (k is ChangeKind.Data or ChangeKind.Capture) UpdateCurrent(); };
    }

    public SensorSession Session { get; }
    public SensorSpec Spec => Session.Spec;
    public ObservableCollection<HistoryEntry> Entries { get; } = [];
    public ObservableCollection<ChartPoint> ZeroSeries { get; } = [];
    public ObservableCollection<ChartPoint> RepeatSeries { get; } = [];
    public ObservableCollection<ChartPoint> MaxDevSeries { get; } = [];
    [ObservableProperty] public partial HistoryEntry? Focused { get; set; }
    public event Action? Changed;

    public double AsFoundLimit => Math.Round(Spec.Span * 0.006, Spec.Decimals);
    public double DriftPerYear { get; private set; }
    public string DriftText => Palette.Signed(DriftPerYear, Spec.Decimals) + " " + Spec.Unit + " per year";
    public string DriftNote => $"Zero error regression since the last adjustment ({LastAdjust:MMM yyyy})";
    public string RepeatTrendText { get; private set; } = "";
    public string LimitText => "±" + Spec.Format(AsFoundLimit) + " " + Spec.Unit + " as-found limit";
    public DateTime LastAdjust { get; private set; }
    public string FocusTitle => Focused == null ? "" : $"{Focused.Id} · {Focused.DateText}";
    public string FocusZero => Focused == null ? "" : Palette.Signed(Focused.ZeroError, Spec.Decimals) + " " + Spec.Unit;
    public string FocusMax => Focused == null ? "" : Spec.Format(Focused.MaxDev) + " " + Spec.Unit;
    public string FocusRepeat => Focused == null ? "" : Spec.Format(Focused.Repeatability) + " " + Spec.Unit;
    public string FocusSens => Focused == null ? "" : Focused.Sensitivity.ToString("F6", Palette.Inv);
    public string FocusResult => Focused?.Result ?? "";
    public string FocusMeta => Focused == null ? "" : $"Operator {Focused.Operator} · ambient {Focused.Ambient.ToString("F1", Palette.Inv)} °C";

    private static readonly string[] Operators = ["I. Brandauer", "L. Ochsner", "M. Vuilleumier", "S. Keller", "R. Amstutz"];

    private void Build()
    {
        var rng = new Rng(500 + (int)Spec.Kind * 31);
        var start = new DateTime(2022, 2, 14);
        var now = new DateTime(2026, 12, 7);
        var dates = new List<DateTime>();
        for (var i = 0; i < 9; i++) dates.Add(start.AddDays(i * 182 + (int)(rng.Gauss() * 9)));
        var adjustIndex = 4;
        LastAdjust = dates[adjustIndex];
        var refs = Enumerable.Range(0, 11).Select(i => Spec.Min + Spec.Span * i / 10).ToArray();
        var years = (now - LastAdjust).TotalDays / 365.25;
        var rate = Spec.Offset * 0.6 / years;   // drift that brings today's offset to the present value

        for (var i = 0; i < dates.Count; i++)
        {
            var d = dates[i];
            double offset, gain;
            if (i < adjustIndex)
            {
                var y = (d - start).TotalDays / 365.25;
                offset = Spec.Offset * 0.45 + rate * 1.4 * y;
                gain = Spec.Gain * (0.55 + 0.25 * y);
            }
            else
            {
                var y = (d - LastAdjust).TotalDays / 365.25;
                offset = Spec.Offset * 0.4 + rate * y;
                gain = Spec.Gain * (0.6 + 0.4 * y / years);
            }
            var sigma = Spec.Noise * (0.62 + 0.38 * (d - start).TotalDays / (now - start).TotalDays) * (1 + 0.08 * rng.Gauss());
            var devs = refs.Select(x =>
            {
                var u = (x - Spec.Min) / Spec.Span;
                var e = Spec.Response(x, Direction.Up) - x - Spec.Offset - Spec.Gain * Spec.Span * u;
                return offset + gain * Spec.Span * u + e + rng.Gauss() * sigma;
            }).ToArray();
            var maxDev = devs.Max(Math.Abs);
            var adjusted = i == adjustIndex;
            Entries.Add(new HistoryEntry
            {
                Date = d, Id = $"CAL-{d:yyyy}-{d:MMdd}-{(i % 3) + 1:00}", Refs = refs, Devs = devs,
                ZeroError = devs[0], Sensitivity = 1 + (devs[^1] - devs[0]) / Spec.Span, Repeatability = Math.Abs(sigma),
                MaxDev = maxDev, Adjusted = adjusted,
                Result = adjusted ? "ADJUSTED" : maxDev > AsFoundLimit ? "OUT OF LIMIT" : "IN LIMIT",
                IsCurrent = false, Operator = Operators[(i * 3 + (int)Spec.Kind) % Operators.Length],
                Ambient = 22.6 + rng.Gauss() * 0.4
            });
        }
        UpdateCurrent();
        Entries[^1].Selected = true;
        Entries[^4].Selected = true;
        Entries[2].Selected = true;
        foreach (var e in Entries) e.PropertyChanged += (_, a) => { if (a.PropertyName == nameof(HistoryEntry.Selected)) Changed?.Invoke(); };
        Focused = Entries[^1];
    }

    /// <summary>Rebuilds today's entry from the live session so edits flow into the history.</summary>
    private void UpdateCurrent()
    {
        var refs = Enumerable.Range(0, 11).Select(i => Spec.Min + Spec.Span * i / 10).ToArray();
        var devs = refs.Select(x =>
        {
            var obs = Session.Measurements.Where(m => !m.Excluded && Math.Abs(m.Reference - x) < Spec.Span * 1e-4).ToList();
            if (obs.Count > 0) return obs.Average(m => m.Reading - m.Reference);
            return Session.Fit is { Valid: true } f ? f.Eval(x) - x : Spec.Response(x, Direction.None) - x;
        }).ToArray();
        var sigma = Session.ObservedRepeatability > 0 ? Session.ObservedRepeatability : Session.Repeatability;
        var today = new DateTime(2026, 12, 7);
        var current = new HistoryEntry
        {
            Date = today, Id = "CAL-2026-1207-04", Refs = refs, Devs = devs, ZeroError = devs[0],
            Sensitivity = 1 + (devs[^1] - devs[0]) / Spec.Span, Repeatability = sigma, MaxDev = devs.Max(Math.Abs),
            Adjusted = false, Result = devs.Max(Math.Abs) > AsFoundLimit ? "OUT OF LIMIT" : "IN LIMIT", IsCurrent = true,
            Operator = "M. Vuilleumier", Ambient = 23.0
        };
        var existing = Entries.FirstOrDefault(e => e.IsCurrent);
        var wasSelected = existing?.Selected ?? true;
        var wasFocused = existing != null && Focused == existing;
        if (existing != null) Entries.Remove(existing);
        current.Selected = wasSelected;
        current.PropertyChanged += (_, a) => { if (a.PropertyName == nameof(HistoryEntry.Selected)) Changed?.Invoke(); };
        Entries.Add(current);
        if (wasFocused) Focused = current;

        // Long-term drift since the last adjustment.
        var since = Entries.Where(e => e.Date >= LastAdjust).ToList();
        if (since.Count >= 2)
        {
            var xs = since.Select(e => (e.Date - LastAdjust).TotalDays / 365.25).ToArray();
            var ys = since.Select(e => e.ZeroError).ToArray();
            var mx = xs.Average(); var my = ys.Average();
            var sxy = xs.Zip(ys, (a, b) => (a - mx) * (b - my)).Sum();
            var sxx = xs.Sum(a => (a - mx) * (a - mx));
            DriftPerYear = sxx > 0 ? sxy / sxx : 0;
        }
        var first = Entries[0].Repeatability;
        var last = Entries[^1].Repeatability;
        RepeatTrendText = $"{Spec.Format(first)} → {Spec.Format(last)} {Spec.Unit} ({Palette.Signed((last / first - 1) * 100, 0)} % since {Entries[0].Date:yyyy})";

        ZeroSeries.Clear(); RepeatSeries.Clear(); MaxDevSeries.Clear();
        foreach (var e in Entries)
        {
            ZeroSeries.Add(new ChartPoint(e.ShortDate, e.ZeroError));
            RepeatSeries.Add(new ChartPoint(e.ShortDate, e.Repeatability));
            MaxDevSeries.Add(new ChartPoint(e.ShortDate, e.MaxDev, Palette.B(e.Adjusted ? Palette.Warn : e.MaxDev > AsFoundLimit ? Palette.Fail : Palette.Ok)));
        }
        OnPropertyChanged(nameof(DriftText));
        OnPropertyChanged(nameof(RepeatTrendText));
        RaiseFocus();
        Changed?.Invoke();
    }

    partial void OnFocusedChanged(HistoryEntry? value) => RaiseFocus();

    private void RaiseFocus()
    {
        OnPropertyChanged(nameof(FocusTitle));
        OnPropertyChanged(nameof(FocusZero));
        OnPropertyChanged(nameof(FocusMax));
        OnPropertyChanged(nameof(FocusRepeat));
        OnPropertyChanged(nameof(FocusSens));
        OnPropertyChanged(nameof(FocusResult));
        OnPropertyChanged(nameof(FocusMeta));
    }

    [RelayCommand]
    private void SelectAll() { foreach (var e in Entries) e.Selected = true; }

    [RelayCommand]
    private void SelectLatest()
    {
        foreach (var e in Entries) e.Selected = false;
        foreach (var e in Entries.Skip(Entries.Count - 3)) e.Selected = true;
    }
}

// ---------------------------------------------------------------- Comparison

public sealed class Characteristic(string name, string unit, Func<SensorSpec, CompareEntry, double> value, string note)
{
    public string Name { get; } = name;
    public string Unit { get; } = unit;
    public string Note { get; } = note;
    public double Of(CompareEntry e) => value(e.Spec, e);
}

public partial class CompareEntry : ObservableObject
{
    public CompareEntry(SensorSession session) { Session = session; }
    public SensorSession Session { get; }
    public SensorSpec Spec => Session.Spec;
    public string Name => Spec.ShortName;
    public string Code => Spec.Code;
    public IBrush Brush => Palette.B(Spec.Color);
    [ObservableProperty] public partial bool Included { get; set; } = true;
    public double[] RefPct { get; } = new double[11];
    public double[] RespPct { get; } = new double[11];
    public double[] DevPct { get; } = new double[11];
    public Fit? NormFit { get; set; }
    public double MaxErr { get; set; }
    public double NonLin { get; set; }
}

public partial class CompareModel : ObservableObject
{
    private readonly Rng _rng = new(4242);

    public CompareModel(IEnumerable<SensorSession> sessions)
    {
        foreach (var s in sessions)
        {
            var e = new CompareEntry(s);
            e.PropertyChanged += (_, a) => { if (a.PropertyName == nameof(CompareEntry.Included)) { RebuildBars(); Changed?.Invoke(); } };
            Entries.Add(e);
        }
        Characteristics =
        [
            new Characteristic("Max error", "% FS", (_, e) => e.MaxErr, "as found"),
            new Characteristic("Non-linearity", "% FS", (_, e) => e.NonLin, "vs best straight line"),
            new Characteristic("Hysteresis", "% FS", (s, _) => 2 * s.Hysteresis / s.Span * 100, "loop width, mid-range"),
            new Characteristic("Repeatability", "% FS", (s, _) => s.Noise / s.Span * 100, "1 σ"),
            new Characteristic("Response t₉₀", "s", (s, _) => 2.303 * s.Tau, "first-order"),
            new Characteristic("Drift", "% FS/d", (s, _) => s.DriftPerHour * 24 / s.Span * 100, "per day"),
            new Characteristic("Resolution", "% FS", (s, _) => s.Resolution / s.Span * 100, "one digit"),
        ];
        Generate(11);
    }

    public ObservableCollection<CompareEntry> Entries { get; } = [];
    public IReadOnlyList<Characteristic> Characteristics { get; }
    public ObservableCollection<ChartPoint> ErrorBars { get; } = [];
    public int Revealed { get; private set; } = 11;
    public double SharedPct { get; private set; } = double.NaN;
    [ObservableProperty] public partial bool Running { get; set; }
    [ObservableProperty] public partial string SharedText { get; set; } = "—";
    [ObservableProperty] public partial CompareEntry? Highlight { get; set; }
    public string RunLabel => Running ? "Calibrating…" : "Run comparative calibration";
    public event Action? Changed;

    partial void OnRunningChanged(bool value) => OnPropertyChanged(nameof(RunLabel));
    partial void OnHighlightChanged(CompareEntry? value) => Changed?.Invoke();

    private void Generate(int reveal)
    {
        foreach (var e in Entries)
        {
            var s = e.Spec;
            var pts = new List<(double, double)>();
            for (var i = 0; i <= 10; i++)
            {
                var x = s.Min + s.Span * i / 10;
                var y = s.Quantise(s.Response(x, Direction.Up) + _rng.Gauss() * s.NoiseAt(x, s.Noise), s.Resolution);
                e.RefPct[i] = i * 10;
                e.RespPct[i] = (y - s.Min) / s.Span * 100;
                e.DevPct[i] = (y - x) / s.Span * 100;
                pts.Add((e.RefPct[i], e.RespPct[i]));
            }
            e.NormFit = Fit.Compute(FitKind.Polynomial, 3, pts, 0, 100);
            e.MaxErr = e.DevPct.Max(Math.Abs);
            var lin = Fit.Compute(FitKind.Linear, 1, pts, 0, 100);
            e.NonLin = lin.Valid ? lin.MaxAbs : 0;
        }
        Revealed = reveal;
        RebuildBars();
        Changed?.Invoke();
    }

    private void RebuildBars()
    {
        ErrorBars.Clear();
        foreach (var e in Entries.Where(e => e.Included))
            ErrorBars.Add(new ChartPoint(e.Code, Math.Round(e.MaxErr, 4), e.Brush));
    }

    [RelayCommand]
    private async Task Run()
    {
        if (Running) return;
        Running = true;
        Generate(0);
        for (var i = 0; i <= 10; i++)
        {
            for (var f = 0; f <= 8; f++)
            {
                SharedPct = i == 0 ? 0 : (i - 1) * 10 + 10 * f / 8.0;
                SharedText = SharedPct.ToString("F1", Palette.Inv) + " % of span";
                Changed?.Invoke();
                await Task.Delay(24);
            }
            Revealed = i + 1;
            Changed?.Invoke();
            await Task.Delay(110);
        }
        SharedPct = double.NaN;
        SharedText = "—";
        Running = false;
        Changed?.Invoke();
    }

    [RelayCommand]
    private void ToggleAll()
    {
        var all = Entries.All(e => e.Included);
        foreach (var e in Entries) e.Included = !all || e == Entries[0];
    }
}
