using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LinneaDental.Drawing;
using LinneaDental.Models;
using LinneaDental.Services;

namespace LinneaDental.Controls;

/// <summary>What a press on the image does.</summary>
public enum ImageTool
{
    Pan,
    Marker,
    Measure,
    Note
}

/// <summary>
/// Shows one synthetic image with smooth zoom and pan, its annotations, and the chart's tooth
/// selection drawn over the regions the image layout gives each tooth.
///
/// Mouse: the wheel zooms about the cursor (with Control or Command held where the page itself
/// scrolls), a drag pans, a double click switches between the whole image and twice its size, a
/// click on a tooth selects it. Touch: drag to pan once zoomed in, pinch
/// to zoom, tap a tooth. Keyboard: plus and minus zoom, 0 fits, the arrows pan, Delete removes the
/// selected annotation, Enter edits its text, Escape steps back, and P, M, R and N pick a tool.
/// </summary>
public sealed class ImageViewerControl : Control
{
    public static readonly StyledProperty<AppState?> StateProperty =
        AvaloniaProperty.Register<ImageViewerControl, AppState?>(nameof(State));

    public static readonly StyledProperty<ImageAsset?> ImageProperty =
        AvaloniaProperty.Register<ImageViewerControl, ImageAsset?>(nameof(Image));

    public static readonly StyledProperty<double> BrightnessProperty =
        AvaloniaProperty.Register<ImageViewerControl, double>(nameof(Brightness));

    public static readonly StyledProperty<double> ContrastProperty =
        AvaloniaProperty.Register<ImageViewerControl, double>(nameof(Contrast));

    public static readonly StyledProperty<ImageTool> ToolProperty =
        AvaloniaProperty.Register<ImageViewerControl, ImageTool>(nameof(Tool), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<ImageViewport?> ViewportProperty =
        AvaloniaProperty.Register<ImageViewerControl, ImageViewport?>(nameof(Viewport));

    public static readonly StyledProperty<Annotation?> SelectedAnnotationProperty =
        AvaloniaProperty.Register<ImageViewerControl, Annotation?>(nameof(SelectedAnnotation), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Where a note that is still being written will go, in normalised image coordinates.</summary>
    public static readonly StyledProperty<Point?> DraftProperty =
        AvaloniaProperty.Register<ImageViewerControl, Point?>(nameof(Draft));

    private static readonly IBrush Backdrop = Palette.Brush(Color.Parse("#131816"));
    private static readonly IBrush LabelBack = Palette.Brush(Color.Parse("#141917"), 0.82);
    private static readonly IBrush Shade = Palette.Brush(Color.Parse("#0C0F0E"), 0.55);
    private static readonly IBrush PorcelainSoft = Palette.Brush(Palette.Porcelain, 0.62);
    private static readonly Pen CopperPen = new(Palette.CopperLightBrush, 2);
    private static readonly Pen CopperStrong = new(Palette.CopperLightBrush, 3);
    private static readonly Pen HaloPen = new(Palette.Brush(Palette.Porcelain, 0.42), 1);
    private static readonly Pen HoverPen = new(Palette.Brush(Palette.Porcelain, 0.55), 1);
    private static readonly Pen PorcelainPen = new(Palette.PorcelainBrush, 1.5);
    private static readonly Pen UnderPen = new(Shade, 5) { LineCap = PenLineCap.Round };
    private static readonly Pen FocusPen = new(Palette.CopperLightBrush, 2);
    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);
    private static readonly Cursor MoveCursor = new(StandardCursorType.SizeAll);
    private static readonly Cursor CrossCursor = new(StandardCursorType.Cross);

    private enum Gesture
    {
        None,
        Pan,
        Move,
        Place,
        Measure,
        Pinch
    }

    private readonly FrameAnimator _animator;
    private readonly ImageViewport _ownViewport = new();
    private readonly Dictionary<int, Rect> _regions = new();
    private readonly Dictionary<int, double> _outline = new();
    private readonly List<(Rect Rect, Annotation Annotation)> _labels = new();
    private readonly Dictionary<int, Point> _touches = new();
    private readonly Dictionary<int, ulong> _touchSeen = new();

    private AppState? _subscribed;
    private ImageViewport? _watched;
    private WriteableBitmap? _bitmap;
    private Bitmap? _placeholder;
    private bool _pending;
    private int _generation;
    private bool _attached;

    // What is on screen now; it eases towards the viewport.
    private double _zoom = 1, _cx = 0.5, _cy = 0.5;
    private bool _anchored;
    private Point _anchorImage, _anchorScreen;
    private bool _ownChange;
    private double _fade = 1;
    private double _mmPerX = 100, _mmPerY = 75;

    private int? _hover;
    private bool _keyboardFocus;
    private bool _selfSelect;

    private Gesture _gesture;
    private Point _press, _last;
    private bool _dragged, _additive, _passive;
    private double _startCx, _startCy;
    private Annotation? _moving;
    private int _handle;
    private Point _draftA, _draftB;
    private double _pinchDistance, _pinchZoom;
    private Point _pinchImage;

    static ImageViewerControl()
    {
        FocusableProperty.OverrideDefaultValue<ImageViewerControl>(true);
        ClipToBoundsProperty.OverrideDefaultValue<ImageViewerControl>(true);
        AffectsRender<ImageViewerControl>(BoundsProperty, SelectedAnnotationProperty, DraftProperty);
    }

    public ImageViewerControl()
    {
        _animator = new FrameAnimator(this, Tick);
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);
    }

