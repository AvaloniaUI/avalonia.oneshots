using System;
using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;
using RadiologyWorkstation.Imaging;
using RadiologyWorkstation.ViewModels;

namespace RadiologyWorkstation.Controls;

/// <summary>
/// One imaging viewport: draws a slice of the volume through the window/level table, then the
/// crosshair, rulers, orientation markers, metadata and annotations, and handles every pointer tool.
/// </summary>
public sealed class ViewportControl : Control
{
    public static readonly StyledProperty<ViewportState?> StateProperty =
        AvaloniaProperty.Register<ViewportControl, ViewportState?>(nameof(State));

    public static readonly StyledProperty<MainViewModel?> ViewModelProperty =
        AvaloniaProperty.Register<ViewportControl, MainViewModel?>(nameof(ViewModel));

    private const double HandleRadius = 9;
    private const double CrosshairMs = 150;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly Cursor ArrowCursor = new(StandardCursorType.Arrow);
    private static readonly Cursor CrossCursor = new(StandardCursorType.Cross);
    private static readonly Cursor PanCursor = new(StandardCursorType.SizeAll);
    private static readonly Cursor ZoomCursor = new(StandardCursorType.SizeNorthSouth);
    private static readonly Cursor TextCursor = new(StandardCursorType.Ibeam);

    private enum DragMode { None, Crosshair, Pan, Zoom, Window, Handle, Body }

    private readonly record struct View(double OriginX, double OriginY, double ScaleU, double ScaleV, PlaneInfo Plane, double PxPerMm)
    {
        public Point ToView(Point image) => new(OriginX + image.X * ScaleU, OriginY + image.Y * ScaleV);
        public Point ToImage(Point view) => new((view.X - OriginX) / ScaleU, (view.Y - OriginY) / ScaleV);
    }

    private readonly TextCache _text = new();
    private readonly uint[] _lut = new uint[Volume.LutSize];
    private (double Width, double Center, bool Invert) _lutKey = (double.NaN, 0, false);
    private WriteableBitmap? _bitmap;
    private (long Revision, Orientation Orientation, int Slice, double Width, double Center, bool Invert) _bitmapKey;

    private MainViewModel? _hooked;
    private bool _attached;

    private DragMode _drag;
    private Point _press, _last;
    private AnnotationModel? _dragAnnotation;
    private int _dragHandle;
    private AnnotationModel? _draft;
    private int _draftIndex;
    private Point? _cursor;
    private double _wheel;

    private Point _shownCross;
    private Point _animFrom;
    private double _animStart;
    private bool _animating;

    public ViewportControl()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    public ViewportState? State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    public MainViewModel? ViewModel
    {
        get => GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    // ------------------------------------------------------------------ wiring

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ViewModelProperty) Hook(_attached ? change.NewValue as MainViewModel : null);
        else if (change.Property == StateProperty) InvalidateVisual();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Hook(ViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Hook(null);
    }

    private void Hook(MainViewModel? vm)
    {
        if (ReferenceEquals(_hooked, vm)) return;
        if (_hooked is not null)
        {
            _hooked.Redraw -= OnRedraw;
            _hooked.CrosshairJumped -= OnCrosshairJumped;
            _hooked.DraftsCancelled -= OnDraftsCancelled;
        }
        _hooked = vm;
        if (vm is not null)
        {
            vm.Redraw += OnRedraw;
            vm.CrosshairJumped += OnCrosshairJumped;
            vm.DraftsCancelled += OnDraftsCancelled;
        }
        InvalidateVisual();
    }

    private void OnRedraw()
    {
        var vm = ViewModel;
        var st = State;
        if (vm is not null && st is not null)
        {
            if (_draft is not null && (_draft.Orientation != st.Orientation || _draft.Slice != vm.SliceIndex(st) || _draft.StudyKey != vm.CurrentStudy.Key))
                _draft = null;
            var cursor = vm.ActiveTool switch
            {
                ToolKind.Pan => PanCursor,
                ToolKind.Zoom => ZoomCursor,
                ToolKind.Distance or ToolKind.Angle or ToolKind.Ellipse => CrossCursor,
                ToolKind.Text => TextCursor,
                _ => ArrowCursor,
            };
            if (!ReferenceEquals(Cursor, cursor)) Cursor = cursor;
        }
        InvalidateVisual();
    }

    private void OnCrosshairJumped()
    {
        _animFrom = _shownCross;
        _animStart = Clock.Elapsed.TotalMilliseconds;
        _animating = true;
        InvalidateVisual();
    }

