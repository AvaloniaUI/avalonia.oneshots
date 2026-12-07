using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ProcessStudio.Model;
using ProcessStudio.Rendering;
using ProcessStudio.Simulation;
using ProcessStudio.ViewModels;

namespace ProcessStudio.Controls;

/// <summary>
/// The process flow diagram: a zoomable blueprint sheet with cutaway equipment, routed pipelines,
/// instruments and floating measurements. Also hosts the editor and the thermal view.
/// </summary>
public sealed partial class FlowCanvas : Control
{
    private const double MinZoom = 0.12;
    private const double MaxZoom = 4.0;

    private MainViewModel? _vm;
    private double _zoom = 0.55;
    private double _targetZoom = 0.55;
    private Vector _pan = new(40, 40);
    private Point? _zoomAnchor;
    private Point _zoomAnchorWorld;
    private bool _hasLayout;
    private bool _autoFit = true;
    private Size _lastSize;

    // Camera flights (fit, focus, minimap).
    private bool _flying;
    private double _flyT;
    private double _flyDuration;
    private double _z0, _z1;
    private Point _c0, _c1;

    private readonly ThermalField _fieldA = new();
    private readonly ThermalField _fieldB = new();
    private double _fieldClock = -1;
    private int _fieldVersion = -1;
    private double _clock;

    // Transient feedback: pulses at points and along new routes.
    private readonly List<(Point At, double T, Color Color)> _pulses = new();
    private readonly List<(List<Point> Route, double T)> _routePulses = new();

    // Stream tracer for the selected path.
    private List<Point> _trace = new();
    private double _traceLength;
    private double _traceDistance;
    private Point _tracerHead;

    public MainViewModel? Vm
    {
        get => _vm;
        set
        {
            if (_vm != null)
            {
                _vm.ProcessChanged -= OnProcessChanged;
                _vm.SelectionChanged -= OnSelectionChanged;
                _vm.TopologyChanged -= OnTopologyChanged;
                _vm.InspectRequested -= OnInspectRequested;
            }
            _vm = value;
            if (_vm != null)
            {
                _vm.ProcessChanged += OnProcessChanged;
                _vm.SelectionChanged += OnSelectionChanged;
                _vm.TopologyChanged += OnTopologyChanged;
                _vm.InspectRequested += OnInspectRequested;
            }
            _fieldVersion = -1;
            InvalidateVisual();
        }
    }

    public FlowCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    public double Zoom => _zoom;
    public Vector Pan => _pan;
    public int Lod => _zoom < 0.42 ? 0 : _zoom < 1.15 ? 1 : 2;

    public Rect VisibleWorld => new(ToWorld(new Point(0, 0)), ToWorld(new Point(Bounds.Width, Bounds.Height)));

    public Point ToWorld(Point s) => new((s.X - _pan.X) / _zoom, (s.Y - _pan.Y) / _zoom);

    public Point ToScreen(Point w) => new(w.X * _zoom + _pan.X, w.Y * _zoom + _pan.Y);

    /// <summary>The whole drawing sheet including its frame and title strip.</summary>
    public Rect SheetFrame => _vm == null ? new Rect(0, 0, 2000, 1160) : new Rect(-40, -50, _vm.Sheet.Sheet.Width + 80, _vm.Sheet.Sheet.Height + 190);

    // ------------------------------------------------------------------ camera

    protected override Size ArrangeOverride(Size finalSize)
    {
        var usable = finalSize.Width > 10 && finalSize.Height > 10;
        var first = !_hasLayout && usable;
        var r = base.ArrangeOverride(finalSize);
        if (first)
        {
            _hasLayout = true;
            FitAll(false, finalSize);
        }
        else if (_hasLayout && usable && _lastSize != finalSize && _lastSize.Width > 10)
        {
            // While the drawing is shown whole, keep it whole when a workspace panel opens or the window resizes;
            // otherwise keep the same point of the drawing in the middle.
            if (_autoFit) FitAll(false, finalSize);
            else _pan += new Vector((finalSize.Width - _lastSize.Width) / 2, (finalSize.Height - _lastSize.Height) / 2);
        }
        if (usable) _lastSize = finalSize;
        return r;
    }

    public void FitAll(bool animate = true, Size? size = null)
    {
        var s = size ?? Bounds.Size;
        if (s.Width < 10 || s.Height < 10) return;
        var r = SheetFrame;
        var z = Math.Clamp(Math.Min((s.Width - 24) / r.Width, (s.Height - 24) / r.Height), MinZoom, MaxZoom);
        FlyTo(r.Center, z, animate, s);
        _autoFit = true;
    }

    public void FlyTo(Point worldCenter, double zoom, bool animate = true, Size? size = null)
    {
        _autoFit = false;
        var s = size ?? Bounds.Size;
        zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        if (!animate)
        {
            _flying = false;
            _zoom = _targetZoom = zoom;
            _pan = new Vector(s.Width / 2 - worldCenter.X * zoom, s.Height / 2 - worldCenter.Y * zoom);
            _zoomAnchor = null;
            InvalidateVisual();
            return;
        }
        _flying = true;
        _flyT = 0;
        _flyDuration = 0.65;
        _z0 = _zoom;
        _z1 = zoom;
        _c0 = ToWorld(new Point(s.Width / 2, s.Height / 2));
        _c1 = worldCenter;
        _zoomAnchor = null;
    }

    public void CenterOn(Point world, bool animate) => FlyTo(world, _zoom, animate);

    public void ZoomBy(double factor, Point? screenAnchor = null)
    {
        var anchor = screenAnchor ?? new Point(Bounds.Width / 2, Bounds.Height / 2);
        _flying = false;
        _autoFit = false;
        _targetZoom = Math.Clamp(_targetZoom * factor, MinZoom, MaxZoom);
        _zoomAnchor = anchor;
        _zoomAnchorWorld = ToWorld(anchor);
    }

    /// <summary>Advances camera easing, flights, stream tracing and pulses. Called every frame.</summary>
    public void Advance(double dt)
    {
        _clock += dt;
        if (_flying)
        {
            _flyT += dt / _flyDuration;
            var t = Math.Min(1, _flyT);
            var e = t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
            // Interpolate zoom geometrically so the motion feels even.
            _zoom = _targetZoom = Math.Exp(Math.Log(_z0) + (Math.Log(_z1) - Math.Log(_z0)) * e);
            var c = new Point(_c0.X + (_c1.X - _c0.X) * e, _c0.Y + (_c1.Y - _c0.Y) * e);
            _pan = new Vector(Bounds.Width / 2 - c.X * _zoom, Bounds.Height / 2 - c.Y * _zoom);
            if (t >= 1) _flying = false;
        }
        else if (_zoomAnchor is { } anchor && Math.Abs(_targetZoom - _zoom) > 1e-4)
        {
            var k = 1 - Math.Exp(-dt * 16);
            _zoom = Math.Exp(Math.Log(_zoom) + (Math.Log(_targetZoom) - Math.Log(_zoom)) * k);
            if (Math.Abs(_targetZoom - _zoom) < 1e-4) _zoom = _targetZoom;
            _pan = new Vector(anchor.X - _zoomAnchorWorld.X * _zoom, anchor.Y - _zoomAnchorWorld.Y * _zoom);
        }

        AdvanceTracer(dt);
        if (_vm is { IsFollowing: true } && _trace.Count > 1 && !_flying && _drag == DragKind.None)
        {
            var target = new Vector(Bounds.Width / 2 - _tracerHead.X * _zoom, Bounds.Height / 2 - _tracerHead.Y * _zoom);
            _pan += (target - _pan) * (1 - Math.Exp(-dt * 3.5));
        }
        ClampPan();

        for (var i = _pulses.Count - 1; i >= 0; i--)
        {
            var p = _pulses[i];
            p.T += dt;
            if (p.T > 1.1) _pulses.RemoveAt(i);
            else _pulses[i] = p;
        }
        for (var i = _routePulses.Count - 1; i >= 0; i--)
        {
            var p = _routePulses[i];
            p.T += dt;
            if (p.T > 1.2) _routePulses.RemoveAt(i);
            else _routePulses[i] = p;
        }
        _vm?.ReportZoom(_zoom, Lod);
        UpdateThermalField();
    }

