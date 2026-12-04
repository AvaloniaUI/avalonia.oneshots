using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ExoplanetExplorer.ViewModels;

namespace ExoplanetExplorer.Controls;

/// <summary>
/// The animated star system: starfield, orbits, star and worlds, drawn directly and
/// driven by a per-frame loop. It owns the camera (pan, zoom, framing a world) and
/// reports selection, hover and zoom back through bindable properties.
/// </summary>
public sealed class OrbitScene : Control
{
    // World units. The system is laid out around the star at (0, 0).
    private const double WorldExtent = 470;
    private const double StarRadius = 20;
    private const double InnerPeriodSeconds = 9;
    private const double RingSquash = 0.36;

    // Screen layout.
    private const double DotsBarHeight = 72;
    private const double FreeBottomInset = 78;
    private const double SidePadding = 20;

    private const double TransitionSeconds = 1.15;
    private const double FocusTimeScale = 0.3;
    private const double MinZoom = MainViewModel.MinZoom;
    private const double MaxZoom = MainViewModel.MaxZoom;
    private const int StarLevels = 14;
    private const int HaloLevels = 4;

    public static readonly StyledProperty<IReadOnlyList<PlanetViewModel>?> PlanetsProperty =
        AvaloniaProperty.Register<OrbitScene, IReadOnlyList<PlanetViewModel>?>(nameof(Planets));