    private void OnDraftsCancelled()
    {
        _draft = null;
        InvalidateVisual();
    }

    // ------------------------------------------------------------------ geometry

    private bool TryGetView(out View view)
    {
        view = default;
        var st = State;
        var vol = ViewModel?.Volume;
        double w = Bounds.Width, h = Bounds.Height;
        if (vol is null || st is null || w < 8 || h < 8) return false;
        var p = vol.Plane(st.Orientation);
        double physW = p.Width * p.SpacingU, physH = p.Height * p.SpacingV;
        double s = Math.Min(w / physW, h / physH) * 0.97 * st.Zoom;
        view = new View(w / 2 + st.PanX - physW * s / 2, h / 2 + st.PanY - physH * s / 2, p.SpacingU * s, p.SpacingV * s, p, s);
        return true;
    }

    private void ZoomAbout(Point at, double zoom)
    {
        var st = State;
        if (st is null || !TryGetView(out var v)) return;
        zoom = Math.Clamp(zoom, 0.5, 16);
        var image = v.ToImage(at);
        double s = v.PxPerMm / st.Zoom * zoom;
        double physW = v.Plane.Width * v.Plane.SpacingU, physH = v.Plane.Height * v.Plane.SpacingV;
        st.Zoom = zoom;
        st.PanX = at.X - image.X * v.Plane.SpacingU * s - Bounds.Width / 2 + physW * s / 2;
        st.PanY = at.Y - image.Y * v.Plane.SpacingV * s - Bounds.Height / 2 + physH * s / 2;
    }

    private static Point ClampToPlane(Point p, PlaneInfo plane) =>
        new(Math.Clamp(p.X, 0, plane.Width), Math.Clamp(p.Y, 0, plane.Height));

    private static double Dist(Point a, Point b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static double SegmentDist(Point p, Point a, Point b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double len2 = dx * dx + dy * dy;
        if (len2 < 1e-9) return Dist(p, a);
        double t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2, 0, 1);
        return Dist(p, new Point(a.X + t * dx, a.Y + t * dy));
    }

    private static Point[] HandlePoints(AnnotationModel a)
    {
        if (a.Kind != AnnotationKind.Ellipse) return a.Points;
        Point p0 = a.Points[0], p1 = a.Points[1];
        return new[] { p0, p1, new Point(p1.X, p0.Y), new Point(p0.X, p1.Y) };
    }

    private static int HandleAt(AnnotationModel a, Point at, in View view)
    {
        var hp = HandlePoints(a);
        for (int i = 0; i < hp.Length; i++)
            if (Dist(view.ToView(hp[i]), at) <= HandleRadius) return i;
        return -1;
    }

    private bool BodyHit(AnnotationModel a, Point at, in View view)
    {
        switch (a.Kind)
        {
            case AnnotationKind.Distance:
                return SegmentDist(at, view.ToView(a.Points[0]), view.ToView(a.Points[1])) <= 6;
            case AnnotationKind.Angle:
                return SegmentDist(at, view.ToView(a.Points[0]), view.ToView(a.Points[1])) <= 6
                       || SegmentDist(at, view.ToView(a.Points[1]), view.ToView(a.Points[2])) <= 6;
            case AnnotationKind.Ellipse:
            {
                Point v0 = view.ToView(a.Points[0]), v1 = view.ToView(a.Points[1]);
                var c = new Point((v0.X + v1.X) / 2, (v0.Y + v1.Y) / 2);
                double rx = Math.Abs(v1.X - v0.X) / 2, ry = Math.Abs(v1.Y - v0.Y) / 2;
                if (rx < 1 || ry < 1) return Dist(c, at) <= 6;
                double nx = (at.X - c.X) / rx, ny = (at.Y - c.Y) / ry;
                return Math.Sqrt(nx * nx + ny * ny) <= 1 + 6 / Math.Min(rx, ry);
            }
            default:
            {
                var p = view.ToView(a.Points[0]);
                var ft = _text.Get(a.Note, Ui.Amber, 12);
                return Dist(p, at) <= 8 || new Rect(p.X + 4, p.Y - 12, ft.Width + 8, ft.Height + 6).Contains(at);
            }
        }
    }

    private bool HitTestAnnotations(Point at, in View view, out AnnotationModel? hit, out int handle)
    {
        hit = null;
        handle = -1;
        var vm = ViewModel;
        var st = State;
        if (vm is null || st is null) return false;
        foreach (var a in vm.AnnotationsFor(st.Orientation, vm.SliceIndex(st)))
        {
            int h = HandleAt(a, at, view);
            if (h >= 0)
            {
                hit = a;
                handle = h;
                if (a.IsSelected) return true;
            }
            else if (hit is null && BodyHit(a, at, view))
            {
                hit = a;
            }
        }
        return hit is not null;
    }

