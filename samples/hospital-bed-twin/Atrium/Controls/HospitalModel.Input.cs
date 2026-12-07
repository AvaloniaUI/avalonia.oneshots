using System;
using Avalonia;
using Avalonia.Input;
using Atrium.Models;

namespace Atrium.Controls;

public sealed partial class HospitalModel
{
    enum DragMode { None, Pending, Pan, Rotate, Transfer }

    DragMode _dragMode;
    Point _pressAt, _pointer, _lastPointer;
    bool _rotateGesture;
    Bed? _pressBed, _dragFrom, _dropTarget, _hoverBed;
    IPointer? _captured;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsInteractive) return;
        var pt = e.GetCurrentPoint(this);
        _pressAt = _lastPointer = _pointer = pt.Position;
        _rotateGesture = pt.Properties.IsRightButtonPressed || e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        _pressBed = HitTest(pt.Position).Bed;
        _dragMode = DragMode.Pending;
        _captured = e.Pointer;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!IsInteractive) return;
        var p = e.GetPosition(this);
        _pointer = p;
        var delta = p - _lastPointer;
        _lastPointer = p;
        switch (_dragMode)
        {
            case DragMode.None:
                var hb = HitTest(p).Bed;
                if (hb != _hoverBed) { _hoverBed = hb; InvalidateVisual(); }
                Cursor = hb is not null ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
                return;
            case DragMode.Pending:
                if (((Vector)(p - _pressAt)).Length < 5) return;
                if (_rotateGesture) _dragMode = DragMode.Rotate;
                else if (AllowTransferDrag && _pressBed is { Status: BedStatus.Occupied, Patient: not null } && Simulation?.ActiveTransfer(_pressBed.Patient!) is null)
                {
                    _dragMode = DragMode.Transfer;
                    _dragFrom = _pressBed;
                }
                else _dragMode = DragMode.Pan;
                break;
        }
        switch (_dragMode)
        {
            case DragMode.Pan:
                _tLook -= delta / _zoom;
                _look -= delta / _zoom;
                _autoFit = false;
                break;
            case DragMode.Rotate:
                _tYaw += delta.X * 0.35;
                if (!PlanView) _tPitch = Math.Clamp(_tPitch - delta.Y * 0.25, 18, 78);
                if (_autoFit) Fit();
                break;
            case DragMode.Transfer:
                var target = HitTest(p).Bed;
                _dropTarget = target is { Status: BedStatus.Available } && target != _dragFrom && !target.Ward.IsClosed ? target : null;
                break;
        }
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!IsInteractive) return;
        var mode = _dragMode;
        _dragMode = DragMode.None;
        _captured?.Capture(null);
        _captured = null;
        var p = e.GetPosition(this);
        if (mode == DragMode.Pending)
        {
            var (level, room, bed) = HitTest(p);
            if (bed is not null) BedClicked?.Invoke(bed);
            else if (room is not null) RoomClicked?.Invoke(room);
            else if (level >= 0) FloorClicked?.Invoke(level);
            else BackgroundClicked?.Invoke();
        }
        else if (mode == DragMode.Transfer && _dragFrom is { } from && _dropTarget is { } to)
        {
            TransferDropped?.Invoke(from, to);
        }
        _dragFrom = null;
        _dropTarget = null;
        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragMode = DragMode.None;
        _dragFrom = null;
        _dropTarget = null;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hoverBed is not null) { _hoverBed = null; InvalidateVisual(); }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (!IsInteractive) return;
        var p = e.GetPosition(this);
        double f = Math.Pow(1.18, e.Delta.Y);
        double nz = Math.Clamp(_tZoom * f, 1.5, 90);
        // Keep the point under the cursor fixed.
        var u = new Point((p.X - Center.X) / _tZoom + _tLook.X, (p.Y - Center.Y) / _tZoom + _tLook.Y);
        _tLook = new Point(u.X - (p.X - Center.X) / nz, u.Y - (p.Y - Center.Y) / nz);
        _tZoom = nz;
        _autoFit = false;
        e.Handled = true;
    }

    // ------------------------------------------------------------------ drags that start outside the model

    /// <summary>Called while a patient card is dragged over the model from another panel.</summary>
    public Bed? UpdateExternalDrag(Bed from, Point local)
    {
        _dragMode = DragMode.Transfer;
        _dragFrom = from;
        _pointer = local;
        var target = new Rect(Bounds.Size).Contains(local) ? HitTest(local).Bed : null;
        _dropTarget = target is { Status: BedStatus.Available } && target != from && !target.Ward.IsClosed ? target : null;
        InvalidateVisual();
        return _dropTarget;
    }

    public Bed? EndExternalDrag()
    {
        var t = _dropTarget;
        _dragMode = DragMode.None;
        _dragFrom = null;
        _dropTarget = null;
        InvalidateVisual();
        return t;
    }
}