    public static readonly StyledProperty<PlanetViewModel?> SelectedPlanetProperty =
        AvaloniaProperty.Register<OrbitScene, PlanetViewModel?>(nameof(SelectedPlanet),
            defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<PlanetViewModel?> HoveredPlanetProperty =
        AvaloniaProperty.Register<OrbitScene, PlanetViewModel?>(nameof(HoveredPlanet),
            defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<double> ZoomProperty =
        AvaloniaProperty.Register<OrbitScene, double>(nameof(Zoom), 1.0,
            defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<int> HomeRequestProperty =
        AvaloniaProperty.Register<OrbitScene, int>(nameof(HomeRequest));

    public static readonly StyledProperty<double> FocusInsetProperty =
        AvaloniaProperty.Register<OrbitScene, double>(nameof(FocusInset));

    public static readonly DirectProperty<OrbitScene, Point> BadgePositionProperty =
        AvaloniaProperty.RegisterDirect<OrbitScene, Point>(nameof(BadgePosition), o => o.BadgePosition);

    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);
    private static readonly Cursor PanCursor = new(StandardCursorType.SizeAll);

    // Brushes and pens shared by every frame. Nothing here is allocated while animating.
    private static readonly IBrush SkyBrush = Radial(0.5, 0.45, 0.9,
        (0, 0xFF0D1633), (0.55, 0xFF070B1D), (1, 0xFF03050C));
    private static readonly IBrush NebulaA = Radial(0.16, 0.22, 0.55, (0, 0x2B5B55D6), (1, 0x005B55D6));
    private static readonly IBrush NebulaB = Radial(0.88, 0.82, 0.6, (0, 0x2223A5A0), (1, 0x0023A5A0));
    private static readonly IBrush SunGlow = Radial(0.5, 0.5, 0.5,
        (0, 0xE6FFD592), (0.16, 0x99FFB65C), (0.45, 0x30FF8A3D), (1, 0x00FF7A30));
    private static readonly IBrush SunCore = Radial(0.5, 0.5, 0.5,
        (0, 0xFFFFFFFF), (0.55, 0xFFFFF1C6), (1, 0xFFFFC46B));
    // Day/night shading. Drawn in a frame whose +X axis points at the star.
    private static readonly IBrush Shade = Radial(0.80, 0.5, 0.86,
        (0, 0x4DFFFFFF), (0.30, 0x00000000), (0.62, 0x8C02030A), (1, 0xEB02030A));

    private static readonly ImmutableSolidColorBrush[][] StarBrushes = BuildStarBrushes();
    private static readonly IBrush[][] StarHalos = BuildStarHalos();
    private static readonly ImmutablePen OrbitPen = new(Solid(0xFF86A4CC, 0.26), 1);
    private static readonly ImmutablePen HoverRingPen = new(Solid(0xFFFFFFFF, 0.75), 1.5);

    private readonly List<Body> _bodies = [];
    private readonly List<Body> _drawOrder = [];
    private readonly StarDot[] _stars = BuildStars(420);

    // Layout, refreshed every frame from the control's size.
    private double _tilt;
    private double _fit;
    private double _inset = FreeBottomInset;
    private double _topInset;
    private Point _centre;

    // Camera.
    private Point _cam;
    private double _logZoom;
    private Point _freeCentre;
    private Point _fromCam;
    private double _fromLogZoom;
    private double _transition = 1;
    private Point? _anchorWorld;
    private Point _anchorScreen;
    private bool _autoFramed;
    private int _internalZoomWrites;

    // Clock.
    private bool _running;
    private TimeSpan? _lastFrame;
    private double _simTime;
    private double _wallTime;
    private double _timeScale = 1;

    // Pointer.
    private Point _pointer;
    private bool _pointerInside;
    private bool _pressed;
    private bool _dragging;
    private Point _pressPoint;
    private Point _lastDragPoint;
    private bool _pinching;
    private double _pinchStartZoom;
    private Point _badgePosition;

    static OrbitScene()
    {
        FocusableProperty.OverrideDefaultValue<OrbitScene>(true);
        ClipToBoundsProperty.OverrideDefaultValue<OrbitScene>(true);
    }

    public OrbitScene()
    {
        GestureRecognizers.Add(new PinchGestureRecognizer());
        AddHandler(PinchEvent, OnPinch);
        AddHandler(PinchEndedEvent, OnPinchEnded);
        AddHandler(PointerTouchPadGestureMagnifyEvent, OnTouchPadMagnify);
    }

    public IReadOnlyList<PlanetViewModel>? Planets
    {
        get => GetValue(PlanetsProperty);
        set => SetValue(PlanetsProperty, value);
    }

    public PlanetViewModel? SelectedPlanet
    {
        get => GetValue(SelectedPlanetProperty);
        set => SetValue(SelectedPlanetProperty, value);
    }

    public PlanetViewModel? HoveredPlanet
    {
        get => GetValue(HoveredPlanetProperty);
        set => SetValue(HoveredPlanetProperty, value);
    }

    /// <summary>Target zoom relative to the view that fits the whole system.</summary>
    public double Zoom
    {
        get => GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    /// <summary>Changes whenever the view model asks for the full system view.</summary>
    public int HomeRequest
    {
        get => GetValue(HomeRequestProperty);
        set => SetValue(HomeRequestProperty, value);
    }

    /// <summary>Height of the inspector drawer, so a framed world sits in the space above it.</summary>
    public double FocusInset
    {
        get => GetValue(FocusInsetProperty);
        set => SetValue(FocusInsetProperty, value);
    }

    /// <summary>Where the hover badge should sit, already nudged off the pointer and kept on screen.</summary>
    public Point BadgePosition
    {
        get => _badgePosition;
        private set => SetAndRaise(BadgePositionProperty, ref _badgePosition, value);
    }

    private double Scale => _fit * Math.Exp(_logZoom);

    // ---------------------------------------------------------------- lifecycle

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _running = true;
        _lastFrame = null;
        TopLevel.GetTopLevel(this)?.RequestAnimationFrame(OnFrame);
        Focus();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _running = false;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnFrame(TimeSpan time)
    {
        if (!_running)
            return;

        var dt = _lastFrame is { } last ? Math.Clamp((time - last).TotalSeconds, 0, 0.1) : 0;
        _lastFrame = time;

        Step(dt);
        InvalidateVisual();
        TopLevel.GetTopLevel(this)?.RequestAnimationFrame(OnFrame);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == PlanetsProperty)
        {
            RebuildBodies();
        }
        else if (change.Property == SelectedPlanetProperty)
        {
            BeginTransition();
            if (FindBody(SelectedPlanet) is { } body)
            {
                SetZoom(FrameZoomFor(body), auto: true);
            }
            else
            {
                _freeCentre = default;
                SetZoom(1, auto: false);
            }
        }
        else if (change.Property == HomeRequestProperty)
        {
            BeginTransition();
            _freeCentre = default;
            SetZoom(1, auto: false);
        }
        else if (change.Property == ZoomProperty)
        {
            if (_internalZoomWrites == 0)
            {
                // Changed from outside (the zoom buttons): zoom about the middle of the view.
                _anchorWorld = null;
                _autoFramed = false;
            }
        }
        else if (change.Property == FocusInsetProperty || change.Property == BoundsProperty)
        {
            // Keep a framed world framed when the drawer or the window changes size.
            if (_autoFramed && FindBody(SelectedPlanet) is { } body)
            {
                UpdateMetrics(0);
                SetZoom(FrameZoomFor(body), auto: true);
            }
        }
    }

    // ---------------------------------------------------------------- simulation

    private void RebuildBodies()
    {
        _bodies.Clear();
        _drawOrder.Clear();
        _tilt = 0;

        if (Planets is not { Count: > 0 } planets)
            return;

        var innermost = planets[0].Planet.OrbitRadius;
        foreach (var vm in planets)
        {
            var p = vm.Planet;
            // Kepler's third law on the display radii keeps inner worlds visibly faster.
            var period = InnerPeriodSeconds * Math.Pow(p.OrbitRadius / innermost, 1.5);
            var w = p.PeriapsisAngle * Math.PI / 180;
            var body = new Body
            {
                Vm = vm,
                A = p.OrbitRadius,
                B = p.OrbitRadius * Math.Sqrt(1 - p.Eccentricity * p.Eccentricity),
                E = p.Eccentricity,
                CosW = Math.Cos(w),
                SinW = Math.Sin(w),
                MeanMotion = 2 * Math.PI / period,
                Phase = p.StartPhase,
                DisplayRadius = p.DisplayRadius,
                AxisTilt = p.AxisTilt * Math.PI / 180,
                HasRings = p.HasRings,
                IsBanded = p.IsBanded,
                Base = Solid(p.BaseColor),
                Glow = Radial(0.5, 0.5, 0.5,
                    (0, WithAlpha(vm.Color, 0.42)), (0.5, WithAlpha(vm.Color, 0.34)), (1, WithAlpha(vm.Color, 0))),
                OrbitHoverPen = new ImmutablePen(Solid(Lighten(vm.Color, 0.45), 0.95), 2),
                OrbitGlowPen = new ImmutablePen(Solid(Lighten(vm.Color, 0.3), 0.20), 7),
                OrbitSelectedPen = new ImmutablePen(Solid(Lighten(vm.Color, 0.4), 0.55), 1.4),
                Features = BuildFeatures(p.IsBanded, p.FeatureColorA, p.FeatureColorB, vm.Index),
                RingBrushes = p.HasRings
                    ?
                    [
                        Solid(p.RingColor, 0.50), Solid(p.RingColor, 0.85),
                        Solid(Lighten(p.RingColor, 0.3), 0.60), Solid(p.RingColor, 0.30),
                    ]
                    : [],
            };
            _bodies.Add(body);
            _drawOrder.Add(body);
        }
    }

    private void Step(double dt)
    {
        UpdateMetrics(dt);
        if (_bodies.Count == 0 || _fit <= 0)
            return;

        var selected = FindBody(SelectedPlanet);

        // Orbits slow down while a world is framed so the view stays calm.
        var targetTimeScale = selected is null ? 1.0 : FocusTimeScale;
        _timeScale += (targetTimeScale - _timeScale) * (1 - Math.Exp(-dt * 3));
        _simTime += dt * _timeScale;
        _wallTime += dt;

        foreach (var b in _bodies)
        {
            var e = SolveKepler(b.Phase + _simTime * b.MeanMotion, b.E);
            var x = b.A * (Math.Cos(e) - b.E);
            var y = b.B * Math.Sin(e);
            b.World = new Point(x * b.CosW - y * b.SinW, (x * b.SinW + y * b.CosW) * _tilt);
        }

        UpdateCamera(dt, selected);

        var scale = Scale;
        var sun = ToScreen(default);
        foreach (var b in _bodies)
        {
            b.Screen = ToScreen(b.World);
            b.ScreenRadius = Math.Max(b.DisplayRadius * scale, 2.6 + 0.3 * b.DisplayRadius);
            b.LightAngle = Math.Atan2(sun.Y - b.Screen.Y, sun.X - b.Screen.X);
        }

        // Far side of the tilted disc first.
        for (var i = 1; i < _drawOrder.Count; i++)
        {
            var item = _drawOrder[i];
            var j = i - 1;
            while (j >= 0 && _drawOrder[j].World.Y > item.World.Y)
            {
                _drawOrder[j + 1] = _drawOrder[j];
                j--;
            }
            _drawOrder[j + 1] = item;
        }

        UpdateHover();
    }

    private void UpdateMetrics(double dt)
    {
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 0 || height <= 0)
        {
            _fit = 0;
            return;
        }

        _topInset = width >= 900 ? 100 : 88;
        var availW = Math.Max(120, width - 2 * SidePadding);
        var availH = Math.Max(120, height - _topInset - FreeBottomInset);

        // Tall views look down on the disc more steeply, so the orbits use the height.
        var tilt = Math.Clamp(0.9 * availH / availW, 0.40, 0.82);
        if (Math.Abs(tilt - _tilt) > 1e-4)
        {
            _tilt = tilt;
            foreach (var b in _bodies)
                b.UpdateEllipse(tilt);
        }

        _fit = Math.Min(availW / (2 * WorldExtent), availH / (2 * WorldExtent * _tilt));

        var targetInset = SelectedPlanet is null ? FreeBottomInset : FocusBottomInset(height);
        _inset = dt <= 0 ? targetInset : _inset + (targetInset - _inset) * (1 - Math.Exp(-dt * 6));
        _centre = new Point(width / 2, _topInset + (height - _topInset - _inset) / 2);
    }

    private double FocusBottomInset(double height) =>
        Math.Min(FocusInset + DotsBarHeight, height - _topInset - 90);

    private void UpdateCamera(double dt, Body? selected)
    {
        var targetLogZoom = Math.Log(Math.Clamp(Zoom, MinZoom, MaxZoom));
        var target = selected?.World ?? _freeCentre;

        if (_transition < 1)
        {
            _transition = Math.Min(1, _transition + dt / TransitionSeconds);
            var e = EaseInOutCubic(_transition);
            var lerped = _fromLogZoom + (targetLogZoom - _fromLogZoom) * e;

            // Move the camera so the target's offset on screen shrinks steadily. Easing pan and
            // zoom separately would throw the target out of view halfway through.
            var from = Math.Exp(_fromLogZoom);
            var to = Math.Exp(targetLogZoom);
            var now = Math.Exp(lerped);
            var u = to >= from ? 1 - (1 - e) * from / now : e * to / now;
            _cam = _fromCam + (target - _fromCam) * u;

            // Between two framed worlds, pull back mid-flight so both stay in view.
            var dip = 0.0;
            if (Math.Min(from, to) > 2)
            {
                var distance = Distance(target, _fromCam) * _fit * Math.Min(from, to);
                var room = 0.42 * Math.Min(Bounds.Width, Bounds.Height - _topInset - _inset);
                dip = Math.Max(0, Math.Log(distance / Math.Max(room, 1)));
            }
            _logZoom = Math.Max(lerped - dip * Math.Sin(Math.PI * e), Math.Min(0, Math.Min(_fromLogZoom, targetLogZoom)));
            return;
        }

        _logZoom += (targetLogZoom - _logZoom) * (1 - Math.Exp(-dt * 14));

        if (selected is not null)
        {
            _cam = selected.World;
        }
        else if (_anchorWorld is { } anchor)
        {
            // Wheel and pinch zoom keep the point under the pointer where it is.
            _cam = anchor - (_anchorScreen - _centre) / Scale;
            _freeCentre = _cam;
        }
        else
        {
            _cam = _freeCentre;
        }
    }

    private void BeginTransition()
    {
        _fromCam = _cam;
        _fromLogZoom = _logZoom;
        _transition = 0;
        _anchorWorld = null;
        _dragging = false;
    }

    private void SetZoom(double value, bool auto)
    {
        _internalZoomWrites++;
        try
        {
            SetCurrentValue(ZoomProperty, Math.Clamp(value, MinZoom, MaxZoom));
        }
        finally
        {
            _internalZoomWrites--;
        }
        _autoFramed = auto;
    }

    private double FrameZoomFor(Body body)
    {
        if (_fit <= 0)
            UpdateMetrics(0);
        if (_fit <= 0)
            return 12;

        var availH = Math.Max(120, Bounds.Height - _topInset - FocusBottomInset(Bounds.Height));
        var radius = Math.Clamp(0.27 * Math.Min(Bounds.Width, availH), 34, 150);
        if (body.HasRings)
            radius /= 1.75;
        return Math.Clamp(radius / (body.DisplayRadius * _fit), 1.5, MaxZoom);
    }

    private void ZoomAbout(double zoom, Point screenPoint)
    {
        if (SelectedPlanet is null && _transition >= 1)
        {
            _anchorScreen = screenPoint;
            _anchorWorld = ToWorld(screenPoint);
        }
        SetZoom(zoom, auto: false);
    }

    private void GoHome()
    {
        if (SelectedPlanet is not null)
        {
            SetCurrentValue(SelectedPlanetProperty, null);
            return;
        }

        BeginTransition();
        _freeCentre = default;
        SetZoom(1, auto: false);
    }

    private Point ToScreen(Point world) => _centre + (world - _cam) * Scale;

    private Point ToWorld(Point screen) => _cam + (screen - _centre) / Scale;

    private Body? FindBody(PlanetViewModel? vm)
    {
        if (vm is null)
            return null;
        foreach (var b in _bodies)
        {
            if (ReferenceEquals(b.Vm, vm))
                return b;
        }
        return null;
    }

    private Body? HitTest(Point point)
    {
        Body? best = null;
        var bestDistance = double.MaxValue;
        foreach (var b in _bodies)
        {
            var d = Distance(point, b.Screen);
            if (d <= Math.Max(b.ScreenRadius + 8, 18) && d < bestDistance)
            {
                best = b;
                bestDistance = d;
            }
        }
        return best;
    }

    private void UpdateHover()
    {
        var hit = _pointerInside && !_dragging && !_pinching ? HitTest(_pointer) : null;
        if (!ReferenceEquals(hit?.Vm, HoveredPlanet))
            SetCurrentValue(HoveredPlanetProperty, hit?.Vm);

        if (hit is not null)
        {
            var x = Math.Clamp(_pointer.X + 16, 8, Math.Max(8, Bounds.Width - 210));
            var y = _pointer.Y + 18;
            if (y > Bounds.Height - 56)
                y = _pointer.Y - 46;
            BadgePosition = new Point(x, y);
        }

        var cursor = _dragging ? PanCursor : hit is not null ? HandCursor : null;
        if (!ReferenceEquals(Cursor, cursor))
            Cursor = cursor;
    }

    // ---------------------------------------------------------------- input

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();

        var point = e.GetCurrentPoint(this);
        if (point.Properties.IsLeftButtonPressed || e.Pointer.Type != PointerType.Mouse)
        {
            _pointer = point.Position;
            _pointerInside = true;
            _pressed = true;
            _dragging = false;
            _pressPoint = point.Position;
            _lastDragPoint = point.Position;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var position = e.GetPosition(this);
        _pointer = position;
        _pointerInside = true;

        if (!_pressed || _pinching)
            return;

        if (!_dragging && Distance(position, _pressPoint) > 6)
        {
            _dragging = true;
            _lastDragPoint = position;
        }

        // Dragging pans the free view. A framed world stays locked to the camera.
        if (_dragging && SelectedPlanet is null && _transition >= 1)
        {
            _anchorWorld = null;
            _freeCentre -= (position - _lastDragPoint) / Scale;
            _cam = _freeCentre;
        }
        _lastDragPoint = position;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var wasClick = _pressed && !_dragging && !_pinching;
        _pressed = false;
        _dragging = false;

        if (wasClick)
        {
            var position = e.GetPosition(this);
            if (HitTest(position) is { } body)
                SetCurrentValue(SelectedPlanetProperty, body.Vm);
            else
                GoHome();
        }

        // A lifted finger is no longer hovering over anything.
        if (e.Pointer.Type != PointerType.Mouse)
            _pointerInside = false;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _pointerInside = false;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _pressed = false;
        _dragging = false;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var delta = Math.Abs(e.Delta.Y) >= Math.Abs(e.Delta.X) ? e.Delta.Y : e.Delta.X;
        if (delta == 0)
            return;

        ZoomAbout(Zoom * Math.Pow(1.2, Math.Clamp(delta, -4, 4)), e.GetPosition(this));
        e.Handled = true;
    }

    private void OnPinch(object? sender, PinchEventArgs e)
    {
        if (!_pinching)
        {
            _pinching = true;
            _pinchStartZoom = Zoom;
            _pressed = false;
            _dragging = false;
        }

        var origin = new Point(
            Math.Clamp(e.ScaleOrigin.X, 0, Bounds.Width),
            Math.Clamp(e.ScaleOrigin.Y, 0, Bounds.Height));
        ZoomAbout(_pinchStartZoom * e.Scale, origin);
        e.Handled = true;
    }

    private void OnPinchEnded(object? sender, PinchEndedEventArgs e)
    {
        _pinching = false;
        _pointerInside = false;
    }

    private void OnTouchPadMagnify(object? sender, PointerDeltaEventArgs e)
    {
        ZoomAbout(Zoom * (1 + e.Delta.X), e.GetPosition(this));
        e.Handled = true;
    }

    // ---------------------------------------------------------------- drawing

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.DrawRectangle(SkyBrush, null, bounds);
        context.DrawRectangle(NebulaA, null, bounds);
        context.DrawRectangle(NebulaB, null, bounds);

        if (_fit <= 0)
            Step(0);
        if (_fit <= 0)
            return;

        var scale = Scale;
        DrawStars(context, bounds, scale);

        var hovered = FindBody(HoveredPlanet);
        var selected = FindBody(SelectedPlanet);

        foreach (var b in _bodies)
        {
            if (!ReferenceEquals(b, hovered))
                DrawOrbit(context, b, scale, false, ReferenceEquals(b, selected));
        }
        if (hovered is not null)
            DrawOrbit(context, hovered, scale, true, false);

        var sunDrawn = false;
        foreach (var b in _drawOrder)
        {
            if (!sunDrawn && b.World.Y >= 0)
            {
                DrawSun(context, bounds, scale);
                sunDrawn = true;
            }
            DrawBody(context, bounds, b, ReferenceEquals(b, hovered));
        }
        if (!sunDrawn)
            DrawSun(context, bounds, scale);
    }

