using System;
using System.Collections.Generic;
using Avalonia;
using Aubera.Sim;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Aubera.ViewModels;

/// <summary>A rotary control on the console: a named, stepped value with live limits.</summary>
public sealed class Knob
{
    public string Name = "", Short = "", Unit = "", Format = "0";
    public Func<double> Min = () => 0, Max = () => 1, Step = () => 1, Get = () => 0;
    public Action<double> Set = _ => { };

    public double Fraction => (Get() - Min()) / Math.Max(1e-9, Max() - Min());
    public void SetSnapped(double v)
    {
        double st = Step(), lo = Min(), hi = Max();
        v = Math.Round(v / st) * st;
        Set(Math.Clamp(v, lo, hi));
    }
}

/// <summary>
/// State of the whole workstation: the scanner, the display configuration, measurements on the
/// current image, the examination record and the console's own interface state.
/// </summary>
public partial class MainViewModel : ViewModelBase
{
    public Engine E { get; } = new();
    public Exam Exam { get; } = new();

    // Display
    public readonly Rep[] PaneRep = { Rep.B, Rep.Color };
    public bool Dual;
    public int ActivePane;

    // Measurements on the live or frozen image
    public string Tool = "select";
    public readonly List<Measure> Measures = new();
    public Measure? Selected;

    // Interface
    public int UiRev;
    public double Clock;
    public string Toast = "";
    public double ToastUntil;
    public Point[]? OldOutline;
    public double TransT = 9;
    public string TransBadge = "";
    public double ProbeGlide;
    public bool Compact;
    public int SheetTab;
    public bool SheetOpen = true;

    public static readonly double[] Speeds = { 0.25, 0.5, 1, 2 };

    public readonly Knob[] Knobs;
    readonly Shot[] _shots = { new(), new() };

    [ObservableProperty] public partial bool ReviewOpen { get; set; }
    [ObservableProperty] public partial bool TextEditing { get; set; }
    [ObservableProperty] public partial string TextDraft { get; set; } = "";
    Measure? _textTarget;
    List<Measure>? _textList;
    public event Action? TextEditStarted;

    public MainViewModel()
    {
        Knobs = new[]
        {
            new Knob { Name = "GAIN", Short = "GAIN", Unit = "dB", Format = "0", Min = () => 20, Max = () => 90, Step = () => 1,
                Get = () => E.Gain, Set = v => { E.Gain = v; E.Touch(); } },
            new Knob { Name = "DEPTH", Short = "DEPTH", Unit = "cm", Format = "0.0", Min = () => E.Probe.DepthMin, Max = () => E.Probe.DepthMax, Step = () => E.Probe.DepthStep,
                Get = () => E.Depth, Set = v => E.SetDepth(v) },
            new Knob { Name = "FREQUENCY", Short = "FREQ", Unit = "MHz", Format = "0.0", Min = () => E.Probe.FreqMin, Max = () => E.Probe.FreqMax, Step = () => 0.5,
                Get = () => E.Freq, Set = v => { E.Freq = v; E.Touch(); } },
            new Knob { Name = "DYN RANGE", Short = "DYN", Unit = "dB", Format = "0", Min = () => 36, Max = () => 84, Step = () => 2,
                Get = () => E.DynRange, Set = v => { E.DynRange = v; E.Touch(); } },
            new Knob { Name = "FOCUS", Short = "FOCUS", Unit = "cm", Format = "0.0#", Min = () => E.Probe.DepthStep, Max = () => E.Depth, Step = () => E.Probe.DepthStep / 2,
                Get = () => E.Focus, Set = v => { E.Focus = v; E.Touch(); } },
        };
        ProbeGlide = Array.IndexOf(ProbeSpec.All, E.Probe);
        ApplyWants();
    }

    public void Bump() => UiRev++;

    public void Say(string text)
    {
        Toast = text; ToastUntil = Clock + 2.2;
        Bump();
    }

    // ─────────────────────────────────────────────── frame loop

    /// <summary>Advances the workstation. Returns true when the imaging display changed.</summary>
    public bool Tick(double dt)
    {
        Clock += dt;
        bool changed = !ReviewOpen && E.Tick(dt);
        if (TransT < 1.6) { TransT += dt / 0.9; changed = true; UiRev++; }
        double target = Array.IndexOf(ProbeSpec.All, E.Probe);
        if (Math.Abs(ProbeGlide - target) > 0.003) { ProbeGlide += (target - ProbeGlide) * Math.Min(1, dt * 9); UiRev++; }
        else ProbeGlide = target;
        if (Toast.Length > 0 && Clock > ToastUntil) { Toast = ""; changed = true; UiRev++; }
        if ((int)(Clock / 20) != (int)((Clock - dt) / 20)) UiRev++;   // keeps the status clock current
        return changed;
    }

