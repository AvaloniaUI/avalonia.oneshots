using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Atrium.Models;
using Atrium.Rendering;

namespace Atrium.Controls;

/// <summary>
/// The isometric cutaway of St Aurelia General. Floors stack with a gap so the interiors show; focusing a floor
/// lifts the floors above away, drops the ones below and enlarges the focused one; plan view tilts the camera
/// straight down. Geometry is cached per floor and camera angle, and floors far from the viewer or off screen
/// are drawn with less detail, which keeps the WebAssembly build smooth.
/// </summary>
public sealed partial class HospitalModel : Control
{
    public const double Storey = 7.6;
    const double DefaultYaw = 24;
    const double DefaultPitch = 36;

    public static readonly StyledProperty<int> FocusLevelProperty =
        AvaloniaProperty.Register<HospitalModel, int>(nameof(FocusLevel), -1);
    public static readonly StyledProperty<bool> PlanViewProperty =
        AvaloniaProperty.Register<HospitalModel, bool>(nameof(PlanView));
    public static readonly StyledProperty<Bed?> SelectedBedProperty =
        AvaloniaProperty.Register<HospitalModel, Bed?>(nameof(SelectedBed));
    public static readonly StyledProperty<Room?> SelectedRoomProperty =
        AvaloniaProperty.Register<HospitalModel, Room?>(nameof(SelectedRoom));
    public static readonly StyledProperty<Department?> HighlightDepartmentProperty =
        AvaloniaProperty.Register<HospitalModel, Department?>(nameof(HighlightDepartment));
    public static readonly StyledProperty<bool> IsInteractiveProperty =
        AvaloniaProperty.Register<HospitalModel, bool>(nameof(IsInteractive), true);
    public static readonly StyledProperty<bool> ShowLabelsProperty =
        AvaloniaProperty.Register<HospitalModel, bool>(nameof(ShowLabels), true);
    public static readonly StyledProperty<bool> AllowTransferDragProperty =
        AvaloniaProperty.Register<HospitalModel, bool>(nameof(AllowTransferDrag), true);
    public static readonly StyledProperty<Simulation?> SimulationProperty =
        AvaloniaProperty.Register<HospitalModel, Simulation?>(nameof(Simulation));

    public int FocusLevel { get => GetValue(FocusLevelProperty); set => SetValue(FocusLevelProperty, value); }
    public bool PlanView { get => GetValue(PlanViewProperty); set => SetValue(PlanViewProperty, value); }
    public Bed? SelectedBed { get => GetValue(SelectedBedProperty); set => SetValue(SelectedBedProperty, value); }
    public Room? SelectedRoom { get => GetValue(SelectedRoomProperty); set => SetValue(SelectedRoomProperty, value); }
    public Department? HighlightDepartment { get => GetValue(HighlightDepartmentProperty); set => SetValue(HighlightDepartmentProperty, value); }
    public bool IsInteractive { get => GetValue(IsInteractiveProperty); set => SetValue(IsInteractiveProperty, value); }
    public bool ShowLabels { get => GetValue(ShowLabelsProperty); set => SetValue(ShowLabelsProperty, value); }
    public bool AllowTransferDrag { get => GetValue(AllowTransferDragProperty); set => SetValue(AllowTransferDragProperty, value); }
    public Simulation? Simulation { get => GetValue(SimulationProperty); set => SetValue(SimulationProperty, value); }

    /// <summary>Beds to ring with a pulsing halo (for example candidate destinations for a transfer).</summary>
    public IReadOnlySet<Bed>? HighlightBeds { get; set; }
    /// <summary>A route to preview with a dotted path, before a transfer is confirmed.</summary>
    public (Bed From, Bed To)? PreviewRoute { get; set; }

    public event Action<Bed>? BedClicked;
    public event Action<Room>? RoomClicked;
    public event Action<int>? FloorClicked;
    public event Action? BackgroundClicked;
    /// <summary>Raised when an occupied bed is dragged onto an available one.</summary>
    public event Action<Bed, Bed>? TransferDropped;

    // ---- camera
    double _yaw = DefaultYaw, _pitch = DefaultPitch, _zoom = 6, _tYaw = DefaultYaw, _tPitch = DefaultPitch, _tZoom = 6;
    Point _look, _tLook;
    bool _autoFit = true, _fitOnce = true;
    readonly double[] _fz = new double[7], _tfz = new double[7], _fa = new double[7], _tfa = new double[7];
    long _lastFrame;
    bool _frameRequested;
    int _frameCount;
    bool _cameraMoving;

    public HospitalModel()
    {
        ClipToBounds = true;
        Focusable = true;
        for (int i = 0; i < 7; i++) { _fz[i] = _tfz[i] = i * Storey; _fa[i] = _tfa[i] = 1; }
    }