    private void DrawStars(DrawingContext context, Rect bounds, double scale)
    {
        const double margin = 20;
        var fieldW = bounds.Width + 2 * margin;
        var fieldH = bounds.Height + 2 * margin;
        var count = (int)Math.Clamp(bounds.Width * bounds.Height / 4200, 110, _stars.Length);
        var shiftX = _cam.X * scale;
        var shiftY = _cam.Y * scale;

        for (var i = 0; i < count; i++)
        {
            ref readonly var s = ref _stars[i];
            var x = Wrap(s.X * fieldW - shiftX * s.Depth, fieldW) - margin;
            var y = Wrap(s.Y * fieldH - shiftY * s.Depth, fieldH) - margin;

            var twinkle = 0.5 + 0.5 * Math.Sin(_wallTime * s.Speed + s.Phase);
            var alpha = s.Alpha * (0.22 + 0.78 * twinkle * twinkle);
            var level = (int)(alpha * (StarLevels - 1) + 0.5);
            var brushes = StarBrushes[s.Tint];
            var point = new Point(x, y);

            if (s.Size > 1.3)
                context.DrawEllipse(StarHalos[s.Tint][level * HaloLevels / StarLevels], null, point, s.Size * 4.5, s.Size * 4.5);
            context.DrawEllipse(brushes[level], null, point, s.Size, s.Size);
        }
    }