    /// <summary>Describes what imaging pane 0 or 1 currently shows.</summary>
    public Shot ShotFor(int pane)
    {
        var s = _shots[pane];
        var rep = PaneRep[pane];
        s.F = E.F; s.Rep = rep; s.Tint = E.Tint;
        s.Image = rep == Rep.Color ? E.BmpColor : E.BmpGray;
        s.Trace = rep == Rep.M ? E.BmpM : rep == Rep.Pw ? E.BmpPw : null;
        var fr = E.Frozen ? E.Frame(E.CineIndex) : null;
        s.TraceCursor = fr?.TraceCol ?? -1;
        s.Measures = Measures;
        s.ProbeModel = E.Probe.Model; s.PresetName = E.Preset.Name; s.PresetKey = E.Preset.Key;
        s.Gain = E.Gain; s.Freq = E.Freq; s.DynRange = E.DynRange; s.Focus = E.Focus;
        s.ColorScale = E.ColorScale; s.ColorOpacity = E.ColorOpacity; s.Fps = E.Fps;
        s.MLineU = E.MLineU; s.GateU = E.GateU; s.GateR = E.GateR;
        s.BoxU0 = E.BoxU0; s.BoxU1 = E.BoxU1; s.BoxR0 = E.BoxR0; s.BoxR1 = E.BoxR1;
        s.T = fr?.T ?? E.T; s.HeartRate = E.Scene.HeartRate; s.PwPsv = E.PwPsv; s.PwEdv = E.PwEdv;
        s.Frozen = E.Frozen; s.FrameIndex = E.CineIndex; s.FrameCount = E.CineCount;
        return s;
    }

    // ─────────────────────────────────────────────── imaging controls

    void ApplyWants()
    {
        bool g = false, c = false, m = false, p = false;
        for (int i = 0; i < (Dual ? 2 : 1); i++)
            switch (PaneRep[i])
            {
                case Rep.B: g = true; break;
                case Rep.Color: c = true; break;
                case Rep.M: g = true; m = true; break;
                case Rep.Pw: g = true; p = true; break;
            }
        E.WantGray = g; E.WantColor = c; E.WantM = m; E.WantPw = p;
        E.Touch();
    }

    public void SetRep(Rep rep)
    {
        PaneRep[ActivePane] = rep;
        ApplyWants();
        Bump();
    }

    public void ToggleDual()
    {
        Dual = !Dual;
        if (!Dual) ActivePane = 0;
        else if (PaneRep[0] == PaneRep[1]) PaneRep[1] = PaneRep[0] == Rep.B ? Rep.Color : Rep.B;
        ApplyWants();
        Bump();
    }

    public void SetActivePane(int i)
    {
        if (!Dual || i == ActivePane) return;
        ActivePane = i;
        Bump();
    }

    public void SetTgc(int i, double v) { E.Tgc[i] = Math.Clamp(v, -1, 1); E.Touch(); }
    public void ResetTgc() { Array.Clear(E.Tgc); E.Touch(); Bump(); }
    public void SetColorScale(double v) { E.ColorScale = Math.Clamp(Math.Round(v / 2) * 2, 10, 120); E.Touch(); }
    public void SetColorOpacity(double v) { E.ColorOpacity = Math.Clamp(v, 0.1, 1); E.Touch(); }
    public void CycleTint() { E.Tint = (E.Tint + 1) % Palettes.Gray.Length; E.Touch(); Bump(); }

    public void ToggleFreeze()
    {
        bool on = !E.Frozen;
        E.Freeze(on);
        if (!on) { Measures.Clear(); Selected = null; Tool = "select"; }
        Bump();
    }

    public void TogglePlay()
    {
        if (!E.Frozen || E.CineCount < 2) return;
        E.Playing = !E.Playing;
        Bump();
    }

    public void CycleSpeed()
    {
        int i = Array.IndexOf(Speeds, E.PlaySpeed);
        E.PlaySpeed = Speeds[(i + 1) % Speeds.Length];
        Bump();
    }

    // ─────────────────────────────────────────────── presets and transducers

    void BeginTransition(string badge)
    {
        OldOutline = E.F.Outline();
        TransT = 0; TransBadge = badge;
    }

    void LoadExam(Preset preset, ProbeSpec probe)
    {
        bool probeChanged = probe != E.Probe;
        BeginTransition(probeChanged ? probe.Model + " · " + probe.Name.ToUpperInvariant() + " ACTIVE" : preset.Name.ToUpperInvariant() + " PRESET");
        E.Load(preset, probe);
        Measures.Clear(); Selected = null; Tool = "select";
        ApplyWants();
        Bump();
    }

    public bool Supports(ProbeSpec probe, string presetKey) => Array.IndexOf(probe.Presets, presetKey) >= 0;

    public void SelectPreset(string key)
    {
        var preset = Preset.Get(key);
        if (preset == E.Preset) return;
        var probe = Supports(E.Probe, key) ? E.Probe : ProbeSpec.Get(preset.Probe);
        LoadExam(preset, probe);
    }

    public void SelectProbe(string key)
    {
        var probe = ProbeSpec.Get(key);
        if (probe == E.Probe) return;
        var preset = Supports(probe, E.Preset.Key) ? E.Preset : Preset.Get(probe.Presets[0]);
        LoadExam(preset, probe);
    }