    private void ClampPan()
    {
        if (Bounds.Width < 10) return;
        var r = SheetFrame;
        var margin = 80.0;
        var minX = margin - r.Right * _zoom;
        var maxX = Bounds.Width - margin - r.X * _zoom;
        var minY = margin - r.Bottom * _zoom;
        var maxY = Bounds.Height - margin - r.Y * _zoom;
        var x = Math.Clamp(_pan.X, Math.Min(minX, maxX), Math.Max(minX, maxX));
        var y = Math.Clamp(_pan.Y, Math.Min(minY, maxY), Math.Max(minY, maxY));
        if (x != _pan.X || y != _pan.Y)
        {
            _pan = new Vector(x, y);
            if (_zoomAnchor is { } a) _zoomAnchorWorld = ToWorld(a);
        }
    }

    // ------------------------------------------------------------------ view-model events

    private void OnProcessChanged()
    {
        _fieldVersion = -1;
        _fieldClock = -1;
        _trace.Clear();
        CancelInteraction();
        if (_hasLayout) FitAll(true);
    }

    private void OnTopologyChanged()
    {
        _fieldClock = -1;
        RebuildTrace();
    }

    private void OnSelectionChanged(bool fly)
    {
        RebuildTrace();
        if (!fly || _vm == null) return;
        if (_vm.SelectedNodeId >= 0 && _vm.Sheet.FindNode(_vm.SelectedNodeId) is { } n)
        {
            FlyTo(n.Center, Math.Max(_zoom, 0.9));
        }
        else if (_vm.PathPipes.Count > 0)
        {
            var pts = _vm.Sheet.Pipes.Where(p => _vm.PathPipes.Contains(p.Id)).SelectMany(p => p.Route).ToList();
            if (pts.Count > 0)
            {
                var r = new Rect(pts[0], pts[0]);
                foreach (var p in pts) r = r.Union(new Rect(p, p));
                r = r.Inflate(120);
                var z = Math.Clamp(Math.Min(Bounds.Width / r.Width, Bounds.Height / r.Height), 0.3, 1.4);
                FlyTo(r.Center, z);
            }
        }
    }

    private void OnInspectRequested(int nodeId)
    {
        if (_vm == null || _vm.Sheet.FindNode(nodeId) is not { } n) return;
        _vm.InspectionOrigin = new Rect(ToScreen(n.Bounds.TopLeft), ToScreen(n.Bounds.BottomRight));
        _vm.Inspect(nodeId);
    }

    public void RequestInspect(int nodeId) => OnInspectRequested(nodeId);

    // ------------------------------------------------------------------ tracer

    private void RebuildTrace()
    {
        _trace = new List<Point>();
        _traceLength = 0;
        if (_vm == null) return;
        var chain = _vm.SelectedChain;
        IEnumerable<int> ids = chain != null ? chain.Pipes : _vm.SelectedPipeId >= 0 ? new[] { _vm.SelectedPipeId } : Array.Empty<int>();
        foreach (var id in ids)
        {
            var p = _vm.Sheet.FindPipe(id);
            if (p == null) continue;
            foreach (var pt in p.Route)
            {
                if (_trace.Count == 0 || _trace[^1] != pt) _trace.Add(pt);
            }
        }
        _traceLength = _trace.Count > 1 ? Router.Length(_trace) : 0;
        _traceDistance = 0;
        if (_trace.Count > 0) _tracerHead = _trace[0];
    }

    private void AdvanceTracer(double dt)
    {
        if (_trace.Count < 2 || _traceLength <= 0 || _vm == null) return;
        var flow = 0.0;
        if (_vm.SelectedPipeId >= 0 && _vm.View.TryPipe(_vm.SelectedPipeId, out var ps)) flow = ps.Flow;
        var speed = 90 + Math.Min(30, flow) * 9;
        _traceDistance = (_traceDistance + dt * speed) % (_traceLength + 160);
        _tracerHead = Router.At(_trace, Math.Min(_traceDistance, _traceLength)).P;
    }

    // ------------------------------------------------------------------ thermal

    private void UpdateThermalField()
    {
        if (_vm == null || !_vm.IsThermal) return;
        var stale = _clock - _fieldClock > 0.25 || _fieldClock < 0;
        if (stale)
        {
            _fieldClock = _clock;
            _fieldA.Compute(_vm.Sheet, _vm.View);
            if (_vm.CompareView != null) _fieldB.Compute(_vm.Sheet, _vm.CompareView);
            _fieldA.Paint(_vm.Thermal, 0.5);
            if (_vm.CompareView != null) _fieldB.Paint(_vm.Thermal, 0.5);
            _fieldVersion = _vm.ThermalVersion;
        }
        else if (_fieldVersion != _vm.ThermalVersion)
        {
            _fieldVersion = _vm.ThermalVersion;
            _fieldA.Paint(_vm.Thermal, 0.5);
            if (_vm.CompareView != null) _fieldB.Paint(_vm.Thermal, 0.5);
        }
    }

    public double ProbeValue(Point world, bool compareSide, out string where)
    {
        where = "";
        if (_vm == null) return double.NaN;
        var frame = compareSide && _vm.CompareView != null ? _vm.CompareView : _vm.View;
        var field = compareSide && _vm.CompareView != null ? _fieldB : _fieldA;
        return field.Probe(_vm.Sheet, frame, world, out where);
    }

    // ------------------------------------------------------------------ rendering

    public override void Render(DrawingContext ctx)
    {
        var b = new Rect(Bounds.Size);
        ctx.DrawRectangle(Bp.Brush(Bp.Paper), null, b);
        if (_vm == null) return;

        DrawGrid(ctx, b);
        if (_vm.IsComparing && _vm.CompareView != null)
        {
            var split = Math.Clamp(_vm.CompareSplit, 0.05, 0.95) * b.Width;
            using (ctx.PushClip(new Rect(0, 0, split, b.Height))) DrawScene(ctx, _vm.View, _fieldA, false);
            using (ctx.PushClip(new Rect(split, 0, b.Width - split, b.Height))) DrawScene(ctx, _vm.CompareView, _fieldB, true);
            DrawDivider(ctx, b, split);
        }
        else
        {
            DrawScene(ctx, _vm.View, _fieldA, false);
        }
        DrawRulers(ctx, b);
        DrawScreenOverlays(ctx, b);
    }