    private void DrawOrbit(DrawingContext context, Body b, double scale, bool hovered, bool selected)
    {
        // The orbit is an exact ellipse in screen space, so it stays true at any zoom.
        var centre = ToScreen(b.EllipseCentre);
        using (context.PushTransform(Matrix.CreateRotation(b.EllipseAngle) * Matrix.CreateTranslation(centre.X, centre.Y)))
        {
            var rx = b.Sigma1 * scale;
            var ry = b.Sigma2 * scale;
            if (hovered)
            {
                context.DrawEllipse(null, b.OrbitGlowPen, default, rx, ry);
                context.DrawEllipse(null, b.OrbitHoverPen, default, rx, ry);
            }
            else
            {
                context.DrawEllipse(null, selected ? b.OrbitSelectedPen : OrbitPen, default, rx, ry);
            }
        }
    }

    private void DrawSun(DrawingContext context, Rect bounds, double scale)
    {
        var centre = ToScreen(default);
        var core = Math.Max(StarRadius * scale, 7);
        var glow = core * (4.6 + 0.18 * Math.Sin(_wallTime * 1.3));
        if (!bounds.Inflate(glow).Contains(centre))
            return;

        context.DrawEllipse(SunGlow, null, centre, glow, glow);
        context.DrawEllipse(SunCore, null, centre, core, core);
    }