    // ------------------------------------------------------------------ pointer tools

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var vm = ViewModel;
        var st = State;
        if (vm is null || st is null) return;
        Focus();
        vm.Activate(st);
        if (!TryGetView(out var view)) return;

        var at = e.GetPosition(this);
        var props = e.GetCurrentPoint(this).Properties;
        e.Handled = true;

        if (_draft is not null)
        {
            if (!props.IsLeftButtonPressed) { _draft = null; InvalidateVisual(); return; }
            MoveDraftPoint(at, view);
            FixDraftPoint(at);
            return;
        }

        _press = _last = at;
        if (props.IsRightButtonPressed) { Begin(DragMode.Window, e); return; }
        if (props.IsMiddleButtonPressed) { Begin(DragMode.Pan, e); return; }
        if (!props.IsLeftButtonPressed) return;

        var tool = vm.ActiveTool;
        bool drawing = tool is ToolKind.Distance or ToolKind.Angle or ToolKind.Ellipse or ToolKind.Text;
        if (e.ClickCount == 2 && !drawing)
        {
            _drag = DragMode.None;
            e.Pointer.Capture(null);
            vm.ToggleMaximize(st);
            return;
        }

        // The handles of the selected annotation stay live whichever tool is active.
        var selected = vm.SelectedAnnotation;
        if (selected is not null && !selected.IsCompleted && selected.StudyKey == vm.CurrentStudy.Key
            && selected.Orientation == st.Orientation && selected.Slice == vm.SliceIndex(st))
        {
            int h = HandleAt(selected, at, view);
            if (h >= 0)
            {
                _dragAnnotation = selected;
                _dragHandle = h;
                Begin(DragMode.Handle, e);
                return;
            }
        }

