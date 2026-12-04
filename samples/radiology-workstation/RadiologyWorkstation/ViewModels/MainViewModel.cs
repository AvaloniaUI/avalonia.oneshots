using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadiologyWorkstation.Imaging;

namespace RadiologyWorkstation.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    public const int HistMin = -1024;
    public const int HistBinWidth = 25;
    public const int HistBinCount = 104;
    public const int HistMax = HistMin + HistBinWidth * HistBinCount;
    /// <summary>Top of the histogram's value axis, and the tallest bar there can be (log10 of a full slice).</summary>
    public const double HistAxisMax = 5.7;
    public const double HistPeak = 4.75;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly int[] FpsOptions = { 5, 10, 15, 24, 30 };

    private readonly uint[] _lut = new uint[Volume.LutSize];
    private readonly int[] _histCounts = new int[HistBinCount];
    private readonly DispatcherTimer _refreshTimer;
    private readonly DispatcherTimer _cineTimer;
    private readonly Dictionary<AnnotationKind, int> _counters = new();
    private bool _started, _propsDirty = true, _histDirty = true, _portrait;
    private int _nextId = 1;
    private int? _maximized;
    private ViewportState? _textViewport;
    private Point _textPoint;

    public MainViewModel()
    {
        var cur = new StudyNode("CUR", "CT CHEST ABDOMEN W CONTRAST", "2026-11-27", "09:42:18", "GRV26-118842", new PhantomSpec())
        {
            IsExpanded = true, IsCurrent = true, StatusText = "LOADING",
        };
        cur.Series.Add(new SeriesNode(cur, 1, "TOPOGRAM AP", Orientation.Scout, WindowPreset.Scout, 1));
        cur.Series.Add(new SeriesNode(cur, 2, "AX 2.5 SOFT B31f", Orientation.Axial, WindowPreset.Soft, cur.Spec.Nz));
        cur.Series.Add(new SeriesNode(cur, 3, "AX 2.5 LUNG B70f", Orientation.Axial, WindowPreset.Lung, cur.Spec.Nz));
        cur.Series.Add(new SeriesNode(cur, 4, "COR MPR 1.5", Orientation.Coronal, WindowPreset.Soft, cur.Spec.Ny));
        cur.Series.Add(new SeriesNode(cur, 5, "SAG MPR 1.5", Orientation.Sagittal, WindowPreset.Soft, cur.Spec.Nx));
        cur.Series.Add(new SeriesNode(cur, 6, "AX 2.5 BONE B60f", Orientation.Axial, WindowPreset.Bone, cur.Spec.Nz));

        var priSpec = new PhantomSpec { Nz = 72, Sz = 5.0, Contrast = false, NoduleMm = 6.0, Seed = 20260314 };
        var pri = new StudyNode("PRI", "CT CHEST W/O CONTRAST", "2026-03-14", "14:07:51", "GRV26-031207", priSpec);
        pri.Series.Add(new SeriesNode(pri, 1, "TOPOGRAM AP", Orientation.Scout, WindowPreset.Scout, 1));
        pri.Series.Add(new SeriesNode(pri, 2, "AX 5.0 SOFT B31f", Orientation.Axial, WindowPreset.Soft, priSpec.Nz));
        pri.Series.Add(new SeriesNode(pri, 3, "AX 5.0 LUNG B70f", Orientation.Axial, WindowPreset.Lung, priSpec.Nz));
        pri.Series.Add(new SeriesNode(pri, 4, "COR MPR 1.5 LUNG", Orientation.Coronal, WindowPreset.Lung, priSpec.Ny));

        Studies.Add(cur);
        Studies.Add(pri);
        CurrentStudy = cur;

        Viewports = new[] { new ViewportState(0), new ViewportState(1), new ViewportState(2), new ViewportState(3) };
        ActiveViewport = Viewports[0];
        ActiveViewport.IsActive = true;
        foreach (var vp in Viewports) vp.PropertyChanged += (_, e) => OnViewportChanged(vp, e.PropertyName);

        foreach (var label in new[]
                 {
                     "MODALITY", "MANUFACTURER", "SERIES", "PLANE", "IMAGE", "SLICE LOCATION", "SLICE THICKNESS",
                     "MATRIX", "PIXEL SPACING", "FIELD OF VIEW", "TUBE VOLTAGE", "EXPOSURE", "KERNEL", "CONTRAST",
                     "WINDOW", "ZOOM", "PHOTOMETRIC",
                 })
            Properties.Add(new PropertyRow(label));

        Shortcuts = new[]
        {
            new ShortcutRow("V", "Select / crosshair"), new ShortcutRow("P", "Pan"), new ShortcutRow("Z", "Zoom"),
            new ShortcutRow("W", "Window / level"), new ShortcutRow("D", "Distance"), new ShortcutRow("A", "Angle"),
            new ShortcutRow("E", "Ellipse ROI"), new ShortcutRow("T", "Text annotation"), new ShortcutRow("I", "Invert image"),
            new ShortcutRow("C", "Toggle crosshairs"), new ShortcutRow("R", "Reset viewport"),
            new ShortcutRow("1 / 2 / 4", "Single / dual / quad layout"),
            new ShortcutRow("S / L / B / N", "Soft tissue / lung / bone / brain preset"),
            new ShortcutRow("Wheel", "Scroll slices"), new ShortcutRow("Ctrl + Wheel", "Zoom at pointer"),
            new ShortcutRow("Right drag", "Window / level"), new ShortcutRow("Middle drag", "Pan"),
            new ShortcutRow("Up / Down", "Previous / next slice"), new ShortcutRow("PgUp / PgDn", "Jump 10 slices"),
            new ShortcutRow("Home / End", "First / last slice"), new ShortcutRow("Space", "Cine play / pause"),
            new ShortcutRow("+ / -", "Cine speed"), new ShortcutRow("Tab", "Next viewport"),
            new ShortcutRow("M or double-click", "Maximise viewport"), new ShortcutRow("F", "Reading mode"),
            new ShortcutRow("Enter", "Mark annotation complete"), new ShortcutRow("Delete", "Delete annotation"),
            new ShortcutRow("[ / ]", "Toggle side panels"), new ShortcutRow("Esc", "Cancel / exit"),
            new ShortcutRow("H or ?", "This list"),
        };

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) };
        _refreshTimer.Tick += (_, _) => RefreshDerived();
        _cineTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000.0 / 15) };
        _cineTimer.Tick += (_, _) => CineTick();

        UpdateLayout();
        UpdateStatusHint();
    }

    // ------------------------------------------------------------------ static demo identity

    public string PatientName => "MARLOWE^TOBIAS R";
    public string PatientId => "GRV-0048213";
    public string PatientBirth => "1961-04-17";
    public string PatientAgeSex => "065Y / M";
    public string Institution => "GRAPHITE DEMO IMAGING";
    public string Referrer => "DR I. VASQUEZ";

    public ObservableCollection<StudyNode> Studies { get; } = new();
    public ViewportState[] Viewports { get; }
    public ObservableCollection<PropertyRow> Properties { get; } = new();
    public ObservableCollection<AnnotationModel> Annotations { get; } = new();
    public ObservableCollection<AnnotationModel> FilteredAnnotations { get; } = new();
    public IReadOnlyList<ShortcutRow> Shortcuts { get; }

    public Volume? Volume { get; private set; }
    public long Revision { get; private set; }
    public double Cx { get; private set; }
    public double Cy { get; private set; }
    public double Cz { get; private set; }

    /// <summary>Raised when viewports and custom-drawn controls should repaint.</summary>
    public event Action? Redraw;

    /// <summary>Raised when the crosshair jumps, so viewports can ease to the new position.</summary>
    public event Action? CrosshairJumped;

    /// <summary>Raised when in-progress drawings should be discarded.</summary>
    public event Action? DraftsCancelled;

    [ObservableProperty]
    public partial StudyNode CurrentStudy { get; set; }

    [ObservableProperty]
    public partial ViewportState ActiveViewport { get; set; }

    [ObservableProperty]
    public partial ToolKind ActiveTool { get; set; } = ToolKind.Select;

    [ObservableProperty]
    public partial LayoutKind Layout { get; set; } = LayoutKind.Quad;

    [ObservableProperty]
    public partial bool ShowCrosshair { get; set; } = true;

    [ObservableProperty]
    public partial bool IsReadingMode { get; set; }

    [ObservableProperty]
    public partial bool IsLeftPanelOpen { get; set; } = true;

    [ObservableProperty]
    public partial bool IsRightPanelOpen { get; set; } = true;

    [ObservableProperty]
    public partial double LeftPanelWidth { get; set; } = 252;

    [ObservableProperty]
    public partial double RightPanelWidth { get; set; } = 296;

    [ObservableProperty]
    public partial bool IsCompact { get; set; }

    [ObservableProperty]
    public partial bool IsHelpOpen { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; } = true;

    [ObservableProperty]
    public partial double LoadProgress { get; set; }

    [ObservableProperty]
    public partial string LoadMessage { get; set; } = "RECONSTRUCTING SYNTHETIC VOLUME";

    [ObservableProperty]
    public partial string StatusHint { get; set; } = "";

    [ObservableProperty]
    public partial string ActivePresetKey { get; set; } = "Soft";

    [ObservableProperty]
    public partial bool ActiveInvert { get; set; }

    [ObservableProperty]
    public partial bool IsMaximized { get; set; }

    [ObservableProperty]
    public partial string WindowText { get; set; } = "W 400  L 40";

    [ObservableProperty]
    public partial IReadOnlyList<HistogramBin> HistogramBins { get; set; } = Array.Empty<HistogramBin>();

    [ObservableProperty]
    public partial string AnnotationSearch { get; set; } = "";

    [ObservableProperty]
    public partial AnnotationModel? SelectedAnnotation { get; set; }

    [ObservableProperty]
    public partial string AnnotationCountText { get; set; } = "0";

    [ObservableProperty]
    public partial bool HasNoAnnotations { get; set; } = true;

    [ObservableProperty]
    public partial bool IsPlaying { get; set; }

    [ObservableProperty]
    public partial int Fps { get; set; } = 15;

    [ObservableProperty]
    public partial string FrameText { get; set; } = "---/---";

    [ObservableProperty]
    public partial bool IsTextEntryOpen { get; set; }

    [ObservableProperty]
    public partial double TextEntryX { get; set; }

    [ObservableProperty]
    public partial double TextEntryY { get; set; }

    [ObservableProperty]
    public partial string TextEntryValue { get; set; } = "";

    [ObservableProperty]
    public partial bool IsScrubPreviewVisible { get; set; }

    [ObservableProperty]
    public partial double ScrubPreviewX { get; set; }

    [ObservableProperty]
    public partial Bitmap? ScrubPreviewImage { get; set; }

    [ObservableProperty]
    public partial string ScrubPreviewText { get; set; } = "";

    public bool IsLeftPanelVisible => IsLeftPanelOpen && !IsReadingMode;
    public bool IsRightPanelVisible => IsRightPanelOpen && !IsReadingMode;
    public bool IsScrimVisible => IsCompact && !IsReadingMode && (IsLeftPanelOpen || IsRightPanelOpen);
    public bool IsChromeVisible => !IsReadingMode;
    public string FpsText => string.Create(Inv, $"{Fps} FPS");

    partial void OnIsLeftPanelOpenChanged(bool value)
    {
        if (value && IsCompact) IsRightPanelOpen = false;
        PanelsChanged();
    }

    partial void OnIsRightPanelOpenChanged(bool value)
    {
        if (value && IsCompact) IsLeftPanelOpen = false;
        PanelsChanged();
    }

    partial void OnIsCompactChanged(bool value) => PanelsChanged();

    partial void OnIsReadingModeChanged(bool value)
    {
        OnPropertyChanged(nameof(IsChromeVisible));
        PanelsChanged();
        UpdateStatusHint();
    }

    private void PanelsChanged()
    {
        OnPropertyChanged(nameof(IsLeftPanelVisible));
        OnPropertyChanged(nameof(IsRightPanelVisible));
        OnPropertyChanged(nameof(IsScrimVisible));
    }

    partial void OnActiveToolChanged(ToolKind value)
    {
        DraftsCancelled?.Invoke();
        UpdateStatusHint();
        RaiseRedraw();
    }

    partial void OnLayoutChanged(LayoutKind value)
    {
        _maximized = null;
        UpdateLayout();
    }

    partial void OnShowCrosshairChanged(bool value) => RaiseRedraw();

    partial void OnAnnotationSearchChanged(string value) => RefreshAnnotationFilter();

    partial void OnFpsChanged(int value)
    {
        _cineTimer.Interval = TimeSpan.FromMilliseconds(1000.0 / Math.Max(1, value));
        OnPropertyChanged(nameof(FpsText));
    }

    partial void OnIsPlayingChanged(bool value)
    {
        if (value) _cineTimer.Start(); else _cineTimer.Stop();
    }

    // ------------------------------------------------------------------ start-up and study loading

    public async Task StartAsync()
    {
        if (_started) return;
        _started = true;
        _refreshTimer.Start();
        await LoadStudyAsync(CurrentStudy, true);
    }

    private async Task LoadStudyAsync(StudyNode study, bool makeCurrent)
    {
        if (study.Volume is null)
        {
            if (study.IsRetrieving) return;
            study.IsRetrieving = true;
            study.StatusText = makeCurrent && Volume is null ? "LOADING" : "RETRIEVING";
            var builder = new PhantomBuilder(study.Spec);
            var sw = Stopwatch.StartNew();
            foreach (var p in builder.Build())
            {
                if (sw.ElapsedMilliseconds < 20) continue;
                study.Progress = p;
                if (Volume is null) LoadProgress = p;
                RaiseRedraw();
                await Task.Delay(1);
                sw.Restart();
            }
            study.Volume = builder.Result;
            study.Progress = 1;
            study.IsRetrieving = false;
            study.StatusText = "ONLINE";
            BuildThumbnails(study);
            SeedAnnotations(study);
        }
        if (makeCurrent) ShowStudy(study);
    }

    private void ShowStudy(StudyNode study)
    {
        if (study.Volume is null) return;
        foreach (var s in Studies) s.IsCurrent = s == study;
        CurrentStudy = study;
        Volume = study.Volume;
        Revision++;
        IsLoading = false;
        IsPlaying = false;
        SelectedAnnotation = null;
        foreach (var a in Annotations) a.IsSelected = false;
        _counters.Clear();
        foreach (var a in Annotations.Where(a => a.StudyKey == study.Key))
            _counters[a.Kind] = Math.Max(_counters.GetValueOrDefault(a.Kind), int.Parse(a.Label.AsSpan(1), Inv));

        var v = study.Volume;
        Cx = v.Nx / 2.0 - 12 / v.Sx + 0.5;
        Cy = v.Ny / 2.0 - 22 / v.Sy + 0.5;
        Cz = Math.Floor(166 / v.Sz) + 0.5;

        ApplyDefaultHanging();
        RefreshAnnotationFilter();
        MarkDirty();
        RaiseRedraw();
    }

    private void ApplyDefaultHanging()
    {
        var series = CurrentStudy.Series;
        SeriesNode Pick(Orientation o, WindowPreset p) =>
            series.FirstOrDefault(s => s.Orientation == o && s.Preset == p) ?? series.FirstOrDefault(s => s.Orientation == o) ?? series[^1];

        ApplySeries(Pick(Orientation.Axial, WindowPreset.Soft), Viewports[0]);
        var sag = series.FirstOrDefault(s => s.Orientation == Orientation.Sagittal);
        if (sag is not null) ApplySeries(sag, Viewports[1]);
        else
        {
            ApplySeries(Pick(Orientation.Axial, WindowPreset.Soft), Viewports[1]);
            Viewports[1].Orientation = Orientation.Sagittal;
            Viewports[1].SeriesLabel = "SAG MPR (DERIVED)";
        }
        ApplySeries(Pick(Orientation.Coronal, WindowPreset.Soft), Viewports[2]);
        ApplySeries(Pick(Orientation.Axial, WindowPreset.Lung), Viewports[3]);
        UpdateSeriesSelection();
    }

    private void ApplySeries(SeriesNode s, ViewportState vp)
    {
        vp.Orientation = s.Orientation;
        vp.ApplyPreset(s.Preset);
        vp.SeriesNumber = s.Number;
        vp.SeriesLabel = s.Description;
        vp.Zoom = 1;
        vp.PanX = 0;
        vp.PanY = 0;
        vp.Invert = false;
    }

    private void UpdateSeriesSelection()
    {
        foreach (var st in Studies)
            foreach (var s in st.Series)
                s.IsSelected = st == CurrentStudy && s.Number == ActiveViewport.SeriesNumber && s.Orientation == ActiveViewport.Orientation;
    }

    private unsafe WriteableBitmap RenderThumb(Volume v, Orientation o, int slice, double ww, double wl, int size)
    {
        Volume.BuildLut(_lut, ww, wl, false);
        var bmp = new WriteableBitmap(new PixelSize(size, size), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var fb = bmp.Lock();
        v.FillThumbnail(o, Math.Clamp(slice, 0, v.SliceCount(o) - 1), (uint*)fb.Address, fb.RowBytes, size, _lut);
        return bmp;
    }

    private void BuildThumbnails(StudyNode study)
    {
        var v = study.Volume!;
        foreach (var s in study.Series)
        {
            int slice = s.Orientation switch
            {
                Orientation.Axial => (int)((s.Preset == WindowPreset.Bone ? 126 : s.Preset == WindowPreset.Lung ? 140 : 172) / v.Sz),
                Orientation.Coronal => v.Ny / 2 + (int)(4 / v.Sy),
                Orientation.Sagittal => v.Nx / 2 + (int)(18 / v.Sx),
                _ => 0,
            };
            s.Thumbnail = RenderThumb(v, s.Orientation, slice, s.Preset.Width, s.Preset.Center, 112);
        }
    }

    // ------------------------------------------------------------------ redraw plumbing

    public void RaiseRedraw() => Redraw?.Invoke();

    private void MarkDirty()
    {
        _propsDirty = true;
        _histDirty = true;
    }

    private void OnViewportChanged(ViewportState vp, string? name)
    {
        if (vp == ActiveViewport)
        {
            _propsDirty = true;
            if (name is nameof(ViewportState.Orientation)) _histDirty = true;
            if (name is nameof(ViewportState.PresetKey)) ActivePresetKey = vp.PresetKey;
            if (name is nameof(ViewportState.Invert)) ActiveInvert = vp.Invert;
            if (name is nameof(ViewportState.WindowWidth) or nameof(ViewportState.WindowCenter)) UpdateWindowText();
        }
        RaiseRedraw();
    }

    private void UpdateWindowText() =>
        WindowText = string.Create(Inv, $"W {ActiveViewport.WindowWidth:0}  L {ActiveViewport.WindowCenter:0}");

    private void RefreshDerived()
    {
        var v = Volume;
        if (v is null) return;
        var vp = ActiveViewport;
        if (_propsDirty)
        {
            _propsDirty = false;
            var p = v.Plane(vp.Orientation);
            int n = v.SliceCount(vp.Orientation), idx = SliceIndex(vp);
            double thick = vp.Orientation == Orientation.Scout ? 0 : v.SliceSpacing(vp.Orientation);
            double loc = vp.Orientation switch
            {
                Orientation.Axial => -(idx + 0.5) * v.Sz,
                Orientation.Coronal => (idx + 0.5 - v.Ny / 2.0) * v.Sy,
                Orientation.Sagittal => (idx + 0.5 - v.Nx / 2.0) * v.Sx,
                _ => 0,
            };
            bool contrast = CurrentStudy.Spec.Contrast;
            string[] values =
            {
                "CT",
                "GRAPHITE SIM (SYNTHETIC)",
                string.Create(Inv, $"S{vp.SeriesNumber:00}  {vp.SeriesLabel}"),
                vp.Orientation switch
                {
                    Orientation.Axial => "AXIAL", Orientation.Coronal => "CORONAL (MPR)",
                    Orientation.Sagittal => "SAGITTAL (MPR)", _ => "AP PROJECTION",
                },
                string.Create(Inv, $"{idx + 1} / {n}"),
                vp.Orientation == Orientation.Scout ? "--" : string.Create(Inv, $"{loc:+0.0;-0.0;0.0} mm"),
                vp.Orientation == Orientation.Scout ? "--" : string.Create(Inv, $"{thick:0.00} mm"),
                string.Create(Inv, $"{p.Width} x {p.Height}"),
                string.Create(Inv, $"{p.SpacingU:0.00} x {p.SpacingV:0.00} mm"),
                string.Create(Inv, $"{p.Width * p.SpacingU:0} x {p.Height * p.SpacingV:0} mm"),
                "120 kVp",
                contrast ? "210 mAs  CTDIvol 8.4 mGy" : "165 mAs  CTDIvol 6.1 mGy",
                vp.PresetKey == "Lung" ? "B70f SHARP" : vp.PresetKey == "Bone" ? "B60f SHARP" : "B31f MEDIUM SMOOTH",
                contrast ? "IV 80 mL, PORTAL VENOUS" : "NONE",
                string.Create(Inv, $"W {vp.WindowWidth:0} / L {vp.WindowCenter:0}  ({vp.PresetName})"),
                string.Create(Inv, $"{vp.Zoom:0.00}x"),
                vp.Invert ? "MONOCHROME1 (INVERTED)" : "MONOCHROME2",
            };
            for (int i = 0; i < values.Length && i < Properties.Count; i++) Properties[i].Value = values[i];
            FrameText = string.Create(Inv, $"{idx + 1:000}/{n:000}");
        }
        if (_histDirty)
        {
            _histDirty = false;
            v.SliceHistogram(vp.Orientation, SliceIndex(vp), _histCounts, HistMin, HistBinWidth);
            var bins = new HistogramBin[HistBinCount];
            for (int i = 0; i < HistBinCount; i++)
                bins[i] = new HistogramBin((HistMin + i * HistBinWidth).ToString(Inv), Math.Log10(1 + _histCounts[i]));
            HistogramBins = bins;
        }
    }

    // ------------------------------------------------------------------ crosshair and slices

    public int SliceCount(ViewportState vp) => Volume?.SliceCount(vp.Orientation) ?? 1;

    public int SliceIndex(ViewportState vp)
    {
        var v = Volume;
        if (v is null) return 0;
        return vp.Orientation switch
        {
            Orientation.Axial => Math.Clamp((int)Cz, 0, v.Nz - 1),
            Orientation.Coronal => Math.Clamp((int)Cy, 0, v.Ny - 1),
            Orientation.Sagittal => Math.Clamp((int)Cx, 0, v.Nx - 1),
            _ => 0,
        };
    }

    public Point CrosshairInPlane(ViewportState vp) => vp.Orientation switch
    {
        Orientation.Axial => new Point(Cx, Cy),
        Orientation.Sagittal => new Point(Cy, Cz),
        _ => new Point(Cx, Cz),
    };

    public void SetCrosshairInPlane(ViewportState vp, Point p, bool animate)
    {
        var v = Volume;
        if (v is null) return;
        switch (vp.Orientation)
        {
            case Orientation.Axial: Cx = p.X; Cy = p.Y; break;
            case Orientation.Sagittal: Cy = p.X; Cz = p.Y; break;
            default: Cx = p.X; Cz = p.Y; break;
        }
        ClampCrosshair(v);
        if (animate) CrosshairJumped?.Invoke();
        MarkDirty();
        RaiseRedraw();
    }

    private void ClampCrosshair(Volume v)
    {
        Cx = Math.Clamp(Cx, 0, v.Nx - 0.001);
        Cy = Math.Clamp(Cy, 0, v.Ny - 0.001);
        Cz = Math.Clamp(Cz, 0, v.Nz - 0.001);
    }

    public void SetSlice(ViewportState vp, int index)
    {
        var v = Volume;
        if (v is null || vp.Orientation == Orientation.Scout) return;
        index = Math.Clamp(index, 0, v.SliceCount(vp.Orientation) - 1);
        switch (vp.Orientation)
        {
            case Orientation.Axial: Cz = index + 0.5; break;
            case Orientation.Coronal: Cy = index + 0.5; break;
            case Orientation.Sagittal: Cx = index + 0.5; break;
        }
        MarkDirty();
        RaiseRedraw();
    }

    public void StepSlice(ViewportState vp, int delta) => SetSlice(vp, SliceIndex(vp) + delta);

    public void Activate(ViewportState vp)
    {
        if (ActiveViewport == vp) return;
        ActiveViewport.IsActive = false;
        ActiveViewport = vp;
        vp.IsActive = true;
        ActivePresetKey = vp.PresetKey;
        ActiveInvert = vp.Invert;
        UpdateWindowText();
        UpdateSeriesSelection();
        MarkDirty();
        RaiseRedraw();
    }

    public void NotifyWindowEdited(ViewportState vp)
    {
        vp.WindowWidth = Math.Clamp(Math.Round(vp.WindowWidth), 1, 4000);
        vp.WindowCenter = Math.Clamp(Math.Round(vp.WindowCenter), -1100, 3000);
        var match = new[] { WindowPreset.Soft, WindowPreset.Lung, WindowPreset.Bone, WindowPreset.Brain }
            .FirstOrDefault(p => Math.Abs(p.Width - vp.WindowWidth) < 0.5 && Math.Abs(p.Center - vp.WindowCenter) < 0.5);
        vp.PresetName = match?.Name ?? "CUSTOM";
        vp.PresetKey = match?.Key ?? "Custom";
    }

    public void SetActiveWindow(double width, double center)
    {
        ActiveViewport.WindowWidth = width;
        ActiveViewport.WindowCenter = center;
        NotifyWindowEdited(ActiveViewport);
    }

    // ------------------------------------------------------------------ layout

    public void SetPortrait(bool portrait)
    {
        if (_portrait == portrait) return;
        _portrait = portrait;
        UpdateLayout();
    }

    public void ToggleMaximize(ViewportState vp)
    {
        if (Layout == LayoutKind.Single) return;
        _maximized = _maximized == vp.Index ? null : vp.Index;
        Activate(vp);
        UpdateLayout();
    }

    private void UpdateLayout()
    {
        void Place(ViewportState vp, bool visible, int row = 0, int col = 0, int rowSpan = 1, int colSpan = 1)
        {
            vp.Row = row; vp.Column = col; vp.RowSpan = rowSpan; vp.ColumnSpan = colSpan;
            vp.IsVisible = visible;
        }

        IsMaximized = _maximized is not null;
        if (_maximized is int m)
        {
            foreach (var vp in Viewports) Place(vp, vp.Index == m, 0, 0, 2, 2);
        }
        else if (Layout == LayoutKind.Single)
        {
            foreach (var vp in Viewports) Place(vp, vp == ActiveViewport, 0, 0, 2, 2);
        }
        else if (Layout == LayoutKind.Dual)
        {
            if (ActiveViewport.Index > 1) Activate(Viewports[0]);
            if (_portrait)
            {
                Place(Viewports[0], true, 0, 0, 1, 2);
                Place(Viewports[1], true, 1, 0, 1, 2);
            }
            else
            {
                Place(Viewports[0], true, 0, 0, 2, 1);
                Place(Viewports[1], true, 0, 1, 2, 1);
            }
            Place(Viewports[2], false);
            Place(Viewports[3], false);
        }
        else
        {
            Place(Viewports[0], true, 0, 0);
            Place(Viewports[1], true, 0, 1);
            Place(Viewports[2], true, 1, 0);
            Place(Viewports[3], true, 1, 1);
        }
        RaiseRedraw();
    }

    // ------------------------------------------------------------------ annotations

    public IEnumerable<AnnotationModel> AnnotationsFor(Orientation o, int slice)
    {
        string key = CurrentStudy.Key;
        foreach (var a in Annotations)
            if (a.StudyKey == key && a.Orientation == o && a.Slice == slice) yield return a;
    }

    public AnnotationModel NewDraft(AnnotationKind kind, ViewportState vp, Point p)
    {
        int n = kind == AnnotationKind.Angle ? 3 : kind == AnnotationKind.Text ? 1 : 2;
        var pts = new Point[n];
        Array.Fill(pts, p);
        var a = new AnnotationModel(_nextId++, kind, CurrentStudy.Key, vp.Orientation, SliceIndex(vp), pts);
        Measure(a);
        return a;
    }

    public void Commit(AnnotationModel a)
    {
        int n = _counters.GetValueOrDefault(a.Kind) + 1;
        _counters[a.Kind] = n;
        a.Label = a.Kind switch
        {
            AnnotationKind.Distance => "D", AnnotationKind.Angle => "A", AnnotationKind.Ellipse => "R", _ => "T",
        } + n.ToString(Inv);
        Measure(a);
        Annotations.Add(a);
        RefreshAnnotationFilter();
        Select(a);
    }

    public void Select(AnnotationModel? a)
    {
        if (SelectedAnnotation == a) return;
        if (SelectedAnnotation is not null) SelectedAnnotation.IsSelected = false;
        SelectedAnnotation = a;
        if (a is not null) a.IsSelected = true;
        RaiseRedraw();
    }

    public void Measure(AnnotationModel a)
    {
        var v = Studies.FirstOrDefault(s => s.Key == a.StudyKey)?.Volume ?? Volume;
        if (v is null) return;
        var p = v.Plane(a.Orientation);
        switch (a.Kind)
        {
            case AnnotationKind.Distance:
            {
                double dx = (a.Points[1].X - a.Points[0].X) * p.SpacingU, dy = (a.Points[1].Y - a.Points[0].Y) * p.SpacingV;
                a.Summary = string.Create(Inv, $"{Math.Sqrt(dx * dx + dy * dy):0.0} mm");
                a.OverlayLines = new[] { a.Summary };
                break;
            }
            case AnnotationKind.Angle:
            {
                double ax = (a.Points[0].X - a.Points[1].X) * p.SpacingU, ay = (a.Points[0].Y - a.Points[1].Y) * p.SpacingV;
                double bx = (a.Points[2].X - a.Points[1].X) * p.SpacingU, by = (a.Points[2].Y - a.Points[1].Y) * p.SpacingV;
                double la = Math.Sqrt(ax * ax + ay * ay), lb = Math.Sqrt(bx * bx + by * by);
                double deg = la < 1e-6 || lb < 1e-6 ? 0 : Math.Acos(Math.Clamp((ax * bx + ay * by) / (la * lb), -1, 1)) * 180 / Math.PI;
                a.Summary = string.Create(Inv, $"{deg:0.0}°");
                a.OverlayLines = new[] { a.Summary };
                break;
            }
            case AnnotationKind.Ellipse:
            {
                double cu = (a.Points[0].X + a.Points[1].X) / 2, cv = (a.Points[0].Y + a.Points[1].Y) / 2;
                double ru = Math.Abs(a.Points[1].X - a.Points[0].X) / 2, rv = Math.Abs(a.Points[1].Y - a.Points[0].Y) / 2;
                double area = Math.PI * ru * p.SpacingU * rv * p.SpacingV / 100;
                var st = v.EllipseStats(a.Orientation, a.Slice, cu, cv, ru, rv);
                a.Summary = string.Create(Inv, $"{st.Mean:0} HU  ·  {area:0.00} cm²");
                a.OverlayLines = new[]
                {
                    string.Create(Inv, $"MEAN {st.Mean:0.0} HU  SD {st.StdDev:0.0}"),
                    string.Create(Inv, $"MIN {st.Min}  MAX {st.Max}"),
                    string.Create(Inv, $"AREA {area:0.00} cm²"),
                };
                break;
            }
            default:
                a.Summary = a.Note;
                a.OverlayLines = new[] { a.Note };
                break;
        }
    }

    private void RefreshAnnotationFilter()
    {
        string q = AnnotationSearch.Trim();
        string key = CurrentStudy.Key;
        FilteredAnnotations.Clear();
        int total = 0;
        foreach (var a in Annotations)
        {
            if (a.StudyKey != key) continue;
            total++;
            if (q.Length == 0
                || a.Label.Contains(q, StringComparison.OrdinalIgnoreCase)
                || a.KindName.Contains(q, StringComparison.OrdinalIgnoreCase)
                || a.Summary.Contains(q, StringComparison.OrdinalIgnoreCase)
                || a.Note.Contains(q, StringComparison.OrdinalIgnoreCase)
                || a.Location.Contains(q, StringComparison.OrdinalIgnoreCase)
                || (a.IsCompleted ? "complete" : "open").Contains(q, StringComparison.OrdinalIgnoreCase))
                FilteredAnnotations.Add(a);
        }
        AnnotationCountText = q.Length == 0 ? total.ToString(Inv) : string.Create(Inv, $"{FilteredAnnotations.Count}/{total}");
        HasNoAnnotations = FilteredAnnotations.Count == 0;
    }

    private void SeedAnnotations(StudyNode study)
    {
        var v = study.Volume!;
        double U(double xmm) => xmm / v.Sx + v.Nx / 2.0;
        double V(double ymm) => ymm / v.Sy + v.Ny / 2.0;
        double W(double zmm) => zmm / v.Sz;
        int n = 0;

        void Add(AnnotationKind kind, Orientation o, int slice, string label, string note, bool done, params Point[] pts)
        {
            var a = new AnnotationModel(_nextId++, kind, study.Key, o, Math.Clamp(slice, 0, v.SliceCount(o) - 1), pts)
            {
                Label = label, Note = note, IsCompleted = done,
            };
            Measure(a);
            Annotations.Add(a);
            n++;
        }

        double r = study.Spec.NoduleMm / 2 + 0.6;
        Add(AnnotationKind.Distance, Orientation.Axial, (int)W(PhantomSpec.NoduleZ), "D1", "RUL nodule, long axis", true,
            new Point(U(PhantomSpec.NoduleX - r * 0.9), V(PhantomSpec.NoduleY + r * 0.45)),
            new Point(U(PhantomSpec.NoduleX + r * 1.25), V(PhantomSpec.NoduleY - r * 0.6)));
        if (study.Key != "CUR") return;

        double cr = PhantomSpec.CystRadius - 2.2;
        Add(AnnotationKind.Ellipse, Orientation.Axial, (int)W(PhantomSpec.CystZ), "R1", "Hepatic cyst, segment 8", true,
            new Point(U(PhantomSpec.CystX - cr), V(PhantomSpec.CystY - cr)), new Point(U(PhantomSpec.CystX + cr), V(PhantomSpec.CystY + cr)));
        Add(AnnotationKind.Text, Orientation.Axial, (int)W(PhantomSpec.CystZ), "T1", "SIMPLE CYST", true,
            new Point(U(PhantomSpec.CystX + 16), V(PhantomSpec.CystY - 16)));
        Add(AnnotationKind.Ellipse, Orientation.Axial, (int)W(PhantomSpec.AortaZ), "R2", "Descending aorta enhancement", false,
            new Point(U(PhantomSpec.AortaX - 7.5), V(PhantomSpec.AortaY - 7.5)), new Point(U(PhantomSpec.AortaX + 7.5), V(PhantomSpec.AortaY + 7.5)));
        Add(AnnotationKind.Angle, Orientation.Coronal, (int)V(-6), "A1", "Subcarinal angle", false,
            new Point(U(-34), W(123)), new Point(U(PhantomSpec.CarinaX), W(PhantomSpec.CarinaZ + 4)), new Point(U(30), W(121)));
        _ = n;
    }

    // ------------------------------------------------------------------ text entry

    public void BeginTextEntry(ViewportState vp, Point imagePoint, Point viewPosition)
    {
        _textViewport = vp;
        _textPoint = imagePoint;
        TextEntryValue = "";
        TextEntryX = viewPosition.X;
        TextEntryY = viewPosition.Y;
        IsTextEntryOpen = true;
    }

    [RelayCommand]
    private void ConfirmText()
    {
        string text = TextEntryValue.Trim();
        IsTextEntryOpen = false;
        if (text.Length == 0 || _textViewport is null) return;
        var a = NewDraft(AnnotationKind.Text, _textViewport, _textPoint);
        a.Note = text;
        Commit(a);
    }

    [RelayCommand]
    private void CancelText() => IsTextEntryOpen = false;

    // ------------------------------------------------------------------ scrubber preview

    public void ShowScrubPreview(int index, double x)
    {
        var v = Volume;
        var vp = ActiveViewport;
        if (v is null || vp.Orientation == Orientation.Scout) return;
        index = Math.Clamp(index, 0, v.SliceCount(vp.Orientation) - 1);
        var old = ScrubPreviewImage;
        ScrubPreviewImage = RenderThumb(v, vp.Orientation, index, vp.WindowWidth, vp.WindowCenter, 104);
        old?.Dispose();
        ScrubPreviewText = string.Create(Inv, $"IM {index + 1}");
        ScrubPreviewX = x;
        IsScrubPreviewVisible = true;
    }

    public void HideScrubPreview() => IsScrubPreviewVisible = false;

    // ------------------------------------------------------------------ commands

    [RelayCommand]
    private void SetTool(string name)
    {
        if (Enum.TryParse<ToolKind>(name, out var t)) ActiveTool = t;
    }

    [RelayCommand]
    private void SetLayout(string name)
    {
        if (!Enum.TryParse<LayoutKind>(name, out var l)) return;
        if (Layout == l)
        {
            _maximized = null;
            UpdateLayout();
        }
        else Layout = l;
    }

    [RelayCommand]
    private void ApplyPreset(string key)
    {
        var p = WindowPreset.Find(key);
        if (p is null) return;
        ActiveViewport.ApplyPreset(p);
    }

    [RelayCommand]
    private void ToggleInvert() => ActiveViewport.Invert = !ActiveViewport.Invert;

    [RelayCommand]
    private void ToggleCrosshair() => ShowCrosshair = !ShowCrosshair;

    [RelayCommand]
    private void ResetView()
    {
        var vp = ActiveViewport;
        vp.Zoom = 1;
        vp.PanX = 0;
        vp.PanY = 0;
        vp.Invert = false;
        var series = CurrentStudy.Series.FirstOrDefault(s => s.Number == vp.SeriesNumber);
        if (series is not null) vp.ApplyPreset(series.Preset);
    }

    [RelayCommand]
    private void DeleteSelected()
    {
        if (SelectedAnnotation is not null) DeleteAnnotation(SelectedAnnotation);
    }

    [RelayCommand]
    private void DeleteAnnotation(AnnotationModel a)
    {
        if (SelectedAnnotation == a) Select(null);
        Annotations.Remove(a);
        RefreshAnnotationFilter();
        RaiseRedraw();
    }

    [RelayCommand]
    private void ToggleComplete(AnnotationModel a)
    {
        a.IsCompleted = !a.IsCompleted;
        RaiseRedraw();
    }

    [RelayCommand]
    private void SelectAnnotation(AnnotationModel a)
    {
        var v = Volume;
        if (v is null) return;
        Select(a);
        // Show it in a visible viewport of the same plane, or switch the active one over.
        var target = Viewports.FirstOrDefault(vp => vp.IsVisible && vp.Orientation == a.Orientation && vp == ActiveViewport)
                     ?? Viewports.FirstOrDefault(vp => vp.IsVisible && vp.Orientation == a.Orientation);
        if (target is null)
        {
            target = ActiveViewport;
            var series = CurrentStudy.Series.FirstOrDefault(s => s.Orientation == a.Orientation);
            if (series is not null) ApplySeries(series, target);
            else target.Orientation = a.Orientation;
            UpdateSeriesSelection();
        }
        Activate(target);
        double cu = a.Points.Average(p => p.X), cv = a.Points.Average(p => p.Y);
        switch (a.Orientation)
        {
            case Orientation.Axial: Cx = cu; Cy = cv; Cz = a.Slice + 0.5; break;
            case Orientation.Coronal: Cx = cu; Cz = cv; Cy = a.Slice + 0.5; break;
            case Orientation.Sagittal: Cy = cu; Cz = cv; Cx = a.Slice + 0.5; break;
            default: Cx = cu; Cz = cv; break;
        }
        ClampCrosshair(v);
        CrosshairJumped?.Invoke();
        MarkDirty();
        RaiseRedraw();
        if (IsCompact) IsRightPanelOpen = false;
    }

    [RelayCommand]
    private async Task SelectSeries(SeriesNode s)
    {
        if (s.Study != CurrentStudy)
        {
            if (s.Study.Volume is null)
            {
                await LoadStudyAsync(s.Study, false);
                if (s.Study.Volume is null) return;
            }
            ShowStudy(s.Study);
        }
        ApplySeries(s, ActiveViewport);
        UpdateSeriesSelection();
        MarkDirty();
        RaiseRedraw();
        if (IsCompact) IsLeftPanelOpen = false;
    }

    [RelayCommand]
    private async Task ToggleStudy(StudyNode study)
    {
        study.IsExpanded = !study.IsExpanded;
        if (study.IsExpanded && study.Volume is null) await LoadStudyAsync(study, false);
    }

    [RelayCommand]
    private void ToggleReadingMode() => IsReadingMode = !IsReadingMode;

    [RelayCommand]
    private void ToggleLeftPanel() => IsLeftPanelOpen = !IsLeftPanelOpen;

    [RelayCommand]
    private void ToggleRightPanel() => IsRightPanelOpen = !IsRightPanelOpen;

    [RelayCommand]
    private void ToggleHelp() => IsHelpOpen = !IsHelpOpen;

    [RelayCommand]
    private void ToggleMaximizeActive() => ToggleMaximize(ActiveViewport);

    [RelayCommand]
    private void ClosePanels()
    {
        IsLeftPanelOpen = false;
        IsRightPanelOpen = false;
    }

    [RelayCommand]
    private void PlayPause()
    {
        if (ActiveViewport.Orientation == Orientation.Scout) return;
        IsPlaying = !IsPlaying;
    }

    [RelayCommand]
    private void StepPrevious() { IsPlaying = false; StepSlice(ActiveViewport, -1); }

    [RelayCommand]
    private void StepNext() { IsPlaying = false; StepSlice(ActiveViewport, 1); }

    [RelayCommand]
    private void FirstSlice() { IsPlaying = false; SetSlice(ActiveViewport, 0); }

    [RelayCommand]
    private void LastSlice() { IsPlaying = false; SetSlice(ActiveViewport, SliceCount(ActiveViewport) - 1); }

    [RelayCommand]
    private void SetFps(string value)
    {
        if (int.TryParse(value, NumberStyles.Integer, Inv, out int f)) Fps = f;
    }

    [RelayCommand]
    private void NextFps()
    {
        int i = Array.IndexOf(FpsOptions, Fps);
        Fps = FpsOptions[(i + 1) % FpsOptions.Length];
    }

    private void CineTick()
    {
        var vp = ActiveViewport;
        int n = SliceCount(vp);
        if (n <= 1 || Volume is null) { IsPlaying = false; return; }
        SetSlice(vp, (SliceIndex(vp) + 1) % n);
    }

    // ------------------------------------------------------------------ keyboard

    public bool HandleKey(Key key, KeyModifiers mods)
    {
        if (IsTextEntryOpen)
        {
            if (key == Key.Escape) { IsTextEntryOpen = false; return true; }
            return false;
        }
        if ((mods & (KeyModifiers.Control | KeyModifiers.Meta | KeyModifiers.Alt)) != 0) return false;
        bool shift = (mods & KeyModifiers.Shift) != 0;

        switch (key)
        {
            case Key.Escape:
                if (IsHelpOpen) IsHelpOpen = false;
                else if (IsReadingMode) IsReadingMode = false;
                else if (IsScrimVisible) ClosePanels();
                else if (_maximized is not null) { _maximized = null; UpdateLayout(); }
                else { DraftsCancelled?.Invoke(); Select(null); }
                return true;
            case Key.V: ActiveTool = ToolKind.Select; return true;
            case Key.P: ActiveTool = ToolKind.Pan; return true;
            case Key.Z: ActiveTool = ToolKind.Zoom; return true;
            case Key.W: ActiveTool = ToolKind.WindowLevel; return true;
            case Key.D: ActiveTool = ToolKind.Distance; return true;
            case Key.A: ActiveTool = ToolKind.Angle; return true;
            case Key.E: ActiveTool = ToolKind.Ellipse; return true;
            case Key.T: ActiveTool = ToolKind.Text; return true;
            case Key.I: ToggleInvert(); return true;
            case Key.C: ToggleCrosshair(); return true;
            case Key.R: ResetView(); return true;
            case Key.D1 or Key.NumPad1: SetLayout("Single"); return true;
            case Key.D2 or Key.NumPad2: SetLayout("Dual"); return true;
            case Key.D4 or Key.NumPad4: SetLayout("Quad"); return true;
            case Key.S: ApplyPreset("Soft"); return true;
            case Key.L: ApplyPreset("Lung"); return true;
            case Key.B: ApplyPreset("Bone"); return true;
            case Key.N: ApplyPreset("Brain"); return true;
            case Key.M: ToggleMaximize(ActiveViewport); return true;
            case Key.F: ToggleReadingMode(); return true;
            case Key.H: ToggleHelp(); return true;
            case Key.OemQuestion when shift: ToggleHelp(); return true;
            case Key.Space: PlayPause(); return true;
            case Key.Up or Key.Left: StepPrevious(); return true;
            case Key.Down or Key.Right: StepNext(); return true;
            case Key.PageUp: IsPlaying = false; StepSlice(ActiveViewport, -10); return true;
            case Key.PageDown: IsPlaying = false; StepSlice(ActiveViewport, 10); return true;
            case Key.Home: FirstSlice(); return true;
            case Key.End: LastSlice(); return true;
            case Key.OemPlus or Key.Add: CycleFps(1); return true;
            case Key.OemMinus or Key.Subtract: CycleFps(-1); return true;
            case Key.Delete or Key.Back: DeleteSelected(); return true;
            case Key.Enter:
                if (SelectedAnnotation is not null) ToggleComplete(SelectedAnnotation);
                return true;
            case Key.OemOpenBrackets: ToggleLeftPanel(); return true;
            case Key.OemCloseBrackets: ToggleRightPanel(); return true;
            case Key.Tab:
            {
                var visible = Viewports.Where(v => v.IsVisible).ToList();
                if (visible.Count > 1)
                {
                    int i = visible.IndexOf(ActiveViewport);
                    Activate(visible[(i + (shift ? visible.Count - 1 : 1)) % visible.Count]);
                }
                return true;
            }
        }
        return false;
    }

    private void CycleFps(int dir)
    {
        int i = Array.IndexOf(FpsOptions, Fps);
        if (i < 0) i = 2;
        Fps = FpsOptions[Math.Clamp(i + dir, 0, FpsOptions.Length - 1)];
    }

    private void UpdateStatusHint()
    {
        StatusHint = IsReadingMode
            ? "READING MODE  ·  F or Esc to exit"
            : ActiveTool switch
            {
                ToolKind.Select => "SELECT  ·  click to place crosshair, drag handles to edit, wheel to scroll",
                ToolKind.Pan => "PAN  ·  drag to move the image",
                ToolKind.Zoom => "ZOOM  ·  drag up or down, or Ctrl + wheel",
                ToolKind.WindowLevel => "WINDOW / LEVEL  ·  drag horizontally for width, vertically for level",
                ToolKind.Distance => "DISTANCE  ·  drag from the first point to the second",
                ToolKind.Angle => "ANGLE  ·  drag the first arm, then click the end of the second",
                ToolKind.Ellipse => "ELLIPSE ROI  ·  drag corner to corner",
                _ => "TEXT  ·  click where the note belongs",
            };
    }
}