    private void DrawBody(DrawingContext context, Rect bounds, Body b, bool hovered)
    {
        var c = b.Screen;
        var r = b.ScreenRadius;
        if (!bounds.Inflate(r * 3 + 12).Contains(c))
            return;

        context.DrawEllipse(b.Glow, null, c, r * 2, r * 2);

        var local = Matrix.CreateRotation(b.AxisTilt) * Matrix.CreateTranslation(c.X, c.Y);
        if (b.HasRings)
            DrawRings(context, b, local, r, back: true);

        context.DrawEllipse(b.Base, null, c, r, r);

        if (r > 5 && b.Features.Length > 0)
        {
            using (context.PushGeometryClip(new EllipseGeometry(new Rect(c.X - r, c.Y - r, 2 * r, 2 * r))))
            using (context.PushTransform(local))
            {
                foreach (var f in b.Features)
                {
                    if (b.IsBanded)
                        context.DrawRectangle(f.Brush, null, new Rect(-r * 1.1, (f.Y - f.Ry) * r, r * 2.2, 2 * f.Ry * r));
                    else
                        context.DrawEllipse(f.Brush, null, new Point(f.X * r, f.Y * r), f.Rx * r, f.Ry * r);
                }
            }
        }

        // One shared gradient, rotated so its lit side faces the star.
        using (context.PushTransform(Matrix.CreateRotation(b.LightAngle) * Matrix.CreateTranslation(c.X, c.Y)))
            context.DrawEllipse(Shade, null, default, r + 0.5, r + 0.5);

        if (b.HasRings)
            DrawRings(context, b, local, r, back: false);

        if (hovered)
            context.DrawEllipse(null, HoverRingPen, c, r + 5, r + 5);
    }

