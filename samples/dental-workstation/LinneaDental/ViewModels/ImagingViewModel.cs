using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LinneaDental.Controls;
using LinneaDental.Drawing;
using LinneaDental.Models;
using LinneaDental.Services;

namespace LinneaDental.ViewModels;

/// <summary>One image in the library. Its small picture arrives a moment after the tile does.</summary>
public partial class ImagingTile : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasThumbnail))]
    private Bitmap? _thumbnail;

    [ObservableProperty] private bool _isPrimary;
    [ObservableProperty] private bool _isSecondary;
    [ObservableProperty] private string _paneTag = "";
    [ObservableProperty] private bool _hasPaneTag;

    public ImagingTile(ImageAsset image, IRelayCommand open)
    {
        Image = image;
        Open = open;
        Label = ImagingViewModel.ShortName(image.Kind);
        Hint = Labels.Of(image.Kind) + ", " + image.Date.ToString("d MMMM yyyy");
    }

    public ImageAsset Image { get; }
    public IRelayCommand Open { get; }
    public string Label { get; }
    public string Hint { get; }
    public bool HasThumbnail => Thumbnail is not null;
}

public sealed record ImagingGroup(string Title, string Detail, IReadOnlyList<ImagingTile> Tiles);

public sealed record ImagingAnnotationRow(Annotation Annotation, string Glyph, string Title, string Detail, bool IsSelected,
    IRelayCommand Select, IRelayCommand Edit, IRelayCommand Remove);