    static HospitalModel()
    {
        AffectsRender<HospitalModel>(SelectedBedProperty, SelectedRoomProperty, HighlightDepartmentProperty);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FocusLevelProperty || change.Property == PlanViewProperty)
        {
            UpdateTargets();
            _autoFit = true;
            Fit();
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (_autoFit || _fitOnce) { Fit(); if (_fitOnce) { SnapCamera(); _fitOnce = false; } }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        RequestFrame();
    }

    void RequestFrame()
    {
        if (_frameRequested) return;
        var top = TopLevel.GetTopLevel(this);
        if (top is null) return;
        _frameRequested = true;
        top.RequestAnimationFrame(OnFrame);
    }

    void OnFrame(TimeSpan time)
    {
        _frameRequested = false;
        if (TopLevel.GetTopLevel(this) is null) return;
        long now = Environment.TickCount64;
        double dt = _lastFrame == 0 ? 0.016 : Math.Clamp((now - _lastFrame) / 1000.0, 0, 0.1);
        _lastFrame = now;
        if (IsEffectivelyVisible && Bounds.Width > 1)
        {
            Step(dt);
            _frameCount++;
            // Settled views redraw at half rate; environmental animation stays smooth enough and the browser idles more.
            bool busy = _cameraMoving || _dragMode != DragMode.None || AnyBedAnimating(now);
            int every = IsInteractive ? (busy ? 1 : 2) : 3;
            if (_frameCount % every == 0) InvalidateVisual();
        }
        RequestFrame();
    }

    bool AnyBedAnimating(long now)
    {
        if (Simulation is null) return false;
        foreach (var b in Simulation.Hospital.Beds)
            if (now - b.ChangedTick < BedPainter.AnimMs) return true;
        return false;
    }

    // ------------------------------------------------------------------ camera targets

    int EffectiveFocus => FocusLevel >= 0 ? FocusLevel : PlanView ? 0 : -1;

    void UpdateTargets()
    {
        int f = EffectiveFocus;
        for (int i = 0; i < 7; i++)
        {
            if (f < 0) { _tfz[i] = i * Storey; _tfa[i] = 1; continue; }
            if (PlanView) { _tfz[i] = f * Storey; _tfa[i] = i == f ? 1 : 0; continue; }
            if (i == f) { _tfz[i] = i * Storey; _tfa[i] = 1; }
            else if (i > f) { _tfz[i] = i * Storey + 26 + (i - f) * 5; _tfa[i] = i == f + 1 ? 0.2 : 0.1; }
            else { _tfz[i] = i * Storey - 12 - (f - i) * 2; _tfa[i] = i == f - 1 ? 0.55 : 0.35; }
        }
        if (PlanView) { _tPitch = 90; _tYaw = Math.Round(_tYaw / 90) * 90; }
        else if (_tPitch > 80) { _tPitch = DefaultPitch; if (Math.Abs(_tYaw % 90) < 1) _tYaw += DefaultYaw; }
    }

