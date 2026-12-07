using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using ProcessStudio.Model;
using ProcessStudio.Rendering;
using ProcessStudio.ViewModels;

namespace ProcessStudio.Controls;

public enum TagDragPhase { Start, Move, Drop, Cancel }

/// <summary>Pointer, wheel, touch and keyboard handling for the flow diagram, including the editor.</summary>
public sealed partial class FlowCanvas
{
    private enum DragKind { None, Pan, MoveNode, MoveCallout, MoveInstrument, DragTag, Connect, Divider, MoveProbe, Pinch }

    private enum TapAction { None, ClearSelection, Probe }

    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);
    private static readonly Cursor MoveCursor = new(StandardCursorType.SizeAll);
    private static readonly Cursor CrossCursor = new(StandardCursorType.Cross);
    private static readonly Cursor ResizeCursor = new(StandardCursorType.SizeWestEast);

    private DragKind _drag;
    private TapAction _tap;
    private bool _movedSinceDown;
    private Point _downScreen;
    private Point _lastScreen;
    private Point _downWorld;
    private Node? _dragNode;
    private Point _dragOrigin;
    private bool _editBegun;
    private Instrument? _dragInst;
    private Probe? _dragProbe;
    private readonly List<(Point A, Point B)> _guides = new();
    private readonly Dictionary<int, Point> _touches = new();
    private double _pinchDistance;
    private double _pinchZoom;
    private Point _pinchWorld;

    private string? _hoverText;
    private Point? _hoverAt;
    private Color _hoverColor = Bp.Ink;

    private Node? _connNode;
    private PortDef? _connPort;
    private Node? _connTargetNode;
    private PortDef? _connTargetPort;
    private string? _connError;
    private List<Point>? _connPreview;
    private Point _connPreviewKey = new(double.NaN, double.NaN);
    private bool _pendingConnect;
    private string _connectHint = "";
    private Color _hintColor = Bp.Turquoise;

    private string? _placeKind;
    private string _placeHint = "";
    private LibraryItem? _placeItem;
    private Node? _placeTarget;
    private Point _placeWorld;

    /// <summary>Raised while an instrument tag is dragged off the diagram towards the analysis canvas.</summary>
    public event Action<Instrument, TagDragPhase, PointerEventArgs>? TagDragged;

    // ------------------------------------------------------------------ hit testing

    private double Tol(double screenPx, double minWorld = 0) => Math.Max(minWorld, screenPx / _zoom);

    private (Node Node, PortDef Port)? PortAt(Point w, bool preferCompatible = false)
    {
        var vm = _vm!;
        var tol = Tol(14, 7);
        (Node, PortDef)? best = null;
        var bestD = double.MaxValue;
        foreach (var n in vm.Sheet.Nodes)
        {
            if (!n.Bounds.Inflate(tol + 4).Contains(w)) continue;
            foreach (var p in n.Info.Ports)
            {
                var d = ((Vector)(n.PortPoint(p) - w)).Length;
                if (d > tol) continue;
                if (preferCompatible && _connNode != null && _connPort != null && vm.CanConnect(_connNode, _connPort, n, p) != null) d += tol;
                if (d < bestD)
                {
                    bestD = d;
                    best = (n, p);
                }
            }
        }
        return best;
    }

    private Node? NodeAt(Point w)
    {
        var nodes = _vm!.Sheet.Nodes;
        for (var i = nodes.Count - 1; i >= 0; i--)
        {
            if (nodes[i].Bounds.Inflate(3).Contains(w)) return nodes[i];
        }
        return null;
    }

    private Instrument? InstrumentAt(Point w)
    {
        var vm = _vm!;
        if (!vm.ShowInstruments || Lod < 1) return null;
        foreach (var i in vm.Sheet.Instruments)
        {
            var n = vm.Sheet.FindNode(i.NodeId);
            if (n != null && ((Vector)(InstPoint(i, n) - w)).Length <= Math.Max(14, Tol(10))) return i;
        }
        return null;
    }

    private Node? CalloutAt(Point w)
    {
        var vm = _vm!;
        if (!vm.ShowMeasurements || Lod < 1) return null;
        for (var i = vm.Sheet.Nodes.Count - 1; i >= 0; i--)
        {
            var n = vm.Sheet.Nodes[i];
            if (CalloutRows(n) > 0 && CalloutRect(n).Contains(w)) return n;
        }
        return null;
    }

    private Pipe? PipeAt(Point w)
    {
        var tol = Tol(8, 5);
        Pipe? best = null;
        var bestD = tol;
        foreach (var p in _vm!.Sheet.Pipes)
        {
            if (p.Route.Count < 2) continue;
            var d = Router.DistanceTo(p.Route, w);
            if (d < bestD)
            {
                bestD = d;
                best = p;
            }
        }
        return best;
    }

    private Probe? ProbeAt(Point w) => _vm!.Probes.LastOrDefault(p => ((Vector)(p.At - w)).Length <= Tol(14, 8));

    private bool OnDivider(Point s)
    {
        if (_vm is not { IsComparing: true } || _vm.CompareView == null) return false;
        var x = Math.Clamp(_vm.CompareSplit, 0.05, 0.95) * Bounds.Width;
        return Math.Abs(s.X - x) < 12 || ((Vector)(s - new Point(x, Bounds.Height / 2))).Length < 22;
    }

    // ------------------------------------------------------------------ pointer

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_vm == null) return;
        Focus();
        var s = e.GetPosition(this);
        _touches[e.Pointer.Id] = s;
        e.Pointer.Capture(this);
        e.Handled = true;
        if (_touches.Count == 2)
        {
            BeginPinch();
            return;
        }
        if (_touches.Count > 2) return;

        _flying = false;
        _downScreen = _lastScreen = s;
        _downWorld = ToWorld(s);
        _movedSinceDown = false;
        _editBegun = false;
        _tap = TapAction.None;
        var w = _downWorld;
        var vm = _vm;

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _drag = DragKind.Pan;
            return;
        }
        if (OnDivider(s))
        {
            _drag = DragKind.Divider;
            return;
        }
        if (_pendingConnect)
        {
            CompletePending(w);
            _drag = DragKind.None;
            return;
        }
        if (vm.IsEditing && PortAt(w) is { } port)
        {
            _connNode = port.Node;
            _connPort = port.Port;
            _connTargetNode = null;
            _connTargetPort = null;
            _connPreview = null;
            _drag = DragKind.Connect;
            SetConnectHint(null);
            return;
        }
        if (vm.IsThermal && ProbeAt(w) is { } probe)
        {
            if (e.ClickCount >= 2)
            {
                vm.RemoveProbe(probe);
                _drag = DragKind.None;
                return;
            }
            _dragProbe = probe;
            _drag = DragKind.MoveProbe;
            return;
        }
        if (InstrumentAt(w) is { } inst)
        {
            if (vm.SelectedInstId != inst.Id) vm.SelectInstrument(inst.Id);
            _dragInst = inst;
            _dragOrigin = new Point(inst.Dx, inst.Dy);
            _drag = vm.IsEditing ? DragKind.MoveInstrument : DragKind.DragTag;
            return;
        }
        if (CalloutAt(w) is { } owner)
        {
            _dragNode = owner;
            _dragOrigin = new Point(owner.AnnDx, owner.AnnDy);
            _drag = DragKind.MoveCallout;
            return;
        }
        if (NodeAt(w) is { } node)
        {
            if (e.ClickCount >= 2 && !vm.IsThermal)
            {
                RequestInspect(node.Id);
                _drag = DragKind.None;
                return;
            }
            if (vm.SelectedNodeId != node.Id) vm.SelectNode(node.Id);
            _dragNode = node;
            _dragOrigin = new Point(node.X, node.Y);
            _drag = vm.IsEditing ? DragKind.MoveNode : DragKind.Pan;
            if (vm.IsThermal) _tap = TapAction.Probe;
            return;
        }
        if (PipeAt(w) is { } pipe)
        {
            vm.SelectPipe(pipe.Id);
            if (e.ClickCount >= 2) vm.IsFollowing = true;
            _drag = DragKind.Pan;
            if (vm.IsThermal) _tap = TapAction.Probe;
            return;
        }
        _drag = DragKind.Pan;
        _tap = vm.IsThermal ? TapAction.Probe : TapAction.ClearSelection;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_vm == null) return;
        var s = e.GetPosition(this);
        if (_touches.ContainsKey(e.Pointer.Id)) _touches[e.Pointer.Id] = s;
        if (_drag == DragKind.Pinch)
        {
            UpdatePinch();
            return;
        }
        if (_drag == DragKind.None)
        {
            if (e.Pointer.Type != PointerType.Touch) UpdateHover(s);
            return;
        }
        var threshold = e.Pointer.Type == PointerType.Touch ? 8 : 3;
        if (!_movedSinceDown && ((Vector)(s - _downScreen)).Length < threshold) return;
        if (!_movedSinceDown)
        {
            _movedSinceDown = true;
            _hoverText = null;
            if (_drag == DragKind.DragTag && _dragInst != null) TagDragged?.Invoke(_dragInst, TagDragPhase.Start, e);
        }
        var w = ToWorld(s);
        Vector dw = w - _downWorld;
        var vm = _vm;
        switch (_drag)
        {
            case DragKind.Pan:
                _autoFit = false;
                _pan += (Vector)(s - _lastScreen);
                _zoomAnchor = null;
                _targetZoom = _zoom;
                if (vm.IsFollowing) vm.IsFollowing = false;
                break;
            case DragKind.Divider:
                vm.CompareSplit = Math.Clamp(s.X / Math.Max(1, Bounds.Width), 0.05, 0.95);
                break;
            case DragKind.MoveProbe when _dragProbe != null:
                _dragProbe.At = w;
                break;
            case DragKind.MoveCallout when _dragNode != null:
                _dragNode.AnnDx = (int)Math.Round(_dragOrigin.X + dw.X);
                _dragNode.AnnDy = (int)Math.Round(_dragOrigin.Y + dw.Y);
                break;
            case DragKind.MoveNode when _dragNode != null:
                MoveNode(_dragNode, dw);
                break;
            case DragKind.MoveInstrument when _dragInst != null:
                if (!_editBegun)
                {
                    vm.BeginEdit();
                    _editBegun = true;
                }
                _dragInst.Dx = (int)MainViewModel.Snap(_dragOrigin.X + dw.X);
                _dragInst.Dy = (int)MainViewModel.Snap(_dragOrigin.Y + dw.Y);
                break;
            case DragKind.DragTag when _dragInst != null:
                TagDragged?.Invoke(_dragInst, TagDragPhase.Move, e);
                break;
            case DragKind.Connect:
                UpdateConnectTarget(w);
                break;
        }
        _lastScreen = s;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _touches.Remove(e.Pointer.Id);
        if (_vm == null) return;
        var s = e.GetPosition(this);
        var w = ToWorld(s);
        if (_drag == DragKind.Pinch)
        {
            if (_touches.Count == 0) _drag = DragKind.None;
            else
            {
                // Carry on panning with the finger that is still down.
                _drag = DragKind.Pan;
                _movedSinceDown = true;
                _lastScreen = _touches.Values.First();
                _tap = TapAction.None;
            }
            return;
        }
        var drag = _drag;
        _drag = DragKind.None;
        e.Pointer.Capture(null);
        FinishDrag(drag, w, e);
        if (e.Pointer.Type != PointerType.Touch) UpdateHover(s);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _touches.Remove(e.Pointer.Id);
        if (_drag is DragKind.None or DragKind.Pinch) return;
        var drag = _drag;
        _drag = DragKind.None;
        if (drag == DragKind.DragTag && _movedSinceDown && _dragInst != null) TagDragged?.Invoke(_dragInst, TagDragPhase.Cancel, null!);
        else if (drag is DragKind.MoveNode or DragKind.MoveInstrument) FinishDrag(drag, _downWorld, null);
        _connNode = null;
        _connPreview = null;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hoverText = null;
        _hoverAt = null;
    }

    private void FinishDrag(DragKind drag, Point w, PointerEventArgs? e)
    {
        var vm = _vm!;
        switch (drag)
        {
            case DragKind.MoveNode when _dragNode != null:
                _guides.Clear();
                if (_editBegun)
                {
                    if (_dragNode.X != _dragOrigin.X || _dragNode.Y != _dragOrigin.Y)
                    {
                        vm.CommitEdit($"{_dragNode.Tag} moved to {_dragNode.X:0}, {_dragNode.Y:0}", _dragNode.Tag);
                        _pulses.Add((_dragNode.Center, 0, vm.Sheet.Accent));
                    }
                    else vm.CancelEdit();
                }
                break;
            case DragKind.MoveInstrument when _dragInst != null:
                if (_editBegun)
                {
                    if (_dragInst.Dx != (int)_dragOrigin.X || _dragInst.Dy != (int)_dragOrigin.Y) vm.CommitEdit($"{_dragInst.Tag} relocated", _dragInst.Tag);
                    else vm.CancelEdit();
                }
                break;
            case DragKind.DragTag when _dragInst != null && _movedSinceDown && e != null:
                TagDragged?.Invoke(_dragInst, TagDragPhase.Drop, e);
                break;
            case DragKind.Connect:
                FinishConnect(w);
                break;
            case DragKind.Pan or DragKind.MoveNode when !_movedSinceDown:
                if (_tap == TapAction.Probe) vm.AddProbe(w);
                else if (_tap == TapAction.ClearSelection) vm.ClearSelection();
                break;
        }
        _dragNode = null;
        _dragInst = null;
        _dragProbe = null;
        _tap = TapAction.None;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_vm == null) return;
        var s = e.GetPosition(this);
        var d = e.Delta;
        if (Math.Abs(d.X) > Math.Abs(d.Y) * 1.5)
        {
            _autoFit = false;
            _pan += new Vector(d.X * 40, 0);
            _zoomAnchor = null;
            _targetZoom = _zoom;
        }
        else
        {
            ZoomBy(Math.Exp(Math.Clamp(d.Y, -4, 4) * 0.16), s);
        }
        e.Handled = true;
    }

    // ------------------------------------------------------------------ pinch

    private void BeginPinch()
    {
        if (_drag is DragKind.MoveNode or DragKind.MoveInstrument) FinishDrag(_drag, _downWorld, null);
        if (_drag == DragKind.DragTag && _movedSinceDown && _dragInst != null) TagDragged?.Invoke(_dragInst, TagDragPhase.Cancel, null!);
        _connNode = null;
        _connPreview = null;
        var pts = _touches.Values.Take(2).ToArray();
        _pinchDistance = Math.Max(10, ((Vector)(pts[0] - pts[1])).Length);
        _pinchZoom = _zoom;
        _pinchWorld = ToWorld(new Point((pts[0].X + pts[1].X) / 2, (pts[0].Y + pts[1].Y) / 2));
        _drag = DragKind.Pinch;
        _flying = false;
        _zoomAnchor = null;
        _tap = TapAction.None;
    }

    private void UpdatePinch()
    {
        if (_touches.Count < 2) return;
        var pts = _touches.Values.Take(2).ToArray();
        var dist = Math.Max(10, ((Vector)(pts[0] - pts[1])).Length);
        var mid = new Point((pts[0].X + pts[1].X) / 2, (pts[0].Y + pts[1].Y) / 2);
        _autoFit = false;
        _zoom = _targetZoom = Math.Clamp(_pinchZoom * dist / _pinchDistance, MinZoom, MaxZoom);
        _pan = new Vector(mid.X - _pinchWorld.X * _zoom, mid.Y - _pinchWorld.Y * _zoom);
    }

    // ------------------------------------------------------------------ moving equipment

    private void MoveNode(Node n, Vector dw)
    {
        var vm = _vm!;
        if (!_editBegun)
        {
            vm.BeginEdit();
            _editBegun = true;
        }
        var x = MainViewModel.Snap(_dragOrigin.X + dw.X);
        var y = MainViewModel.Snap(_dragOrigin.Y + dw.Y);
        var sheet = vm.Sheet.Sheet;
        x = Math.Clamp(x, 0, sheet.Width - n.W);
        y = Math.Clamp(y, 0, sheet.Height - n.H);
        ApplyGuides(n, ref x, ref y);
        if (x == n.X && y == n.Y) return;
        n.X = x;
        n.Y = y;
        Router.RouteTouching(vm.Sheet, new[] { n.Id });
    }

    /// <summary>Snaps edges and centres to other equipment and records the alignment guides to draw.</summary>
    private void ApplyGuides(Node n, ref double x, ref double y)
    {
        _guides.Clear();
        var tol = Tol(8, 6);
        double bestX = tol + 1, bestY = tol + 1;
        double[] mx = { x, x + n.W / 2, x + n.W };
        double[] my = { y, y + n.H / 2, y + n.H };
        foreach (var o in _vm!.Sheet.Nodes)
        {
            if (o == n) continue;
            double[] ox = { o.X, o.X + o.W / 2, o.X + o.W };
            double[] oy = { o.Y, o.Y + o.H / 2, o.Y + o.H };
            for (var i = 0; i < 3; i++)
            for (var j = 0; j < 3; j++)
            {
                var dx = ox[j] - mx[i];
                if (Math.Abs(dx) < Math.Abs(bestX)) bestX = dx;
                var dy = oy[j] - my[i];
                if (Math.Abs(dy) < Math.Abs(bestY)) bestY = dy;
            }
        }
        if (Math.Abs(bestX) <= tol) x += bestX;
        if (Math.Abs(bestY) <= tol) y += bestY;

        double[] fx = { x, x + n.W / 2, x + n.W };
        double[] fy = { y, y + n.H / 2, y + n.H };
        foreach (var o in _vm.Sheet.Nodes)
        {
            if (o == n || _guides.Count > 6) continue;
            double[] ox = { o.X, o.X + o.W / 2, o.X + o.W };
            double[] oy = { o.Y, o.Y + o.H / 2, o.Y + o.H };
            for (var i = 0; i < 3; i++)
            for (var j = 0; j < 3; j++)
            {
                if (Math.Abs(ox[j] - fx[i]) < 0.5)
                {
                    var top = Math.Min(y, o.Y) - 24;
                    var bottom = Math.Max(y + n.H, o.Y + o.H) + 24;
                    _guides.Add((new Point(fx[i], top), new Point(fx[i], bottom)));
                }
                if (Math.Abs(oy[j] - fy[i]) < 0.5)
                {
                    var left = Math.Min(x, o.X) - 24;
                    var right = Math.Max(x + n.W, o.X + o.W) + 24;
                    _guides.Add((new Point(left, fy[i]), new Point(right, fy[i])));
                }
            }
        }
    }

    // ------------------------------------------------------------------ connecting ports

    private void SetConnectHint(string? error)
    {
        if (_connNode == null || _connPort == null) return;
        var from = $"{_connNode.Tag} {_connPort.Name}";
        if (error != null)
        {
            _connectHint = $"×  {error}";
            _hintColor = Bp.Coral;
        }
        else if (_connTargetNode != null && _connTargetPort != null)
        {
            var (a, b) = _connPort.IsOutlet ? (from, $"{_connTargetNode.Tag} {_connTargetPort.Name}") : ($"{_connTargetNode.Tag} {_connTargetPort.Name}", from);
            _connectHint = $"Release to connect  {a}  →  {b}";
            _hintColor = Bp.Turquoise;
        }
        else
        {
            _connectHint = _connPort.IsOutlet ? $"{from} outlet · drag to a pulsing inlet · Esc cancels" : $"{from} inlet · drag to a pulsing outlet · Esc cancels";
            _hintColor = Bp.Ink;
        }
    }

    private void UpdateConnectTarget(Point w)
    {
        if (_connNode == null || _connPort == null) return;
        var vm = _vm!;
        var hit = PortAt(w, true);
        if (hit == null && NodeAt(w) is { } over && over != _connNode)
        {
            // Over equipment but not on a port: aim at its nearest compatible port.
            hit = over.Info.Ports
                .Where(p => vm.CanConnect(_connNode, _connPort, over, p) == null)
                .Select(p => ((Node, PortDef)?)(over, p))
                .OrderBy(t => ((Vector)(t!.Value.Item1.PortPoint(t.Value.Item2) - w)).Length)
                .FirstOrDefault();
        }
        if (hit is { } t2 && (t2.Node != _connNode || t2.Port != _connPort))
        {
            _connTargetNode = t2.Node;
            _connTargetPort = t2.Port;
            _connError = vm.CanConnect(_connNode, _connPort, t2.Node, t2.Port);
        }
        else
        {
            _connTargetNode = null;
            _connTargetPort = null;
            _connError = null;
        }
        SetConnectHint(_connError);

        // Re-route the preview only when the snapped end point changes.
        var start = _connNode.PortPoint(_connPort);
        Point end;
        PortDir endDir;
        if (_connTargetNode != null && _connTargetPort != null)
        {
            end = _connTargetNode.PortPoint(_connTargetPort);
            endDir = _connTargetPort.Dir;
        }
        else
        {
            end = new Point(MainViewModel.Snap(w.X), MainViewModel.Snap(w.Y));
            var d = end - start;
            endDir = Math.Abs(d.X) >= Math.Abs(d.Y) ? (d.X >= 0 ? PortDir.Left : PortDir.Right) : (d.Y >= 0 ? PortDir.Up : PortDir.Down);
        }
        if (end != _connPreviewKey || _connPreview == null)
        {
            _connPreviewKey = end;
            _connPreview = Router.Route(vm.Sheet, start, _connPort.Dir, end, endDir, null, _connNode.Id, _connTargetNode?.Id ?? -1);
            if (_connPreview.Count < 2) _connPreview = new List<Point> { start, end };
        }
    }

    private void FinishConnect(Point w)
    {
        var vm = _vm!;
        if (_connNode == null || _connPort == null) return;
        if (!_movedSinceDown && !_pendingConnect)
        {
            // A tap on a port starts a two-tap connection, which also suits touch screens.
            _pendingConnect = true;
            _connPreview = null;
            SetConnectHint(null);
            _connectHint = $"{_connNode.Tag} {_connPort.Name} picked · tap a pulsing port to connect · Esc cancels";
            return;
        }
        if (_connTargetNode != null && _connTargetPort != null)
        {
            var err = vm.CanConnect(_connNode, _connPort, _connTargetNode, _connTargetPort);
            if (err == null && vm.Connect(_connNode, _connPort, _connTargetNode, _connTargetPort) is { } pipe)
            {
                if (pipe.Route.Count >= 2) _routePulses.Add((pipe.Route.ToList(), 0));
                _pulses.Add((_connNode.PortPoint(_connPort), 0, vm.Sheet.Accent));
            }
            else
            {
                _pulses.Add((w, 0, Bp.Coral));
                vm.ShowToast(err ?? "Those ports cannot be connected");
            }
        }
        else
        {
            _pulses.Add((w, 0, Bp.Coral));
        }
        EndConnect();
    }

    private void CompletePending(Point w)
    {
        UpdateConnectTarget(w);
        _movedSinceDown = true;
        if (_connTargetNode == null)
        {
            _pulses.Add((w, 0, Bp.Coral));
            // Say why nothing connected: tapped equipment with every compatible port already in use.
            if (NodeAt(w) is { } over && over != _connNode && _connPort != null)
            {
                _vm!.ShowToast(_connPort.IsOutlet ? $"{over.Tag} has no free inlet for this line" : $"{over.Tag} has no free outlet for this line");
            }
            EndConnect();
            return;
        }
        FinishConnect(w);
    }

    private void EndConnect()
    {
        _pendingConnect = false;
        _connNode = null;
        _connPort = null;
        _connTargetNode = null;
        _connTargetPort = null;
        _connPreview = null;
        _connError = null;
    }

    /// <summary>Starts a two-tap connection from the given equipment's nearest free outlet.</summary>
    private bool BeginPendingFrom(Node n, Point near)
    {
        var vm = _vm!;
        var outlet = n.Info.Ports.Where(p => p.IsOutlet && vm.Sheet.PipeAt(n.Id, p.Name) == null)
            .OrderBy(p => ((Vector)(n.PortPoint(p) - near)).Length).FirstOrDefault();
        if (outlet == null) return false;
        _connNode = n;
        _connPort = outlet;
        _pendingConnect = true;
        _movedSinceDown = false;
        _connectHint = $"New line from {n.Tag} {outlet.Name} · tap a pulsing inlet · Esc cancels";
        _hintColor = Bp.Turquoise;
        _pulses.Add((n.PortPoint(outlet), 0, vm.Sheet.Accent));
        UpdateConnectTarget(near);
        return true;
    }

    public void CancelInteraction()
    {
        EndConnect();
        _drag = DragKind.None;
        _guides.Clear();
        _touches.Clear();
        _placeItem = null;
        _placeKind = null;
        _placeTarget = null;
        _hoverText = null;
        _dragNode = null;
        _dragInst = null;
        _dragProbe = null;
    }

    // ------------------------------------------------------------------ hover

    private void UpdateHover(Point s)
    {
        var vm = _vm!;
        var w = ToWorld(s);
        _hoverAt = s;
        string? text = null;
        var col = Bp.Ink;
        Cursor? cursor = null;
        if (_pendingConnect)
        {
            UpdateConnectTarget(w);
            cursor = CrossCursor;
        }
        else if (OnDivider(s)) cursor = ResizeCursor;
        else if (vm.IsEditing && PortAt(w) is { } port)
        {
            var used = vm.Sheet.PipeAt(port.Node.Id, port.Port.Name) != null;
            text = $"{port.Node.Tag} {port.Port.Name} · {(port.Port.IsOutlet ? "OUTLET" : "INLET")}{(used ? " · CONNECTED" : " · DRAG TO CONNECT")}";
            col = Bp.Turquoise;
            cursor = CrossCursor;
        }
        else if (vm.IsThermal && ProbeAt(w) != null) cursor = MoveCursor;
        else if (InstrumentAt(w) is { } inst)
        {
            vm.View.TryInst(inst.Id, out var st);
            var lost = st.Lost || double.IsNaN(st.Value);
            text = lost ? $"{inst.Tag} · SIGNAL LOST" : $"{inst.Tag} · {FormatInst(inst.Kind, st.Value)} {Instrument.Unit(inst.Kind)}{(vm.IsEditing ? "" : " · DRAG TO PLOT")}";
            col = lost ? Bp.Coral : Bp.Violet;
            cursor = HandCursor;
        }
        else if (CalloutAt(w) != null) cursor = MoveCursor;
        else if (NodeAt(w) is { } n)
        {
            if (vm.IsThermal)
            {
                var v = ProbeValue(w, IsCompareSide(s), out var where);
                text = $"{v:0.0} °C · {where}";
                col = vm.Thermal.Color(v);
                cursor = CrossCursor;
            }
            else
            {
                text = $"{n.Tag} · {n.Info.Title.ToUpperInvariant()}{(vm.IsEditing ? "" : " · DOUBLE-CLICK TO INSPECT")}";
                col = vm.Sheet.Accent;
                cursor = vm.IsEditing ? MoveCursor : HandCursor;
            }
        }
        else if (PipeAt(w) is { } p)
        {
            vm.View.TryPipe(p.Id, out var ps);
            text = $"{p.LineNo} · {ps.Flow:0.0} m³/h · {ps.Temp:0.0} °C";
            col = StreamColor(ps);
            cursor = HandCursor;
        }
        else if (vm.IsThermal)
        {
            var v = ProbeValue(w, IsCompareSide(s), out _);
            text = $"{v:0.0} °C";
            col = vm.Thermal.Color(v);
            cursor = CrossCursor;
        }
        _hoverText = text;
        _hoverColor = col;
        if (!ReferenceEquals(Cursor, cursor)) Cursor = cursor;
    }

    private bool IsCompareSide(Point s) =>
        _vm is { IsComparing: true } && _vm.CompareView != null && s.X > Math.Clamp(_vm.CompareSplit, 0.05, 0.95) * Bounds.Width;

    // ------------------------------------------------------------------ keyboard

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var vm = _vm;
        if (vm == null || e.Handled) return;
        var cmd = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        switch (e.Key)
        {
            case Key.Delete or Key.Back when vm.IsEditing:
                vm.DeleteSelection();
                e.Handled = true;
                break;
            case Key.Z when cmd:
                if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) vm.RedoCommand.Execute(null);
                else vm.UndoCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Y when cmd:
                vm.RedoCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Escape:
                if (_pendingConnect || _connNode != null) EndConnect();
                else if (vm.IsInspecting) vm.IsInspecting = false;
                else vm.ClearSelection();
                e.Handled = true;
                break;
            case Key.F when !cmd:
                FitAll();
                e.Handled = true;
                break;
            case Key.OemPlus or Key.Add:
                ZoomBy(1.3);
                e.Handled = true;
                break;
            case Key.OemMinus or Key.Subtract:
                ZoomBy(1 / 1.3);
                e.Handled = true;
                break;
            case Key.Space when !cmd:
                vm.TogglePlayCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    // ------------------------------------------------------------------ library drops

    /// <summary>Shows where a library item would land while it is dragged over the canvas.</summary>
    public void PreviewLibrary(LibraryItem? item, Point canvasPoint)
    {
        if (_vm == null) return;
        _placeItem = item;
        if (item == null)
        {
            _placeKind = null;
            _placeTarget = null;
            return;
        }
        var w = ToWorld(canvasPoint);
        _placeWorld = w;
        _placeKind = item.Kind.ToString();
        _placeTarget = null;
        switch (item.Kind)
        {
            case LibraryKind.Equipment:
                var info = EqCatalog.Get(item.Equipment);
                _placeHint = $"Release to place {info.Title.ToLowerInvariant()} · {_vm.Sheet.NextTag(info.Prefix)}";
                _hintColor = Bp.Turquoise;
                break;
            case LibraryKind.Pipe:
                _placeTarget = NearestNode(w, 40);
                var free = _placeTarget?.Info.Ports.Any(p => p.IsOutlet && _vm.Sheet.PipeAt(_placeTarget.Id, p.Name) == null) ?? false;
                _placeHint = _placeTarget == null ? "Drop the line onto the equipment it leaves from"
                    : free ? $"Release to start a line from {_placeTarget.Tag}" : $"{_placeTarget.Tag} has no free outlet";
                _hintColor = _placeTarget != null && free ? Bp.Turquoise : Bp.Coral;
                if (!free) _placeTarget = _placeTarget == null ? null : _placeTarget;
                break;
            case LibraryKind.Instrument:
                _placeTarget = NearestNode(w, 40);
                _placeHint = _placeTarget == null ? "Drop the transmitter onto a piece of equipment" : $"Release to fit {item.Instrument}-6xx on {_placeTarget.Tag}";
                _hintColor = _placeTarget == null ? Bp.Coral : Bp.Turquoise;
                break;
        }
    }

    /// <summary>Places a library item dropped onto the canvas. Returns false when nothing was placed.</summary>
    public bool DropLibrary(LibraryItem item, Point canvasPoint)
    {
        var vm = _vm;
        PreviewLibrary(null, default);
        if (vm == null) return false;
        var w = ToWorld(canvasPoint);
        if (!vm.IsEditing) vm.IsEditing = true;
        switch (item.Kind)
        {
            case LibraryKind.Equipment:
            {
                var n = vm.AddNode(item.Equipment, w);
                _pulses.Add((n.Center, 0, vm.Sheet.Accent));
                return true;
            }
            case LibraryKind.Pipe:
            {
                var n = NearestNode(w, 40);
                if (n == null)
                {
                    vm.ShowToast("Drop the process line onto the equipment it should leave from");
                    _pulses.Add((w, 0, Bp.Coral));
                    return false;
                }
                if (!BeginPendingFrom(n, w))
                {
                    vm.ShowToast($"{n.Tag} has no free outlet");
                    _pulses.Add((w, 0, Bp.Coral));
                    return false;
                }
                return true;
            }
            default:
            {
                var n = NearestNode(w, 40);
                if (n == null)
                {
                    vm.ShowToast("Drop the transmitter onto a piece of equipment");
                    _pulses.Add((w, 0, Bp.Coral));
                    return false;
                }
                var at = n.Bounds.Inflate(-4).Contains(w) ? new Point(n.X + n.W + 30, w.Y) : w;
                var inst = vm.AddInstrument(item.Instrument, n, at);
                if (inst != null) _pulses.Add((InstPoint(inst, n), 0, Bp.Violet));
                return inst != null;
            }
        }
    }

    private Node? NearestNode(Point w, double reach)
    {
        Node? best = null;
        var bestD = reach;
        foreach (var n in _vm!.Sheet.Nodes)
        {
            var r = n.Bounds;
            var dx = Math.Max(0, Math.Max(r.X - w.X, w.X - r.Right));
            var dy = Math.Max(0, Math.Max(r.Y - w.Y, w.Y - r.Bottom));
            var d = Math.Sqrt(dx * dx + dy * dy);
            if (d <= bestD)
            {
                bestD = d;
                best = n;
            }
        }
        return best;
    }

    // ------------------------------------------------------------------ editor drawing

    private void DrawEditOverlays(DrawingContext ctx, in PaintArgs a)
    {
        var vm = _vm!;
        var px = 1 / _zoom;
        var accent = vm.Sheet.Accent;

        if (_placeItem != null)
        {
            if (_placeItem.Kind == LibraryKind.Equipment)
            {
                var info = EqCatalog.Get(_placeItem.Equipment);
                var r = new Rect(MainViewModel.Snap(_placeWorld.X - info.Width / 2.0), MainViewModel.Snap(_placeWorld.Y - info.Height / 2.0), info.Width, info.Height);
                ctx.DrawRectangle(Bp.Brush(Bp.Turquoise, 0.08), Bp.P(Bp.Turquoise, Math.Max(1.2, 1.2 * px), 0.9, PenLineCap.Flat, 1), r);
                var t = Bp.Text($"{info.Width * 18:0} × {info.Height * 18:0}", 7, Bp.Turquoise, FontKind.Mono);
                ctx.DrawText(t, new Point(r.X, r.Bottom + 4));
            }
            else if (_placeTarget != null)
            {
                ctx.DrawRectangle(Bp.Brush(_hintColor, 0.1), Bp.P(_hintColor, Math.Max(1.4, 1.4 * px), 0.95, PenLineCap.Flat, 1), _placeTarget.Bounds.Inflate(8));
            }
        }

        var connecting = _connNode != null && _connPort != null && (_drag == DragKind.Connect || _pendingConnect);
        if (vm.IsEditing || connecting)
        {
            var pulse = 0.5 + 0.5 * Math.Sin(_clock * 6);
            foreach (var n in vm.Sheet.Nodes)
            {
                foreach (var port in n.Info.Ports)
                {
                    var p = n.PortPoint(port);
                    var used = vm.Sheet.PipeAt(n.Id, port.Name) != null;
                    if (connecting)
                    {
                        if (n == _connNode && port == _connPort)
                        {
                            ctx.DrawEllipse(Bp.Brush(accent), Bp.P(Bp.Ink, 1.2), p, 6, 6);
                            continue;
                        }
                        var ok = vm.CanConnect(_connNode!, _connPort!, n, port) == null;
                        if (ok)
                        {
                            var target = n == _connTargetNode && port == _connTargetPort;
                            var rr = target ? 10 : 6 + 4 * pulse;
                            ctx.DrawEllipse(Bp.Brush(Bp.Turquoise, target ? 0.35 : 0.12 + 0.12 * pulse), Bp.P(Bp.Turquoise, target ? 2 : 1.4), p, rr, rr);
                            ctx.DrawEllipse(Bp.Brush(Bp.Turquoise), null, p, 2.5, 2.5);
                        }
                        else
                        {
                            ctx.DrawEllipse(null, Bp.P(Bp.Ink, 0.8, 0.25), p, 3.5, 3.5);
                        }
                    }
                    else
                    {
                        var col = port.IsOutlet ? Bp.Amber : Bp.Turquoise;
                        ctx.DrawEllipse(used ? Bp.Brush(col) : Bp.Brush(Bp.PaperDeep), Bp.P(col, 1.4), p, 4.5, 4.5);
                        if (a.Lod >= 2)
                        {
                            var t = Bp.Text(port.Name, 5.5, Bp.WithAlpha(col, 0.95), FontKind.MonoMedium);
                            var off = Router.DirVector(port.Dir) * 9;
                            ctx.DrawText(t, new Point(p.X + off.X - t.Width / 2, p.Y + off.Y - t.Height / 2 - (port.Dir is PortDir.Left or PortDir.Right ? 7 : 0)));
                        }
                    }
                }
            }
        }

        if (_guides.Count > 0)
        {
            var gp = Bp.P(Bp.Violet, Math.Max(0.9, 1 * px), 0.95, PenLineCap.Flat, 1);
            foreach (var (ga, gb) in _guides) ctx.DrawLine(gp, ga, gb);
        }

        if (connecting && _connPreview is { Count: > 1 } route)
        {
            var valid = _connTargetNode != null && _connError == null;
            var col = valid ? Bp.Turquoise : _connTargetNode != null ? Bp.Coral : Bp.Ink;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(route[0], false);
                for (var i = 1; i < route.Count; i++) c.LineTo(route[i]);
                c.EndFigure(false);
            }
            ctx.DrawGeometry(null, Bp.P(col, Math.Max(6, 4 * px), 0.18, PenLineCap.Round), g);
            var dash = new Pen(Bp.Brush(col), Math.Max(2, 1.6 * px), new DashStyle(new double[] { 3, 2.5 }, -_clock * 6), PenLineCap.Flat);
            ctx.DrawGeometry(null, dash, g);
            var end = route[^1];
            ctx.DrawEllipse(Bp.Brush(col, 0.3), Bp.P(col, 1.4), end, 7, 7);
        }
    }
}