    private static void DrawRings(DrawingContext context, Body b, Matrix local, double r, bool back)
    {
        // The far half goes down before the planet and the near half after it.
        var reach = r * 2.4 + 2;
        var clip = back ? new Rect(-reach, -reach, 2 * reach, reach) : new Rect(-reach, 0, 2 * reach, reach);

        using (context.PushTransform(local))
        using (context.PushClip(clip))
        {
            for (var i = 0; i < RingBands.Length; i++)
            {
                var (radius, thickness) = RingBands[i];
                var pen = new ImmutablePen(b.RingBrushes[i], Math.Max(thickness * r, 0.6));
                context.DrawEllipse(null, pen, default, radius * r, radius * r * RingSquash);
            }
        }
    }

    private static readonly (double Radius, double Thickness)[] RingBands =
    [
        (1.50, 0.14), (1.74, 0.24), (1.99, 0.14), (2.19, 0.08),
    ];

    // ---------------------------------------------------------------- helpers

    private static double SolveKepler(double meanAnomaly, double eccentricity)
    {
        var m = meanAnomaly % (2 * Math.PI);
        var e = m + eccentricity * Math.Sin(m);
        for (var i = 0; i < 4; i++)
            e -= (e - eccentricity * Math.Sin(e) - m) / (1 - eccentricity * Math.Cos(e));
        return e;
    }

