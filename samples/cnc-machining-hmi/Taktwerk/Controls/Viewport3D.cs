using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;
using Taktwerk.Scene;
using Taktwerk.Sim;

namespace Taktwerk.Controls;

/// <summary>One shared animation clock. The main view raises it once per display frame.</summary>
public static class FrameClock
{
    public static event Action<double>? Tick;
    public static double Now { get; private set; }

    public static void Raise(double seconds)
    {
        Now = seconds;
        Tick?.Invoke(seconds);
    }
}

/// <summary>View options shared between the view model and the 3D workspace.</summary>
public sealed class SceneOptions
{
    public SceneMode Mode;
    public int PathMode = 1;
    public bool Coolant = true;
    public bool Chips = true;
    public bool RemovalMap;
    public bool GhostMachine;
    public bool Enclosure = true;
    public bool StockGhost = true;
    public int LookIndex = -1;
    public int HighlightOp = -1;
    public int SelectedFeature = -1;
    public int InspectColour = 1;
}

/// <summary>
/// The interactive machining workspace. Drag to orbit, shift or right drag to pan, wheel or pinch to zoom.
/// </summary>
public sealed class Viewport3D : Control
{
    private readonly SceneRenderer _renderer;
    private readonly Dictionary<int, Point> _touches = new();
    private CameraPose _pose = CameraPose.Preset("PERSP", default);
    private CameraPose _from, _to;
    private CameraPose _resume;
    private bool _atChanger;
    private double _anim = 1, _lastClock;
    private SceneState? _state;
    private Point _last, _down;
    private bool _dragging, _panning, _moved;
    private double _pinch;

    public Machine? Machine { get; set; }
    public SceneOptions Options { get; set; } = new();

    public event Action<int>? FeaturePicked;

    public Viewport3D()
    {
        SKTypeface? face = null;
        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://Taktwerk/Assets/Fonts/IBMPlexMono-Medium.ttf"));
            face = SKTypeface.FromStream(stream);
        }
        catch (Exception)
        {
            face = null;
        }