    public AppState? State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    public ImageAsset? Image
    {
        get => GetValue(ImageProperty);
        set => SetValue(ImageProperty, value);
    }

    /// <summary>-1 to 1; 0 leaves the image as rendered.</summary>
    public double Brightness
    {
        get => GetValue(BrightnessProperty);
        set => SetValue(BrightnessProperty, value);
    }

    /// <summary>-1 to 1; 0 leaves the image as rendered.</summary>
    public double Contrast
    {
        get => GetValue(ContrastProperty);
        set => SetValue(ContrastProperty, value);
    }

    public ImageTool Tool
    {
        get => GetValue(ToolProperty);
        set => SetValue(ToolProperty, value);
    }

    public ImageViewport? Viewport
    {
        get => GetValue(ViewportProperty);
        set => SetValue(ViewportProperty, value);
    }

    public Annotation? SelectedAnnotation
    {
        get => GetValue(SelectedAnnotationProperty);
        set => SetValue(SelectedAnnotationProperty, value);
    }

    public Point? Draft
    {
        get => GetValue(DraftProperty);
        set => SetValue(DraftProperty, value);
    }

    /// <summary>The Note tool was used at this point of the image (normalised); the host asks for the text.</summary>
    public event Action<Point>? NoteRequested;

    /// <summary>The text of this annotation should be opened for editing.</summary>
    public event Action<Annotation>? EditRequested;

    private ImageViewport View => Viewport ?? _ownViewport;

    // ───────────────────────────── Scale and regions, shared with the view model ─────────────────────────────

    /// <summary>Millimetres across the whole width and the whole height of an image of this kind, at its nominal scale.</summary>
    public static (double Width, double Height) NominalSize(ImageKind kind)
    {
        var aspect = ImageLayout.Aspect(kind);
        if (kind is ImageKind.IntraoralUpper or ImageKind.IntraoralLower)
        {
            var units = ImageLayout.OcclusalPlacement(kind, Labels.TeethShown(kind)[0]).UnitsPerMm;
            return (aspect / units, 1 / units);
        }
        var fdi = Labels.TeethShown(kind)[0];
        var across = ToothArt.Dimensions(fdi).Width / Math.Max(1e-6, ImageLayout.ToothRegion(kind, fdi).Width);
        return (across, across / aspect);
    }