    private static double EaseInOutCubic(double t) =>
        t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;

    private static double Distance(Point a, Point b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static double Wrap(double value, double size)
    {
        var r = value % size;
        return r < 0 ? r + size : r;
    }

    private static uint WithAlpha(uint argb, double alpha) =>
        (argb & 0x00FFFFFF) | ((uint)Math.Clamp((int)(alpha * 255 + 0.5), 0, 255) << 24);

    private static uint Lighten(uint argb, double amount)
    {
        static uint Mix(uint channel, double t) => (uint)(channel + (255 - channel) * t);
        var r = Mix((argb >> 16) & 0xFF, amount);
        var g = Mix((argb >> 8) & 0xFF, amount);
        var b = Mix(argb & 0xFF, amount);
        return (argb & 0xFF000000) | (r << 16) | (g << 8) | b;
    }

    private static ImmutableSolidColorBrush Solid(uint argb, double opacity = 1) =>
        new(Color.FromUInt32(WithAlpha(argb, ((argb >> 24) & 0xFF) / 255.0 * opacity)));

    private static IBrush Radial(double centreX, double centreY, double radius, params (double Offset, uint Color)[] stops)
    {
        var centre = new RelativePoint(centreX, centreY, RelativeUnit.Relative);
        var brush = new RadialGradientBrush
        {
            Center = centre,
            GradientOrigin = centre,
            RadiusX = new RelativeScalar(radius, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(radius, RelativeUnit.Relative),
        };
        foreach (var (offset, color) in stops)
            brush.GradientStops.Add(new GradientStop(Color.FromUInt32(color), offset));
        return brush.ToImmutable();
    }

    private static ImmutableSolidColorBrush[][] BuildStarBrushes()
    {
        uint[] tints = [0xFFFFFFFF, 0xFFBFD6FF, 0xFFFFE2B8];
        var result = new ImmutableSolidColorBrush[tints.Length][];
        for (var t = 0; t < tints.Length; t++)
        {
            result[t] = new ImmutableSolidColorBrush[StarLevels];
            for (var level = 0; level < StarLevels; level++)
                result[t][level] = Solid(tints[t], level / (double)(StarLevels - 1));
        }
        return result;
    }

    private static IBrush[][] BuildStarHalos()
    {
        uint[] tints = [0xFFFFFFFF, 0xFFBFD6FF, 0xFFFFE2B8];
        var result = new IBrush[tints.Length][];
        for (var t = 0; t < tints.Length; t++)
        {
            result[t] = new IBrush[HaloLevels];
            for (var level = 0; level < HaloLevels; level++)
            {
                var alpha = 0.10 + 0.12 * level;
                result[t][level] = Radial(0.5, 0.5, 0.5, (0, WithAlpha(tints[t], alpha)), (1, WithAlpha(tints[t], 0)));
            }
        }
        return result;
    }

    private static StarDot[] BuildStars(int count)
    {
        var random = new Random(7);
        var stars = new StarDot[count];
        for (var i = 0; i < count; i++)
        {
            var bright = random.NextDouble() < 0.09;
            stars[i] = new StarDot(
                X: random.NextDouble(),
                Y: random.NextDouble(),
                Size: bright ? 1.4 + random.NextDouble() * 0.6 : 0.5 + random.NextDouble() * 0.7,
                Depth: 0.004 + random.NextDouble() * 0.016,
                Phase: random.NextDouble() * Math.PI * 2,
                Speed: 0.6 + random.NextDouble() * 2.4,
                Alpha: bright ? 0.85 + random.NextDouble() * 0.15 : 0.35 + random.NextDouble() * 0.5,
                Tint: random.Next(10) switch { < 6 => 0, < 8 => 1, _ => 2 });
        }
        return stars;
    }

    private static Feature[] BuildFeatures(bool banded, uint colorA, uint colorB, int seed)
    {
        var random = new Random(31 + seed * 17);
        var features = new List<Feature>();

        if (banded)
        {
            // Cloud belts across the disc, alternating dark and light.
            var y = -0.86;
            var dark = true;
            while (y < 0.9)
            {
                var half = 0.05 + random.NextDouble() * 0.07;
                features.Add(new Feature(0, y + half, 0, half,
                    Solid(dark ? colorA : colorB, 0.35 + random.NextDouble() * 0.3)));
                y += 2 * half + 0.03 + random.NextDouble() * 0.09;
                dark = !dark;
            }
        }
        else
        {
            // Continents, lava fields or cloud decks, depending on the colours.
            for (var i = 0; i < 11; i++)
            {
                var angle = random.NextDouble() * Math.PI * 2;
                var distance = Math.Sqrt(random.NextDouble()) * 0.8;
                features.Add(new Feature(
                    Math.Cos(angle) * distance,
                    Math.Sin(angle) * distance,
                    0.14 + random.NextDouble() * 0.26,
                    0.08 + random.NextDouble() * 0.14,
                    Solid(i % 3 == 2 ? colorB : colorA, 0.45 + random.NextDouble() * 0.35)));
            }
        }

        return features.ToArray();
    }

    private readonly record struct StarDot(
        double X, double Y, double Size, double Depth, double Phase, double Speed, double Alpha, int Tint);

    private readonly record struct Feature(double X, double Y, double Rx, double Ry, IBrush Brush);

    private sealed class Body
    {
        public required PlanetViewModel Vm { get; init; }

        // Orbit in its own plane: semi-axes, eccentricity, orientation and speed.
        public required double A { get; init; }
        public required double B { get; init; }
        public required double E { get; init; }
        public required double CosW { get; init; }
        public required double SinW { get; init; }
        public required double MeanMotion { get; init; }
        public required double Phase { get; init; }

        public required double DisplayRadius { get; init; }
        public required double AxisTilt { get; init; }
        public required bool HasRings { get; init; }
        public required bool IsBanded { get; init; }

        public required IBrush Base { get; init; }
        public required IBrush Glow { get; init; }
        public required ImmutablePen OrbitHoverPen { get; init; }
        public required ImmutablePen OrbitGlowPen { get; init; }
        public required ImmutablePen OrbitSelectedPen { get; init; }
        public required Feature[] Features { get; init; }
        public required ImmutableSolidColorBrush[] RingBrushes { get; init; }

        // The orbit as it appears on the tilted disc: centre, semi-axes and rotation.
        public Point EllipseCentre { get; private set; }
        public double Sigma1 { get; private set; }
        public double Sigma2 { get; private set; }
        public double EllipseAngle { get; private set; }

        public Point World { get; set; }
        public Point Screen { get; set; }
        public double ScreenRadius { get; set; }
        public double LightAngle { get; set; }

        /// <summary>
        /// Rotating and tilting an ellipse gives another ellipse. Its axes are the
        /// eigenvectors of LᵀL, where L maps the unit circle onto the orbit.
        /// </summary>
        public void UpdateEllipse(double tilt)
        {
            var l11 = A * CosW;
            var l12 = tilt * A * SinW;
            var l21 = -B * SinW;
            var l22 = tilt * B * CosW;

            var sxx = l11 * l11 + l21 * l21;
            var sxy = l11 * l12 + l21 * l22;
            var syy = l12 * l12 + l22 * l22;

            var mean = (sxx + syy) / 2;
            var spread = Math.Sqrt((sxx - syy) * (sxx - syy) / 4 + sxy * sxy);
            Sigma1 = Math.Sqrt(mean + spread);
            Sigma2 = Math.Sqrt(Math.Max(mean - spread, 0));
            EllipseAngle = 0.5 * Math.Atan2(2 * sxy, sxx - syy);

            // The star sits at a focus, so the centre is offset along the major axis.
            EllipseCentre = new Point(-A * E * CosW, -A * E * SinW * tilt);
        }
    }
}