    private PaintArgs Args(int lod) => new()
    {
        Px = 1 / _zoom, Lod = lod, Thermal = _vm!.IsThermal, Scale = _vm.Thermal, Mats = _vm.Sheet.Materials,
        Accent = _vm.Sheet.Accent, Labels = _vm.ShowLabels,
    };

    private void DrawScene(DrawingContext ctx, Frame frame, ThermalField field, bool compareSide)
    {
        var vm = _vm!;
        var lod = Lod;
        var a = Args(lod);
        using (ctx.PushTransform(Matrix.CreateScale(_zoom, _zoom) * Matrix.CreateTranslation(_pan.X, _pan.Y)))
        {
            DrawSheet(ctx, a);
            if (vm.IsThermal && field.Bitmap != null)
            {
                using (ctx.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
                {
                    var src = new Rect(0, 0, field.Cols, field.Rows);
                    var dst = new Rect(-ThermalField.Cell / 2, -ThermalField.Cell / 2, field.Cols * ThermalField.Cell, field.Rows * ThermalField.Cell);
                    ctx.DrawImage(field.Bitmap, src, dst);
                }
                if (field.Isotherms != null && lod >= 1) ctx.DrawGeometry(null, Bp.P(Bp.Ink, 0.8 / _zoom, 0.28), field.Isotherms);
            }
            if (lod >= 1 || vm.ShowLabels) DrawStages(ctx, a);
            DrawPipes(ctx, frame, a);
            if (vm.ShowInstruments && lod >= 1) DrawSignalLines(ctx, frame, a);
            DrawNodes(ctx, frame, a);
            DrawDispatch(ctx, frame, a);
            if (vm.ShowInstruments && lod >= 1) DrawInstruments(ctx, frame, a);
            if (vm.ShowMeasurements && lod >= 1) DrawCallouts(ctx, frame, a);
            DrawSelection(ctx, a);
            DrawEditOverlays(ctx, a);
            if (vm.IsThermal) DrawProbes(ctx, compareSide);
            DrawPulses(ctx);
        }
    }

    // ------------------------------------------------------------------ sheet, grid and rulers

    private void DrawGrid(DrawingContext ctx, Rect b)
    {
        var w0 = ToWorld(b.TopLeft);
        var w1 = ToWorld(b.BottomRight);
        void Lines(double step, double alpha, double width)
        {
            if (step * _zoom < 7) return;
            var pen = Bp.P(Bp.Ink, width, alpha);
            for (var x = Math.Floor(w0.X / step) * step; x <= w1.X; x += step)
            {
                var sx = Math.Round(x * _zoom + _pan.X) + 0.5;
                ctx.DrawLine(pen, new Point(sx, 0), new Point(sx, b.Height));
            }
            for (var y = Math.Floor(w0.Y / step) * step; y <= w1.Y; y += step)
            {
                var sy = Math.Round(y * _zoom + _pan.Y) + 0.5;
                ctx.DrawLine(pen, new Point(0, sy), new Point(b.Width, sy));
            }
        }
        Lines(10, 0.028, 1);
        Lines(50, 0.05, 1);
        Lines(250, 0.085, 1);
    }

    private void DrawRulers(DrawingContext ctx, Rect b)
    {
        const double band = 16;
        var bg = Bp.Brush(Bp.PaperDeep, 0.92);
        ctx.DrawRectangle(bg, null, new Rect(0, 0, b.Width, band));
        ctx.DrawRectangle(bg, null, new Rect(0, band, band, b.Height - band));
        var line = Bp.P(Bp.Ink, 1, 0.35);
        ctx.DrawLine(line, new Point(0, band - 0.5), new Point(b.Width, band - 0.5));
        ctx.DrawLine(line, new Point(band - 0.5, band), new Point(band - 0.5, b.Height));

        // Choose a tick step that gives readable spacing; world units are millimetres at 1:50.
        var steps = new[] { 10.0, 20, 50, 100, 200, 500, 1000 };
        var major = steps.FirstOrDefault(s => s * _zoom >= 70, 1000);
        var minor = major / 5;
        var tick = Bp.P(Bp.Ink, 1, 0.55);
        var w0 = ToWorld(new Point(band, band));
        var w1 = ToWorld(b.BottomRight);
        for (var x = Math.Floor(w0.X / minor) * minor; x <= w1.X; x += minor)
        {
            var sx = Math.Round(x * _zoom + _pan.X) + 0.5;
            if (sx < band) continue;
            var isMajor = Math.Abs(x / major - Math.Round(x / major)) < 1e-6;
            ctx.DrawLine(tick, new Point(sx, band - (isMajor ? 8 : 4)), new Point(sx, band));
            if (isMajor)
            {
                var t = Bp.Text(((int)Math.Round(x)).ToString(), 8.5, Bp.WithAlpha(Bp.Ink, 0.7));
                ctx.DrawText(t, new Point(sx + 3, 1));
            }
        }
        for (var y = Math.Floor(w0.Y / minor) * minor; y <= w1.Y; y += minor)
        {
            var sy = Math.Round(y * _zoom + _pan.Y) + 0.5;
            if (sy < band) continue;
            var isMajor = Math.Abs(y / major - Math.Round(y / major)) < 1e-6;
            ctx.DrawLine(tick, new Point(band - (isMajor ? 8 : 4), sy), new Point(band, sy));
            if (isMajor)
            {
                var t = Bp.Text(((int)Math.Round(y)).ToString(), 8.5, Bp.WithAlpha(Bp.Ink, 0.7));
                using (ctx.PushTransform(Matrix.CreateRotation(-Math.PI / 2) * Matrix.CreateTranslation(1, sy - 3)))
                {
                    ctx.DrawText(t, new Point(0, 0));
                }
            }
        }
        ctx.DrawRectangle(Bp.Brush(Bp.PaperDeep), null, new Rect(0, 0, band, band));
    }

    private void DrawSheet(DrawingContext ctx, in PaintArgs a)
    {
        var vm = _vm!;
        var r = SheetFrame;
        var w = vm.Sheet.Sheet.Width;
        var h = vm.Sheet.Sheet.Height;
        ctx.DrawRectangle(null, Bp.P(Bp.Ink, Math.Max(2.2, 1.2 / _zoom), 0.85), r);
        var inner = r.Deflate(18);
        ctx.DrawRectangle(null, Bp.P(Bp.Ink, Math.Max(0.9, 0.8 / _zoom), 0.7), inner);

        // Zone references along the border.
        var zoneText = Bp.WithAlpha(Bp.Ink, 0.6);
        var tickPen = Bp.P(Bp.Ink, Math.Max(0.8, 0.8 / _zoom), 0.6);
        for (var i = 0; i <= 10; i++)
        {
            var x = inner.X + inner.Width * i / 10;
            ctx.DrawLine(tickPen, new Point(x, r.Y), new Point(x, inner.Y));
            ctx.DrawLine(tickPen, new Point(x, inner.Bottom), new Point(x, r.Bottom));
            if (i < 10)
            {
                var t = Bp.Text((i + 1).ToString(), 10, zoneText, FontKind.SansMedium);
                var cx = x + inner.Width / 20 - t.Width / 2;
                ctx.DrawText(t, new Point(cx, r.Y + 9 - t.Height / 2));
                ctx.DrawText(t, new Point(cx, inner.Bottom + 9 - t.Height / 2));
            }
        }
        for (var i = 0; i <= 6; i++)
        {
            var y = inner.Y + inner.Height * i / 6;
            ctx.DrawLine(tickPen, new Point(r.X, y), new Point(inner.X, y));
            ctx.DrawLine(tickPen, new Point(inner.Right, y), new Point(r.Right, y));
            if (i < 6)
            {
                var t = Bp.Text(((char)('A' + i)).ToString(), 10, zoneText, FontKind.SansMedium);
                var cy = y + inner.Height / 12 - t.Height / 2;
                ctx.DrawText(t, new Point(r.X + 9 - t.Width / 2, cy));
                ctx.DrawText(t, new Point(inner.Right + 9 - t.Width / 2, cy));
            }
        }

        // Title strip along the foot of the sheet.
        var strip = new Rect(inner.X, h + 28, inner.Width, inner.Bottom - (h + 28));
        var pen = Bp.P(Bp.Ink, Math.Max(1, 0.8 / _zoom), 0.8);
        ctx.DrawRectangle(Bp.Brush(Bp.PaperDeep, 0.35), pen, strip);
        double[] cols = { 0, 0.30, 0.56, 0.70, 0.84, 1 };
        for (var i = 1; i < cols.Length - 1; i++)
        {
            var x = strip.X + strip.Width * cols[i];
            ctx.DrawLine(pen, new Point(x, strip.Y), new Point(x, strip.Bottom));
        }
        var mid = strip.Y + strip.Height * 0.42;
        ctx.DrawLine(Bp.P(Bp.Ink, Math.Max(0.6, 0.6 / _zoom), 0.4), new Point(strip.X + strip.Width * cols[1], mid), new Point(strip.Right, mid));

        void Cell(int c, string label, string value, double size, FontKind kind, Color? col = null)
        {
            var x = strip.X + strip.Width * cols[c] + 12;
            ctx.DrawText(Bp.Text(label, 7, Bp.WithAlpha(Bp.Ink, 0.55), FontKind.Mono), new Point(x, strip.Y + 8));
            ctx.DrawText(Bp.Text(value, size, col ?? Bp.Ink, kind), new Point(x, strip.Y + 20));
        }
        // Maker mark.
        var mx = strip.X + 14;
        ctx.DrawText(Bp.Text("NORDVIK HALLÉ", 22, Bp.Ink, FontKind.SansSemi), new Point(mx, strip.Y + 14));
        ctx.DrawText(Bp.Text("INSTRUMENTATION ATELIER · PROCESS STUDIO", 8.5, Bp.WithAlpha(Bp.Ink, 0.7), FontKind.SansMedium), new Point(mx, strip.Y + 46));
        ctx.DrawText(Bp.Text("ILLUSTRATIVE SIMULATION · NOT FOR CONSTRUCTION", 7.5, Bp.WithAlpha(Bp.Violet, 0.95), FontKind.Mono), new Point(mx, strip.Y + 66));
        Cell(1, "DRAWING TITLE", vm.Sheet.Title.ToUpperInvariant(), 15, FontKind.SansSemi);
        Cell(2, "DRAWING NO.", vm.Sheet.Drawing, 15, FontKind.MonoMedium, vm.Sheet.Accent);
        Cell(3, "SCALE · SHEET", "1:50 · 1/1", 13, FontKind.Mono);
        Cell(4, "REVISION", "C · 2026-12", 13, FontKind.Mono);
        var lower = strip.Y + strip.Height * 0.42 + 8;
        var note = Bp.Text(Wrap(vm.Sheet.Description, 120), 8, Bp.WithAlpha(Bp.Ink, 0.72), FontKind.Mono);
        ctx.DrawText(note, new Point(strip.X + strip.Width * cols[1] + 12, lower));
        _ = w;
    }

    private static string Wrap(string s, int width)
    {
        var words = s.Split(' ');
        var lines = new List<string>();
        var line = "";
        foreach (var word in words)
        {
            if (line.Length + word.Length + 1 > width)
            {
                lines.Add(line);
                line = word;
            }
            else line = line.Length == 0 ? word : line + " " + word;
        }
        if (line.Length > 0) lines.Add(line);
        return string.Join("\n", lines.Take(3));
    }

    private void DrawStages(DrawingContext ctx, in PaintArgs a)
    {
        var vm = _vm!;
        var groups = vm.Sheet.Nodes.GroupBy(n => n.Stage);
        var violet = Bp.Violet;
        foreach (var g in groups)
        {
            var r = g.First().Bounds;
            foreach (var n in g) r = r.Union(n.Bounds);
            r = r.Inflate(new Thickness(22, 44, 22, 40));
            if (a.Lod >= 1)
            {
                ctx.DrawRectangle(null, Bp.P(violet, Math.Max(0.9, 0.8 / _zoom), 0.45, PenLineCap.Flat, 3), r);
                var t = Bp.Text(g.Key.ToUpperInvariant(), 9, Bp.WithAlpha(violet, 0.95), FontKind.SansSemi);
                ctx.DrawRectangle(Bp.Brush(Bp.Paper, 0.9), null, new Rect(r.X + 8, r.Y - t.Height / 2, t.Width + 8, t.Height));
                ctx.DrawText(t, new Point(r.X + 12, r.Y - t.Height / 2));
            }
            else
            {
                ctx.DrawRectangle(Bp.Brush(violet, 0.05), Bp.P(violet, 1.2 / _zoom, 0.5), r);
                // Overview labels sit inside their section and shrink to fit it, so neighbouring sections never collide.
                var t = Bp.Text(g.Key.ToUpperInvariant(), 30, Bp.WithAlpha(violet, 0.95), FontKind.SansSemi);
                if (t.Width > r.Width - 20)
                {
                    t = Bp.Text(g.Key.ToUpperInvariant(), Math.Max(11, 30 * (r.Width - 20) / t.Width), Bp.WithAlpha(violet, 0.95), FontKind.SansSemi);
                }
                // A paper backing keeps the label legible where a motor or nozzle rises into the band.
                ctx.DrawRectangle(Bp.Brush(Bp.Paper, 0.88), null, new Rect(r.X + 6, r.Y + 5, t.Width + 8, t.Height + 2));
                ctx.DrawText(t, new Point(r.X + 10, r.Y + 6));
            }
        }
    }

    // ------------------------------------------------------------------ pipes

    private Color StreamColor(in PipeState ps)
    {
        if (ps.R + ps.G + ps.B < 1) return Bp.WithAlpha(Bp.Ink, 0.5);
        return Bp.Rgb(ps.R, ps.G, ps.B);
    }

    private void DrawPipes(DrawingContext ctx, Frame frame, in PaintArgs a)
    {
        var vm = _vm!;
        var hasPath = vm.PathPipes.Count > 0;
        var px = 1 / _zoom;
        foreach (var p in vm.Sheet.Pipes)
        {
            if (p.Route.Count < 2) continue;
            frame.TryPipe(p.Id, out var ps);
            var inPath = vm.PathPipes.Contains(p.Id);
            var dim = hasPath && !inPath;
            var geo = RouteGeometry(p.Route);
            var flowing = ps.Flow > 0.05;

            if (inPath)
            {
                ctx.DrawGeometry(null, Bp.P(vm.Sheet.Accent, 14, 0.16, PenLineCap.Round), geo);
                ctx.DrawGeometry(null, Bp.P(vm.Sheet.Accent, 9, 0.24, PenLineCap.Round), geo);
            }
            var opacity = dim ? 0.32 : 1.0;
            using (ctx.PushOpacity(opacity))
            {
                // Double-line pipe wall with the stream colour inside.
                ctx.DrawGeometry(null, Bp.P(Bp.Ink, Math.Max(6.4, 2.6 * px), 0.9), geo);
                ctx.DrawGeometry(null, Bp.P(Bp.Paper, Math.Max(4.4, 1.2 * px)), geo);
                if (a.Thermal) DrawThermalPipe(ctx, p, ps);
                else
                {
                    var col = StreamColor(ps);
                    ctx.DrawGeometry(null, Bp.P(col, Math.Max(3.4, 1 * px), flowing ? 0.95 : 0.35), geo);
                }
                if (vm.ShowFlows && flowing && a.Lod >= 1)
                {
                    var dash = new Pen(Bp.Brush(Colors.White, 0.55), Math.Max(1.4, 0.8 * px), new DashStyle(new double[] { 3, 5 }, -ps.Phase * 3.2));
                    ctx.DrawGeometry(null, dash, geo);
                    DrawChevrons(ctx, p.Route, ps, a);
                }
                DrawArrowHead(ctx, p.Route, a.Thermal ? Bp.Ink : StreamColor(ps));
                if (a.Lod >= 2 && vm.ShowLabels) DrawLineNumber(ctx, p, ps);
            }
        }
    }

    private readonly Dictionary<int, (int Hash, Geometry Geo)> _routeCache = new();

    private Geometry RouteGeometry(List<Point> route)
    {
        var hash = route.Count;
        foreach (var pt in route) hash = HashCode.Combine(hash, pt.X, pt.Y);
        var key = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(route);
        if (_routeCache.TryGetValue(key, out var c) && c.Hash == hash) return c.Geo;
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(route[0], false);
            for (var i = 1; i < route.Count; i++) s.LineTo(route[i]);
            s.EndFigure(false);
        }
        if (_routeCache.Count > 400) _routeCache.Clear();
        _routeCache[key] = (hash, g);
        return g;
    }

