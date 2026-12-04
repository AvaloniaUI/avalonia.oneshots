using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using PcbThermal.Models;
using PcbThermal.Rendering;
using PcbThermal.Simulation;
using PcbThermal.ViewModels;
using Ui = PcbThermal.Rendering.Theme;

namespace PcbThermal.Controls;

/// <summary>The engineering canvas: board rendering, thermal layers, navigation and measurement tools.</summary>
public sealed class BoardCanvas : Control
{
    public static readonly StyledProperty<MainViewModel?> ModelProperty =
        AvaloniaProperty.Register<BoardCanvas, MainViewModel?>(nameof(Model));

    public MainViewModel? Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    private enum DragKind { None, Pan, Rotate, Split, Region, Gradient, Pinch }

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly Cursor ArrowCursor = new(StandardCursorType.Arrow);
    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);
    private static readonly Cursor CrossCursor = new(StandardCursorType.Cross);
    private static readonly Cursor MoveCursor = new(StandardCursorType.SizeAll);
    private static readonly Cursor SplitCursor = new(StandardCursorType.SizeWestEast);

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private MainViewModel? _vm;
    private BoardPainter? _painter;
    private RenderTargetBitmap? _cache;
    private double _cachePpm;
    private Rect _cacheRect;
    private WriteableBitmap? _bmpLeft, _bmpRight;
    private int[] _pixels = [];
    private (int Ver, int Pal, double Lo, double Hi) _leftKey = (-1, 0, 0, 0);
    private (int Ver, int Pal, double Lo, double Hi, bool Delta) _rightKey = (-1, 0, 0, 0, false);

    // Camera: current and eased target.
    private Point _centre, _tCentre;
    private double _scale = 10, _tScale = 10, _rot, _tRot;
    private bool _userMoved, _hasFit, _rafPending;
    private bool _anchorActive;
    private Point _anchorBoard, _anchorScreen;
    private double _lastRaf;

    // Interaction.
    private readonly Dictionary<int, Point> _pointers = new();
    private DragKind _drag;
    private Point _pressPos, _dragStartBoard, _dragNowBoard, _pressCentre;
    private double _pressRot, _pinchDist, _pinchAngle, _pinchScale;
    private Point _pinchBoard;
    private bool _moved, _placeOnRelease;
    private Point? _hover;
    private PcbComponent? _hoverPart;
    private List<(Point Pos, double Temp)> _hotspots = [];
    private int _hotVer = -100;

    public BoardCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ModelProperty) Attach(change.GetNewValue<MainViewModel?>());
        else if (change.Property == BoundsProperty)
        {
            if (!_userMoved || !_hasFit) FitNow(false);
            InvalidateVisual();
        }
    }

    private void Attach(MainViewModel? vm)
    {
        if (_vm != null)
        {
            _vm.BoardChanged -= OnBoardChanged;
            _vm.FrameUpdated -= OnFrame;
            _vm.NavRequested -= OnNav;
            _vm.PropertyChanged -= OnVmChanged;
        }
        _vm = vm;
        if (vm == null) return;
        vm.BoardChanged += OnBoardChanged;
        vm.FrameUpdated += OnFrame;
        vm.NavRequested += OnNav;
        vm.PropertyChanged += OnVmChanged;
        OnBoardChanged();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _cache?.Dispose();
        _cache = null;
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

    private void OnFrame() => InvalidateVisual();

    private void OnBoardChanged()
    {
        if (_vm == null) return;
        _painter = new BoardPainter(_vm.Design);
        _cache?.Dispose();
        _cache = null;
        _bmpLeft = null;
        _bmpRight = null;
        _leftKey = (-1, 0, 0, 0);
        _rightKey = (-1, 0, 0, 0, false);
        _hover = null;
        _hoverPart = null;
        _hotVer = -100;
        _userMoved = false;
        _tRot = _rot = 0;
        FitNow(false);
        InvalidateVisual();
    }

    // ---- camera ---------------------------------------------------------------------------

    private BoardDesign? Design => _vm?.Design;

    private Matrix ViewMatrix()
        => Matrix.CreateTranslation(-_centre.X, -_centre.Y) * Matrix.CreateScale(_scale, _scale)
           * Matrix.CreateRotation(_rot * Math.PI / 180) * Matrix.CreateTranslation(Bounds.Width / 2, Bounds.Height / 2);

    private Point ToBoard(Point screen) => ViewMatrix().TryInvert(out var inv) ? inv.Transform(screen) : default;

    private Point ToScreen(Point board) => ViewMatrix().Transform(board);

    private double FitScale(double rotation)
    {
        var d = Design;
        if (d == null || Bounds.Width < 20 || Bounds.Height < 20) return 10;
        double a = rotation * Math.PI / 180, c = Math.Abs(Math.Cos(a)), s = Math.Abs(Math.Sin(a));
        double w = d.Width * c + d.Height * s, h = d.Width * s + d.Height * c;
        double m = Math.Min(40, Bounds.Width * 0.07);
        return Math.Max(1, Math.Min((Bounds.Width - 2 * m) / w, (Bounds.Height - 2 * m - 16) / h));
    }

    private void FitNow(bool animate)
    {
        var d = Design;
        if (d == null || Bounds.Width < 20 || Bounds.Height < 20) return;
        _hasFit = true;
        _anchorActive = false;
        _tScale = FitScale(_tRot);
        _tCentre = new Point(d.Width / 2, d.Height / 2);
        if (animate) RequestFrame();
        else
        {
            _scale = _tScale;
            _centre = _tCentre;
            _rot = _tRot;
        }
    }

    private void OnNav(NavAction action, PcbComponent? part)
    {
        var d = Design;
        if (d == null) return;
        switch (action)
        {
            case NavAction.ZoomIn: ZoomAbout(new Point(Bounds.Width / 2, Bounds.Height / 2), 1.5); break;
            case NavAction.ZoomOut: ZoomAbout(new Point(Bounds.Width / 2, Bounds.Height / 2), 1 / 1.5); break;
            case NavAction.Fit:
                _userMoved = false;
                _tRot = Math.Round(_tRot / 90) * 90;
                FitNow(true);
                break;
            case NavAction.RotateLeft:
            case NavAction.RotateRight:
                _anchorActive = false;
                _tRot = Math.Round(_tRot / 90) * 90 + (action == NavAction.RotateLeft ? -90 : 90);
                if (!_userMoved) _tScale = FitScale(_tRot);
                RequestFrame();
                break;
            case NavAction.Centre when part != null:
                _anchorActive = false;
                _userMoved = true;
                _tCentre = new Point(part.X, part.Y);
                double want = Math.Min(Bounds.Width, Bounds.Height) / (Math.Max(Math.Max(part.BoundsW, part.BoundsH), 5) * 6);
                _tScale = Math.Clamp(Math.Max(_tScale, want), FitScale(_tRot) * 0.5, 160);
                RequestFrame();
                break;
        }
    }

    private void ZoomAbout(Point screen, double factor)
    {
        _userMoved = true;
        _anchorBoard = ToBoard(screen);
        _anchorScreen = screen;
        _anchorActive = true;
        _tScale = Math.Clamp(_tScale * factor, FitScale(_tRot) * 0.35, 240);
        RequestFrame();
    }

    private Point CentreFor(Point board, Point screen, double scale, double rotation)
    {
        double a = -rotation * Math.PI / 180;
        double dx = (screen.X - Bounds.Width / 2) / scale, dy = (screen.Y - Bounds.Height / 2) / scale;
        return new Point(board.X - (dx * Math.Cos(a) - dy * Math.Sin(a)), board.Y - (dx * Math.Sin(a) + dy * Math.Cos(a)));
    }

    private void RequestFrame()
    {
        if (_rafPending) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        _rafPending = true;
        _lastRaf = _clock.Elapsed.TotalSeconds;
        top.RequestAnimationFrame(OnAnimationFrame);
    }

    private void OnAnimationFrame(TimeSpan _)
    {
        _rafPending = false;
        double now = _clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _lastRaf, 0.001, 0.05);
        double k = 1 - Math.Exp(-dt / 0.085);
        _scale *= Math.Pow(_tScale / _scale, k);
        _rot += (_tRot - _rot) * k;
        if (_anchorActive) _tCentre = _centre = CentreFor(_anchorBoard, _anchorScreen, _scale, _rot);
        else _centre += (_tCentre - _centre) * k;
        bool moving = Math.Abs(_tScale / _scale - 1) > 0.002 || Math.Abs(_tRot - _rot) > 0.05
            || (!_anchorActive && Math.Abs(_tCentre.X - _centre.X) + Math.Abs(_tCentre.Y - _centre.Y) > 0.4 / _scale);
        if (!moving)
        {
            _scale = _tScale;
            _rot = _tRot;
            if (_anchorActive) _tCentre = _centre = CentreFor(_anchorBoard, _anchorScreen, _scale, _rot);
            else _centre = _tCentre;
            _anchorActive = false;
        }
        InvalidateVisual();
        if (moving) RequestFrame();
    }

    // ---- input ----------------------------------------------------------------------------

    private double SplitX => Bounds.Width * (_vm?.Split ?? 0.5);

    private PcbComponent? PartAt(Point board)
    {
        var d = Design;
        if (d == null) return null;
        PcbComponent? best = null;
        foreach (var c in d.Components)
            if (c.Bounds.Contains(board) && (best == null || c.Area < best.Area)) best = c;
        return best;
    }

    private bool OnBoard(Point board) => _painter != null && Design!.Bounds.Contains(board) && _painter.Outline.FillContains(board);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var vm = _vm;
        if (vm == null) return;
        var p = e.GetPosition(this);
        _pointers[e.Pointer.Id] = p;
        e.Pointer.Capture(this);
        if (_pointers.Count == 2)
        {
            BeginPinch();
            return;
        }
        var props = e.GetCurrentPoint(this).Properties;
        _pressPos = p;
        _pressCentre = _centre;
        _pressRot = _rot;
        _moved = false;
        _placeOnRelease = false;
        _anchorActive = false;
        _dragStartBoard = _dragNowBoard = ToBoard(p);
        if (vm.CompareEnabled && Math.Abs(p.X - SplitX) < 14) _drag = DragKind.Split;
        else if (props.IsMiddleButtonPressed) _drag = DragKind.Pan;
        else if (props.IsRightButtonPressed || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) _drag = DragKind.Rotate;
        else if (vm.ToolIndex == 2) _drag = DragKind.Region;
        else if (vm.ToolIndex == 3) _drag = DragKind.Gradient;
        else
        {
            _drag = DragKind.Pan;
            _placeOnRelease = true;
        }
        UpdateCursor(p);
        e.Handled = true;
    }

    private void BeginPinch()
    {
        var pts = new List<Point>(_pointers.Values);
        _drag = DragKind.Pinch;
        _moved = true;
        _anchorActive = false;
        _pinchDist = Math.Max(8, Dist(pts[0], pts[1]));
        _pinchAngle = Math.Atan2(pts[1].Y - pts[0].Y, pts[1].X - pts[0].X);
        _pinchScale = _scale;
        _pressRot = _rot;
        _pinchBoard = ToBoard(new Point((pts[0].X + pts[1].X) / 2, (pts[0].Y + pts[1].Y) / 2));
    }

    private static double Dist(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var vm = _vm;
        if (vm == null) return;
        var p = e.GetPosition(this);
        if (_pointers.ContainsKey(e.Pointer.Id)) _pointers[e.Pointer.Id] = p;
        if (_drag != DragKind.None && Dist(p, _pressPos) > 4) _moved = true;
        switch (_drag)
        {
            case DragKind.Pinch when _pointers.Count >= 2:
            {
                var pts = new List<Point>(_pointers.Values);
                double dist = Math.Max(8, Dist(pts[0], pts[1]));
                double ang = Math.Atan2(pts[1].Y - pts[0].Y, pts[1].X - pts[0].X);
                var mid = new Point((pts[0].X + pts[1].X) / 2, (pts[0].Y + pts[1].Y) / 2);
                _userMoved = true;
                _tScale = _scale = Math.Clamp(_pinchScale * dist / _pinchDist, FitScale(_rot) * 0.35, 240);
                _tRot = _rot = _pressRot + (ang - _pinchAngle) * 180 / Math.PI;
                _tCentre = _centre = CentreFor(_pinchBoard, mid, _scale, _rot);
                break;
            }
            case DragKind.Pan when _moved:
                _userMoved = true;
                _tCentre = _centre = CentreFor(_dragStartBoard, p, _scale, _rot);
                break;
            case DragKind.Rotate:
                _userMoved = true;
                _tRot = _rot = _pressRot + (p.X - _pressPos.X) * 0.4;
                break;
            case DragKind.Split:
                vm.Split = Math.Clamp(p.X / Math.Max(1, Bounds.Width), 0.04, 0.96);
                break;
            case DragKind.Region:
            case DragKind.Gradient:
                _dragNowBoard = ToBoard(p);
                break;
        }
        UpdateHover(p);
        UpdateCursor(p);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var vm = _vm;
        var p = e.GetPosition(this);
        // Releasing the capture raises OnPointerCaptureLost, which resets the drag: read the drag kind first.
        var drag = _drag;
        _pointers.Remove(e.Pointer.Id);
        if (vm == null || drag == DragKind.Pinch)
        {
            _drag = DragKind.None;
            _pointers.Clear();
            e.Pointer.Capture(null);
            if (vm != null) SnapRotation();
            return;
        }
        _drag = DragKind.None;
        e.Pointer.Capture(null);
        var board = ToBoard(p);
        switch (drag)
        {
            case DragKind.Pan when !_moved && _placeOnRelease:
                if (vm.ToolIndex == 1)
                {
                    if (OnBoard(board))
                    {
                        vm.Probes.Add(new Probe { Id = vm.NextId(), Pos = board });
                        vm.AnnotationsChanged();
                    }
                }
                else vm.Select(OnBoard(board) ? PartAt(board) : null, false);
                break;
            case DragKind.Rotate:
                SnapRotation();
                break;
            case DragKind.Region when _moved:
            {
                var r = Normalised(_dragStartBoard, board).Intersect(Design!.Bounds);
                if (r.Width > 0.4 && r.Height > 0.4)
                {
                    vm.Regions.Add(new RegionBox { Id = vm.NextId(), Rect = r });
                    vm.AnnotationsChanged();
                }
                break;
            }
            case DragKind.Gradient when _moved:
                if (Dist(_dragStartBoard, board) > 0.5)
                {
                    vm.Gradients.Add(new GradientLine { Id = vm.NextId(), A = _dragStartBoard, B = board });
                    vm.AnnotationsChanged();
                }
                break;
        }
        UpdateCursor(p);
        InvalidateVisual();
    }

    private void SnapRotation()
    {
        double near = Math.Round(_rot / 90) * 90;
        if (Math.Abs(near - _rot) < 5)
        {
            _tRot = near;
            RequestFrame();
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _pointers.Remove(e.Pointer.Id);
        if (_pointers.Count == 0) _drag = DragKind.None;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_drag != DragKind.None) return;
        _hover = null;
        _hoverPart = null;
        _vm?.SetHover("Move over the board to read temperatures", double.NaN);
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_vm == null) return;
        ZoomAbout(e.GetPosition(this), Math.Pow(1.18, e.Delta.Y));
        e.Handled = true;
    }

    private static Rect Normalised(Point a, Point b)
        => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    private void UpdateCursor(Point p)
    {
        var vm = _vm;
        if (vm == null) return;
        Cursor c;
        if (_drag == DragKind.Split || (_drag == DragKind.None && vm.CompareEnabled && Math.Abs(p.X - SplitX) < 14)) c = SplitCursor;
        else if (_drag is DragKind.Pan or DragKind.Rotate && _moved) c = MoveCursor;
        else if (vm.ToolIndex != 0) c = CrossCursor;
        else c = _hoverPart != null ? HandCursor : ArrowCursor;
        if (!ReferenceEquals(Cursor, c)) Cursor = c;
    }

    private void UpdateHover(Point p)
    {
        var vm = _vm;
        if (vm == null) return;
        var b = ToBoard(p);
        _hover = p;
        if (!OnBoard(b))
        {
            _hoverPart = null;
            vm.SetHover(string.Format(Inv, "X {0,7:0.00}  Y {1,7:0.00} mm  ·  off board", b.X, b.Y), double.NaN);
            return;
        }
        _hoverPart = PartAt(b);
        double t = vm.Engine.FrameA.Sample(b.X, b.Y);
        string part = _hoverPart == null ? "bare board" : $"{_hoverPart.Ref} · {_hoverPart.Description}";
        vm.SetHover(string.Format(Inv, "X {0,7:0.00}  Y {1,7:0.00} mm  ·  {2:0.0} °C  ·  {3}", b.X, b.Y, t, part), t);
    }

    // ---- bitmaps --------------------------------------------------------------------------

    private void EnsureCache()
    {
        var d = Design;
        if (_cache != null || d == null || _painter == null) return;
        const double margin = 3;
        _cachePpm = Math.Min(2400 / (Math.Max(d.Width, d.Height) + 2 * margin), 56);
        _cacheRect = new Rect(-margin, -margin, d.Width + 2 * margin, d.Height + 2 * margin);
        var size = new PixelSize((int)Math.Ceiling(_cacheRect.Width * _cachePpm), (int)Math.Ceiling(_cacheRect.Height * _cachePpm));
        _cache = new RenderTargetBitmap(size, new Vector(96, 96));
        using var ctx = _cache.CreateDrawingContext();
        using (ctx.PushTransform(Matrix.CreateTranslation(margin, margin) * Matrix.CreateScale(_cachePpm, _cachePpm)))
        {
            _painter.DrawShadow(ctx);
            _painter.Draw(ctx, null);
        }
    }

    private WriteableBitmap Upload(WriteableBitmap? bmp, ThermalFrame f, uint[] lut, double lo, double hi)
    {
        if (bmp == null || bmp.PixelSize.Width != f.W || bmp.PixelSize.Height != f.H)
            bmp = new WriteableBitmap(new PixelSize(f.W, f.H), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        if (_pixels.Length != f.Field.Length) _pixels = new int[f.Field.Length];
        f.Colorize(lut, lo, hi, _pixels);
        using var fb = bmp.Lock();
        for (int y = 0; y < f.H; y++) Marshal.Copy(_pixels, y * f.W, fb.Address + y * fb.RowBytes, f.W);
        return bmp;
    }

    private void EnsureThermal(MainViewModel vm)
    {
        var e = vm.Engine;
        var key = (vm.FrameVersion, vm.PaletteIndex, vm.ScaleMin, vm.ScaleMax);
        if (_bmpLeft == null || key != _leftKey)
        {
            _bmpLeft = Upload(_bmpLeft, e.FrameA, vm.Lut, vm.ScaleMin, vm.ScaleMax);
            _leftKey = key;
        }
        if (!vm.CompareEnabled) return;
        var rk = (vm.FrameVersion, vm.PaletteIndex, vm.ScaleMin, vm.ScaleMax, vm.CompareShowDelta);
        if (_bmpRight != null && rk == _rightKey) return;
        _bmpRight = vm.CompareShowDelta
            ? Upload(_bmpRight, e.FrameDelta, Palettes.Diverging, -e.DeltaRange, e.DeltaRange)
            : Upload(_bmpRight, e.FrameB, vm.Lut, vm.ScaleMin, vm.ScaleMax);
        _rightKey = rk;
    }

    // ---- rendering ------------------------------------------------------------------------

    public override void Render(DrawingContext ctx)
    {
        var vm = _vm;
        var d = Design;
        var bounds = new Rect(Bounds.Size);
        ctx.FillRectangle(Ui.B(Ui.Canvas), bounds);
        if (vm == null || d == null || _painter == null || bounds.Width < 4) return;
        if (!_hasFit) FitNow(false);
        EnsureCache();
        EnsureThermal(vm);
        var m = ViewMatrix();
        var visible = VisibleBoardRect();
        DrawGrid(ctx, m, visible);

        if (!vm.CompareEnabled) DrawBoard(ctx, vm, m, visible, false);
        else
        {
            double sx = SplitX;
            using (ctx.PushClip(new Rect(0, 0, sx, bounds.Height))) DrawBoard(ctx, vm, m, visible, false);
            using (ctx.PushClip(new Rect(sx, 0, bounds.Width - sx, bounds.Height))) DrawBoard(ctx, vm, m, visible, true);
        }

        DrawEdgeLabels(ctx, d);
        DrawAnnotations(ctx, vm, m);
        DrawSelection(ctx, vm, m);
        if (vm.ShowHotspots) DrawHotspots(ctx, vm);
        if (vm.CompareEnabled) DrawDivider(ctx, vm);
        DrawHud(ctx, vm);
        DrawHoverInfo(ctx, vm);
    }

    private Rect VisibleBoardRect()
    {
        Point a = ToBoard(new Point(0, 0)), b = ToBoard(new Point(Bounds.Width, 0)),
            c = ToBoard(new Point(0, Bounds.Height)), e = ToBoard(new Point(Bounds.Width, Bounds.Height));
        double x0 = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, e.X)), x1 = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, e.X));
        double y0 = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, e.Y)), y1 = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, e.Y));
        return new Rect(x0, y0, x1 - x0, y1 - y0);
    }

    private double GridStep(double minPixels)
    {
        foreach (double s in (double[])[0.5, 1, 2, 5, 10, 20, 50, 100])
            if (s * _scale >= minPixels) return s;
        return 200;
    }

    private void DrawGrid(DrawingContext ctx, Matrix m, Rect vis)
    {
        double step = GridStep(22);
        var minor = Ui.P(Color.FromArgb(46, 132, 146, 163), 1 / _scale);
        var major = Ui.P(Color.FromArgb(96, 132, 146, 163), 1 / _scale);
        using (ctx.PushTransform(m))
        {
            int n = 0;
            for (double x = Math.Floor(vis.X / step) * step; x <= vis.Right && n < 400; x += step, n++)
                ctx.DrawLine(Math.Abs(x / (step * 5) - Math.Round(x / (step * 5))) < 1e-6 ? major : minor, new Point(x, vis.Y), new Point(x, vis.Bottom));
            n = 0;
            for (double y = Math.Floor(vis.Y / step) * step; y <= vis.Bottom && n < 400; y += step, n++)
                ctx.DrawLine(Math.Abs(y / (step * 5) - Math.Round(y / (step * 5))) < 1e-6 ? major : minor, new Point(vis.X, y), new Point(vis.Right, y));
        }
    }

    private void DrawBoard(DrawingContext ctx, MainViewModel vm, Matrix m, Rect visible, bool right)
    {
        var d = vm.Design;
        var painter = _painter!;
        int mode = vm.ViewModeIndex;
        double scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        using (ctx.PushTransform(m))
        {
            if (mode == 3)
            {
                DrawOutlineMode(ctx, vm, visible, right);
                return;
            }
            if (mode is 0 or 2)
            {
                bool vector = _cache == null || _scale * scaling > _cachePpm * 1.5;
                if (vector)
                {
                    painter.DrawShadow(ctx);
                    painter.Draw(ctx, visible.Inflate(1));
                }
                else
                {
                    var q = _scale * scaling < _cachePpm * 0.9 ? BitmapInterpolationMode.HighQuality : BitmapInterpolationMode.MediumQuality;
                    using (ctx.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = q }))
                        ctx.DrawImage(_cache!, new Rect(0, 0, _cache!.PixelSize.Width, _cache.PixelSize.Height), _cacheRect);
                }
                painter.DrawHeatsinks(ctx, (right ? vm.CondB : vm.CondA).Heatsink, vm.Engine.SimTime, visible.Inflate(2));
            }
            else painter.DrawShadow(ctx);

            if (mode is 1 or 2)
            {
                var bmp = right ? _bmpRight : _bmpLeft;
                if (bmp != null)
                {
                    var f = vm.Engine.FrameA;
                    using (ctx.PushGeometryClip(painter.Outline))
                    using (ctx.PushOpacity(mode == 2 ? vm.OverlayOpacity : 1))
                    using (ctx.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
                        ctx.DrawImage(bmp, new Rect(0, 0, f.W, f.H), new Rect(0, 0, f.W / f.PixelsPerMm, f.H / f.PixelsPerMm));
                }
                if (mode == 1)
                {
                    ctx.DrawGeometry(null, Ui.P(Color.FromArgb(200, 20, 28, 40), 1.4 / _scale), painter.Outline);
                    if (_scale > 9)
                    {
                        var pen = Ui.P(Color.FromArgb(54, 255, 255, 255), 1 / _scale);
                        foreach (var c in d.Components)
                            if (c.Area > 6 && visible.Intersects(c.Bounds)) ctx.DrawRectangle(null, pen, c.Bounds, 0.15, 0.15);
                    }
                }
            }
        }
    }

    private void DrawOutlineMode(DrawingContext ctx, MainViewModel vm, Rect visible, bool right)
    {
        var d = vm.Design;
        var e = vm.Engine;
        var painter = _painter!;
        painter.DrawShadow(ctx);
        ctx.DrawGeometry(Ui.B(Color.Parse("#F8FAFB")), Ui.P(Ui.InkSoft, 1.5 / _scale), painter.Outline);
        var faint = Ui.P(Color.FromArgb(90, 132, 146, 163), 1 / _scale);
        foreach (var p in d.Pours) ctx.DrawRectangle(Ui.B(Color.FromArgb(20, 90, 107, 130)), faint, p.Rect, p.Radius, p.Radius);
        foreach (var k in d.Keepouts) ctx.DrawRectangle(null, Ui.Dashed(Ui.InkFaint, 1 / _scale, 4, 3), k);
        foreach (var h in d.Holes) ctx.DrawEllipse(null, faint, new Point(h.X, h.Y), h.Pad / 2, h.Pad / 2);
        if (d.EdgeFingers is { } f) ctx.DrawRectangle(Ui.B(Color.FromArgb(26, 90, 107, 130)), faint, f);
        var edge = Ui.P(Color.FromArgb(210, 42, 59, 82), 1 / _scale);
        bool delta = right && vm.CompareShowDelta;
        var lut = delta ? Palettes.Diverging : vm.Lut;
        double lo = delta ? -e.DeltaRange : vm.ScaleMin, hi = delta ? e.DeltaRange : vm.ScaleMax;
        foreach (var c in d.Components)
        {
            var b = c.Bounds;
            if (!visible.Intersects(b)) continue;
            double t = delta ? e.TempOf(c, true) - e.TempOf(c) : e.TempOf(c, right);
            var col = Palettes.ColorAt(lut, (t - lo) / Math.Max(0.01, hi - lo));
            ctx.DrawRectangle(Ui.B(col), edge, b, 0.12, 0.12);
            if (Math.Max(b.Width, b.Height) * _scale < 26) continue;
            bool tall = b.Height > b.Width * 1.25;
            double along = tall ? b.Height : b.Width, across = tall ? b.Width : b.Height;
            double size = Math.Min(along * 1.5 / c.Ref.Length, across * 0.66);
            if (size * _scale < 6.5) continue;
            Ui.BoardText(ctx, c.Ref, c.X, c.Y, size, Palettes.Contrast(col), Ui.Mono, tall ? 270 : 0);
        }
    }

    private void DrawEdgeLabels(DrawingContext ctx, BoardDesign d)
    {
        double step = GridStep(22) * 5;
        if (step * _scale < 60) step *= 2;
        var brush = Ui.B(Ui.InkFaint);
        double a = _rot * Math.PI / 180;
        var up = new Vector(Math.Sin(a), -Math.Cos(a)) * 11;
        var left = new Vector(-Math.Cos(a), -Math.Sin(a)) * 15;
        for (double x = 0; x <= d.Width + 1e-6; x += step)
        {
            var p = ToScreen(new Point(x, 0)) + up;
            var t = Ui.Text(x.ToString("0.#", Inv), Ui.Mono, 9.5, brush);
            ctx.DrawText(t, new Point(p.X - t.Width / 2, p.Y - t.Height / 2));
        }
        for (double y = step; y <= d.Height + 1e-6; y += step)
        {
            var p = ToScreen(new Point(0, y)) + left;
            var t = Ui.Text(y.ToString("0.#", Inv), Ui.Mono, 9.5, brush);
            ctx.DrawText(t, new Point(p.X - t.Width / 2, p.Y - t.Height / 2));
        }
    }

    /// <summary>A small white label with a hairline border; returns the rectangle it occupied.</summary>
    private Rect DrawTag(DrawingContext ctx, string text, Point topLeft, bool strong = false, string? second = null)
    {
        var t1 = Ui.Text(text, strong ? Ui.MonoBold : Ui.Mono, 11, Ui.B(Ui.Ink));
        FormattedText? t2 = second == null ? null : Ui.Text(second, Ui.Mono, 10, Ui.B(Ui.InkSoft));
        double w = Math.Max(t1.Width, t2?.Width ?? 0) + 12, h = t1.Height + (t2?.Height ?? 0) + 6;
        double x = Math.Clamp(topLeft.X, 2, Math.Max(2, Bounds.Width - w - 2)), y = Math.Clamp(topLeft.Y, 2, Math.Max(2, Bounds.Height - h - 2));
        var r = new Rect(Math.Round(x) + 0.5, Math.Round(y) + 0.5, Math.Round(w), Math.Round(h));
        ctx.DrawRectangle(Ui.B(Color.FromArgb(238, 250, 251, 252)), Ui.P(Ui.DividerStrong, 1), r, 1, 1);
        ctx.DrawText(t1, new Point(r.X + 6, r.Y + 3));
        if (t2 != null) ctx.DrawText(t2, new Point(r.X + 6, r.Y + 3 + t1.Height));
        return r;
    }

    private static readonly IPen Halo = Ui.P(Color.FromArgb(230, 255, 255, 255), 3.2, 1);
    private static readonly IPen InkLine = Ui.P(Ui.Ink, 1.2, 1);

    private void Leader(DrawingContext ctx, Point from, Rect tag)
    {
        var to = new Point(Math.Clamp(from.X, tag.X, tag.Right), Math.Clamp(from.Y, tag.Y, tag.Bottom));
        ctx.DrawLine(Ui.P(Color.FromArgb(200, 255, 255, 255), 2.4), from, to);
        ctx.DrawLine(Ui.P(Ui.Ink, 1), from, to);
    }

    private void DrawAnnotations(DrawingContext ctx, MainViewModel vm, Matrix m)
    {
        var e = vm.Engine;
        bool cmp = vm.CompareEnabled;

        foreach (var r in vm.Regions) DrawRegion(ctx, vm, m, r.Rect, "R" + r.Id);
        if (_drag == DragKind.Region && _moved) DrawRegion(ctx, vm, m, Normalised(_dragStartBoard, _dragNowBoard), "R");

        foreach (var g in vm.Gradients) DrawGradient(ctx, vm, g.A, g.B, "G" + g.Id);
        if (_drag == DragKind.Gradient && _moved) DrawGradient(ctx, vm, _dragStartBoard, _dragNowBoard, "G");

        foreach (var p in vm.Probes)
        {
            var s = ToScreen(p.Pos);
            if (s.X < -40 || s.Y < -40 || s.X > Bounds.Width + 40 || s.Y > Bounds.Height + 40) continue;
            double ta = e.FrameA.Sample(p.Pos.X, p.Pos.Y);
            string? second = null;
            if (cmp)
            {
                double tb = e.FrameB.Sample(p.Pos.X, p.Pos.Y);
                second = string.Format(Inv, "B {0:0.0}  Δ {1:+0.0;-0.0}", tb, tb - ta);
            }
            var tag = DrawTag(ctx, string.Format(Inv, "P{0}  {1:0.0} °C", p.Id, ta), new Point(s.X + 24, s.Y - 34), true, second);
            Leader(ctx, s, tag);
            ctx.DrawEllipse(Ui.B(Colors.White), Ui.P(Ui.Ink, 1.6), s, 4.5, 4.5);
            ctx.DrawEllipse(Ui.B(Ui.Ink), null, s, 1.6, 1.6);
        }
    }

    private void DrawRegion(DrawingContext ctx, MainViewModel vm, Matrix m, Rect r, string name)
    {
        using (ctx.PushTransform(m))
        {
            ctx.DrawRectangle(Ui.B(Color.FromArgb(28, 255, 255, 255)), Ui.P(Color.FromArgb(230, 255, 255, 255), 3 / _scale), r);
            ctx.DrawRectangle(null, Ui.Dashed(Ui.Ink, 1.3 / _scale, 5, 3), r);
        }
        var (min, avg, max) = Stats(vm.Engine.FrameA, r);
        Point a = ToScreen(r.TopLeft), b = ToScreen(r.TopRight), c = ToScreen(r.BottomLeft), d = ToScreen(r.BottomRight);
        var anchor = new Point(Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)), Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y)));
        DrawTag(ctx, string.Format(Inv, "{0}  max {1:0.0}  avg {2:0.0}  min {3:0.0} °C", name, max, avg, min),
            new Point(anchor.X, anchor.Y - 36), true, string.Format(Inv, "{0:0.0} x {1:0.0} mm", r.Width, r.Height));
    }

    private static (double Min, double Avg, double Max) Stats(ThermalFrame f, Rect r)
    {
        int x0 = Math.Clamp((int)(r.X * f.PixelsPerMm), 0, f.W - 1), x1 = Math.Clamp((int)(r.Right * f.PixelsPerMm), 0, f.W - 1);
        int y0 = Math.Clamp((int)(r.Y * f.PixelsPerMm), 0, f.H - 1), y1 = Math.Clamp((int)(r.Bottom * f.PixelsPerMm), 0, f.H - 1);
        double min = double.MaxValue, max = double.MinValue, sum = 0;
        int n = 0;
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            double v = f.Field[y * f.W + x];
            if (v < min) min = v;
            if (v > max) max = v;
            sum += v;
            n++;
        }
        return n == 0 ? (0, 0, 0) : (min, sum / n, max);
    }

    private void DrawGradient(DrawingContext ctx, MainViewModel vm, Point a, Point b, string name)
    {
        var f = vm.Engine.FrameA;
        Point sa = ToScreen(a), sb = ToScreen(b);
        ctx.DrawLine(Halo, sa, sb);
        ctx.DrawLine(InkLine, sa, sb);
        foreach (var s in (Point[])[sa, sb])
        {
            ctx.DrawEllipse(Ui.B(Colors.White), Ui.P(Ui.Ink, 1.5), s, 4, 4);
        }
        double ta = f.Sample(a.X, a.Y), tb = f.Sample(b.X, b.Y), len = Dist(a, b);
        var mid = new Point((sa.X + sb.X) / 2, (sa.Y + sb.Y) / 2);
        DrawTag(ctx, string.Format(Inv, "{0}  ΔT {1:+0.0;-0.0} °C", name, tb - ta), new Point(mid.X + 10, mid.Y + 8), true,
            string.Format(Inv, "{0:0.0} → {1:0.0} °C · {2:0.0} mm · {3:0.00} °C/mm", ta, tb, len, len > 0.01 ? (tb - ta) / len : 0));
    }

    private void DrawSelection(DrawingContext ctx, MainViewModel vm, Matrix m)
    {
        double phase = _clock.Elapsed.TotalSeconds * 9 % 9;
        using (ctx.PushTransform(m))
        {
            if (_hoverPart != null && !ReferenceEquals(_hoverPart, vm.SelectedComponent) && _drag == DragKind.None)
            {
                var hb = _hoverPart.Bounds.Inflate(0.18);
                ctx.DrawRectangle(null, Ui.P(Color.FromArgb(220, 255, 255, 255), 2.6 / _scale), hb, 0.2, 0.2);
                ctx.DrawRectangle(null, Ui.P(Ui.Ink, 1 / _scale), hb, 0.2, 0.2);
            }
            if (vm.SelectedComponent is { } sel)
            {
                var sb = sel.Bounds.Inflate(0.3 + 2 / _scale);
                ctx.DrawRectangle(null, Ui.P(Colors.White, 3.4 / _scale), sb, 0.25, 0.25);
                ctx.DrawRectangle(null, new ImmutablePen(Ui.B(Ui.Ink), 1.8 / _scale, new ImmutableDashStyle([3.2, 2.2], -phase)), sb, 0.25, 0.25);
            }
        }
        if (vm.SelectedComponent is { } s && !double.IsNaN(vm.SelTemp))
        {
            var b = s.Bounds;
            Point p0 = ToScreen(b.TopLeft), p1 = ToScreen(b.TopRight), p2 = ToScreen(b.BottomLeft), p3 = ToScreen(b.BottomRight);
            double right = Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X)), top = Math.Min(Math.Min(p0.Y, p1.Y), Math.Min(p2.Y, p3.Y));
            DrawTag(ctx, string.Format(Inv, "{0}  {1:0.0} °C", s.Ref, vm.SelTemp), new Point(right + 8, top - 24), true);
        }
    }

    private readonly List<Rect> _hotTags = new();

    private void DrawHotspots(DrawingContext ctx, MainViewModel vm)
    {
        var f = vm.Engine.FrameA;
        if (Math.Abs(vm.FrameVersion - _hotVer) >= 6)
        {
            _hotVer = vm.FrameVersion;
            _hotspots = FindHotspots(f, vm.Design, 4);
        }
        _hotTags.Clear();
        foreach (var (hp, _) in _hotspots)
        {
            var hs = ToScreen(hp);
            _hotTags.Add(new Rect(hs.X - 11, hs.Y - 11, 22, 22));
        }
        for (int i = 0; i < _hotspots.Count; i++)
        {
            var (pos, _) = _hotspots[i];
            var s = ToScreen(pos);
            if (s.X < -30 || s.Y < -30 || s.X > Bounds.Width + 30 || s.Y > Bounds.Height + 30) continue;
            double t = f.Sample(pos.X, pos.Y);
            // Try a few places for the tag; where the board is small and they would pile up, keep only the marker.
            string text = string.Format(Inv, "H{0}  {1:0.0} °C", i + 1, t);
            const double tw = 96, th = 20;
            Point? spot = null;
            foreach (var o in (Point[])[new(s.X - tw - 6, s.Y + 18), new(s.X + 18, s.Y + 14), new(s.X + 18, s.Y - th - 12), new(s.X - tw - 6, s.Y - th - 18)])
            {
                var probe = new Rect(o.X - 3, o.Y - 3, tw + 6, th + 6);
                if (o.X < 2 || o.Y < 26 || probe.Right > Bounds.Width - 2 || probe.Bottom > Bounds.Height - 26) continue;
                bool clash = false;
                foreach (var u in _hotTags) if (u.Intersects(probe)) { clash = true; break; }
                if (clash) continue;
                spot = o;
                _hotTags.Add(probe);
                break;
            }
            if (spot is { } at) Leader(ctx, s, DrawTag(ctx, text, at));
            ctx.DrawEllipse(null, Ui.P(Color.FromArgb(235, 255, 255, 255), 3.4), s, 9, 9);
            ctx.DrawEllipse(null, Ui.P(Ui.Ink, 1.4), s, 9, 9);
            ctx.DrawLine(Ui.P(Ui.Ink, 1.2), new Point(s.X - 13, s.Y), new Point(s.X - 5, s.Y));
            ctx.DrawLine(Ui.P(Ui.Ink, 1.2), new Point(s.X + 5, s.Y), new Point(s.X + 13, s.Y));
            ctx.DrawLine(Ui.P(Ui.Ink, 1.2), new Point(s.X, s.Y - 13), new Point(s.X, s.Y - 5));
            ctx.DrawLine(Ui.P(Ui.Ink, 1.2), new Point(s.X, s.Y + 5), new Point(s.X, s.Y + 13));
        }
    }

    private static List<(Point, double)> FindHotspots(ThermalFrame f, BoardDesign d, int count)
    {
        var peaks = new List<(Point Pos, double Temp)>();
        float threshold = f.Min + (f.Max - f.Min) * 0.45f;
        int w = f.W, h = f.H;
        var a = f.Field;
        for (int y = 3; y < h - 3; y++)
        for (int x = 3; x < w - 3; x++)
        {
            float v = a[y * w + x];
            if (v < threshold) continue;
            if (v < a[y * w + x - 2] || v < a[y * w + x + 2] || v < a[(y - 2) * w + x] || v < a[(y + 2) * w + x]
                || v < a[(y - 2) * w + x - 2] || v < a[(y - 2) * w + x + 2] || v < a[(y + 2) * w + x - 2] || v < a[(y + 2) * w + x + 2]
                || v < a[y * w + x - 1] || v < a[y * w + x + 1] || v < a[(y - 1) * w + x] || v < a[(y + 1) * w + x]) continue;
            peaks.Add((new Point((x + 0.5) / f.PixelsPerMm, (y + 0.5) / f.PixelsPerMm), v));
        }
        peaks.Sort((p, q) => q.Temp.CompareTo(p.Temp));
        var picked = new List<(Point, double)>();
        double minSep = Math.Max(d.Width, d.Height) * 0.09;
        foreach (var p in peaks)
        {
            bool near = false;
            foreach (var (q, _) in picked)
                if (Dist(p.Pos, q) < minSep) { near = true; break; }
            if (near) continue;
            picked.Add(p);
            if (picked.Count >= count) break;
        }
        return picked;
    }

    private void DrawDivider(DrawingContext ctx, MainViewModel vm)
    {
        double x = Math.Round(SplitX) + 0.5, h = Bounds.Height;
        ctx.DrawLine(Ui.P(Color.FromArgb(235, 255, 255, 255), 4), new Point(x, 0), new Point(x, h));
        ctx.DrawLine(Ui.P(Ui.Ink, 1.2), new Point(x, 0), new Point(x, h));
        var grip = new Rect(x - 9, h / 2 - 24, 18, 48);
        ctx.DrawRectangle(Ui.B(Color.Parse("#F6F8FA")), Ui.P(Ui.Ink, 1.2), grip, 2, 2);
        for (int i = -1; i <= 1; i++)
            ctx.DrawLine(Ui.P(Ui.InkSoft, 1), new Point(x - 3.5 + i * 0, h / 2 + i * 6 - 0.5), new Point(x + 3.5, h / 2 + i * 6 - 0.5));

        var ta = Ui.Text("A", Ui.Display, 15, Ui.B(Ui.Ink));
        var tb = Ui.Text(vm.CompareShowDelta ? "B − A" : "B", Ui.Display, 15, Ui.B(Ui.Ink));
        var la = Ui.Text("BASELINE", Ui.LabelBold, 11, Ui.B(Ui.InkSoft));
        var lb = Ui.Text(vm.CompareShowDelta ? "TEMPERATURE DIFFERENCE" : "ALTERNATE CONDITION", Ui.LabelBold, 11, Ui.B(Ui.InkSoft));
        double y = 34;
        var ra = new Rect(x - 16 - Math.Max(ta.Width, la.Width) - 12, y, Math.Max(ta.Width, la.Width) + 12, 36);
        var rb = new Rect(x + 16, y, Math.Max(tb.Width, lb.Width) + 12, 36);
        foreach (var r in (Rect[])[ra, rb]) ctx.DrawRectangle(Ui.B(Color.FromArgb(232, 250, 251, 252)), Ui.P(Ui.DividerStrong, 1), r, 1, 1);
        ctx.DrawText(ta, new Point(ra.Right - 6 - ta.Width, ra.Y + 1));
        ctx.DrawText(la, new Point(ra.Right - 6 - la.Width, ra.Y + 20));
        ctx.DrawText(tb, new Point(rb.X + 6, rb.Y + 1));
        ctx.DrawText(lb, new Point(rb.X + 6, rb.Y + 20));

        if (!vm.CompareShowDelta || vm.ViewModeIndex == 0) return;
        // Difference scale, bottom right.
        double range = vm.Engine.DeltaRange;
        const double bw = 132;
        double bx = Bounds.Width - bw - 14, by = Bounds.Height - 46;
        if (bx < x + 12) return;
        var lut = Palettes.Diverging;
        ctx.DrawRectangle(Ui.B(Color.FromArgb(232, 250, 251, 252)), Ui.P(Ui.DividerStrong, 1), new Rect(bx - 8.5, by - 18.5, bw + 17, 44), 1, 1);
        for (int i = 0; i < 44; i++)
            ctx.FillRectangle(Ui.B(Palettes.ColorAt(lut, i / 43.0)), new Rect(bx + i * bw / 44, by, bw / 44 + 0.6, 8));
        ctx.DrawRectangle(null, Ui.P(Ui.DividerStrong, 1), new Rect(bx - 0.5, by - 0.5, bw + 1, 9));
        var title = Ui.Text("ΔT  B − A  (°C)", Ui.LabelBold, 10.5, Ui.B(Ui.InkSoft));
        ctx.DrawText(title, new Point(bx, by - 15));
        string[] ticks = [(-range).ToString("0.#", Inv), "0", "+" + range.ToString("0.#", Inv)];
        for (int i = 0; i < 3; i++)
        {
            var t = Ui.Text(ticks[i], Ui.Mono, 9.5, Ui.B(Ui.Ink));
            ctx.DrawText(t, new Point(bx + bw * i / 2 - (i == 0 ? 0 : i == 1 ? t.Width / 2 : t.Width), by + 10));
        }
    }

    private static readonly string[] ModeNames = ["PHYSICAL", "THERMAL IMAGING", "THERMAL OVERLAY", "COMPONENT OUTLINES"];

    private void DrawHud(DrawingContext ctx, MainViewModel vm)
    {
        var ink = Ui.B(Ui.InkSoft);
        // View tag, top left.
        string mode = ModeNames[Math.Clamp(vm.ViewModeIndex, 0, 3)];
        if (vm.ViewModeIndex != 0) mode += " · " + Palettes.Names[Math.Clamp(vm.PaletteIndex, 0, 3)].ToUpperInvariant();
        if (vm.IsReview) mode += " · REVIEW";
        var mt = Ui.Text(mode, Ui.LabelBold, 11.5, ink);
        ctx.DrawText(mt, new Point(12, 9));

        // Airflow, top right: the arrow follows the board's +X axis.
        double v = vm.CondA.Airflow;
        var at = Ui.Text(v < 0.05 ? "STILL AIR" : string.Format(Inv, "AIRFLOW {0:0.0} m/s", v), Ui.LabelBold, 11.5, ink);
        double ax = Bounds.Width - at.Width - 12;
        if (ax > mt.Width + 60)
        {
            ctx.DrawText(at, new Point(ax, 9));
            if (v >= 0.05)
            {
                double a = _rot * Math.PI / 180;
                var c = new Point(ax - 20, 9 + at.Height / 2);
                var dir = new Vector(Math.Cos(a), Math.Sin(a));
                var n = new Vector(-dir.Y, dir.X);
                var pen = Ui.P(Ui.InkSoft, 1.5, 1);
                ctx.DrawLine(pen, c - dir * 9, c + dir * 9);
                ctx.DrawLine(pen, c + dir * 9, c + dir * 4 + n * 4);
                ctx.DrawLine(pen, c + dir * 9, c + dir * 4 - n * 4);
            }
        }

        // Scale bar, bottom left.
        double len = 100;
        foreach (double s in (double[])[0.2, 0.5, 1, 2, 5, 10, 20, 50, 100])
            if (s * _scale >= 56) { len = s; break; }
        double px = len * _scale, y = Bounds.Height - 15.5;
        var pen2 = Ui.P(Ui.Ink, 1.2);
        ctx.DrawLine(pen2, new Point(12.5, y), new Point(12.5 + px, y));
        ctx.DrawLine(pen2, new Point(12.5, y - 4), new Point(12.5, y + 4));
        ctx.DrawLine(pen2, new Point(12.5 + px, y - 4), new Point(12.5 + px, y + 4));
        var st = Ui.Text(len.ToString("0.#", Inv) + " mm", Ui.Mono, 10, Ui.B(Ui.Ink));
        ctx.DrawText(st, new Point(18, y - 16));
        var zt = Ui.Text(string.Format(Inv, "{0:0.0} px/mm · {1:0}°", _scale, ((_rot % 360) + 360) % 360), Ui.Mono, 10, ink);

        // Disclaimer: bottom right, or under the view tag when the difference scale or a narrow view needs that corner.
        var dt = Ui.Text("ILLUSTRATIVE SIMULATION · NOT ENGINEERING-VALIDATED", Ui.LabelBold, 10.5, Ui.B(Ui.InkFaint));
        bool deltaScale = vm.CompareEnabled && vm.CompareShowDelta && vm.ViewModeIndex != 0;
        bool bottom = !deltaScale && dt.Width + 40 + px < Bounds.Width;
        if (bottom) ctx.DrawText(dt, new Point(Bounds.Width - dt.Width - 12, Bounds.Height - 22));
        else
        {
            var ds = dt.Width + 24 < Bounds.Width ? dt : Ui.Text("ILLUSTRATIVE · NOT VALIDATED", Ui.LabelBold, 10.5, Ui.B(Ui.InkFaint));
            ctx.DrawText(ds, new Point(12, 9 + mt.Height + 2));
        }
        double zoomRight = bottom ? Bounds.Width - dt.Width - 24 : deltaScale ? Bounds.Width - 190 : Bounds.Width - 12;
        if (22 + px + zt.Width < zoomRight) ctx.DrawText(zt, new Point(22 + px, y - 7));
    }

    private void DrawHoverInfo(DrawingContext ctx, MainViewModel vm)
    {
        if (_hover is not { } p || _drag is DragKind.Pan or DragKind.Rotate or DragKind.Pinch or DragKind.Split) return;
        var b = ToBoard(p);
        bool on = OnBoard(b);
        var hair = Ui.P(Color.FromArgb(on ? (byte)150 : (byte)80, 42, 59, 82), 1);
        double x = Math.Round(p.X) + 0.5, y = Math.Round(p.Y) + 0.5;
        ctx.DrawLine(hair, new Point(x, 0), new Point(x, y - 7));
        ctx.DrawLine(hair, new Point(x, y + 7), new Point(x, Bounds.Height));
        ctx.DrawLine(hair, new Point(0, y), new Point(x - 7, y));
        ctx.DrawLine(hair, new Point(x + 7, y), new Point(Bounds.Width, y));
        if (!on) return;
        var e = vm.Engine;
        double ta = e.FrameA.Sample(b.X, b.Y);
        string head = string.Format(Inv, "{0:0.0} °C", ta);
        if (vm.CompareEnabled)
        {
            double tb = e.FrameB.Sample(b.X, b.Y);
            head = string.Format(Inv, "A {0:0.0}  B {1:0.0}  Δ {2:+0.0;-0.0} °C", ta, tb, tb - ta);
        }
        string second = string.Format(Inv, "{0}  X {1:0.00} Y {2:0.00}", _hoverPart?.Ref ?? "PCB", b.X, b.Y);
        double tx = p.X + 16, ty = p.Y + 18;
        if (tx > Bounds.Width - 190) tx = p.X - 196;
        if (ty > Bounds.Height - 60) ty = p.Y - 52;
        DrawTag(ctx, head, new Point(tx, ty), true, second);
    }
}