    /// <summary>The length of a measurement in millimetres at the image's nominal scale.</summary>
    public static double Millimetres(ImageKind kind, Annotation a)
    {
        var (w, h) = NominalSize(kind);
        var dx = (a.X2 - a.X1) * w;
        var dy = (a.Y2 - a.Y1) * h;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>The tooth whose region holds this point of the image, if any.</summary>
    public static int? ToothAt(ImageKind kind, double x, double y)
    {
        int? best = null;
        var bestDistance = double.MaxValue;
        var p = new Point(x, y);
        foreach (var fdi in Labels.TeethShown(kind))
        {
            var r = ImageLayout.ToothRegion(kind, fdi);
            if (r.Width <= 0 || !r.Contains(p)) continue;
            var d = Math.Abs(r.Center.X - x) / r.Width + Math.Abs(r.Center.Y - y) / r.Height;
            if (d >= bestDistance) continue;
            bestDistance = d;
            best = fdi;
        }
        return best;
    }

    public static string Length(double millimetres) => millimetres.ToString("0.0", CultureInfo.InvariantCulture) + " mm";

    // ───────────────────────────── Lifetime ─────────────────────────────

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Subscribe();
        Watch();
        Snap();
        PrepareImage();
        Load(false);
        SyncOutlines(false);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        _generation++;
        _pending = false;
        if (_subscribed is not null) _subscribed.Changed -= OnStateChanged;
        _subscribed = null;
        if (_watched is not null) _watched.Changed -= OnViewportChanged;
        _watched = null;
        _animator.Stop();
        _gesture = Gesture.None;
        _touches.Clear();
        _touchSeen.Clear();
        _bitmap?.Dispose();
        _bitmap = null;
        _placeholder = null;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StateProperty)
        {
            if (!_attached) return;
            Subscribe();
            Load(false);
            SyncOutlines(false);
        }
        else if (change.Property == ImageProperty)
        {
            if (!_attached) return;
            _gesture = Gesture.None;
            _hover = null;
            PrepareImage();
            Load(false);
            SyncOutlines(false);
            _fade = 0;
            _animator.Start();
        }
        else if (change.Property == ViewportProperty)
        {
            if (!_attached) return;
            Watch();
            Snap();
            InvalidateVisual();
        }
        else if (change.Property == BrightnessProperty || change.Property == ContrastProperty)
        {
            if (_bitmap is null || State is null || Image is null) return;
            if (!ImageSynth.Adjust(State, Image, _bitmap, Brightness, Contrast)) Load(true);
            InvalidateVisual();
        }
        else if (change.Property == ToolProperty)
        {
            _gesture = Gesture.None;
            Cursor = Tool == ImageTool.Pan ? Cursor.Default : CrossCursor;
            InvalidateVisual();
        }
    }

    private void Subscribe()
    {
        if (ReferenceEquals(_subscribed, State)) return;
        if (_subscribed is not null) _subscribed.Changed -= OnStateChanged;
        _subscribed = State;
        if (_subscribed is not null) _subscribed.Changed += OnStateChanged;
    }

    private void Watch()
    {
        var view = View;
        if (ReferenceEquals(_watched, view)) return;
        if (_watched is not null) _watched.Changed -= OnViewportChanged;
        _watched = view;
        _watched.Changed += OnViewportChanged;
    }

    private void OnStateChanged(Change what)
    {
        if ((what & (Change.Chart | Change.Data)) != 0) Load(true);
        if ((what & Change.Selection) != 0)
        {
            SyncOutlines(true);
            if (!_selfSelect) Reveal();
        }
        if ((what & Change.Imaging) != 0) InvalidateVisual();
    }

    // ───────────────────────────── The picture ─────────────────────────────

    private void PrepareImage()
    {
        _regions.Clear();
        if (Image is not { } image) return;
        foreach (var fdi in Labels.TeethShown(image.Kind))
        {
            var r = ImageLayout.ToothRegion(image.Kind, fdi);
            if (r.Width > 0 && r.Height > 0) _regions[fdi] = r;
        }
        (_mmPerX, _mmPerY) = NominalSize(image.Kind);
    }

    /// <summary>
    /// Fetches the rendering. One that is already cached appears at once; otherwise the small library
    /// picture stands in while the full one is drawn after the frame in hand, so the page never stalls
    /// with nothing to show.
    /// </summary>
    private void Load(bool keepCurrent)
    {
        var generation = ++_generation;
        _pending = false;
        var state = State;
        var image = Image;
        if (state is null || image is null)
        {
            _bitmap?.Dispose();
            _bitmap = null;
            _placeholder = null;
            InvalidateVisual();
            return;
        }
        var width = ImageSynth.ViewerWidth(image.Kind);
        if (ImageSynth.IsCached(state, image, width))
        {
            if (keepCurrent && _bitmap is not null && ImageSynth.Adjust(state, image, _bitmap, Brightness, Contrast))
            {
                InvalidateVisual();
                return;
            }
            Show(ImageSynth.Render(state, image, width, Brightness, Contrast));
            return;
        }
        if (!keepCurrent || _bitmap is null)
        {
            _bitmap?.Dispose();
            _bitmap = null;
            _placeholder = ImageSynth.Thumbnail(state, image);
        }
        _pending = true;
        InvalidateVisual();
        Dispatcher.UIThread.Post(() =>
        {
            if (generation != _generation || !_attached) return;
            if (State is not { } s || Image is not { } i) return;
            Show(ImageSynth.Render(s, i, ImageSynth.ViewerWidth(i.Kind), Brightness, Contrast));
        }, DispatcherPriority.Background);
    }

    private void Show(WriteableBitmap bitmap)
    {
        var old = _bitmap;
        _bitmap = bitmap;
        _placeholder = null;
        _pending = false;
        old?.Dispose();
        InvalidateVisual();
    }

    // ───────────────────────────── Geometry ─────────────────────────────

    /// <summary>The size of the whole image on screen when it is fitted to the view.</summary>
    private (double Width, double Height) Fitted()
    {
        var aspect = Image is { } image ? ImageLayout.Aspect(image.Kind) : 4.0 / 3.0;
        var w = Math.Max(1, Bounds.Width);
        var h = Math.Max(1, Bounds.Height);
        var bw = Math.Min(w, h * aspect);
        return (bw, bw / aspect);
    }

    /// <summary>Keeps the image from being dragged off the view: an axis that fits stays centred.</summary>
    private (double X, double Y) Constrain(double zoom, double cx, double cy)
    {
        var (bw, bh) = Fitted();
        var fx = Bounds.Width / (bw * zoom);
        var fy = Bounds.Height / (bh * zoom);
        cx = fx >= 1 ? 0.5 : Math.Clamp(cx, fx / 2, 1 - fx / 2);
        cy = fy >= 1 ? 0.5 : Math.Clamp(cy, fy / 2, 1 - fy / 2);
        return (cx, cy);
    }

    private void Settle() => (_cx, _cy) = Constrain(_zoom, _cx, _cy);

    private void Snap()
    {
        var view = View;
        _zoom = view.Zoom;
        (_cx, _cy) = Constrain(_zoom, view.CentreX, view.CentreY);
        _anchored = false;
    }

    private Point ToScreen(double x, double y)
    {
        var (bw, bh) = Fitted();
        return new Point(Bounds.Width / 2 + (x - _cx) * bw * _zoom, Bounds.Height / 2 + (y - _cy) * bh * _zoom);
    }

    private Point ToImage(Point screen)
    {
        var (bw, bh) = Fitted();
        return new Point(_cx + (screen.X - Bounds.Width / 2) / (bw * _zoom), _cy + (screen.Y - Bounds.Height / 2) / (bh * _zoom));
    }

    private Rect ToScreen(Rect r)
    {
        var a = ToScreen(r.X, r.Y);
        var b = ToScreen(r.Right, r.Bottom);
        return new Rect(a, b);
    }

    private static bool Inside(Point p) => p.X >= 0 && p.X <= 1 && p.Y >= 0 && p.Y <= 1;

    private static Point Clamp(Point p) => new(Math.Clamp(p.X, 0, 1), Math.Clamp(p.Y, 0, 1));

    // ───────────────────────────── Zoom and pan ─────────────────────────────

    private void OnViewportChanged(ImageViewport view)
    {
        if (!_ownChange) _anchored = false;
        if (!view.Animate) Snap();
        else _animator.Start();
        InvalidateVisual();
    }

    private void Move(double zoom, double cx, double cy, bool animate)
    {
        _ownChange = true;
        View.Set(zoom, cx, cy, animate);
        _ownChange = false;
    }

    /// <summary>Zooms so that the point of the image under <paramref name="screen"/> stays under it.</summary>
    private void ZoomAbout(Point screen, double zoom, bool animate = true)
    {
        zoom = Math.Clamp(zoom, 1, ImageViewport.MaxZoom);
        Settle();
        var at = ToImage(screen);
        var (bw, bh) = Fitted();
        var (cx, cy) = Constrain(zoom, at.X - (screen.X - Bounds.Width / 2) / (bw * zoom), at.Y - (screen.Y - Bounds.Height / 2) / (bh * zoom));
        _anchored = animate;
        _anchorImage = at;
        _anchorScreen = screen;
        Move(zoom, cx, cy, animate);
        if (animate) _animator.Start();
    }

    /// <summary>Brings the tooth selected elsewhere into view when the image is zoomed in past it.</summary>
    private void Reveal()
    {
        if (State?.PrimaryTooth is not { } fdi || !_regions.TryGetValue(fdi, out var region)) return;
        var view = View;
        if (view.IsFit) return;
        var (bw, bh) = Fitted();
        var zoom = view.Zoom;
        var (cx, cy) = Constrain(zoom, view.CentreX, view.CentreY);
        var spanX = Bounds.Width / (bw * zoom);
        var spanY = Bounds.Height / (bh * zoom);
        var seen = new Rect(cx - spanX / 2, cy - spanY / 2, spanX, spanY);
        if (seen.Contains(region)) return;
        if (region.Width > spanX * 0.86 || region.Height > spanY * 0.86)
            zoom = Math.Max(1, Math.Min(zoom, Math.Min(0.86 * Bounds.Width / (bw * region.Width), 0.86 * Bounds.Height / (bh * region.Height))));
        (cx, cy) = Constrain(zoom, region.Center.X, region.Center.Y);
        _anchored = false;
        View.Set(zoom, cx, cy);
    }

    private void SyncOutlines(bool animate)
    {
        var selected = State?.SelectedTeeth;
        var stale = new List<int>();
        foreach (var fdi in _outline.Keys)
            if (selected is null || !selected.Contains(fdi)) stale.Add(fdi);
        foreach (var fdi in stale) _outline.Remove(fdi);
        if (selected is not null)
        {
            foreach (var fdi in selected)
                if (_regions.ContainsKey(fdi) && !_outline.ContainsKey(fdi)) _outline[fdi] = animate ? 0 : 1;
        }
        if (animate) _animator.Start();
        InvalidateVisual();
    }

    private bool Tick(double dt)
    {
        var more = false;
        var view = View;
        var k = 1 - Math.Exp(-dt * 15);
        var (tx, ty) = Constrain(view.Zoom, view.CentreX, view.CentreY);
        var zoomFar = Math.Abs(Math.Log(view.Zoom / _zoom)) > 0.002;
        if (_anchored)
        {
            if (zoomFar)
            {
                _zoom = Math.Exp(Ease.Lerp(Math.Log(_zoom), Math.Log(view.Zoom), k));
                var (bw, bh) = Fitted();
                _cx = _anchorImage.X - (_anchorScreen.X - Bounds.Width / 2) / (bw * _zoom);
                _cy = _anchorImage.Y - (_anchorScreen.Y - Bounds.Height / 2) / (bh * _zoom);
                Settle();
                more = true;
            }
            else
            {
                _zoom = view.Zoom;
                _cx = tx;
                _cy = ty;
                _anchored = false;
            }
        }
        else if (zoomFar || Math.Abs(tx - _cx) > 0.0004 || Math.Abs(ty - _cy) > 0.0004)
        {
            _zoom = Math.Exp(Ease.Lerp(Math.Log(_zoom), Math.Log(view.Zoom), k));
            _cx += (tx - _cx) * k;
            _cy += (ty - _cy) * k;
            more = true;
        }
        else
        {
            _zoom = view.Zoom;
            _cx = tx;
            _cy = ty;
        }

        if (_outline.Count > 0)
        {
            var keys = new List<int>(_outline.Keys);
            foreach (var fdi in keys)
            {
                var v = _outline[fdi];
                if (v >= 1) continue;
                _outline[fdi] = Ease.Approach(v, 1, dt, 0.34);
                more = true;
            }
        }
        if (_fade < 1)
        {
            _fade = Ease.Approach(_fade, 1, dt, 0.26);
            more = true;
        }
        InvalidateVisual();
        return more;
    }

    // ───────────────────────────── Drawing ─────────────────────────────

    public override void Render(DrawingContext dc)
    {
        var size = Bounds.Size;
        if (size.Width < 2 || size.Height < 2) return;
        var all = new Rect(size);
        dc.FillRectangle(Backdrop, all);
        _labels.Clear();

        if (Image is not { } image)
        {
            Palette.DrawCentred(dc, "No image is open", Palette.SerifItalic, 16, PorcelainSoft, all.Center);
            return;
        }

        Settle();
        var (bw, bh) = Fitted();
        var frame = new Rect(size.Width / 2 - _cx * bw * _zoom, size.Height / 2 - _cy * bh * _zoom, bw * _zoom, bh * _zoom);
        IImage? picture = _bitmap is not null ? _bitmap : _placeholder;
        if (picture is not null)
        {
            using (dc.PushOpacity(Ease.OutCubic(_fade)))
                dc.DrawImage(picture, new Rect(picture.Size), frame);
        }

        DrawTeeth(dc);
        DrawAnnotations(dc, image);

        if (_pending)
        {
            var text = Palette.Text("Drawing the image", Palette.SerifItalic, 13, PorcelainSoft);
            dc.DrawText(text, new Point(size.Width - text.Width - 14, size.Height - text.Height - 10));
        }
        if (_keyboardFocus)
            dc.DrawRectangle(null, FocusPen, all.Deflate(2), 10, 10);
    }

    private void DrawTeeth(DrawingContext dc)
    {
        var state = State;
        if (state is null) return;
        foreach (var fdi in state.SelectedTeeth)
        {
            if (!_regions.TryGetValue(fdi, out var region)) continue;
            var e = Ease.OutCubic(_outline.TryGetValue(fdi, out var t) ? t : 1);
            var rect = ToScreen(region).Inflate(3 + (1 - e) * 12);
            using (dc.PushOpacity(e))
            {
                dc.DrawRectangle(null, HaloPen, rect.Inflate(2), 9, 9);
                dc.DrawRectangle(null, CopperPen, rect, 7, 7);
                var above = rect.Y > 26;
                Pill(dc, fdi.ToString(CultureInfo.InvariantCulture), rect.X + 2, above ? rect.Y - 13 : rect.Y + 14, -1,
                    Palette.CopperBrush, Palette.PorcelainBrush, true);
            }
        }
        if (_hover is { } hover && _regions.TryGetValue(hover, out var hr))
        {
            var rect = ToScreen(hr).Inflate(2);
            if (!state.SelectedTeeth.Contains(hover)) dc.DrawRectangle(null, HoverPen, rect, 7, 7);
            var below = rect.Bottom < Bounds.Height - 26;
            Pill(dc, hover + " · " + Teeth.Name(hover), rect.Center.X, below ? rect.Bottom + 14 : rect.Bottom - 14, 0,
                LabelBack, Palette.PorcelainBrush, false);
        }
    }

    private void DrawAnnotations(DrawingContext dc, ImageAsset image)
    {
        var selected = SelectedAnnotation;
        foreach (var a in image.Annotations)
        {
            var chosen = ReferenceEquals(a, selected);
            var p1 = ToScreen(a.X1, a.Y1);
            switch (a.Kind)
            {
                case AnnotationKind.Marker:
                {
                    var r = chosen ? 12 : 9.5;
                    dc.DrawEllipse(null, UnderPen, p1, r, r);
                    dc.DrawEllipse(null, chosen ? CopperStrong : CopperPen, p1, r, r);
                    dc.DrawEllipse(Palette.PorcelainBrush, null, p1, 1.6, 1.6);
                    if (a.Text.Length > 0) Beside(dc, Short(a.Text), p1, r + 7, a, chosen);
                    break;
                }
                case AnnotationKind.Note:
                {
                    var r = chosen ? 7.5 : 6;
                    dc.DrawEllipse(Palette.CopperBrush, PorcelainPen, p1, r, r);
                    Beside(dc, a.Text.Length > 0 ? Short(a.Text) : "Note", p1, r + 7, a, chosen);
                    break;
                }
                default:
                {
                    var p2 = ToScreen(a.X2, a.Y2);
                    Ruler(dc, p1, p2, chosen);
                    var label = Length(Millimetres(image.Kind, a)) + (a.Text.Length > 0 ? " · " + Short(a.Text) : "");
                    var mid = new Point((p1.X + p2.X) / 2, (p1.Y + p2.Y) / 2);
                    var rect = Pill(dc, label, mid.X, mid.Y - 16, 0, chosen ? Palette.CopperBrush : LabelBack, Palette.PorcelainBrush, chosen);
                    _labels.Add((rect, a));
                    break;
                }
            }
        }

        if (_gesture == Gesture.Measure && _dragged)
        {
            var p1 = ToScreen(_draftA.X, _draftA.Y);
            var p2 = ToScreen(_draftB.X, _draftB.Y);
            Ruler(dc, p1, p2, true);
            var mm = Math.Sqrt(Math.Pow((_draftB.X - _draftA.X) * _mmPerX, 2) + Math.Pow((_draftB.Y - _draftA.Y) * _mmPerY, 2));
            Pill(dc, Length(mm), (p1.X + p2.X) / 2, (p1.Y + p2.Y) / 2 - 16, 0, Palette.CopperBrush, Palette.PorcelainBrush, true);
        }

        if (Draft is { } draft)
        {
            var p = ToScreen(draft.X, draft.Y);
            dc.DrawEllipse(null, UnderPen, p, 10, 10);
            dc.DrawEllipse(null, PorcelainPen, p, 10, 10);
            dc.DrawEllipse(Palette.CopperBrush, PorcelainPen, p, 4.5, 4.5);
        }
    }

    private static void Ruler(DrawingContext dc, Point p1, Point p2, bool chosen)
    {
        var pen = chosen ? CopperStrong : CopperPen;
        dc.DrawLine(UnderPen, p1, p2);
        dc.DrawLine(pen, p1, p2);
        var dx = p2.X - p1.X;
        var dy = p2.Y - p1.Y;
        var len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1) return;
        var n = new Vector(-dy / len * 6, dx / len * 6);
        dc.DrawLine(pen, p1 - n, p1 + n);
        dc.DrawLine(pen, p2 - n, p2 + n);
    }

    private void Beside(DrawingContext dc, string text, Point at, double offset, Annotation a, bool chosen)
    {
        var width = Palette.Text(text, Palette.Sans, 11.5, Palette.PorcelainBrush).Width + 16;
        var right = at.X + offset + width < Bounds.Width - 4 || at.X - offset - width < 4;
        var rect = Pill(dc, text, right ? at.X + offset : at.X - offset, at.Y, right ? -1 : 1,
            chosen ? Palette.CopperBrush : LabelBack, Palette.PorcelainBrush, chosen);
        _labels.Add((rect, a));
    }

    /// <summary>A small rounded label. <paramref name="side"/>: -1 starts at x, 0 is centred on it, 1 ends at it.</summary>
    private Rect Pill(DrawingContext dc, string text, double x, double y, int side, IBrush back, IBrush fore, bool strong)
    {
        var ft = Palette.Text(text, strong ? Palette.SansMedium : Palette.Sans, 11.5, fore);
        var w = ft.Width + 16;
        const double h = 21;
        var left = side < 0 ? x : side > 0 ? x - w : x - w / 2;
        left = Math.Clamp(left, 4, Math.Max(4, Bounds.Width - w - 4));
        var top = Math.Clamp(y - h / 2, 4, Math.Max(4, Bounds.Height - h - 4));
        var rect = new Rect(left, top, w, h);
        dc.DrawRectangle(back, null, rect, h / 2, h / 2);
        dc.DrawText(ft, new Point(left + 8, top + (h - ft.Height) / 2));
        return rect;
    }

    private static string Short(string text) => text.Length <= 46 ? text : text[..44].TrimEnd() + "...";

    // ───────────────────────────── Hit testing ─────────────────────────────

    private (Annotation? Annotation, int Handle) HitAnnotation(Point screen)
    {
        if (Image is not { } image) return (null, 0);
        for (var i = image.Annotations.Count - 1; i >= 0; i--)
        {
            var a = image.Annotations[i];
            var p1 = ToScreen(a.X1, a.Y1);
            if (a.Kind != AnnotationKind.Measure)
            {
                if (Distance(p1, screen) <= 15) return (a, 0);
                continue;
            }
            var p2 = ToScreen(a.X2, a.Y2);
            if (Distance(p1, screen) <= 12) return (a, 1);
            if (Distance(p2, screen) <= 12) return (a, 2);
            if (ToSegment(screen, p1, p2) <= 9) return (a, 0);
        }
        foreach (var (rect, a) in _labels)
            if (rect.Contains(screen)) return (a, 0);
        return (null, 0);
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static double ToSegment(Point p, Point a, Point b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var len = dx * dx + dy * dy;
        if (len < 1e-6) return Distance(p, a);
        var t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len, 0, 1);
        return Distance(p, new Point(a.X + dx * t, a.Y + dy * t));
    }

    private int? HitTooth(Point screen)
    {
        if (Image is not { } image) return null;
        var p = ToImage(screen);
        return Inside(p) ? ToothAt(image.Kind, p.X, p.Y) : null;
    }

    // ───────────────────────────── Pointer ─────────────────────────────

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Image is null) return;
        var point = e.GetCurrentPoint(this);
        var touch = e.Pointer.Type == PointerType.Touch;
        if (!touch && !point.Properties.IsLeftButtonPressed) return;
        Focus(NavigationMethod.Pointer);
        _keyboardFocus = false;
        var pos = point.Position;
        Settle();

        if (touch)
        {
            // A finger that went on to scroll the page never reports being lifted; forget it after a while.
            List<int>? gone = null;
            foreach (var (id, seen) in _touchSeen)
                if (e.Timestamp - seen > 1500) (gone ??= new List<int>()).Add(id);
            if (gone is not null)
            {
                foreach (var id in gone)
                {
                    _touches.Remove(id);
                    _touchSeen.Remove(id);
                }
            }
            _touches[e.Pointer.Id] = pos;
            _touchSeen[e.Pointer.Id] = e.Timestamp;
            if (_touches.Count == 2)
            {
                // A second finger turns whatever was happening into a pinch.
                _gesture = Gesture.Pinch;
                _dragged = true;
                var (a, b) = TwoTouches();
                _pinchDistance = Math.Max(8, Distance(a, b));
                _pinchZoom = _zoom;
                _pinchImage = ToImage(new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2));
                e.Pointer.Capture(this);
                e.PreventGestureRecognition();
                e.Handled = true;
                InvalidateVisual();
                return;
            }
        }

        _press = _last = pos;
        _dragged = false;
        _additive = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Meta)) != 0;
        _gesture = Gesture.None;
        _passive = false;

        if (Tool == ImageTool.Pan)
        {
            if (e.ClickCount == 2)
            {
                if (View.IsFit) ZoomAbout(pos, 2);
                else View.Fit();
                e.Handled = true;
                return;
            }
            var (hit, handle) = HitAnnotation(pos);
            if (hit is not null)
            {
                SelectedAnnotation = hit;
                _moving = hit;
                _handle = handle;
                _gesture = Gesture.Move;
            }
            else
            {
                _gesture = Gesture.Pan;
                _startCx = _cx;
                _startCy = _cy;
                // A finger on the fitted image is left alone so that it can scroll the page; a tap still selects.
                if (touch && View.IsFit)
                {
                    _passive = true;
                    return;
                }
            }
        }
        else if (Tool == ImageTool.Measure)
        {
            _gesture = Gesture.Measure;
            _draftA = _draftB = Clamp(ToImage(pos));
        }
        else
        {
            _gesture = Gesture.Place;
        }

        e.Pointer.Capture(this);
        e.PreventGestureRecognition();
        e.Handled = true;
    }

    private (Point, Point) TwoTouches()
    {
        Point a = default, b = default;
        var i = 0;
        foreach (var p in _touches.Values)
        {
            if (i == 0) a = p;
            else if (i == 1) b = p;
            i++;
        }
        return (a, b);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);
        var touch = e.Pointer.Type == PointerType.Touch;
        if (touch && _touches.ContainsKey(e.Pointer.Id))
        {
            _touches[e.Pointer.Id] = pos;
            _touchSeen[e.Pointer.Id] = e.Timestamp;
        }

        if (_gesture == Gesture.Pinch)
        {
            if (_touches.Count < 2) return;
            var (a, b) = TwoTouches();
            var mid = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            var zoom = Math.Clamp(_pinchZoom * Distance(a, b) / _pinchDistance, 1, ImageViewport.MaxZoom);
            var (bw, bh) = Fitted();
            var (cx, cy) = Constrain(zoom, _pinchImage.X - (mid.X - Bounds.Width / 2) / (bw * zoom), _pinchImage.Y - (mid.Y - Bounds.Height / 2) / (bh * zoom));
            Move(zoom, cx, cy, false);
            e.Handled = true;
            return;
        }

        if (_gesture == Gesture.None)
        {
            if (touch) return;
            var hover = HitTooth(pos);
            var overAnnotation = Tool == ImageTool.Pan && HitAnnotation(pos).Annotation is not null;
            Cursor = Tool != ImageTool.Pan ? CrossCursor
                : overAnnotation || hover is not null ? HandCursor
                : View.IsFit ? Cursor.Default : MoveCursor;
            if (hover == _hover) return;
            _hover = hover;
            InvalidateVisual();
            return;
        }

        if (!_dragged && Distance(pos, _press) < 4) return;
        _dragged = true;
        if (_passive) return;
        var (w, h) = Fitted();
        switch (_gesture)
        {
            case Gesture.Pan:
            {
                var (cx, cy) = Constrain(_zoom, _startCx - (pos.X - _press.X) / (w * _zoom), _startCy - (pos.Y - _press.Y) / (h * _zoom));
                Move(View.Zoom, cx, cy, false);
                Cursor = MoveCursor;
                break;
            }
            case Gesture.Move when _moving is { } a:
            {
                var dx = (pos.X - _last.X) / (w * _zoom);
                var dy = (pos.Y - _last.Y) / (h * _zoom);
                if (_handle == 1 || a.Kind != AnnotationKind.Measure)
                {
                    a.X1 = Math.Clamp(a.X1 + dx, 0, 1);
                    a.Y1 = Math.Clamp(a.Y1 + dy, 0, 1);
                }
                else if (_handle == 2)
                {
                    a.X2 = Math.Clamp(a.X2 + dx, 0, 1);
                    a.Y2 = Math.Clamp(a.Y2 + dy, 0, 1);
                }
                else
                {
                    // The whole line moves, and stops as a whole at the edge of the image.
                    dx = Math.Clamp(dx, -Math.Min(a.X1, a.X2), 1 - Math.Max(a.X1, a.X2));
                    dy = Math.Clamp(dy, -Math.Min(a.Y1, a.Y2), 1 - Math.Max(a.Y1, a.Y2));
                    a.X1 += dx;
                    a.X2 += dx;
                    a.Y1 += dy;
                    a.Y2 += dy;
                }
                break;
            }
            case Gesture.Measure:
                _draftB = Clamp(ToImage(pos));
                break;
        }
        _last = pos;
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _touches.Remove(e.Pointer.Id);
        _touchSeen.Remove(e.Pointer.Id);
        var gesture = _gesture;
        _gesture = Gesture.None;
        if (ReferenceEquals(e.Pointer.Captured, this)) e.Pointer.Capture(null);
        if (gesture is Gesture.None or Gesture.Pinch || Image is not { } image) return;

        var pos = e.GetPosition(this);
        var at = ToImage(pos);
        switch (gesture)
        {
            case Gesture.Pan when !_dragged:
                SelectedAnnotation = null;
                if (HitTooth(pos) is { } fdi && State is { } state)
                {
                    _selfSelect = true;
                    state.SelectTooth(fdi, _additive);
                    _selfSelect = false;
                }
                break;
            case Gesture.Move when _dragged:
                State?.ImagingChanged();
                break;
            case Gesture.Place when Inside(at):
                if (Tool == ImageTool.Note)
                    NoteRequested?.Invoke(at);
                else
                    Add(image, new Annotation { Kind = AnnotationKind.Marker, X1 = at.X, Y1 = at.Y, X2 = at.X, Y2 = at.Y });
                break;
            case Gesture.Measure:
                var a = ToScreen(_draftA.X, _draftA.Y);
                var b = ToScreen(_draftB.X, _draftB.Y);
                if (_dragged && Distance(a, b) >= 8)
                    Add(image, new Annotation { Kind = AnnotationKind.Measure, X1 = _draftA.X, Y1 = _draftA.Y, X2 = _draftB.X, Y2 = _draftB.Y });
                break;
        }
        _moving = null;
        if (!_passive) e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _touches.Remove(e.Pointer.Id);
        _touchSeen.Remove(e.Pointer.Id);
        if (_gesture == Gesture.None) return;
        _gesture = Gesture.None;
        _moving = null;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hover is null) return;
        _hover = null;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Image is null || e.Delta.Y == 0) return;
        var view = View;
        // The wheel belongs to the page while the whole image is showing and the page has somewhere to
        // scroll to; holding Control or Command zooms regardless. Scrolling out of a fitted image never zooms.
        var forced = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        if (view.IsFit && (e.Delta.Y < 0 || (!forced && PageScrolls()))) return;
        ZoomAbout(e.GetPosition(this), view.Zoom * Math.Pow(1.22, e.Delta.Y));
        e.Handled = true;
    }

    private bool PageScrolls()
    {
        foreach (var ancestor in this.GetVisualAncestors())
            if (ancestor is ScrollViewer scroller && scroller.Extent.Height > scroller.Viewport.Height + 1) return true;
        return false;
    }

    private void Add(ImageAsset image, Annotation annotation)
    {
        image.Annotations.Add(annotation);
        SelectedAnnotation = annotation;
        State?.ImagingChanged();
    }

    // ───────────────────────────── Keyboard ─────────────────────────────

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _keyboardFocus = e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional;
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _keyboardFocus = false;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Image is not { } image) return;
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta | KeyModifiers.Alt)) != 0) return;
        var view = View;
        var (bw, bh) = Fitted();
        var stepX = 0.18 * Bounds.Width / (bw * view.Zoom);
        var stepY = 0.18 * Bounds.Height / (bh * view.Zoom);
        switch (e.Key)
        {
            case Key.Add:
            case Key.OemPlus:
                view.ZoomBy(1.4);
                break;
            case Key.Subtract:
            case Key.OemMinus:
                view.ZoomBy(1 / 1.4);
                break;
            case Key.D0:
            case Key.NumPad0:
                view.Fit();
                break;
            case Key.Left:
                Pan(-stepX, 0);
                break;
            case Key.Right:
                Pan(stepX, 0);
                break;
            case Key.Up:
                Pan(0, -stepY);
                break;
            case Key.Down:
                Pan(0, stepY);
                break;
            case Key.Delete:
            case Key.Back:
                if (SelectedAnnotation is not { } doomed || !image.Annotations.Remove(doomed)) return;
                SelectedAnnotation = null;
                State?.ImagingChanged();
                break;
            case Key.Enter:
                if (SelectedAnnotation is not { } chosen) return;
                EditRequested?.Invoke(chosen);
                break;
            case Key.Escape:
                if (_gesture != Gesture.None) _gesture = Gesture.None;
                else if (SelectedAnnotation is not null) SelectedAnnotation = null;
                else if (Tool != ImageTool.Pan) Tool = ImageTool.Pan;
                else return;
                break;
            case Key.P:
                Tool = ImageTool.Pan;
                break;
            case Key.M:
                Tool = ImageTool.Marker;
                break;
            case Key.R:
                Tool = ImageTool.Measure;
                break;
            case Key.N:
                Tool = ImageTool.Note;
                break;
            default:
                return;
        }
        _keyboardFocus = true;
        e.Handled = true;
        InvalidateVisual();
    }

    private void Pan(double dx, double dy)
    {
        var view = View;
        var (cx, cy) = Constrain(view.Zoom, view.CentreX + dx, view.CentreY + dy);
        _anchored = false;
        view.Set(view.Zoom, cx, cy);
    }
}