/// <summary>
/// The imaging workspace: a viewer (or two, for comparison) with annotation tools, the patient's
/// image library and the details of the open image. Every image is synthesised from the chart as it
/// stood on the image's date.
/// </summary>
public partial class ImagingViewModel : ViewModelBase
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToolIndex))]
    private ImageTool _tool;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAdjusted))]
    private double _brightness;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAdjusted))]
    private double _contrast;

    [ObservableProperty] private bool _isCompare;
    [ObservableProperty] private bool _isLinked = true;
    [ObservableProperty] private ImageAsset? _primaryImage;
    [ObservableProperty] private ImageAsset? _secondaryImage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPrimaryMarked), nameof(IsSecondaryMarked))]
    private int _activePane;

    [ObservableProperty] private Annotation? _selectedAnnotation;
    [ObservableProperty] private Point? _draftPrimary;
    [ObservableProperty] private Point? _draftSecondary;
    [ObservableProperty] private int _filterIndex;
    [ObservableProperty] private bool _hasImages;
    [ObservableProperty] private string _emptyText = "";

    [ObservableProperty] private string _captionPrimary = "";
    [ObservableProperty] private string _captionSecondary = "";
    [ObservableProperty] private string _detailEyebrow = "OPEN IMAGE";
    [ObservableProperty] private string _detailTitle = "";
    [ObservableProperty] private string _detailMeta = "";
    [ObservableProperty] private string _detailCaption = "";
    [ObservableProperty] private bool _hasAnnotations;
    [ObservableProperty] private IReadOnlyList<int> _highlightTeeth = Array.Empty<int>();
    [ObservableProperty] private string _chartNote = "";

    [ObservableProperty] private double _paneAspect = 1.5;
    [ObservableProperty] private string _libraryHint = "";
    [ObservableProperty] private string _zoomText = "Fit";
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private bool _hasSelectedAnnotation;

    [ObservableProperty] private bool _isEditorOpen;
    [ObservableProperty] private string _editorTitle = "";
    [ObservableProperty] private string _editorText = "";

    private readonly Queue<ImagingTile> _wanted = new();
    private readonly List<ImagingTile> _tiles = new();
    private bool _shown;
    private bool _loading;
    private bool _syncing;
    private bool _stale;
    private int _patientId = -1;
    private Annotation? _editing;
    private ImageAsset? _noteImage;
    private Point _notePoint;

    public ImagingViewModel(AppState state)
    {
        State = state;
        ViewportPrimary.Changed += v => OnViewportChanged(v, ViewportSecondary);
        ViewportSecondary.Changed += v => OnViewportChanged(v, ViewportPrimary);
        state.Changed += OnStateChanged;
        LoadPatient();
    }

    public AppState State { get; }
    public ImageViewport ViewportPrimary { get; } = new();
    public ImageViewport ViewportSecondary { get; } = new();
    public ObservableCollection<ImagingGroup> Groups { get; } = new();
    public ObservableCollection<ImagingAnnotationRow> Annotations { get; } = new();

    public int ToolIndex
    {
        get => (int)Tool;
        set
        {
            if (value < 0) return;
            Tool = (ImageTool)value;
        }
    }

    public bool IsAdjusted => Math.Abs(Brightness) > 0.001 || Math.Abs(Contrast) > 0.001;

    /// <summary>The copper edge that shows which of two panes the library and the toolbar act on.</summary>
    public bool IsPrimaryMarked => IsCompare && ActivePane == 0;
    public bool IsSecondaryMarked => IsCompare && ActivePane == 1;

    private ImageAsset? ActiveImage => IsCompare && ActivePane == 1 ? SecondaryImage : PrimaryImage;
    private ImageViewport ActiveViewport => IsCompare && ActivePane == 1 ? ViewportSecondary : ViewportPrimary;

    public static string ShortName(ImageKind kind) => kind switch
    {
        ImageKind.Panoramic => "Panoramic",
        ImageKind.BitewingRight => "Bitewing, right",
        ImageKind.BitewingLeft => "Bitewing, left",
        ImageKind.IntraoralFrontal => "Frontal",
        ImageKind.IntraoralUpper => "Upper arch",
        _ => "Lower arch"
    };

    // ───────────────────────────── Shown and hidden ─────────────────────────────

    /// <summary>Called by the view when it appears: work that only matters on screen starts here.</summary>
    public void Attach()
    {
        _shown = true;
        if (_patientId != State.CurrentPatient.Id) LoadPatient();
        else
        {
            TakeFocusImage();
            if (_stale) RefreshThumbnails();
        }
        PumpThumbnails();
    }

    public void Detach()
    {
        _shown = false;
        CancelNote();
    }

    private void OnStateChanged(Change what)
    {
        if ((what & Change.Data) != 0)
        {
            ImageSynth.Invalidate();
            LoadPatient();
            return;
        }
        if ((what & Change.Patient) != 0)
        {
            LoadPatient();
            return;
        }
        if ((what & Change.Chart) != 0)
        {
            // The pictures are drawn from the chart, so a change to the chart makes them out of date.
            ImageSynth.Invalidate(State, State.CurrentPatient.Id);
            if (_shown) RefreshThumbnails();
            else _stale = true;
        }
        if ((what & Change.Imaging) != 0)
        {
            TakeFocusImage();
            if (SelectedAnnotation is { } a && !OwnerOf(a)) SelectedAnnotation = null;
            RebuildAnnotations();
            UpdateStatus();
        }
    }

    private bool OwnerOf(Annotation a) =>
        (PrimaryImage?.Annotations.Contains(a) ?? false) || (SecondaryImage?.Annotations.Contains(a) ?? false);

    // ───────────────────────────── Patient and library ─────────────────────────────

    private void LoadPatient()
    {
        var patient = State.CurrentPatient;
        _patientId = patient.Id;
        CancelNote();
        SelectedAnnotation = null;
        var images = State.ImagesFor(patient.Id).ToList();
        HasImages = images.Count > 0;
        EmptyText = HasImages ? "" : "No images are held for " + patient.FullName + ".";

        var focus = State.FocusImageId is { } id ? images.FirstOrDefault(i => i.Id == id) : null;
        if (focus is not null) State.FocusImageId = null;
        var first = focus ?? images.FirstOrDefault(i => i.Kind == ImageKind.Panoramic) ?? images.FirstOrDefault();

        _syncing = true;
        ViewportPrimary.Fit();
        ViewportSecondary.Fit();
        _syncing = false;
        ActivePane = 0;
        PrimaryImage = first;
        SecondaryImage = IsCompare && first is not null ? Counterpart(first, images) : null;
        RebuildLibrary();
        RefreshOpen();
    }

    /// <summary>Opens the image another workspace asked for, if it left a request.</summary>
    private void TakeFocusImage()
    {
        if (State.FocusImageId is not { } id) return;
        State.FocusImageId = null;
        var image = State.ImagesFor(State.CurrentPatient.Id).FirstOrDefault(i => i.Id == id);
        if (image is null) return;
        if (FilterIndex != 0 && !Passes(image.Kind)) FilterIndex = 0;
        Open(image);
    }

    private bool Passes(ImageKind kind) => FilterIndex switch
    {
        1 => kind == ImageKind.Panoramic,
        2 => kind is ImageKind.BitewingLeft or ImageKind.BitewingRight,
        3 => !Labels.IsRadiograph(kind),
        _ => true
    };

    partial void OnFilterIndexChanged(int value)
    {
        if (value < 0)
        {
            FilterIndex = 0;
            return;
        }
        RebuildLibrary();
    }

    private void RebuildLibrary()
    {
        Groups.Clear();
        _tiles.Clear();
        _wanted.Clear();
        var images = State.ImagesFor(State.CurrentPatient.Id).Where(i => Passes(i.Kind)).ToList();
        foreach (var day in images.GroupBy(i => i.Date.Date).OrderByDescending(g => g.Key))
        {
            var tiles = new List<ImagingTile>();
            foreach (var image in day)
            {
                var captured = image;
                var tile = new ImagingTile(image, new RelayCommand(() => Open(captured)));
                if (ImageSynth.HasThumbnail(State, image)) tile.Thumbnail = ImageSynth.Thumbnail(State, image);
                else _wanted.Enqueue(tile);
                tiles.Add(tile);
                _tiles.Add(tile);
            }
            var count = tiles.Count == 1 ? "1 image" : tiles.Count + " images";
            Groups.Add(new ImagingGroup(day.Key.ToString("d MMMM yyyy"), Ago(day.Key) + " · " + count, tiles));
        }
        if (Groups.Count == 0 && HasImages) EmptyText = "No images of this kind are held for " + State.CurrentPatient.FullName + ".";
        else if (HasImages) EmptyText = "";
        MarkTiles();
        PumpThumbnails();
    }

    private string Ago(DateTime date)
    {
        var days = (State.Today.Date - date.Date).Days;
        if (days <= 0) return "Today";
        if (days < 45) return days == 1 ? "1 day ago" : days + " days ago";
        var months = (int)Math.Round(days / 30.4);
        if (months < 18) return months + " months ago";
        var years = Math.Round(days / 365.25, 1);
        return years.ToString("0.#") + " years ago";
    }

    private void RefreshThumbnails()
    {
        _stale = false;
        _wanted.Clear();
        foreach (var tile in _tiles)
            if (!ImageSynth.HasThumbnail(State, tile.Image)) _wanted.Enqueue(tile);
        PumpThumbnails();
    }

    /// <summary>Draws the library pictures one at a time between frames, so a long list never holds the page up.</summary>
    private void PumpThumbnails()
    {
        if (_loading || !_shown || _wanted.Count == 0) return;
        _loading = true;
        Dispatcher.UIThread.Post(() =>
        {
            _loading = false;
            if (!_shown || _wanted.Count == 0) return;
            var tile = _wanted.Dequeue();
            if (_tiles.Contains(tile)) tile.Thumbnail = ImageSynth.Thumbnail(State, tile.Image);
            PumpThumbnails();
        }, DispatcherPriority.Background);
    }

    private void MarkTiles()
    {
        foreach (var tile in _tiles)
        {
            tile.IsPrimary = ReferenceEquals(tile.Image, PrimaryImage);
            tile.IsSecondary = IsCompare && ReferenceEquals(tile.Image, SecondaryImage);
            tile.PaneTag = !IsCompare ? (tile.IsPrimary ? "Open" : "")
                : tile.IsPrimary && tile.IsSecondary ? "A and B"
                : tile.IsPrimary ? "A"
                : tile.IsSecondary ? "B" : "";
            tile.HasPaneTag = tile.PaneTag.Length > 0;
        }
    }

    // ───────────────────────────── Opening and comparing ─────────────────────────────

    private void Open(ImageAsset image)
    {
        CancelNote();
        SelectedAnnotation = null;
        if (IsCompare && ActivePane == 1)
        {
            SecondaryImage = image;
            if (!IsLinked) ViewportSecondary.Fit();
        }
        else
        {
            PrimaryImage = image;
            if (!(IsCompare && IsLinked)) ViewportPrimary.Fit();
        }
        MarkTiles();
        RefreshOpen();
    }

    /// <summary>The image worth setting beside another: the same view from an earlier date, or failing that a later one.</summary>
    private static ImageAsset Counterpart(ImageAsset image, List<ImageAsset> all)
    {
        var same = all.Where(i => i.Kind == image.Kind && !ReferenceEquals(i, image)).ToList();
        var earlier = same.Where(i => i.Date < image.Date).OrderByDescending(i => i.Date).FirstOrDefault();
        if (earlier is not null) return earlier;
        var later = same.OrderBy(i => i.Date).FirstOrDefault();
        if (later is not null) return later;
        var family = all.Where(i => !ReferenceEquals(i, image) && Labels.IsRadiograph(i.Kind) == Labels.IsRadiograph(image.Kind))
            .OrderByDescending(i => i.Date).FirstOrDefault();
        return family ?? image;
    }

    partial void OnIsCompareChanged(bool value)
    {
        if (value)
        {
            if (PrimaryImage is { } primary && (SecondaryImage is null || ReferenceEquals(SecondaryImage, primary)))
                SecondaryImage = Counterpart(primary, State.ImagesFor(State.CurrentPatient.Id).ToList());
            if (IsLinked) ViewportSecondary.CopyFrom(ViewportPrimary);
        }
        else
        {
            ActivePane = 0;
            if (SelectedAnnotation is { } a && !(PrimaryImage?.Annotations.Contains(a) ?? false)) SelectedAnnotation = null;
        }
        OnPropertyChanged(nameof(IsPrimaryMarked));
        OnPropertyChanged(nameof(IsSecondaryMarked));
        MarkTiles();
        RefreshOpen();
    }

    partial void OnIsLinkedChanged(bool value)
    {
        if (value && IsCompare) (ActivePane == 1 ? ViewportPrimary : ViewportSecondary).CopyFrom(ActiveViewport);
    }

    partial void OnActivePaneChanged(int value)
    {
        RefreshOpen();
    }

    /// <summary>Makes a pane the one the library, the zoom buttons and the details panel refer to.</summary>
    public void Activate(int pane)
    {
        if (!IsCompare) pane = 0;
        if (ActivePane != pane) ActivePane = pane;
    }

    private void OnViewportChanged(ImageViewport changed, ImageViewport other)
    {
        if (!_syncing && IsCompare && IsLinked)
        {
            _syncing = true;
            other.CopyFrom(changed);
            _syncing = false;
        }
        UpdateZoom();
    }

    private void UpdateZoom()
    {
        var view = ActiveViewport;
        ZoomText = view.IsFit ? "Fit" : Math.Round(view.Zoom * 100) + "%";
    }

    [RelayCommand]
    private void ZoomIn() => ActiveViewport.ZoomBy(1.5);

    [RelayCommand]
    private void ZoomOut() => ActiveViewport.ZoomBy(1 / 1.5);

    [RelayCommand]
    private void Fit() => ActiveViewport.Fit();

    [RelayCommand]
    private void ResetAdjustments()
    {
        Brightness = 0;
        Contrast = 0;
    }

    // ───────────────────────────── The open image ─────────────────────────────

    private void RefreshOpen()
    {
        CaptionPrimary = Caption(PrimaryImage, IsCompare ? "A" : "");
        CaptionSecondary = Caption(SecondaryImage, "B");
        if (PrimaryImage is { } shown)
        {
            var aspect = ImageLayout.Aspect(shown.Kind);
            PaneAspect = IsCompare && SecondaryImage is { } other ? Math.Min(aspect, ImageLayout.Aspect(other.Kind)) : aspect;
        }
        var image = ActiveImage;
        DetailEyebrow = !IsCompare ? "OPEN IMAGE" : ActivePane == 1 ? "IMAGE B" : "IMAGE A";
        LibraryHint = ActivePane == 1
            ? "Choosing an image here changes B. Click image A to change that one instead."
            : "Choosing an image here changes A. Click image B to change that one instead.";
        if (image is null)
        {
            DetailTitle = "No image is open";
            DetailMeta = "";
            DetailCaption = "";
            HighlightTeeth = Array.Empty<int>();
            ChartNote = "";
        }
        else
        {
            var teeth = Labels.TeethShown(image.Kind);
            DetailTitle = Labels.Of(image.Kind);
            DetailMeta = image.Date.ToString("d MMMM yyyy") + " · " + Ago(image.Date);
            DetailCaption = image.Caption;
            HighlightTeeth = teeth;
            ChartNote = teeth.Count >= 32
                ? "This image shows every tooth. Select one here or on the image."
                : "The " + teeth.Count + " teeth this image shows are marked. Select one here or on the image.";
        }
        RebuildAnnotations();
        UpdateZoom();
        UpdateStatus();
    }

    private static string Caption(ImageAsset? image, string pane)
    {
        if (image is null) return "";
        var text = ShortName(image.Kind) + " · " + image.Date.ToString("d MMM yyyy");
        return pane.Length > 0 ? pane + " · " + text : text;
    }

    private void RebuildAnnotations()
    {
        Annotations.Clear();
        var image = ActiveImage;
        if (image is not null)
        {
            foreach (var a in image.Annotations)
            {
                var captured = a;
                Annotations.Add(new ImagingAnnotationRow(a, GlyphOf(a.Kind), TitleOf(image, a), DetailOf(image, a),
                    ReferenceEquals(a, SelectedAnnotation),
                    new RelayCommand(() => Select(captured)),
                    new RelayCommand(() => EditAnnotation(captured)),
                    new RelayCommand(() => Remove(captured))));
            }
        }
        HasAnnotations = Annotations.Count > 0;
    }

    private static string GlyphOf(AnnotationKind kind) => kind switch
    {
        AnnotationKind.Marker => "pin",
        AnnotationKind.Measure => "ruler",
        _ => "note"
    };

    private static string KindName(AnnotationKind kind) => kind switch
    {
        AnnotationKind.Marker => "Marker",
        AnnotationKind.Measure => "Measurement",
        _ => "Note"
    };

    private static string TitleOf(ImageAsset image, Annotation a) => a.Kind switch
    {
        AnnotationKind.Measure => "Measurement · " + ImageViewerControl.Length(ImageViewerControl.Millimetres(image.Kind, a)),
        AnnotationKind.Marker => a.Text.Length > 0 ? a.Text : "Marker",
        _ => a.Text.Length > 0 ? a.Text : "Note"
    };

    private static string DetailOf(ImageAsset image, Annotation a)
    {
        var x = a.Kind == AnnotationKind.Measure ? (a.X1 + a.X2) / 2 : a.X1;
        var y = a.Kind == AnnotationKind.Measure ? (a.Y1 + a.Y2) / 2 : a.Y1;
        var where = ImageViewerControl.ToothAt(image.Kind, x, y) is { } fdi ? "At tooth " + fdi : "Outside the teeth";
        return a.Kind switch
        {
            AnnotationKind.Measure => (a.Text.Length > 0 ? a.Text + " · " : "") + where + " · nominal scale",
            AnnotationKind.Marker => (a.Text.Length > 0 ? "Marker · " : "") + where,
            _ => (a.Text.Length > 0 ? "Note · " : "") + where
        };
    }

    partial void OnSelectedAnnotationChanged(Annotation? value)
    {
        // A mark chosen in the other pane brings that pane forward.
        if (value is not null && IsCompare)
        {
            var inActive = ActiveImage?.Annotations.Contains(value) ?? false;
            if (!inActive)
            {
                if (PrimaryImage?.Annotations.Contains(value) ?? false) ActivePane = 0;
                else if (SecondaryImage?.Annotations.Contains(value) ?? false) ActivePane = 1;
            }
        }
        RebuildAnnotations();
        UpdateStatus();
    }

    partial void OnToolChanged(ImageTool value) => UpdateStatus();

    private void UpdateStatus()
    {
        HasSelectedAnnotation = SelectedAnnotation is not null;
        if (SelectedAnnotation is { } a)
        {
            var image = (PrimaryImage?.Annotations.Contains(a) ?? false) ? PrimaryImage : SecondaryImage;
            var text = a.Kind == AnnotationKind.Measure && image is not null
                ? ImageViewerControl.Length(ImageViewerControl.Millimetres(image.Kind, a)) + (a.Text.Length > 0 ? " · " + a.Text : "")
                : a.Text.Length > 0 ? a.Text : "no text yet";
            StatusText = KindName(a.Kind) + " selected · " + text;
            return;
        }
        StatusText = Tool switch
        {
            ImageTool.Marker => "Click the image to place a marker. Its text can be added afterwards.",
            ImageTool.Measure => "Drag across the image to measure. Lengths use the nominal scale of the image.",
            ImageTool.Note => "Click the image where the note belongs, then type it.",
            _ => "Drag to pan. Scroll, pinch or double click to zoom. Click a tooth to select it on the chart."
        };
    }

    private void Select(Annotation a)
    {
        SelectedAnnotation = ReferenceEquals(SelectedAnnotation, a) ? null : a;
        if (SelectedAnnotation is null) return;
        var view = ActiveViewport;
        if (!view.IsFit) view.Set(view.Zoom, a.Kind == AnnotationKind.Measure ? (a.X1 + a.X2) / 2 : a.X1, a.Kind == AnnotationKind.Measure ? (a.Y1 + a.Y2) / 2 : a.Y1);
    }

    private void Remove(Annotation a)
    {
        var image = (PrimaryImage?.Annotations.Contains(a) ?? false) ? PrimaryImage : SecondaryImage;
        if (image is null || !image.Annotations.Remove(a)) return;
        if (ReferenceEquals(_editing, a)) CancelNote();
        if (ReferenceEquals(SelectedAnnotation, a)) SelectedAnnotation = null;
        State.ImagingChanged();
    }

    [RelayCommand]
    private void EditSelected()
    {
        if (SelectedAnnotation is { } a) EditAnnotation(a);
    }

    [RelayCommand]
    private void DeleteSelected()
    {
        if (SelectedAnnotation is { } a) Remove(a);
    }

    // ───────────────────────────── Writing a note ─────────────────────────────

    /// <summary>The Note tool was used at a point of the image in the given pane.</summary>
    public void BeginNote(int pane, Point at)
    {
        Activate(pane);
        var image = pane == 1 ? SecondaryImage : PrimaryImage;
        if (image is null) return;
        _editing = null;
        _noteImage = image;
        _notePoint = at;
        DraftPrimary = pane == 0 ? at : null;
        DraftSecondary = pane == 1 ? at : null;
        EditorTitle = ImageViewerControl.ToothAt(image.Kind, at.X, at.Y) is { } fdi ? "New note at tooth " + fdi : "New note";
        EditorText = "";
        IsEditorOpen = true;
    }

    /// <summary>Opens the text of an existing annotation.</summary>
    public void EditAnnotation(Annotation a)
    {
        if (!OwnerOf(a)) return;
        SelectedAnnotation = a;
        _editing = a;
        _noteImage = null;
        DraftPrimary = DraftSecondary = null;
        EditorTitle = "Text of the " + KindName(a.Kind).ToLowerInvariant();
        EditorText = a.Text;
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void SaveNote()
    {
        if (!IsEditorOpen) return;
        var text = (EditorText ?? "").Trim();
        if (_editing is { } a)
        {
            a.Text = text;
            Close();
            State.ImagingChanged();
            return;
        }
        var image = _noteImage;
        var at = _notePoint;
        Close();
        if (image is null || text.Length == 0) return;
        var note = new Annotation { Kind = AnnotationKind.Note, X1 = at.X, Y1 = at.Y, X2 = at.X, Y2 = at.Y, Text = text };
        image.Annotations.Add(note);
        SelectedAnnotation = note;
        State.ImagingChanged();
    }

    [RelayCommand]
    private void CancelNote() => Close();

    private void Close()
    {
        _editing = null;
        _noteImage = null;
        DraftPrimary = DraftSecondary = null;
        IsEditorOpen = false;
        EditorText = "";
    }
}