    private void DrawThermalPipe(DrawingContext ctx, Pipe p, in PipeState ps)
    {
        var scale = _vm!.Thermal;
        var len = Router.Length(p.Route);
        var acc = 0.0;
        for (var i = 0; i + 1 < p.Route.Count; i++)
        {
            var a = p.Route[i];
            var b = p.Route[i + 1];
            var seg = ((Vector)(b - a)).Length;
            if (seg <= 0) continue;
            var t0 = ps.Temp + (ps.TempEnd - ps.Temp) * (len <= 0 ? 0 : acc / len);
            acc += seg;
            var t1 = ps.Temp + (ps.TempEnd - ps.Temp) * (len <= 0 ? 0 : acc / len);
            var brush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(a, RelativeUnit.Absolute),
                EndPoint = new RelativePoint(b, RelativeUnit.Absolute),
                GradientStops = new GradientStops { new GradientStop(scale.Color(t0), 0), new GradientStop(scale.Color(t1), 1) },
            };
            ctx.DrawLine(new Pen(brush, 4.2, lineCap: PenLineCap.Square), a, b);
        }
    }

    private void DrawChevrons(DrawingContext ctx, List<Point> route, in PipeState ps, in PaintArgs a)
    {
        var len = Router.Length(route);
        if (len < 30) return;
        const double spacing = 64;
        var offset = (ps.Phase * 3.2) % spacing;
        var pen = Bp.P(Colors.White, Math.Max(1.4, 1 / _zoom), 0.9, PenLineCap.Round);
        for (var d = offset + 16; d < len - 14; d += spacing)
        {
            var (pt, dir) = Router.At(route, d);
            var n = new Vector(-dir.Y, dir.X);
            var tip = pt + dir * 3.5;
            ctx.DrawLine(pen, tip, tip - dir * 5 + n * 3.6);
            ctx.DrawLine(pen, tip, tip - dir * 5 - n * 3.6);
        }
    }

    private void DrawArrowHead(DrawingContext ctx, List<Point> route, Color color)
    {
        var end = route[^1];
        var prev = route[^2];
        Vector d = end - prev;
        var len = d.Length;
        if (len < 0.1) return;
        d /= len;
        var n = new Vector(-d.Y, d.X);
        var tip = end - d * 1;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(tip, true);
            c.LineTo(tip - d * 11 + n * 5);
            c.LineTo(tip - d * 11 - n * 5);
            c.EndFigure(true);
        }
        ctx.DrawGeometry(Bp.Brush(Bp.Ink), Bp.P(Bp.Paper, 0.8), g);
        _ = color;
    }

    private void DrawLineNumber(DrawingContext ctx, Pipe p, in PipeState ps)
    {
        // Label the longest horizontal run.
        var best = -1;
        var bestLen = 0.0;
        for (var i = 0; i + 1 < p.Route.Count; i++)
        {
            var a = p.Route[i];
            var b = p.Route[i + 1];
            if (Math.Abs(a.Y - b.Y) > 0.5) continue;
            var l = Math.Abs(b.X - a.X);
            if (l > bestLen)
            {
                bestLen = l;
                best = i;
            }
        }
        if (best < 0 || bestLen < 70) return;
        var m = new Point((p.Route[best].X + p.Route[best + 1].X) / 2, p.Route[best].Y);
        var t = Bp.Text(p.LineNo, 6.5, Bp.WithAlpha(Bp.Ink, 0.8));
        ctx.DrawText(t, new Point(m.X - t.Width / 2, m.Y - 6 - t.Height));
        var f = Bp.Text($"{ps.Flow:0.0} m³/h · {ps.Temp:0.0} °C", 6, Bp.WithAlpha(Bp.Turquoise, 0.95));
        ctx.DrawText(f, new Point(m.X - f.Width / 2, m.Y + 5.5));
    }

    // ------------------------------------------------------------------ equipment

    private void DrawNodes(DrawingContext ctx, Frame frame, in PaintArgs a)
    {
        var vm = _vm!;
        var hasPath = vm.PathPipes.Count > 0;
        var visible = VisibleWorld.Inflate(80);
        foreach (var n in vm.Sheet.Nodes)
        {
            if (!visible.Intersects(n.Bounds)) continue;
            if (!frame.TryNode(n.Id, out var s)) continue;
            var dim = hasPath && !vm.PathNodes.Contains(n.Id);
            if (_drag == DragKind.MoveNode && _dragNode == n && _movedSinceDown)
            {
                // A soft shadow under equipment being moved.
                ctx.DrawRectangle(Bp.Brush(Bp.PaperDeep, 0.55), null, n.Bounds.Translate(new Vector(6, 8)));
            }
            if (dim)
            {
                using (ctx.PushOpacity(0.38)) Painter.DrawNode(ctx, n, s, a);
            }
            else Painter.DrawNode(ctx, n, s, a);
        }
    }

    private void DrawDispatch(DrawingContext ctx, Frame frame, in PaintArgs a)
    {
        if (a.Lod < 1) return;
        var vm = _vm!;
        foreach (var n in vm.Sheet.Nodes)
        {
            if (n.Type != EqType.Storage || vm.Sheet.Pipes.Any(p => p.From == n.Id)) continue;
            if (!frame.TryNode(n.Id, out var s)) continue;
            var start = new Point(n.X + 140, n.Y + 160);
            var end = start + new Vector(40, 0);
            var pen = Bp.P(Bp.Ink, Math.Max(1.1, 1 / _zoom));
            var active = s.Dispatch > 0 && s.QOut > 0.05;
            ctx.DrawLine(Bp.P(active ? Painter.LiquidColor(s) : Bp.WithAlpha(Bp.Ink, 0.4), 3), start, end);
            if (active && vm.ShowFlows)
            {
                ctx.DrawLine(new Pen(Bp.Brush(Colors.White, 0.7), 1.2, new DashStyle(new double[] { 2, 4 }, -s.Phase2 * 6)), start, end);
            }
            var con = new StreamGeometry();
            using (var c = con.Open())
            {
                c.BeginFigure(end + new Vector(0, -8), true);
                c.LineTo(end + new Vector(46, -8));
                c.LineTo(end + new Vector(56, 0));
                c.LineTo(end + new Vector(46, 8));
                c.LineTo(end + new Vector(0, 8));
                c.EndFigure(true);
            }
            ctx.DrawGeometry(Bp.Brush(Bp.Paper), pen, con);
            var t = Bp.Text("DISPATCH", 6, active ? Bp.Turquoise : Bp.Ink, FontKind.MonoMedium);
            ctx.DrawText(t, end + new Vector(4, -t.Height / 2));
        }
    }

    // ------------------------------------------------------------------ instruments

    private Point InstPoint(Instrument i, Node n) => new(n.X + i.Dx, n.Y + i.Dy);

    private void DrawSignalLines(DrawingContext ctx, Frame frame, in PaintArgs a)
    {
        var vm = _vm!;
        foreach (var i in vm.Sheet.Instruments)
        {
            var n = vm.Sheet.FindNode(i.NodeId);
            if (n == null) continue;
            frame.TryInst(i.Id, out var st);
            var lost = st.Lost || double.IsNaN(st.Value);
            var c = InstPoint(i, n);
            var target = ClosestOnRect(n.Bounds.Deflate(4), c);
            var pen = Bp.P(lost ? Bp.Coral : Bp.Violet, Math.Max(0.9, 0.8 / _zoom), lost ? 0.9 : 0.75, PenLineCap.Flat, 2);
            ctx.DrawLine(pen, c, target);
            ctx.DrawEllipse(Bp.Brush(lost ? Bp.Coral : Bp.Violet), null, target, 1.6, 1.6);
            if (lost)
            {
                var m = new Point((c.X + target.X) / 2, (c.Y + target.Y) / 2);
                var xp = Bp.P(Bp.Coral, 1.2);
                ctx.DrawLine(xp, m + new Vector(-3, -3), m + new Vector(3, 3));
                ctx.DrawLine(xp, m + new Vector(-3, 3), m + new Vector(3, -3));
            }
        }
    }

    private static Point ClosestOnRect(Rect r, Point p) => new(Math.Clamp(p.X, r.X, r.Right), Math.Clamp(p.Y, r.Y, r.Bottom));

    private void DrawInstruments(DrawingContext ctx, Frame frame, in PaintArgs a)
    {
        var vm = _vm!;
        var blink = Math.Sin(_clock * 6) > 0;
        foreach (var i in vm.Sheet.Instruments)
        {
            var n = vm.Sheet.FindNode(i.NodeId);
            if (n == null) continue;
            frame.TryInst(i.Id, out var st);
            var lost = st.Lost || double.IsNaN(st.Value);
            var c = InstPoint(i, n);
            var selected = vm.SelectedInstId == i.Id;
            var ring = lost ? Bp.Coral : selected ? vm.Sheet.Accent : Bp.Ink;
            if (selected) ctx.DrawEllipse(Bp.Brush(vm.Sheet.Accent, 0.18), null, c, 19, 19);
            ctx.DrawEllipse(Bp.Brush(Bp.Paper), Bp.P(ring, selected ? 1.8 : 1.2), c, 13, 13);
            ctx.DrawLine(Bp.P(ring, 0.8, 0.8), c + new Vector(-13, 0), c + new Vector(13, 0));
            var parts = i.Tag.Split('-');
            var k = Bp.Text(parts[0], 7.5, Bp.Ink, FontKind.SansSemi);
            ctx.DrawText(k, new Point(c.X - k.Width / 2, c.Y - 1 - k.Height));
            if (parts.Length > 1)
            {
                var num = Bp.Text(parts[1], 6.5, Bp.WithAlpha(Bp.Ink, 0.85), FontKind.Mono);
                ctx.DrawText(num, new Point(c.X - num.Width / 2, c.Y + 1));
            }
            if (vm.ShowMeasurements)
            {
                var text = lost ? "BAD PV" : $"{FormatInst(i.Kind, st.Value)} {Instrument.Unit(i.Kind)}";
                var col = lost ? (blink ? Bp.Coral : Bp.WithAlpha(Bp.Coral, 0.35)) : Bp.Turquoise;
                var t = Bp.Text(text, 7, col, FontKind.MonoMedium);
                var box = new Rect(c.X + 16, c.Y - t.Height / 2 - 2, t.Width + 8, t.Height + 4);
                ctx.DrawRectangle(Bp.Brush(Bp.PaperDeep, 0.85), Bp.P(col, 0.6, 0.7), box);
                ctx.DrawText(t, new Point(box.X + 4, box.Y + 2));
            }
        }
    }

    public static string FormatInst(InstKind k, double v) => double.IsNaN(v) ? "—" : k switch
    {
        InstKind.PT => v.ToString("0"),
        InstKind.LT => v.ToString("0.00"),
        _ => v.ToString("0.0"),
    };

    // ------------------------------------------------------------------ callouts

    private static int CalloutRows(Node n) => n.Type switch
    {
        EqType.Valve => 0,
        EqType.Pump => 3,
        EqType.Exchanger => 3,
        _ => 4,
    };

    private double Drift(Node n) => Math.Sin(_clock * 0.7 + n.Id * 1.7) * 1.6;

    public Rect CalloutRect(Node n)
    {
        var rows = CalloutRows(n);
        return new Rect(n.X + n.AnnDx, n.Y + n.AnnDy + Drift(n), 104, rows * 11 + 20);
    }

    private void DrawCallouts(DrawingContext ctx, Frame frame, in PaintArgs a)
    {
        var vm = _vm!;
        var hasPath = vm.PathPipes.Count > 0;
        foreach (var n in vm.Sheet.Nodes)
        {
            var rows = CalloutRows(n);
            if (rows == 0 || !frame.TryNode(n.Id, out var s)) continue;
            var dim = hasPath && !vm.PathNodes.Contains(n.Id);
            var r = CalloutRect(n);
            using (ctx.PushOpacity(dim ? 0.35 : 1))
            {
                // Leader line with a knee, from the equipment to the nearest side of the box.
                var anchor = ClosestOnRect(n.Bounds.Deflate(10), r.Center);
                var knee = r.Center.X < anchor.X ? new Point(r.Right, r.Y + 10) : new Point(r.X, r.Y + 10);
                if (r.Bottom < n.Y) knee = new Point(Math.Clamp(anchor.X, r.X + 8, r.Right - 8), r.Bottom);
                else if (r.Y > n.Bounds.Bottom) knee = new Point(Math.Clamp(anchor.X, r.X + 8, r.Right - 8), r.Y);
                var lp = Bp.P(Bp.Ink, Math.Max(0.8, 0.8 / _zoom), 0.75);
                ctx.DrawLine(lp, anchor, knee);
                ctx.DrawEllipse(Bp.Brush(Bp.Ink), null, anchor, 2, 2);

                ctx.DrawRectangle(Bp.Brush(Bp.PaperDeep, 0.86), Bp.P(Bp.Ink, Math.Max(0.7, 0.7 / _zoom), 0.7), r);
                ctx.DrawLine(Bp.P(vm.Sheet.Accent, 1.6), r.TopLeft, r.TopRight);
                var head = Bp.Text(n.Tag, 7, Bp.WithAlpha(Bp.Ink, 0.9), FontKind.SansSemi);
                ctx.DrawText(head, new Point(r.X + 6, r.Y + 3));
                var y = r.Y + 15;
                void Row(string key, string value, string unit, Color col)
                {
                    ctx.DrawText(Bp.Text(key, 7, Bp.WithAlpha(Bp.Violet, 1), FontKind.MonoMedium), new Point(r.X + 6, y));
                    var v = Bp.Text(value, 7.5, col, FontKind.MonoMedium);
                    var u = Bp.Text(unit, 6.5, Bp.WithAlpha(Bp.Ink, 0.6), FontKind.Mono);
                    ctx.DrawText(u, new Point(r.Right - 6 - u.Width, y + 0.8));
                    ctx.DrawText(v, new Point(r.Right - 10 - u.Width - v.Width, y));
                    y += 11;
                }
                var tc = a.Thermal ? a.Scale.Color(n.Info.IsVessel ? s.Temp : s.TOut) : Bp.Ink;
                switch (n.Type)
                {
                    case EqType.Pump:
                        Row("P", s.Pressure.ToString("0"), "kPa", Bp.Ink);
                        Row("F", s.QOut.ToString("0.0"), "m³/h", Bp.Ink);
                        Row("T", s.TOut.ToString("0.0"), "°C", tc);
                        break;
                    case EqType.Exchanger:
                        Row("TI", s.TIn.ToString("0.0"), "°C", a.Thermal ? a.Scale.Color(s.TIn) : Bp.Ink);
                        Row("TO", s.TOut.ToString("0.0"), "°C", tc);
                        Row("F", s.QOut.ToString("0.0"), "m³/h", Bp.Ink);
                        break;
                    default:
                        Row("T", s.Temp.ToString("0.0"), "°C", tc);
                        Row("P", s.Pressure.ToString("0"), "kPa", Bp.Ink);
                        Row("F", (n.Type == EqType.Feed ? s.Supply : s.QOut).ToString("0.0"), "m³/h", Bp.Ink);
                        Row("V", s.Volume.ToString("0.00"), "m³", Bp.Ink);
                        break;
                }
            }
        }
    }

    // ------------------------------------------------------------------ selection, tracer and probes

    private void DrawSelection(DrawingContext ctx, in PaintArgs a)
    {
        var vm = _vm!;
        var accent = vm.Sheet.Accent;
        if (vm.SelectedNodeId >= 0 && vm.Sheet.FindNode(vm.SelectedNodeId) is { } n)
        {
            var r = n.Bounds.Inflate(10);
            var len = Math.Min(18, Math.Min(r.Width, r.Height) / 3);
            var pen = Bp.P(accent, Math.Max(1.6, 1.4 / _zoom));
            void Corner(Point p, double dx, double dy)
            {
                ctx.DrawLine(pen, p, p + new Vector(dx * len, 0));
                ctx.DrawLine(pen, p, p + new Vector(0, dy * len));
            }
            Corner(r.TopLeft, 1, 1);
            Corner(r.TopRight, -1, 1);
            Corner(r.BottomLeft, 1, -1);
            Corner(r.BottomRight, -1, -1);
            if (a.Lod >= 1)
            {
                // Dimension line under the selection.
                var y = r.Bottom + 34;
                var dp = Bp.P(accent, Math.Max(0.8, 0.7 / _zoom), 0.8);
                ctx.DrawLine(dp, new Point(n.X, y), new Point(n.X + n.W, y));
                ctx.DrawLine(dp, new Point(n.X, y - 4), new Point(n.X, y + 4));
                ctx.DrawLine(dp, new Point(n.X + n.W, y - 4), new Point(n.X + n.W, y + 4));
                var t = Bp.Text($"{n.W * 18:0}", 6.5, accent, FontKind.Mono);
                ctx.DrawRectangle(Bp.Brush(Bp.Paper), null, new Rect(n.X + n.W / 2 - t.Width / 2 - 2, y - t.Height / 2, t.Width + 4, t.Height));
                ctx.DrawText(t, new Point(n.X + n.W / 2 - t.Width / 2, y - t.Height / 2));
            }
        }
        if (_trace.Count > 1 && _traceLength > 0)
        {
            // Bright tracers running along the selected stream.
            for (var k = 0; k < 4; k++)
            {
                var d = _traceDistance - k * 46;
                if (d < 0 || d > _traceLength) continue;
                var p = Router.At(_trace, d).P;
                var fade = 1 - k * 0.22;
                ctx.DrawEllipse(Bp.Brush(accent, 0.22 * fade), null, p, 11, 11);
                ctx.DrawEllipse(Bp.Brush(Colors.White, 0.95 * fade), Bp.P(accent, 1.4), p, 4, 4);
            }
        }
    }

    private void DrawProbes(DrawingContext ctx, bool compareSide)
    {
        var vm = _vm!;
        foreach (var probe in vm.Probes)
        {
            var p = probe.At;
            var value = ProbeValue(p, compareSide, out var where);
            var col = vm.Thermal.Color(value);
            var pen = Bp.P(Bp.Ink, 1.2);
            ctx.DrawEllipse(Bp.Brush(col), pen, p, 6, 6);
            ctx.DrawLine(pen, p + new Vector(-12, 0), p + new Vector(-7, 0));
            ctx.DrawLine(pen, p + new Vector(7, 0), p + new Vector(12, 0));
            ctx.DrawLine(pen, p + new Vector(0, -12), p + new Vector(0, -7));
            ctx.DrawLine(pen, p + new Vector(0, 7), p + new Vector(0, 12));
            var lead = p + new Vector(22, -26);
            ctx.DrawLine(Bp.P(Bp.Ink, 0.8, 0.8), p + new Vector(5, -5), lead);
            var title = Bp.Text($"P{probe.Number} · {where}", 7, Bp.WithAlpha(Bp.Ink, 0.75), FontKind.Mono);
            var text = $"{value:0.0} °C";
            if (vm.IsComparing && vm.CompareView != null)
            {
                var other = ProbeValue(p, !compareSide, out _);
                var delta = compareSide ? value - other : value - other;
                text += $"  DIFF {(delta >= 0 ? "+" : "−")}{Math.Abs(delta):0.0}";
            }
            var val = Bp.Text(text, 10, Bp.Ink, FontKind.MonoMedium);
            var box = new Rect(lead.X, lead.Y - val.Height - title.Height - 4, Math.Max(val.Width, title.Width) + 12, val.Height + title.Height + 6);
            ctx.DrawRectangle(Bp.Brush(Bp.PaperDeep, 0.9), Bp.P(Bp.Ink, 0.7, 0.7), box);
            ctx.DrawRectangle(Bp.Brush(col), null, new Rect(box.X, box.Y, 3, box.Height));
            ctx.DrawText(title, new Point(box.X + 7, box.Y + 2));
            ctx.DrawText(val, new Point(box.X + 7, box.Y + 2 + title.Height));
        }
    }

    private void DrawPulses(DrawingContext ctx)
    {
        foreach (var (at, t, color) in _pulses)
        {
            var k = Math.Min(1, t / 1.1);
            ctx.DrawEllipse(null, Bp.P(color, 2.2 * (1 - k) + 0.4, 1 - k), at, 6 + k * 28, 6 + k * 28);
        }
        foreach (var (route, t) in _routePulses)
        {
            if (route.Count < 2) continue;
            var len = Router.Length(route);
            var k = Math.Min(1, t / 0.9);
            var p = Router.At(route, len * k).P;
            ctx.DrawEllipse(Bp.Brush(_vm!.Sheet.Accent, 0.3), null, p, 14, 14);
            ctx.DrawEllipse(Bp.Brush(Colors.White), null, p, 4.5, 4.5);
            if (t > 0.9)
            {
                var f = Math.Min(1, (t - 0.9) / 0.3);
                ctx.DrawEllipse(null, Bp.P(_vm.Sheet.Accent, 2 * (1 - f) + 0.3, 1 - f), route[^1], 6 + f * 24, 6 + f * 24);
            }
        }
    }

    // ------------------------------------------------------------------ screen overlays

    private void DrawDivider(DrawingContext ctx, Rect b, double x)
    {
        var vm = _vm!;
        ctx.DrawLine(Bp.P(Bp.Ink, 2), new Point(x, 0), new Point(x, b.Height));
        ctx.DrawLine(Bp.P(Bp.PaperDeep, 6, 0.4), new Point(x + 4, 0), new Point(x + 4, b.Height));
        var c = new Point(x, b.Height / 2);
        ctx.DrawEllipse(Bp.Brush(Bp.PaperDeep), Bp.P(Bp.Ink, 1.6), c, 17, 17);
        var pen = Bp.P(Bp.Ink, 1.6, 1, PenLineCap.Round);
        ctx.DrawLine(pen, c + new Vector(-4, -5), c + new Vector(-9, 0));
        ctx.DrawLine(pen, c + new Vector(-9, 0), c + new Vector(-4, 5));
        ctx.DrawLine(pen, c + new Vector(4, -5), c + new Vector(9, 0));
        ctx.DrawLine(pen, c + new Vector(9, 0), c + new Vector(4, 5));

        var bTime = Math.Max(vm.Sim.EarliestTime, vm.ViewTime - vm.CompareMinutes);
        var la = Bp.Text($"A · {Simulator.Clock(vm.ViewTime)}", 11, Bp.Ink, FontKind.MonoMedium);
        var lb = Bp.Text($"B · {Simulator.Clock(bTime)}  (−{vm.CompareMinutes} MIN)", 11, Bp.Ink, FontKind.MonoMedium);
        var ya = 26.0;
        ctx.DrawRectangle(Bp.Brush(Bp.PaperDeep, 0.92), Bp.P(Bp.Ink, 1, 0.6), new Rect(x - la.Width - 22, ya, la.Width + 12, la.Height + 6));
        ctx.DrawText(la, new Point(x - la.Width - 16, ya + 3));
        ctx.DrawRectangle(Bp.Brush(Bp.PaperDeep, 0.92), Bp.P(Bp.Violet, 1, 0.8), new Rect(x + 10, ya, lb.Width + 12, lb.Height + 6));
        ctx.DrawText(lb, new Point(x + 16, ya + 3));
    }

    private void DrawScreenOverlays(DrawingContext ctx, Rect b)
    {
        var vm = _vm!;
        // Scale bar, bottom left.
        var steps = new[] { 50.0, 100, 200, 500, 1000, 2000 };
        var world = steps.FirstOrDefault(s => s * _zoom >= 70, 2000);
        var len = world * _zoom;
        var origin = new Point(30, b.Height - 26);
        var pen = Bp.P(Bp.Ink, 1.2, 0.85);
        ctx.DrawLine(pen, origin, origin + new Vector(len, 0));
        for (var i = 0; i <= 4; i++)
        {
            var x = origin.X + len * i / 4;
            ctx.DrawLine(pen, new Point(x, origin.Y - (i % 2 == 0 ? 6 : 3)), new Point(x, origin.Y));
        }
        ctx.DrawRectangle(Bp.Brush(Bp.Ink, 0.85), null, new Rect(origin.X, origin.Y - 3, len / 4, 3));
        ctx.DrawRectangle(Bp.Brush(Bp.Ink, 0.85), null, new Rect(origin.X + len / 2, origin.Y - 3, len / 4, 3));
        var label = Bp.Text($"{world / 1000 * 50:0.#} m  ·  1:50", 8.5, Bp.WithAlpha(Bp.Ink, 0.8));
        ctx.DrawText(label, new Point(origin.X, origin.Y + 3));

        // Hover readout near the pointer.
        if (_hoverText != null && _drag == DragKind.None && _hoverAt is { } h)
        {
            var t = Bp.Text(_hoverText, 10, Bp.Ink, FontKind.MonoMedium);
            var r = new Rect(h.X + 16, h.Y + 14, t.Width + 12, t.Height + 6);
            if (r.Right > b.Width - 4) r = r.Translate(new Vector(-(r.Width + 30), 0));
            if (r.Bottom > b.Height - 4) r = r.Translate(new Vector(0, -(r.Height + 30)));
            ctx.DrawRectangle(Bp.Brush(Bp.PaperDeep, 0.94), Bp.P(_hoverColor, 1, 0.9), r);
            ctx.DrawText(t, new Point(r.X + 6, r.Y + 3));
        }

        // Editing hints.
        string? hint = null;
        if (_drag == DragKind.Connect || _pendingConnect) hint = _connectHint;
        else if (_placeKind != null) hint = _placeHint;
        if (hint != null)
        {
            var t = Bp.Text(hint, 10.5, Bp.Ink, FontKind.Mono);
            var r = new Rect(b.Width / 2 - t.Width / 2 - 10, 26, t.Width + 20, t.Height + 10);
            ctx.DrawRectangle(Bp.Brush(Bp.PaperDeep, 0.94), Bp.P(_hintColor, 1.2), r);
            ctx.DrawText(t, new Point(r.X + 10, r.Y + 5));
        }
        _ = vm;
    }
}