        switch (tool)
        {
            case ToolKind.Select:
                if (HitTestAnnotations(at, view, out var hit, out int handle) && hit is not null)
                {
                    vm.Select(hit);
                    if (!hit.IsCompleted)
                    {
                        _dragAnnotation = hit;
                        _dragHandle = handle;
                        Begin(handle >= 0 ? DragMode.Handle : DragMode.Body, e);
                    }
                }
                else
                {
                    vm.Select(null);
                    vm.SetCrosshairInPlane(st, view.ToImage(at), true);
                    Begin(DragMode.Crosshair, e);
                }
                break;
            case ToolKind.Pan:
                Begin(DragMode.Pan, e);
                break;
            case ToolKind.Zoom:
                Begin(DragMode.Zoom, e);
                break;
            case ToolKind.WindowLevel:
                Begin(DragMode.Window, e);
                break;
            case ToolKind.Text:
            {
                vm.Select(null);
                var image = ClampToPlane(view.ToImage(at), view.Plane);
                var host = this.GetVisualParent();
                var pos = (host is null ? null : this.TranslatePoint(at, host)) ?? at;
                var size = host?.Bounds.Size ?? Bounds.Size;
                vm.BeginTextEntry(st, image, new Point(
                    Math.Clamp(pos.X, 4, Math.Max(4, size.Width - 268)),
                    Math.Clamp(pos.Y - 14, 4, Math.Max(4, size.Height - 36))));
                break;
            }
            default:
            {
                var kind = tool switch
                {
                    ToolKind.Distance => AnnotationKind.Distance,
                    ToolKind.Angle => AnnotationKind.Angle,
                    _ => AnnotationKind.Ellipse,
                };
                vm.Select(null);
                _draft = vm.NewDraft(kind, st, ClampToPlane(view.ToImage(at), view.Plane));
                _draftIndex = 1;
                e.Pointer.Capture(this);
                InvalidateVisual();
                break;
            }
        }
    }

    private void Begin(DragMode mode, PointerPressedEventArgs e)
    {
        _drag = mode;
        e.Pointer.Capture(this);
    }

    private void MoveDraftPoint(Point at, in View view)
    {
        if (_draft is null) return;
        var image = ClampToPlane(view.ToImage(at), view.Plane);
        for (int i = _draftIndex; i < _draft.Points.Length; i++) _draft.Points[i] = image;
        ViewModel?.Measure(_draft);
        InvalidateVisual();
    }

    private void FixDraftPoint(Point at)
    {
        var d = _draft;
        if (d is null) return;
        if (_draftIndex < d.Points.Length - 1)
        {
            _draftIndex++;
            _press = at;
            return;
        }
        _draft = null;
        bool degenerate = d.Kind == AnnotationKind.Angle
            ? Dist(d.Points[0], d.Points[1]) < 0.5 || Dist(d.Points[1], d.Points[2]) < 0.5
            : Dist(d.Points[0], d.Points[1]) < 0.5;
        if (!degenerate) ViewModel?.Commit(d);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var vm = ViewModel;
        var st = State;
        if (vm is null || st is null || !TryGetView(out var view)) return;
        var at = e.GetPosition(this);
        _cursor = at;

        if (_draft is not null)
        {
            MoveDraftPoint(at, view);
            return;
        }

        double dx = at.X - _last.X, dy = at.Y - _last.Y;
        switch (_drag)
        {
            case DragMode.Crosshair:
                vm.SetCrosshairInPlane(st, view.ToImage(at), false);
                break;
            case DragMode.Pan:
                st.PanX += dx;
                st.PanY += dy;
                break;
            case DragMode.Zoom:
                ZoomAbout(_press, st.Zoom * Math.Exp(-dy * 0.008));
                break;
            case DragMode.Window:
            {
                double k = Math.Max(0.5, st.WindowWidth / 400);
                st.WindowWidth += dx * 2 * k;
                st.WindowCenter += dy * k;
                vm.NotifyWindowEdited(st);
                break;
            }
            case DragMode.Handle when _dragAnnotation is { } a:
            {
                var image = ClampToPlane(view.ToImage(at), view.Plane);
                if (a.Kind == AnnotationKind.Ellipse && _dragHandle >= 2)
                {
                    if (_dragHandle == 2)
                    {
                        a.Points[1] = new Point(image.X, a.Points[1].Y);
                        a.Points[0] = new Point(a.Points[0].X, image.Y);
                    }
                    else
                    {
                        a.Points[0] = new Point(image.X, a.Points[0].Y);
                        a.Points[1] = new Point(a.Points[1].X, image.Y);
                    }
                }
                else
                {
                    a.Points[_dragHandle] = image;
                }
                vm.Measure(a);
                vm.RaiseRedraw();
                break;
            }
            case DragMode.Body when _dragAnnotation is { } a:
            {
                double du = dx / view.ScaleU, dv = dy / view.ScaleV;
                foreach (var p in a.Points)
                {
                    du = Math.Clamp(du, -p.X, view.Plane.Width - p.X);
                    dv = Math.Clamp(dv, -p.Y, view.Plane.Height - p.Y);
                }
                for (int i = 0; i < a.Points.Length; i++) a.Points[i] = new Point(a.Points[i].X + du, a.Points[i].Y + dv);
                vm.Measure(a);
                vm.RaiseRedraw();
                break;
            }
            default:
                InvalidateVisual();
                break;
        }
        _last = at;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var at = e.GetPosition(this);
        if (_draft is not null)
        {
            if (Dist(at, _press) > 4 && TryGetView(out var view))
            {
                MoveDraftPoint(at, view);
                FixDraftPoint(at);
            }
        }
        _drag = DragMode.None;
        _dragAnnotation = null;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _drag = DragMode.None;
        _dragAnnotation = null;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _cursor = null;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var vm = ViewModel;
        var st = State;
        if (vm is null || st is null || vm.Volume is null) return;
        e.Handled = true;
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0)
        {
            ZoomAbout(e.GetPosition(this), st.Zoom * Math.Exp(Math.Clamp(e.Delta.Y, -3, 3) * 0.16));
            return;
        }
        _wheel += e.Delta.Y;
        int steps = (int)_wheel;
        if (steps == 0) return;
        _wheel -= steps;
        vm.Activate(st);
        vm.StepSlice(st, -Math.Clamp(steps, -6, 6));
    }

    // ------------------------------------------------------------------ rendering

    private unsafe void EnsureBitmap(MainViewModel vm, Volume vol, ViewportState st, int slice, PlaneInfo p)
    {
        var key = (vm.Revision, st.Orientation, slice, st.WindowWidth, st.WindowCenter, st.Invert);
        bool sized = _bitmap is not null && _bitmap.PixelSize.Width == p.Width && _bitmap.PixelSize.Height == p.Height;
        if (sized && key == _bitmapKey) return;
        if (!sized)
        {
            _bitmap?.Dispose();
            _bitmap = new WriteableBitmap(new PixelSize(p.Width, p.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        }
        var lutKey = (st.WindowWidth, st.WindowCenter, st.Invert);
        if (lutKey != _lutKey)
        {
            Volume.BuildLut(_lut, st.WindowWidth, st.WindowCenter, st.Invert);
            _lutKey = lutKey;
        }
        using (var fb = _bitmap!.Lock())
            vol.FillSlice(st.Orientation, slice, (uint*)fb.Address, fb.RowBytes, _lut);
        _bitmapKey = key;
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        var bounds = new Rect(0, 0, w, h);
        ctx.FillRectangle(Ui.Black, bounds);
        var vm = ViewModel;
        var st = State;
        if (vm is null || st is null || w < 8 || h < 8) return;

        var vol = vm.Volume;
        if (vol is null || !TryGetView(out var view))
        {
            DrawLoading(ctx, vm, w, h);
            DrawFrame(ctx, vm, st, w, h);
            return;
        }

        int slice = vm.SliceIndex(st);
        var plane = view.Plane;
        EnsureBitmap(vm, vol, st, slice, plane);
        var dest = new Rect(view.OriginX, view.OriginY, plane.Width * view.ScaleU, plane.Height * view.ScaleV);
        using (ctx.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
            ctx.DrawImage(_bitmap!, new Rect(0, 0, plane.Width, plane.Height), dest);

        if (vm.ShowCrosshair) DrawCrosshair(ctx, vm, st, view, w, h);
        else _animating = false;

        foreach (var a in vm.AnnotationsFor(st.Orientation, slice)) DrawAnnotation(ctx, a, view, false, w, h);
        if (_draft is not null) DrawAnnotation(ctx, _draft, view, true, w, h);

        if (w >= 150 && h >= 150) DrawRuler(ctx, view, w, h);
        DrawOrientation(ctx, st.Orientation, w, h);
        DrawMetadata(ctx, vm, vol, st, view, slice, w, h);
        DrawFrame(ctx, vm, st, w, h);
    }

    private void DrawLoading(DrawingContext ctx, MainViewModel vm, double w, double h)
    {
        string pct = string.Create(Inv, $"{vm.LoadProgress * 100:0}%");
        var title = _text.Get(w < 260 ? "RECONSTRUCTING" : vm.LoadMessage, Ui.TextDim, 11);
        var value = _text.Get(pct, Ui.Cyan, 11);
        double barW = Math.Min(180, w - 40), x = Math.Round((w - barW) / 2), y = Math.Round(h / 2);
        ctx.DrawText(title, new Point((w - title.Width) / 2, y - 24));
        ctx.FillRectangle(Ui.Divider, new Rect(x, y, barW, 2));
        ctx.FillRectangle(Ui.Cyan, new Rect(x, y, barW * Math.Clamp(vm.LoadProgress, 0, 1), 2));
        ctx.DrawText(value, new Point((w - value.Width) / 2, y + 10));
    }

    private static void DrawFrame(DrawingContext ctx, MainViewModel vm, ViewportState st, double w, double h)
    {
        bool highlight = st.IsActive && vm.Layout != LayoutKind.Single && !vm.IsMaximized;
        ctx.DrawRectangle(null, highlight ? Ui.CyanPen : Ui.DividerPen, new Rect(0.5, 0.5, w - 1, h - 1));
    }

    private void DrawCrosshair(DrawingContext ctx, MainViewModel vm, ViewportState st, in View view, double w, double h)
    {
        var target = vm.CrosshairInPlane(st);
        var shown = target;
        if (_animating)
        {
            double t = (Clock.Elapsed.TotalMilliseconds - _animStart) / CrosshairMs;
            if (t >= 1)
            {
                _animating = false;
            }
            else
            {
                double ease = 1 - Math.Pow(1 - Math.Max(0, t), 3);
                shown = new Point(_animFrom.X + (target.X - _animFrom.X) * ease, _animFrom.Y + (target.Y - _animFrom.Y) * ease);
                TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ => InvalidateVisual());
            }
        }
        _shownCross = shown;

        var c = view.ToView(shown);
        double x = Ui.Snap(c.X), y = Ui.Snap(c.Y);
        const double gap = 14;
        if (st.Orientation != Orientation.Scout && x >= 0 && x <= w)
        {
            ctx.DrawLine(Ui.CyanSoftPen, new Point(x, 0), new Point(x, y - gap));
            ctx.DrawLine(Ui.CyanSoftPen, new Point(x, y + gap), new Point(x, h));
        }
        if (y >= 0 && y <= h)
        {
            if (st.Orientation == Orientation.Scout)
            {
                ctx.DrawLine(Ui.CyanSoftPen, new Point(0, y), new Point(w, y));
            }
            else
            {
                ctx.DrawLine(Ui.CyanSoftPen, new Point(0, y), new Point(x - gap, y));
                ctx.DrawLine(Ui.CyanSoftPen, new Point(x + gap, y), new Point(w, y));
            }
        }
    }

    private static void DrawHandle(DrawingContext ctx, Point p, IPen pen)
    {
        var r = new Rect(Math.Round(p.X) - 3.5, Math.Round(p.Y) - 3.5, 7, 7);
        ctx.DrawRectangle(Ui.Black, pen, r);
    }

    private static void Line(DrawingContext ctx, IPen pen, Point a, Point b)
    {
        ctx.DrawLine(Ui.ShadowPen, a, b);
        ctx.DrawLine(pen, a, b);
    }

    private void DrawAnnotation(DrawingContext ctx, AnnotationModel a, in View view, bool draft, double w, double h)
    {
        bool selected = a.IsSelected && !draft;
        IBrush brush = draft ? Ui.Amber : selected ? Ui.Cyan : a.IsCompleted ? Ui.Green : Ui.Amber;
        IPen pen = draft ? Ui.AmberPen : selected ? Ui.CyanBoldPen : a.IsCompleted ? Ui.GreenPen : Ui.AmberPen;
        bool handles = draft || (selected && !a.IsCompleted);
        Point labelAt, flipAt, belowAt;
        bool centred = false;

        switch (a.Kind)
        {
            case AnnotationKind.Distance:
            {
                Point p0 = view.ToView(a.Points[0]), p1 = view.ToView(a.Points[1]);
                Line(ctx, pen, p0, p1);
                double len = Dist(p0, p1);
                if (len > 1)
                {
                    double nx = -(p1.Y - p0.Y) / len * 4, ny = (p1.X - p0.X) / len * 4;
                    ctx.DrawLine(pen, new Point(p0.X - nx, p0.Y - ny), new Point(p0.X + nx, p0.Y + ny));
                    ctx.DrawLine(pen, new Point(p1.X - nx, p1.Y - ny), new Point(p1.X + nx, p1.Y + ny));
                }
                var right = p1.X >= p0.X ? p1 : p0;
                var left = p1.X >= p0.X ? p0 : p1;
                labelAt = new Point(right.X + 9, right.Y - 7);
                flipAt = new Point(left.X - 9, left.Y - 7);
                belowAt = new Point((p0.X + p1.X) / 2, Math.Max(p0.Y, p1.Y) + 8);
                break;
            }
            case AnnotationKind.Angle:
            {
                Point p0 = view.ToView(a.Points[0]), v = view.ToView(a.Points[1]), p2 = view.ToView(a.Points[2]);
                Line(ctx, pen, p0, v);
                Line(ctx, pen, v, p2);
                double l0 = Dist(p0, v), l2 = Dist(p2, v);
                if (l0 > 6 && l2 > 6)
                {
                    double a0 = Math.Atan2(p0.Y - v.Y, p0.X - v.X), a1 = Math.Atan2(p2.Y - v.Y, p2.X - v.X);
                    double sweep = a1 - a0;
                    while (sweep > Math.PI) sweep -= 2 * Math.PI;
                    while (sweep < -Math.PI) sweep += 2 * Math.PI;
                    double r = Math.Min(18, Math.Min(l0, l2) * 0.45);
                    var prev = new Point(v.X + Math.Cos(a0) * r, v.Y + Math.Sin(a0) * r);
                    for (int i = 1; i <= 10; i++)
                    {
                        double ang = a0 + sweep * i / 10;
                        var next = new Point(v.X + Math.Cos(ang) * r, v.Y + Math.Sin(ang) * r);
                        ctx.DrawLine(pen, prev, next);
                        prev = next;
                    }
                }
                // The label sits outside the angle, on the far side of the vertex from the two arms.
                double bx = 0, by = 1;
                if (l0 > 1e-6 && l2 > 1e-6)
                {
                    double ux = (p0.X - v.X) / l0 + (p2.X - v.X) / l2, uy = (p0.Y - v.Y) / l0 + (p2.Y - v.Y) / l2;
                    double ul = Math.Sqrt(ux * ux + uy * uy);
                    if (ul > 0.05) { bx = -ux / ul; by = -uy / ul; }
                }
                labelAt = new Point(v.X + bx * 34, v.Y + by * 16);
                flipAt = labelAt;
                belowAt = labelAt;
                centred = true;
                break;
            }
            case AnnotationKind.Ellipse:
            {
                Point v0 = view.ToView(a.Points[0]), v1 = view.ToView(a.Points[1]);
                var c = new Point((v0.X + v1.X) / 2, (v0.Y + v1.Y) / 2);
                double rx = Math.Abs(v1.X - v0.X) / 2, ry = Math.Abs(v1.Y - v0.Y) / 2;
                ctx.DrawEllipse(null, Ui.ShadowPen, c, rx, ry);
                ctx.DrawEllipse(null, pen, c, rx, ry);
                labelAt = new Point(c.X + rx + 9, c.Y - ry);
                flipAt = new Point(c.X - rx - 9, c.Y - ry);
                belowAt = new Point(c.X, c.Y + ry + 7);
                break;
            }
            default:
            {
                var p = view.ToView(a.Points[0]);
                ctx.DrawLine(pen, new Point(p.X - 3, p.Y), new Point(p.X + 3, p.Y));
                ctx.DrawLine(pen, new Point(p.X, p.Y - 3), new Point(p.X, p.Y + 3));
                labelAt = new Point(p.X + 8, p.Y - 9);
                flipAt = new Point(p.X - 8, p.Y - 9);
                belowAt = new Point(p.X, p.Y + 7);
                break;
            }
        }

        if (handles)
            foreach (var hp in HandlePoints(a)) DrawHandle(ctx, view.ToView(hp), pen);

        double size = a.Kind == AnnotationKind.Text ? 12 : 11;
        int count = a.OverlayLines.Length;
        if (count == 0) return;
        Span<double> heights = stackalloc double[Math.Min(count, 8)];
        var lines = new string[heights.Length];
        double maxW = 0, totalH = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = a.OverlayLines[i];
            if (i == 0 && a.Kind != AnnotationKind.Text && a.Label.Length > 0) line = a.Label + "  " + line;
            lines[i] = line;
            if (line.Length == 0) continue;
            var ft = _text.Get(line, brush, size);
            heights[i] = ft.Height + 1;
            maxW = Math.Max(maxW, ft.Width);
            totalH += heights[i];
        }

        double x = labelAt.X, y = labelAt.Y;
        if (centred)
        {
            x -= maxW / 2;
            y -= totalH / 2;
        }
        else if (x + maxW > w - 28)
        {
            if (flipAt.X - maxW >= 2)
            {
                x = flipAt.X - maxW;
                y = flipAt.Y;
            }
            else
            {
                // No room on either side (a narrow viewport): go underneath rather than over the shape.
                x = belowAt.X - maxW / 2;
                y = belowAt.Y;
            }
        }
        x = Math.Max(2, Math.Min(x, w - maxW - 4));
        y = Math.Max(2, Math.Min(y, h - totalH - 2));
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].Length == 0) continue;
            _text.Draw(ctx, lines[i], new Point(x, y), brush, size);
            y += heights[i];
        }
    }

    private void DrawRuler(DrawingContext ctx, in View view, double w, double h)
    {
        double len = 5;
        foreach (double candidate in new[] { 200.0, 100, 50, 20, 10 })
        {
            if (candidate * view.PxPerMm <= h * 0.5)
            {
                len = candidate;
                break;
            }
        }
        double px = len * view.PxPerMm;
        double x = Ui.Snap(w - 12), y0 = Math.Round((h - px) / 2);
        // Dark pass first, so the ruler survives an inverted (white) image.
        foreach (var pen in new[] { Ui.ShadowPen, Ui.TextPen })
        {
            ctx.DrawLine(pen, new Point(x, y0), new Point(x, y0 + px));
            for (int i = 0; i <= 10; i++)
            {
                double y = Ui.Snap(y0 + px * i / 10);
                double tick = i % 5 == 0 ? 7 : 4;
                ctx.DrawLine(pen, new Point(x - tick, y), new Point(x, y));
            }
        }
        string label = len >= 10 ? string.Create(Inv, $"{len / 10:0} cm") : string.Create(Inv, $"{len:0} mm");
        var ft = _text.Get(label, Ui.Text, 10);
        _text.Draw(ctx, label, new Point(w - 6 - ft.Width, y0 + px + 4), Ui.Text, 10);
    }

    private void DrawOrientation(DrawingContext ctx, Orientation o, double w, double h)
    {
        (string left, string right, string top, string bottom) = o switch
        {
            Orientation.Axial => ("R", "L", "A", "P"),
            Orientation.Sagittal => ("A", "P", "S", "I"),
            _ => ("R", "L", "S", "I"),
        };
        const double size = 14;
        var m = _text.Get(top, Ui.TextBright, size, true);
        _text.Draw(ctx, top, new Point((w - m.Width) / 2, 5), Ui.TextBright, size, true);
        _text.Draw(ctx, bottom, new Point((w - m.Width) / 2, h - m.Height - 5), Ui.TextBright, size, true);
        _text.Draw(ctx, left, new Point(8, (h - m.Height) / 2), Ui.TextBright, size, true);
        _text.Draw(ctx, right, new Point(w - 30 - m.Width, (h - m.Height) / 2), Ui.TextBright, size, true);
    }

    private void DrawMetadata(DrawingContext ctx, MainViewModel vm, Volume vol, ViewportState st, in View view, int slice, double w, double h)
    {
        int detail = w >= 430 && h >= 300 ? 2 : w >= 250 && h >= 190 ? 1 : 0;
        double size = detail == 0 ? 10 : 11;
        double lh = size + 3;
        const double m = 8, mr = 26;
        var study = vm.CurrentStudy;
        int n = vol.SliceCount(st.Orientation);

        void Left(string s, double y, IBrush b) => _text.Draw(ctx, s, new Point(m, y), b, size);
        void Right(string s, double y, IBrush b)
        {
            var ft = _text.Get(s, b, size);
            _text.Draw(ctx, s, new Point(w - mr - ft.Width, y), b, size);
        }

        string series = string.Create(Inv, $"S{st.SeriesNumber:00} {st.SeriesLabel}");
        string image = st.Orientation == Orientation.Scout ? "IM 1/1" : string.Create(Inv, $"IM {slice + 1}/{n}");
        string window = string.Create(Inv, $"W {st.WindowWidth:0} L {st.WindowCenter:0}");

        // top left: who and what
        double y = m;
        if (detail >= 1) { Left(vm.PatientName, y, Ui.TextBright); y += lh; }
        if (detail == 2) { Left(vm.PatientId + "  " + vm.PatientAgeSex, y, Ui.Text); y += lh; }
        // In a very small viewport the full series name would run into the orientation letter at top centre.
        if (detail == 0 && _text.Get(series, Ui.TextBright, size).Width > w / 2 - m - 14)
            series = string.Create(Inv, $"S{st.SeriesNumber:00}");
        Left(series, y, detail == 0 ? Ui.TextBright : Ui.Text);

        // top right: where and when
        if (detail >= 1)
        {
            y = m;
            if (detail == 2) { Right(vm.Institution, y, Ui.Text); y += lh; }
            Right(study.Date + (detail == 2 ? "  " + study.Time : ""), y, Ui.Text);
            y += lh;
            if (detail == 2) { Right("ACC " + study.Accession, y, Ui.Text); y += lh; }
            Right(detail == 2 ? "SYNTHETIC · NOT FOR CLINICAL USE" : "SYNTHETIC DEMO", y, Ui.AmberDim);
        }

        // bottom left: slice and display state
        y = h - m - lh;
        if (detail == 2) { Left(string.Create(Inv, $"ZOOM {st.Zoom:0.00}x"), y, Ui.Text); y -= lh; }
        Left(detail == 0 ? window : window + "  " + st.PresetName, y, Ui.Text);
        y -= lh;
        if (detail >= 1 && st.Orientation != Orientation.Scout)
        {
            double loc = st.Orientation switch
            {
                Orientation.Axial => -(slice + 0.5) * vol.Sz,
                Orientation.Coronal => (slice + 0.5 - vol.Ny / 2.0) * vol.Sy,
                _ => (slice + 0.5 - vol.Nx / 2.0) * vol.Sx,
            };
            Left(string.Create(Inv, $"SL {loc:+0.0;-0.0;0.0} mm  ST {vol.SliceSpacing(st.Orientation):0.0} mm"), y, Ui.Text);
            y -= lh;
        }
        Left(image, y, Ui.TextBright);

        // bottom right: acquisition and the value under the pointer
        if (detail >= 1)
        {
            y = h - m - lh;
            if (detail == 2)
            {
                Right(string.Create(Inv, $"{view.Plane.SpacingU:0.00} x {view.Plane.SpacingV:0.00} mm/px"), y, Ui.Text);
                y -= lh;
                Right(study.Spec.Contrast ? "120 kVp  210 mAs" : "120 kVp  165 mAs", y, Ui.Text);
                y -= lh;
            }
            if (_cursor is { } cur)
            {
                var img = view.ToImage(cur);
                int u = (int)Math.Floor(img.X), v = (int)Math.Floor(img.Y);
                if (u >= 0 && v >= 0 && u < view.Plane.Width && v < view.Plane.Height)
                    Right(string.Create(Inv, $"X {u} Y {v}  {vol.Sample(st.Orientation, slice, u, v):+0;-0;0} HU"), y, Ui.TextBright);
            }
        }
    }
}