    /// <summary>Fits the visible floors into the control at the target camera angle.</summary>
    void Fit()
    {
        if (Bounds.Width < 10 || Bounds.Height < 10) return;
        var pr = new Proj(_tYaw, _tPitch);
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        int f = EffectiveFocus;
        for (int i = 0; i < 7; i++)
        {
            if (f >= 0 && i != f) continue;
            foreach (var z in new[] { _tfz[i] - 0.5, _tfz[i] + 2.8 })
                foreach (var (x, y) in new[] { (0.0, 0.0), (Hospital.Width, 0.0), (0.0, Hospital.Depth), (Hospital.Width, Hospital.Depth) })
                {
                    var p = pr.P(x, y, z);
                    minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X);
                    minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y);
                }
        }
        double padX = Bounds.Width < 500 ? 16 : 48, padTop = 36, padBottom = Bounds.Width < 500 ? 40 : 56;
        double zx = (Bounds.Width - padX * 2) / Math.Max(1, maxX - minX);
        double zy = (Bounds.Height - padTop - padBottom) / Math.Max(1, maxY - minY);
        _tZoom = Math.Clamp(Math.Min(zx, zy), 1.5, 80);
        _tLook = new Point((minX + maxX) / 2, (minY + maxY) / 2 + (padBottom - padTop) / 2 / _tZoom);
    }

    void SnapCamera()
    {
        _yaw = _tYaw; _pitch = _tPitch; _zoom = _tZoom; _look = _tLook;
        Array.Copy(_tfz, _fz, 7); Array.Copy(_tfa, _fa, 7);
    }

    void Step(double dt)
    {
        double k = 1 - Math.Exp(-dt * 7.5);
        double kz = 1 - Math.Exp(-dt * 6);
        if (_autoFit) Fit();
        double dyaw = _tYaw - _yaw, dp = _tPitch - _pitch;
        _yaw += dyaw * k; _pitch += dp * k;
        _zoom *= Math.Pow(_tZoom / _zoom, kz);
        _look += (_tLook - _look) * kz;
        bool moving = Math.Abs(dyaw) > 0.05 || Math.Abs(dp) > 0.05 || Math.Abs(_tZoom / _zoom - 1) > 0.002 || ((Vector)(_tLook - _look)).Length * _zoom > 0.3;
        for (int i = 0; i < 7; i++)
        {
            double d = _tfz[i] - _fz[i];
            _fz[i] += d * kz;
            _fa[i] += (_tfa[i] - _fa[i]) * k;
            if (Math.Abs(d) > 0.02) moving = true;
        }
        if (!moving) { _yaw = _tYaw; _pitch = _tPitch; }
        _cameraMoving = moving;
    }

    // ------------------------------------------------------------------ public camera commands

    public void RotateBy(double degrees) { _tYaw += degrees; if (PlanView) _tYaw = Math.Round(_tYaw / 90) * 90; if (_autoFit) Fit(); }

    public void ZoomBy(double factor)
    {
        _tZoom = Math.Clamp(_tZoom * factor, 1.5, 90);
        _autoFit = false;
    }

    public void ResetView()
    {
        _tYaw = PlanView ? 0 : DefaultYaw;
        _tPitch = PlanView ? 90 : DefaultPitch;
        _autoFit = true;
        Fit();
    }

    /// <summary>Moves the camera to a bed (the caller sets <see cref="FocusLevel"/> first).</summary>
    public void FlyTo(Bed bed, double minZoom = 22)
    {
        UpdateTargets();
        var pr = new Proj(_tYaw, _tPitch);
        var p = pr.P(bed.Position, _tfz[bed.Floor.Level]);
        Fit();
        _tZoom = Math.Max(_tZoom * 1.9, Math.Min(minZoom, Bounds.Width / 30));
        _tLook = p;
        _autoFit = false;
    }

    public void FlyTo(Room room)
    {
        UpdateTargets();
        var pr = new Proj(_tYaw, _tPitch);
        var p = pr.P(room.Center, _tfz[room.Floor.Level]);
        Fit();
        _tZoom = Math.Max(_tZoom * 1.6, Math.Min(18, Bounds.Width / 34));
        _tLook = p;
        _autoFit = false;
    }

    // ------------------------------------------------------------------ coordinate helpers

    Proj CurrentProj => new(_yaw, _pitch);
    Point Center => new(Bounds.Width / 2, Bounds.Height / 2);

    Point ToScreen(Point unit) => new((unit.X - _look.X) * _zoom + Center.X, (unit.Y - _look.Y) * _zoom + Center.Y);
    Point ToUnit(Point screen) => new((screen.X - Center.X) / _zoom + _look.X, (screen.Y - Center.Y) / _zoom + _look.Y);

    Matrix FloorMatrix(Proj pr, double z) =>
        Matrix.CreateTranslation(-_look.X, -_look.Y - z * pr.CosP) * Matrix.CreateScale(_zoom, _zoom) * Matrix.CreateTranslation(Center.X, Center.Y);

    Point WorldToScreen(Proj pr, double x, double y, int level, double zLocal) =>
        ToScreen(pr.P(x, y, _fz[level] + zLocal));

    /// <summary>Finds what is under a screen point: the floor, room and bed, if any.</summary>
    public (int Level, Room? Room, Bed? Bed) HitTest(Point screen)
    {
        var pr = CurrentProj;
        var u = ToUnit(screen);
        for (int i = 6; i >= 0; i--)
        {
            if (_fa[i] < 0.5) continue;
            var floor = Simulation?.Hospital.Floors[i];
            if (floor is null) continue;
            var w0 = pr.Inverse(u, _fz[i]);
            if (w0.X < -0.2 || w0.Y < -0.2 || w0.X > Hospital.Width + 0.2 || w0.Y > Hospital.Depth + 0.2) continue;
            var wb = pr.Inverse(u, _fz[i] + BedArt.MattressH);
            Bed? best = null; double bestD = double.MaxValue;
            foreach (var b in floor.Beds)
            {
                Vector d = wb - b.Position;
                double along = Vector.Dot(d, b.HeadDir), across = Vector.Dot(d, new Vector(-b.HeadDir.Y, b.HeadDir.X));
                if (Math.Abs(along) < b.Length / 2 + 0.25 && Math.Abs(across) < b.Width / 2 + 0.3)
                {
                    double dd = d.Length;
                    if (dd < bestD) { bestD = dd; best = b; }
                }
            }
            var room = floor.Rooms.FirstOrDefault(r => r.Bounds.Contains(w0));
            return (i, best?.Room ?? room, best);
        }
        return (-1, null, null);
    }

    public Bed? BedAt(Point screen) => HitTest(screen).Bed;
}