    public void MoveProbe(double dx, double dy)
    {
        if (E.Frozen) return;
        var s = E.Scene;
        E.Pose.X = Math.Clamp(E.Pose.X + dx, s.MapX0 + 0.4, s.MapX1 - 0.4);
        E.Pose.Y = Math.Clamp(E.Pose.Y + dy, s.MapY0 + 0.4, s.MapY1 - 0.4);
    }

    public void RotateProbe(double deg)
    {
        if (E.Frozen) return;
        while (deg > 180) deg -= 360;
        while (deg <= -180) deg += 360;
        E.Pose.Rot = deg;
    }

    public void TiltProbe(double deg)
    {
        if (E.Frozen) return;
        E.Pose.Tilt = Math.Clamp(deg, -40, 40);
    }

    // ─────────────────────────────────────────────── measurements and annotations

    public void SetTool(string tool)
    {
        Tool = tool;
        if (tool != "select" && !E.Frozen) E.Freeze(true);
        Bump();
    }

    public static string NextLabel(MeasureKind kind, List<Measure> list)
    {
        string prefix = kind switch { MeasureKind.Distance => "D", MeasureKind.Ellipse => "E", MeasureKind.Trace => "T", MeasureKind.Angle => "A", _ => "N" };
        int max = 0;
        foreach (var m in list)
            if (m.Kind == kind && m.Label.Length > 1 && int.TryParse(m.Label.AsSpan(1), out int n) && n > max) max = n;
        return prefix + (max + 1);
    }

    public void DeleteSelected()
    {
        if (Measures.Count == 0) return;
        var m = Selected != null && Measures.Contains(Selected) ? Selected : Measures[^1];
        Measures.Remove(m);
        Selected = null;
        Bump();
    }

    public void ClearMeasures()
    {
        Measures.Clear(); Selected = null;
        Bump();
    }

    public void BeginText(Measure m, List<Measure> list)
    {
        _textTarget = m; _textList = list;
        TextDraft = m.Text;
        TextEditing = true;
        TextEditStarted?.Invoke();
    }

    [RelayCommand]
    void CommitText()
    {
        if (_textTarget != null)
        {
            _textTarget.Text = (TextDraft ?? "").Trim();
            if (_textTarget.Text.Length == 0) _textList?.Remove(_textTarget);
        }
        EndText();
    }

    [RelayCommand]
    void CancelText()
    {
        if (_textTarget != null && _textTarget.Text.Length == 0) _textList?.Remove(_textTarget);
        EndText();
    }

    void EndText()
    {
        _textTarget = null; _textList = null;
        TextEditing = false;
        Bump();
    }

    // ─────────────────────────────────────────────── examination record

    /// <summary>Stores the displayed frame, or the most recent second and a half as a sequence.</summary>
    public void Store(bool clip)
    {
        if (E.CineCount == 0) return;
        int idx = E.Frozen ? E.CineIndex : E.CineCount - 1;
        int from = clip ? Math.Max(0, idx - 44) : idx;
        var src = ShotFor(ActivePane);
        var c = new Capture
        {
            Id = Exam.NextId++, Time = DateTime.Now, Frames = E.CopyFrames(from, idx),
            F = src.F, Rep = src.Rep, Tint = src.Tint, Image = Field.NewBitmap(),
            Trace = src.Trace != null ? Capture.CopyBitmap(src.Trace) : null,
            TraceCursor = E.Frozen ? src.TraceCursor : E.TraceCol,
            ProbeModel = src.ProbeModel, PresetName = src.PresetName, PresetKey = src.PresetKey,
            Gain = src.Gain, Freq = src.Freq, DynRange = src.DynRange, Focus = src.Focus,
            ColorScale = src.ColorScale, ColorOpacity = src.ColorOpacity, Fps = src.Fps,
            MLineU = src.MLineU, GateU = src.GateU, GateR = src.GateR,
            BoxU0 = src.BoxU0, BoxU1 = src.BoxU1, BoxR0 = src.BoxR0, BoxR1 = src.BoxR1,
            HeartRate = src.HeartRate, PwPsv = src.PwPsv, PwEdv = src.PwEdv, Frozen = true,
        };
        c.Index = c.Frames.Length - 1;
        foreach (var m in Measures) c.Measures.Add(m.Clone());
        c.Render();
        Exam.Items.Add(c);
        Say(c.IsClip ? "Sequence " + c.Id + " stored · " + c.Frames.Length + " frames" : "Image " + c.Id + " stored");
    }

    public void OpenReview() { ReviewOpen = true; Bump(); }
    public void CloseReview() { ReviewOpen = false; Bump(); }

    // ─────────────────────────────────────────────── compact console

    public void SelectTab(int i)
    {
        if (SheetTab == i && SheetOpen) SheetOpen = false;
        else { SheetTab = i; SheetOpen = true; }
        Bump();
    }
}