        _renderer = new SceneRenderer(face);
        ClipToBounds = true;
        Focusable = true;
    }

    public string ViewName { get; private set; } = "PERSP";

    public void SetView(string name)
    {
        _atChanger = false;
        _from = _pose;
        _to = CameraPose.Preset(name, _pose);
        _anim = 0;
        ViewName = name == "ORTHO" ? (_to.Ortho > 0.5 ? "ORTHO" : "PERSP") : name;
    }

    /// <summary>
    /// Swings the camera over to the changer while a tool change is slow enough to watch, then back again.
    /// Any camera input from the operator cancels the excursion.
    /// </summary>
    private void FollowToolChange(Machine m)
    {
        bool watch = Options.Mode == SceneMode.Machining && (m.ManualBusy || (m.ChangePhase >= 0 && m.Playing && m.Speed <= 2));
        if (watch && !_atChanger && _touches.Count == 0)
        {
            _resume = _anim < 1 ? _to : _pose;
            _from = _pose;
            _to = new CameraPose
            {
                Yaw = 40 * Math.PI / 180, Pitch = 15 * Math.PI / 180, Zoom = 0.64, Ortho = _pose.Ortho,
                Tx = CamBuilder.AtcX - 50, Ty = CamBuilder.AtcY, Tz = CamBuilder.NoseZAtc - 85
            };
            _anim = 0;
            _atChanger = true;
        }
        else if (!watch && _atChanger)
        {
            _from = _pose;
            _to = _resume;
            _anim = 0;
            _atChanger = false;
        }
    }

    /// <summary>Captures the simulation for the next frame. Called once per display frame.</summary>
    public void Frame(double clock)
    {
        var m = Machine;
        if (m == null || m.Prog.Moves.Length == 0 || Bounds.Width < 2 || Bounds.Height < 2 || !IsEffectivelyVisible) return;
        double dt = Math.Clamp(clock - _lastClock, 0, 0.1);
        _lastClock = clock;
        FollowToolChange(m);
        if (_anim < 1)
        {
            _anim = Math.Min(1, _anim + dt / 0.65);
            double e = _anim * _anim * (3 - 2 * _anim);
            _pose = CameraPose.Lerp(_from, _to, e);
        }

        var f = m.Field;
        if (f.HasDirty)
        {
            _renderer.MarkDirty(f.DirtyI0, f.DirtyJ0, f.DirtyI1, f.DirtyJ1);
            f.ClearDirty();
        }

        var o = Options;
        var p = m.Project;
        bool inspect = o.Mode == SceneMode.Inspection;
        double extent = inspect ? Math.Max(p.SizeX, p.SizeY) * 1.3 : Math.Max(p.SizeX, p.SizeY) * 1.75 + 90;
        var pose = _pose;
        pose.Tz += inspect ? p.Floor / 2 : 34;
        var r = m.Read(m.Time, true);
        _state = new SceneState
        {
            Projector = new Projector(pose, Bounds.Width, Bounds.Height, extent),
            Mode = o.Mode,
            Project = p,
            Prog = m.Prog,
            Field = f,
            Revision = m.Revision,
            Look = o.LookIndex >= 0 ? MaterialLook.All[o.LookIndex] : p.Look,
            ToolPos = m.ToolPos,
            NoseZ = m.NoseZ,
            Tool = m.Tool,
            ChangeFrom = m.ChangeFrom,
            ChangeTo = m.ChangeTo,
            ChangePhase = m.ChangePhase,
            MoveIndex = m.MoveIndex,
            MoveFrac = m.MoveFrac,
            OpIndex = m.OpIndex,
            Rpm = m.Playing ? r.Rpm : 0,
            Cutting = m.Cutting,
            Coolant = m.Op.Coolant && m.Playing,
            Halted = m.Halted,
            PathMode = o.PathMode,
            ShowCoolant = o.Coolant,
            ShowChips = o.Chips,
            RemovalMap = o.RemovalMap,
            GhostMachine = o.GhostMachine,
            ShowEnclosure = o.Enclosure,
            ShowStockGhost = o.StockGhost,
            HighlightOp = o.HighlightOp,
            InspectColour = o.InspectColour,
            SelectedFeature = o.SelectedFeature,
            Clock = clock
        };
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var rect = new Rect(Bounds.Size);
        context.FillRectangle(Brushes.Transparent, rect);
        if (_state != null) context.Custom(new DrawOp(rect, _renderer, _state));
    }

    private sealed class DrawOp : ICustomDrawOperation
    {
        private readonly SceneRenderer _renderer;
        private readonly SceneState _state;

        public DrawOp(Rect bounds, SceneRenderer renderer, SceneState state)
        {
            Bounds = bounds;
            _renderer = renderer;
            _state = state;
        }

        public Rect Bounds { get; }
        public bool HitTest(Point p) => Bounds.Contains(p);
        public bool Equals(ICustomDrawOperation? other) => false;

        public void Dispose()
        {
        }

        public void Render(ImmediateDrawingContext context)
        {
            var feature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (feature == null) return;
            using var lease = feature.Lease();
            var canvas = lease.SkCanvas;
            canvas.Save();
            canvas.ClipRect(new SKRect(0, 0, (float)Bounds.Width, (float)Bounds.Height));
            _renderer.Render(canvas, _state);
            canvas.Restore();
        }
    }

    // ------------------------------------------------------------------ input

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var pt = e.GetCurrentPoint(this);
        _touches[e.Pointer.Id] = pt.Position;
        e.Pointer.Capture(this);
        _anim = 1;
        _atChanger = false;
        if (_touches.Count == 2)
        {
            _pinch = TouchSpread();
            _last = TouchCentre();
            _dragging = false;
            _moved = true;
            return;
        }

        _dragging = true;
        _moved = false;
        _panning = pt.Properties.IsRightButtonPressed || pt.Properties.IsMiddleButtonPressed ||
                   e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        _last = _down = pt.Position;
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);
        if (!_touches.ContainsKey(e.Pointer.Id)) return;
        _touches[e.Pointer.Id] = pos;
        if (_touches.Count >= 2)
        {
            double spread = TouchSpread();
            var centre = TouchCentre();
            if (_pinch > 1 && spread > 1) _pose.Zoom = Math.Clamp(_pose.Zoom * spread / _pinch, 0.35, 7);
            Pan(centre - _last);
            _pinch = spread;
            _last = centre;
            return;
        }

        if (!_dragging) return;
        var d = pos - _last;
        _last = pos;
        if (Math.Abs(pos.X - _down.X) + Math.Abs(pos.Y - _down.Y) > 4) _moved = true;
        if (!_moved) return;
        if (_panning)
        {
            Pan(d);
        }
        else
        {
            _pose.Yaw -= d.X * 0.0085;
            _pose.Pitch = Math.Clamp(_pose.Pitch + d.Y * 0.0085, 3 * Math.PI / 180, 89.5 * Math.PI / 180);
            ViewName = _pose.Ortho > 0.5 ? "ORTHO" : "PERSP";
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _touches.Remove(e.Pointer.Id);
        e.Pointer.Capture(null);
        if (_dragging && !_moved && _touches.Count == 0) Pick(e.GetPosition(this));
        _dragging = false;
        if (_touches.Count == 1)
        {
            foreach (var kv in _touches) _last = _down = kv.Value;
            _dragging = true;
            _moved = true;
            _panning = false;
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _touches.Remove(e.Pointer.Id);
        _dragging = false;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        _anim = 1;
        _atChanger = false;
        _pose.Zoom = Math.Clamp(_pose.Zoom * Math.Pow(1.14, e.Delta.Y), 0.35, 7);
        e.Handled = true;
    }

    private double TouchSpread()
    {
        Point a = default, b = default;
        int n = 0;
        foreach (var kv in _touches)
        {
            if (n == 0) a = kv.Value;
            else if (n == 1) b = kv.Value;
            n++;
        }

        return Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    }

    private Point TouchCentre()
    {
        double x = 0, y = 0;
        foreach (var kv in _touches)
        {
            x += kv.Value.X;
            y += kv.Value.Y;
        }

        return new Point(x / _touches.Count, y / _touches.Count);
    }

    private void Pan(Vector d)
    {
        var pr = _state?.Projector;
        if (pr == null) return;
        double s = pr.Focal / pr.Dist;
        _pose.Tx -= (d.X * pr.Rx - d.Y * pr.Ux) / s;
        _pose.Ty -= (d.X * pr.Ry - d.Y * pr.Uy) / s;
        _pose.Tz -= (d.X * pr.Rz - d.Y * pr.Uz) / s;
        _pose.Tx = Math.Clamp(_pose.Tx, -220, 220);
        _pose.Ty = Math.Clamp(_pose.Ty, -220, 220);
        _pose.Tz = Math.Clamp(_pose.Tz, -120, 220);
    }

    private void Pick(Point at)
    {
        var st = _state;
        if (st == null || st.Mode != SceneMode.Inspection) return;
        var feats = st.Project.Features;
        int best = -1;
        double bestD = 34 * 34;
        for (int i = 0; i < feats.Length; i++)
        {
            var p = st.Projector.P(SceneRenderer.FeatureAnchor(feats[i]));
            double d = (p.X - at.X) * (p.X - at.X) + (p.Y - at.Y) * (p.Y - at.Y);
            if (d < bestD)
            {
                bestD = d;
                best = i;
            }
        }

        if (best >= 0) FeaturePicked?.Invoke(best);
    }
}
