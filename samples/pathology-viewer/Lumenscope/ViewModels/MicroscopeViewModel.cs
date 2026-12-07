using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lumenscope.Controls;
using Lumenscope.Engine;
using Lumenscope.Models;

namespace Lumenscope.ViewModels;

public enum SideTab { Stain, Focus, Annotate, Analysis, Journal, Specimen }

/// <summary>The single-slide workspace: optics, stain lab, focus, annotations, journal and analysis.</summary>
public sealed partial class MicroscopeViewModel : ViewModelBase
{
    readonly HashSet<string> _seeded = new();
    bool _syncing;

    public MicroscopeViewModel()
    {
        Viewport = new Viewport(SpecimenCatalogue.All[0]);
        Viewport.Changed += OnViewportChanged;
        Annotations.CollectionChanged += (_, _) => RefreshAnnotations();
        Journal.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasJournal));
        SelectedTool = Tools[0];
        SelectedStain = StainOptions[0];
        InkColour = Palette[0];
        Seed(Viewport.Specimen);
        UpdateReadouts();
    }

    public Viewport Viewport { get; }
    public Specimen Specimen => Viewport.Specimen;

    public void Open(Specimen s)
    {
        if (Viewport.Specimen != s) { Viewport.Specimen = s; Analysis = null; Overlay.Result = null; }
        Seed(s);
        RefreshAnnotations();
        SpecimenChanged();
    }

    void SpecimenChanged()
    {
        OnPropertyChanged(nameof(Specimen));
        OnPropertyChanged(nameof(MarkerText));
    }

    void OnViewportChanged(ViewportChange c)
    {
        if (c == ViewportChange.Focus && !_syncing) { _syncing = true; Focus = Viewport.Focus; _syncing = false; }
        if (c == ViewportChange.Specimen) SpecimenChanged();
        UpdateReadouts();
    }

    // ─────────────────────────────── optics ───────────────────────────────

    public double[] Presets { get; } = { 2, 4, 10, 20, 40 };
    public ObjectiveItem[] Objectives { get; } = { new(2), new(4), new(10), new(20), new(40) };

    [ObservableProperty] public partial string MagnificationText { get; set; } = "";
    [ObservableProperty] public partial string FieldText { get; set; } = "";
    [ObservableProperty] public partial double RotationDegrees { get; set; }
    [ObservableProperty] public partial double ActivePreset { get; set; }

    void UpdateReadouts()
    {
        var vp = Viewport;
        MagnificationText = $"{vp.Magnification:0.0}×";
        double fw = vp.ScreenSize.Width * vp.UmPerPx;
        FieldText = $"field {Annotation.FormatLength(fw)} · {vp.UmPerPx:0.000} µm/px";
        _syncing = true;
        RotationDegrees = Math.Round(vp.Rotation * 180 / Math.PI);
        _syncing = false;
        double best = 0;
        foreach (var p in Presets) if (Math.Abs(Math.Log(vp.Magnification / p)) < 0.08) best = p;
        ActivePreset = best;
        foreach (var o in Objectives) o.IsActive = o.Magnification == best;
    }

    partial void OnRotationDegreesChanged(double value)
    {
        if (_syncing) return;
        Viewport.Set(Viewport.CenterX, Viewport.CenterY, Viewport.UmPerPx, value * Math.PI / 180);
    }

    [RelayCommand] void Zoom(double mag) => Viewport.ZoomToMagnification(mag);
    [RelayCommand] void ZoomIn() => Viewport.ZoomAt(new Point(Viewport.ScreenSize.Width / 2, Viewport.ScreenSize.Height / 2), 1.6);
    [RelayCommand] void ZoomOut() => Viewport.ZoomAt(new Point(Viewport.ScreenSize.Width / 2, Viewport.ScreenSize.Height / 2), 1 / 1.6);
    [RelayCommand] void RotateLeft() => Viewport.FlyTo(Viewport.CenterX, Viewport.CenterY, Viewport.Magnification, Viewport.Rotation - Math.PI / 12, 0.35);
    [RelayCommand] void RotateRight() => Viewport.FlyTo(Viewport.CenterX, Viewport.CenterY, Viewport.Magnification, Viewport.Rotation + Math.PI / 12, 0.35);
    [RelayCommand] void HomeView() => Viewport.FlyTo(Specimen.HomeX, Specimen.HomeY, Specimen.HomeMagnification, 0, 0.9);

    // ─────────────────────────────── tools ───────────────────────────────

    public ToolItem[] Tools => ToolItem.All;
    [ObservableProperty] public partial ToolItem SelectedTool { get; set; }
    [ObservableProperty] public partial CanvasTool Tool { get; set; }
    partial void OnSelectedToolChanged(ToolItem value) { if (value != null) Tool = value.Tool; }

    public void UseTool(CanvasTool t) => SelectedTool = Tools.First(x => x.Tool == t);

    // ─────────────────────────────── stain lab ───────────────────────────────

    public StainOption[] StainOptions => StainOption.All;
    [ObservableProperty] public partial StainOption SelectedStain { get; set; }
    [ObservableProperty] public partial double Brightness { get; set; }
    [ObservableProperty] public partial double Contrast { get; set; } = 1;
    [ObservableProperty] public partial double Temperature { get; set; }
    [ObservableProperty] public partial double Tint { get; set; }
    [ObservableProperty] public partial double Counterstain { get; set; } = 1;
    [ObservableProperty] public partial double Primary { get; set; } = 1;

    public string MarkerText => $"{Specimen.Marker} — {Specimen.MarkerNote}";

    partial void OnSelectedStainChanged(StainOption value) { if (value != null) Viewport.Profile.TransitionTo(value.Kind); }
    partial void OnBrightnessChanged(double value) => ApplyAdjust();
    partial void OnContrastChanged(double value) => ApplyAdjust();
    partial void OnTemperatureChanged(double value) => ApplyAdjust();
    partial void OnTintChanged(double value) => ApplyAdjust();
    partial void OnCounterstainChanged(double value) => ApplyAdjust();
    partial void OnPrimaryChanged(double value) => ApplyAdjust();

    void ApplyAdjust() => Viewport.Profile.SetAdjust((float)Brightness, (float)Contrast, (float)Temperature, (float)Tint, (float)Counterstain, (float)Primary);

    [RelayCommand]
    void ResetStain()
    {
        Brightness = 0; Contrast = 1; Temperature = 0; Tint = 0; Counterstain = 1; Primary = 1;
    }

    // ─────────────────────────────── focus ───────────────────────────────

    [ObservableProperty] public partial double Focus { get; set; }
    partial void OnFocusChanged(double value)
    {
        OnPropertyChanged(nameof(FocusText));
        if (!_syncing) Viewport.SetFocus(value);
    }

    public string FocusText => Math.Abs(Focus) < 0.25
        ? "In focus at the mid-plane of the 4 µm section."
        : $"Focal plane {(Focus > 0 ? "above" : "below")} the mid-plane by {Math.Abs(Focus):0.0} µm: nuclei at that depth sharpen, others blur and fade.";

    [RelayCommand] void AutoFocus() => Focus = 0;
    [RelayCommand] void FocusStep(double d) => Focus = Math.Clamp(Math.Round((Focus + d) * 4) / 4, -4, 4);

    // ─────────────────────────────── annotations ───────────────────────────────

    public ObservableCollection<Annotation> Annotations { get; } = new();
    public ObservableCollection<Annotation> SpecimenAnnotations { get; } = new();
    public ColourSwatch[] Palette { get; } = Annotation.Palette.Select(h => new ColourSwatch(h)).ToArray();

    [ObservableProperty] public partial ColourSwatch InkColour { get; set; }
    [ObservableProperty] public partial Annotation? SelectedAnnotation { get; set; }
    [ObservableProperty] public partial bool ShowAnnotations { get; set; } = true;

    public string InkHex => InkColour?.Hex ?? Annotation.Palette[0];
    partial void OnInkColourChanged(ColourSwatch value)
    {
        OnPropertyChanged(nameof(InkHex));
        if (SelectedAnnotation != null && value != null) SelectedAnnotation.Colour = value.Hex;
    }

    partial void OnSelectedAnnotationChanged(Annotation? oldValue, Annotation? newValue)
    {
        if (oldValue != null) oldValue.IsSelected = false;
        if (newValue != null) newValue.IsSelected = true;
        OnPropertyChanged(nameof(HasSelection));
    }

    public bool HasSelection => SelectedAnnotation != null;

    void RefreshAnnotations()
    {
        SpecimenAnnotations.Clear();
        foreach (var a in Annotations) if (a.SpecimenId == Specimen.Id) SpecimenAnnotations.Add(a);
        OnPropertyChanged(nameof(HasAnnotations));
    }

    public bool HasAnnotations => SpecimenAnnotations.Count > 0;

    [RelayCommand]
    void DeleteAnnotation(Annotation? a)
    {
        a ??= SelectedAnnotation;
        if (a == null) return;
        Annotations.Remove(a);
        if (SelectedAnnotation == a) SelectedAnnotation = null;
    }

    [RelayCommand] void ToggleAnnotationVisible(Annotation a) => a.IsVisible = !a.IsVisible;

    [RelayCommand]
    void GoToAnnotation(Annotation a)
    {
        SelectedAnnotation = a;
        var b = a.Bounds();
        double span = Math.Max(Math.Max(b.Width, b.Height) * 1.8, 60);
        double mag = Math.Clamp(10.0 / (span / Math.Max(200, Math.Min(Viewport.ScreenSize.Width, Viewport.ScreenSize.Height))), 1, 60);
        Viewport.FlyTo(b.Center.X, b.Center.Y, mag);
    }

    [RelayCommand] void PickColour(ColourSwatch c) => InkColour = c;

    // ─────────────────────────────── journal ───────────────────────────────

    public ObservableCollection<JournalEntry> Journal { get; } = new();
    public bool HasJournal => Journal.Count > 0;
    [ObservableProperty] public partial JournalEntry? SelectedJournal { get; set; }

    partial void OnSelectedJournalChanged(JournalEntry? oldValue, JournalEntry? newValue)
    {
        if (oldValue != null) oldValue.IsSelected = false;
        if (newValue == null) return;
        newValue.IsSelected = true;
        GoTo(newValue);
    }

    /// <summary>Raised when the journal needs another specimen shown (the main view model switches slides).</summary>
    public event Action<Specimen>? SpecimenRequested;

    public void GoTo(JournalEntry e)
    {
        if (e.Specimen != Specimen) SpecimenRequested?.Invoke(e.Specimen);
        if (SelectedStain.Kind != e.Stain) SelectedStain = StainOptions.First(s => s.Kind == e.Stain);
        Focus = e.Focus;
        Viewport.FlyTo(e.X, e.Y, 10.0 / e.UmPerPx, e.Rotation);
    }

    [RelayCommand] void AddRegion() => AddEntry(JournalKind.Region);
    [RelayCommand] void AddCapture() => AddEntry(JournalKind.Capture);
    [RelayCommand] void AddObservation() => AddEntry(JournalKind.Observation);
    [RelayCommand] void AddBookmark() => AddEntry(JournalKind.Bookmark);

    public JournalEntry AddEntry(JournalKind kind, string? notes = null, string? title = null)
    {
        var vp = Viewport;
        var e = new JournalEntry(kind, vp.Specimen, vp.CenterX, vp.CenterY, vp.UmPerPx, vp.Rotation, vp.Focus, vp.Profile.Kind);
        if (notes != null) e.Notes = notes;
        if (title != null) e.Title = title;
        Journal.Insert(0, e);
        RenderThumbnail(e, vp.Profile, vp.ScreenSize);
        return e;
    }

    static void RenderThumbnail(JournalEntry e, StainProfile profile, Size screen)
    {
        // Match the visible field's width so the thumbnail shows what the reader saw.
        const int w = 360, h = 240;
        double um = e.UmPerPx * Math.Max(screen.Width, 300) / w;
        Thumbnails.Capture(e.Specimen, profile, e.X, e.Y, um, e.Rotation, e.Focus, w, h, bmp => e.Thumbnail = bmp);
    }

    [RelayCommand]
    void DeleteJournal(JournalEntry e)
    {
        Journal.Remove(e);
        if (SelectedJournal == e) SelectedJournal = null;
    }

    // ─────────────────────────────── analysis ───────────────────────────────

    public AnalysisOverlay Overlay { get; } = new();
    [ObservableProperty] public partial AnalysisResult? Analysis { get; set; }
    [ObservableProperty] public partial bool IsAnalysing { get; set; }
    [ObservableProperty] public partial double AnalysisProgress { get; set; }
    [ObservableProperty] public partial bool ShowCells { get; set; } = true;
    [ObservableProperty] public partial bool ShowNuclei { get; set; } = true;
    [ObservableProperty] public partial bool ShowHeatmap { get; set; }
    [ObservableProperty] public partial bool ShowRegion { get; set; } = true;
    [ObservableProperty] public partial bool ShowAnalysis { get; set; } = true;
    [ObservableProperty] public partial CellRegion? SelectedCell { get; set; }
    [ObservableProperty] public partial string AnalysisScope { get; set; } = "";

    public ObservableCollection<ChartPoint> Composition { get; } = new();
    public Avalonia.Controls.Charts.ChartPalette ChartColours { get; } = Avalonia.Controls.Charts.ChartPalette.FromColors(
        Avalonia.Media.Color.Parse("#7A4E8C"), Avalonia.Media.Color.Parse("#B76E5D"), Avalonia.Media.Color.Parse("#2F7C78"),
        Avalonia.Media.Color.Parse("#C29A3A"), Avalonia.Media.Color.Parse("#D9A797"), Avalonia.Media.Color.Parse("#9C8597"));
    public ObservableCollection<ChartPoint> AreaDistribution { get; } = new();
    public ObservableCollection<ChartPoint> ShapeDistribution { get; } = new();

    public bool HasAnalysis => Analysis != null;
    public ICanvasOverlay? ActiveOverlay => ShowAnalysis ? Overlay : null;

    partial void OnShowCellsChanged(bool value) => Overlay.ShowCells = value;
    partial void OnShowNucleiChanged(bool value) => Overlay.ShowNuclei = value;
    partial void OnShowHeatmapChanged(bool value) => Overlay.ShowHeatmap = value;
    partial void OnShowRegionChanged(bool value) => Overlay.ShowRegion = value;
    partial void OnShowAnalysisChanged(bool value) => OnPropertyChanged(nameof(ActiveOverlay));
    partial void OnSelectedCellChanged(CellRegion? value)
    {
        Overlay.Selected = value;
        OnPropertyChanged(nameof(CellText)); OnPropertyChanged(nameof(HasCell));
    }

    public bool HasCell => SelectedCell != null;
    public string CellText => SelectedCell is { } c
        ? $"Cell territory {c.Area:0} µm² · nucleus {c.Nucleus.Area:0.0} µm²\nnucleus : territory {c.Ratio:0.00} · eccentricity {c.Nucleus.Eccentricity:0.00}\naxes {c.Nucleus.Major * 2:0.0} × {c.Nucleus.Minor * 2:0.0} µm · {c.Neighbours} neighbours"
        : "";

    partial void OnAnalysisChanged(AnalysisResult? value)
    {
        Overlay.Result = value;
        SelectedCell = null;
        Composition.Clear(); AreaDistribution.Clear(); ShapeDistribution.Clear();
        if (value != null)
        {
            var total = Math.Max(1, value.TissueSamples);
            var comps = Enumerable.Range(0, (int)Compartment.Count)
                .Select(i => (Comp: (Compartment)i, N: value.CompartmentCounts[i]))
                .Where(t => t.N > 0 && t.Comp != Compartment.Glass && t.Comp != Compartment.Space)
                .OrderByDescending(t => t.N).ToList();
            int other = 0;
            for (int i = 0; i < comps.Count; i++)
            {
                if (i < 5) Composition.Add(new ChartPoint(CompartmentInfo.Name(comps[i].Comp), Math.Round(100.0 * comps[i].N / total, 1)));
                else other += comps[i].N;
            }
            if (other > 0) Composition.Add(new ChartPoint("Other", Math.Round(100.0 * other / total, 1)));

            double[] edges = { 0, 10, 20, 30, 40, 55, 70, 90, 1000 };
            for (int i = 0; i < edges.Length - 1; i++)
            {
                int n = value.Nuclei.Count(x => x.Area >= edges[i] && x.Area < edges[i + 1]);
                AreaDistribution.Add(new ChartPoint(i == edges.Length - 2 ? $"{edges[i]:0}+" : $"{edges[i]:0}–{edges[i + 1]:0}", n));
            }
            for (int i = 0; i < 6; i++)
            {
                double a = i / 6.0, b = (i + 1) / 6.0;
                int n = value.Nuclei.Count(x => x.Eccentricity >= a && (x.Eccentricity < b || (i == 5 && x.Eccentricity <= 1)));
                ShapeDistribution.Add(new ChartPoint($"{a:0.0#}", n));
            }
        }
        OnPropertyChanged(nameof(HasAnalysis));
        OnPropertyChanged(nameof(AnalysisSummary));
        OnPropertyChanged(nameof(AnalysisStats));
    }

    public string AnalysisSummary => Analysis is { } r
        ? $"{r.Nuclei.Count:#,0} nuclei · {r.Cells.Count:#,0} territories in {Annotation.FormatArea(r.TissueAreaUm2)} of tissue"
        : "Choose a region and run the analysis.";

    public IReadOnlyList<ChartPoint> AnalysisStats => Analysis is { } r && r.Nuclei.Count > 0
        ? new[]
        {
            new ChartPoint("Nuclear density /mm²", Math.Round(r.NucleiPerMm2)),
            new ChartPoint("Mean nuclear area µm²", Math.Round(r.Nuclei.Average(n => n.Area), 1)),
            new ChartPoint("Mean eccentricity", Math.Round(r.Nuclei.Average(n => n.Eccentricity), 2)),
            new ChartPoint("Mean territory µm²", r.Cells.Count > 0 ? Math.Round(r.Cells.Average(c => c.Area)) : 0),
        }
        : Array.Empty<ChartPoint>();

    [RelayCommand]
    void RunAnalysis()
    {
        if (IsAnalysing) return;
        var vp = Viewport;
        Rect region;
        Func<Point, bool>? mask = null;
        if (SelectedAnnotation is { IsClosed: true } a && a.SpecimenId == Specimen.Id)
        {
            region = a.Bounds();
            mask = a.Contains;
            AnalysisScope = $"Inside “{a.Label}”";
        }
        else
        {
            // The visible field, capped so it samples finely enough to resolve nuclei.
            var c0 = vp.ScreenToWorld(new Point(0, 0)); var c1 = vp.ScreenToWorld(new Point(vp.ScreenSize.Width, vp.ScreenSize.Height));
            double w = Math.Min(Math.Abs(c1.X - c0.X), 520), h = Math.Min(Math.Abs(c1.Y - c0.Y), 380);
            if (Math.Abs(vp.Rotation) > 0.01) { w = Math.Min(w, h) * 0.9; h = w * 0.75; }
            region = new Rect(vp.CenterX - w / 2, vp.CenterY - h / 2, w, h);
            AnalysisScope = vp.Magnification < 8 ? "Central field (zoom in for finer nuclei)" : "Current field";
        }
        if (region.Width < 10 || region.Height < 10) return;
        IsAnalysing = true;
        AnalysisProgress = 0;
        Overlay.Pending = region;
        Overlay.Refresh();
        ShowAnalysis = true;
        Analyzer.Run(Specimen, region, vp.Focus, mask, p => AnalysisProgress = p * 100, r =>
        {
            Overlay.Pending = null;
            IsAnalysing = false;
            Analysis = r;
        });
    }

    [RelayCommand] void ClearAnalysis() { Analysis = null; Overlay.Pending = null; Overlay.Refresh(); }

    public void Inspect(Point world)
    {
        if (Analysis == null) return;
        SelectedCell = Overlay.CellAt(world);
    }

    // ─────────────────────────────── seeded notes ───────────────────────────────

    /// <summary>Each slide arrives with a couple of journal pages and annotations around its first tour stop.</summary>
    void Seed(Specimen s)
    {
        if (!_seeded.Add(s.Id) || s.Tour.Count == 0) return;
        var stop = s.Tour[0];
        var (x, y) = s.Locate(stop.Target, stop.HintX, stop.HintY);
        double r = Math.Clamp(1400 / stop.Magnification, 25, 180);
        Annotations.Add(new Annotation(AnnotationKind.Ellipse, new[] { new Point(x - r, y - r * 0.8), new Point(x + r, y + r * 0.8) }, Annotation.Palette[1])
        {
            SpecimenId = s.Id, Label = stop.Title, Notes = stop.Caption
        });
        Annotations.Add(new Annotation(AnnotationKind.Distance, new[] { new Point(x - r * 0.9, y + r * 1.25), new Point(x + r * 0.9, y + r * 1.25) }, Annotation.Palette[0])
        {
            SpecimenId = s.Id, Label = "Scale check"
        });
        var home = new JournalEntry(JournalKind.Bookmark, s, s.HomeX, s.HomeY, 10.0 / s.HomeMagnification, 0, 0, StainKind.HE)
        { Title = $"{s.Name} — overview", Notes = s.Note };
        var region = new JournalEntry(JournalKind.Region, s, x, y, 10.0 / stop.Magnification, 0, 0, StainKind.HE)
        { Title = stop.Title, Notes = stop.Caption };
        Journal.Add(region);
        Journal.Add(home);
        var size = new Size(Math.Max(Viewport.ScreenSize.Width, 600), 400);
        RenderThumbnail(region, Thumbnails.ProfileFor(StainKind.HE), size);
        RenderThumbnail(home, Thumbnails.ProfileFor(StainKind.HE), size);
    }
}
