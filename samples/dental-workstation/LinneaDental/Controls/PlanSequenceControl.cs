using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LinneaDental.Drawing;
using LinneaDental.Models;
using LinneaDental.Services;

namespace LinneaDental.Controls;

/// <summary>The order in which a patient's plan reads: what is done, what is booked, what is proposed.</summary>
public static class PlanSequence
{
    public static List<Procedure> Ordered(AppState state, int patientId)
    {
        var all = state.ProceduresFor(patientId).ToList();
        var done = all.Where(p => p.Status == ProcedureStatus.Completed).OrderBy(p => p.Date ?? DateTime.MinValue).ThenBy(p => p.Order).ThenBy(p => p.Id);
        var booked = all.Where(p => p.Status == ProcedureStatus.Scheduled).OrderBy(p => p.Date ?? DateTime.MaxValue).ThenBy(p => p.Order).ThenBy(p => p.Id);
        var proposed = all.Where(p => p.Status == ProcedureStatus.Proposed).OrderBy(p => p.Order).ThenBy(p => p.Id);
        return done.Concat(booked).Concat(proposed).ToList();
    }

    public static string Stage(ProcedureStatus s) => s switch
    {
        ProcedureStatus.Completed => "Completed",
        ProcedureStatus.Scheduled => "Booked",
        _ => "Proposed"
    };

    /// <summary>For example "Tooth 36 · MO", "Teeth 14, 15" or "Whole mouth".</summary>
    public static string TeethText(Procedure p)
    {
        if (p.Teeth.Count == 0) return "Whole mouth";
        var teeth = (p.Teeth.Count == 1 ? "Tooth " : "Teeth ") + string.Join(", ", p.Teeth);
        var surfaces = Labels.Outcome(p.Kind) is { } o && Labels.IsSurfaceBased(o) ? Teeth.SurfaceCode(p.Surfaces) : "";
        return surfaces.Length > 0 ? teeth + " · " + surfaces : teeth;
    }
}

/// <summary>
/// The treatment plan drawn as a path of visits: a hairline with a node for every step, in the order
/// completed, booked, proposed. Steps are selected by pointer, touch or the arrow keys; a copper marker
/// travels to the selected step, and steps glide to their new place when the plan is rearranged.
/// Lays itself out along a row when there is room and down a column on a narrow view.
/// </summary>
public sealed class PlanSequenceControl : Control
{
    public static readonly StyledProperty<AppState?> StateProperty =
        AvaloniaProperty.Register<PlanSequenceControl, AppState?>(nameof(State));

    public static readonly StyledProperty<int?> SelectedIdProperty =
        AvaloniaProperty.Register<PlanSequenceControl, int?>(nameof(SelectedId), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Width of the scrolling viewport that hosts the control, so that it can fill it or outgrow it.</summary>
    public static readonly StyledProperty<double> ViewportWidthProperty =
        AvaloniaProperty.Register<PlanSequenceControl, double>(nameof(ViewportWidth));

    private const double NodeRadius = 9;
    private const double RowHeight = 58;
    private const double TrackY = 46;
    private const double LineHeight = 17;
    private const double NameLine = 20;

    private sealed class Node
    {
        public Procedure P = null!;
        public Point Pos;
        public Point Target;
        public bool Placed;
        public double Appear;
        public FormattedText? Name, Teeth, When, Cost;
    }

    private readonly FrameAnimator _animator;
    private readonly Dictionary<int, Node> _nodes = new();
    private readonly List<(string Text, Point At)> _stages = new();
    private List<Node> _order = new();
    private AppState? _subscribed;
    private int _patientId = -1;
    private bool _vertical;
    private double _colW = 150;
    private double _layoutWidth = -1;
    private int _nameLines = 1;
    private Size _extent;
    private Point _marker;
    private double _markerAlpha;
    private double _markerPop = 1;
    private int? _hover;
    private bool _keyboardFocus;
    private Point? _touchDown;
    private bool _revealPending;

    static PlanSequenceControl()
    {
        FocusableProperty.OverrideDefaultValue<PlanSequenceControl>(true);
        AffectsMeasure<PlanSequenceControl>(ViewportWidthProperty);
    }

    public PlanSequenceControl()
    {
        _animator = new FrameAnimator(this, Tick);
        ClipToBounds = true;
    }

    /// <summary>Raised when a step is chosen with the pointer or a finger (not with the keyboard).</summary>
    public event EventHandler? StepActivated;

    public AppState? State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    /// <summary>Id of the selected procedure, or null.</summary>
    public int? SelectedId
    {
        get => GetValue(SelectedIdProperty);
        set => SetValue(SelectedIdProperty, value);
    }

    public double ViewportWidth
    {
        get => GetValue(ViewportWidthProperty);
        set => SetValue(ViewportWidthProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StateProperty) Subscribe();
        else if (change.Property == SelectedIdProperty) OnSelectionChanged(change.GetOldValue<int?>() is null);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Subscribe();
        Sync(true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_subscribed is not null) _subscribed.Changed -= OnStateChanged;
        _subscribed = null;
        _animator.Stop();
    }

    private void Subscribe()
    {
        if (ReferenceEquals(_subscribed, State)) return;
        if (_subscribed is not null) _subscribed.Changed -= OnStateChanged;
        _subscribed = State;
        if (_subscribed is not null) _subscribed.Changed += OnStateChanged;
        Sync(true);
    }

    private void OnStateChanged(Change what)
    {
        if ((what & (Change.Plan | Change.Patient | Change.Schedule | Change.Data)) != 0)
            Sync((what & (Change.Patient | Change.Data)) != 0);
    }

    /// <summary>Reads the plan again. Steps that were already drawn keep their place and travel to the new one.</summary>
    private void Sync(bool fresh)
    {
        var state = State;
        if (state is null)
        {
            _nodes.Clear();
            _order.Clear();
            InvalidateMeasure();
            return;
        }
        var pid = state.CurrentPatient.Id;
        if (fresh || pid != _patientId)
        {
            _nodes.Clear();
            _patientId = pid;
            _revealPending = true;
        }
        var steps = PlanSequence.Ordered(state, pid);
        var keep = steps.Select(p => p.Id).ToHashSet();
        foreach (var id in _nodes.Keys.Where(k => !keep.Contains(k)).ToList()) _nodes.Remove(id);
        _order = new List<Node>(steps.Count);
        foreach (var p in steps)
        {
            if (!_nodes.TryGetValue(p.Id, out var n))
            {
                n = new Node { Appear = fresh ? 1 : 0 };
                _nodes[p.Id] = n;
            }
            n.P = p;
            n.Name = null;
            _order.Add(n);
        }
        _layoutWidth = -1;
        InvalidateMeasure();
        InvalidateVisual();
        _animator.Start();
    }

    // ───────────────────────────── Layout ─────────────────────────────

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? ViewportWidth : availableSize.Width;
        if (width <= 0 || double.IsNaN(width)) width = 320;
        Arrange(width);
        return _extent;
    }

    private void Arrange(double width)
    {
        if (Math.Abs(width - _layoutWidth) < 0.5 && _order.All(n => n.Name is not null)) return;
        _layoutWidth = width;
        _stages.Clear();
        var count = _order.Count;
        if (count == 0)
        {
            _extent = new Size(width, 64);
            return;
        }

        _vertical = width < 560;
        if (_vertical)
        {
            _colW = width;
            var y = 0.0;
            ProcedureStatus? stage = null;
            foreach (var n in _order)
            {
                if (n.P.Status != stage)
                {
                    stage = n.P.Status;
                    _stages.Add((PlanSequence.Stage(n.P.Status), new Point(42, y + 6)));
                    y += 30;
                }
                n.Target = new Point(18, y + 22);
                y += RowHeight;
            }
            _extent = new Size(width, y + 4);
        }
        else
        {
            _colW = Math.Clamp((width - 26) / count, 126, 214);
            ProcedureStatus? stage = null;
            for (var i = 0; i < count; i++)
            {
                var n = _order[i];
                n.Target = new Point(20 + i * _colW, TrackY);
                if (n.P.Status == stage) continue;
                stage = n.P.Status;
                _stages.Add((PlanSequence.Stage(n.P.Status), new Point(n.Target.X - NodeRadius, 4)));
            }
        }

        var state = State;
        var lines = 1;
        foreach (var n in _order)
        {
            var p = n.P;
            var done = p.Status == ProcedureStatus.Completed;
            var nameBrush = done ? Palette.ForestSoftBrush : Palette.ForestBrush;
            n.Name = Palette.Text(Labels.Of(p.Kind), Palette.Serif, 15.5, nameBrush);
            n.Name.Trimming = TextTrimming.CharacterEllipsis;
            if (_vertical)
            {
                n.Name.MaxLineCount = 1;
                n.Name.MaxTextWidth = Math.Max(60, width - 42 - 84);
            }
            else
            {
                n.Name.MaxLineCount = 2;
                n.Name.MaxTextWidth = _colW - 20;
                n.Name.LineHeight = NameLine;
                if (n.Name.Height > NameLine * 1.5) lines = 2;
            }

            var who = state?.Data.Practitioners.FirstOrDefault(x => x.Id == p.PractitionerId)?.Initials ?? "";
            var cost = $"{p.Cost:N0} kr";
            n.Teeth = Palette.Text(_vertical ? PlanSequence.TeethText(p) + " · " + who : PlanSequence.TeethText(p), Palette.Sans, 12, Palette.ForestSoftBrush);
            n.Teeth.Trimming = TextTrimming.CharacterEllipsis;
            n.Teeth.MaxLineCount = 1;
            n.Teeth.MaxTextWidth = _vertical ? Math.Max(60, width - 42 - 8) : _colW - 20;

            n.When = p.Status switch
            {
                ProcedureStatus.Completed => Palette.Text(p.Date is { } d ? "Done " + d.ToString("d MMM yyyy") : "Done", Palette.Sans, 11.5, Palette.MutedBrush),
                ProcedureStatus.Scheduled => Palette.Text(p.Date is { } d ? d.ToString("ddd d MMM · HH:mm") : "Booked", Palette.SansSemiBold, 11.5, Palette.CopperBrush),
                _ => Palette.Text("not yet booked", Palette.SerifItalic, 13, Palette.MutedBrush)
            };
            n.Cost = _vertical
                ? Palette.Text(cost, Palette.SansMedium, 12.5, nameBrush)
                : Palette.Text(who + " · " + cost, Palette.SansMedium, 12, nameBrush);
        }
        _nameLines = lines;
        if (!_vertical)
            _extent = new Size(Math.Max(width, 20 + count * _colW + 6), TrackY + 22 + lines * NameLine + 3 * LineHeight + 12);

        foreach (var n in _order)
        {
            if (n.Placed) continue;
            n.Pos = n.Target;
            n.Placed = true;
        }
        if (Selected() is { } s && _markerAlpha < 0.05) _marker = s.Target;
        if (_revealPending)
        {
            _revealPending = false;
            Dispatcher.UIThread.Post(RevealCurrent, DispatcherPriority.Background);
        }
        _animator.Start();
    }

    /// <summary>Opens on the part of the plan that is still ahead rather than on its oldest history.</summary>
    private void RevealCurrent()
    {
        if (_vertical || this.FindAncestorOfType<ScrollViewer>() is not { } scroller) return;
        var first = _order.FirstOrDefault(n => n.P.Status != ProcedureStatus.Completed) ?? _order.LastOrDefault();
        if (first is null) return;
        var max = Math.Max(0, _extent.Width - scroller.Viewport.Width);
        scroller.Offset = new Vector(Math.Clamp(first.Target.X - 20 - _colW, 0, max), scroller.Offset.Y);
    }

    /// <summary>Scrolls the selected step into view: sideways inside the sequence, or down the page when the keyboard is driving.</summary>
    private void EnsureVisible(Node n)
    {
        var cell = CellOf(n.Target);
        if (_vertical)
        {
            if (_keyboardFocus) this.BringIntoView(cell.Inflate(new Thickness(0, 34)));
            return;
        }
        if (this.FindAncestorOfType<ScrollViewer>() is not { } scroller) return;
        var x = scroller.Offset.X;
        var view = scroller.Viewport.Width;
        if (cell.X - 24 < x) x = cell.X - 24;
        else if (cell.Right + 24 > x + view) x = cell.Right + 24 - view;
        var max = Math.Max(0, _extent.Width - view);
        scroller.Offset = new Vector(Math.Clamp(x, 0, max), scroller.Offset.Y);
    }

    private Node? Selected() => SelectedId is { } id && _nodes.TryGetValue(id, out var n) ? n : null;

    private Rect CellOf(Point at) => _vertical
        ? new Rect(3, at.Y - 23, Math.Max(10, Bounds.Width - 6), RowHeight - 4)
        : new Rect(at.X - 17, at.Y - 20, _colW - 6, Math.Max(10, _extent.Height - at.Y + 18));

    private Rect HitCell(Node n) => _vertical
        ? new Rect(0, n.Target.Y - 25, Bounds.Width, RowHeight)
        : new Rect(n.Target.X - 20, 0, _colW, Bounds.Height);

    private void OnSelectionChanged(bool fromNothing)
    {
        if (Selected() is { } n)
        {
            if (fromNothing || _markerAlpha < 0.05) _marker = n.Pos;
            _markerPop = 0;
            Dispatcher.UIThread.Post(() => EnsureVisible(n), DispatcherPriority.Background);
        }
        _animator.Start();
        InvalidateVisual();
    }

    private bool Tick(double dt)
    {
        var more = false;
        var k = 1 - Math.Exp(-dt * 11);
        foreach (var n in _order)
        {
            var d = n.Target - n.Pos;
            if (Math.Abs(d.X) + Math.Abs(d.Y) > 0.4)
            {
                n.Pos += d * k;
                more = true;
            }
            else n.Pos = n.Target;
            if (n.Appear < 1)
            {
                n.Appear = Math.Min(1, n.Appear + dt / 0.35);
                more = true;
            }
        }

        var sel = Selected();
        var alphaTarget = sel is null ? 0.0 : 1.0;
        if (Math.Abs(_markerAlpha - alphaTarget) > 0.001)
        {
            _markerAlpha = Ease.Approach(_markerAlpha, alphaTarget, dt, 0.18);
            more = true;
        }
        if (sel is not null)
        {
            var d = sel.Pos - _marker;
            if (Math.Abs(d.X) + Math.Abs(d.Y) > 0.4)
            {
                _marker += d * (1 - Math.Exp(-dt * 14));
                more = true;
            }
            else _marker = sel.Pos;
            if (_markerPop < 1)
            {
                _markerPop = Math.Min(1, _markerPop + dt / 0.38);
                more = true;
            }
        }
        InvalidateVisual();
        return more;
    }

    // ───────────────────────────── Rendering ─────────────────────────────

    public override void Render(DrawingContext dc)
    {
        base.Render(dc);
        if (Bounds.Width < 10 || Bounds.Height < 10) return;
        // An invisible fill so the whole control receives pointer input.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));

        if (_order.Count == 0)
        {
            dc.DrawText(Palette.Text("Nothing is in the plan yet. Add a first step to begin the sequence.", Palette.SerifItalic, 14.5, Palette.MutedBrush), new Point(2, 20));
            return;
        }

        // The track, drawn step to step so that it follows steps while they travel.
        for (var i = 1; i < _order.Count; i++)
        {
            var a = _order[i - 1];
            var b = _order[i];
            var pen = b.P.Status switch
            {
                ProcedureStatus.Completed => new Pen(Palette.SageDeepBrush, 1.6),
                ProcedureStatus.Scheduled => new Pen(Palette.CopperBrush, 1.2),
                _ => new Pen(Palette.CopperLightBrush, 1.2, new DashStyle(new[] { 3.0, 3.0 }, 0))
            };
            dc.DrawLine(pen, a.Pos, b.Pos);
        }

        foreach (var (text, at) in _stages)
            dc.DrawText(Palette.Text(text, Palette.SerifItalic, 15, Palette.MutedBrush), at);

        if (_hover is { } hid && hid != SelectedId && _nodes.TryGetValue(hid, out var hovered))
            dc.DrawRectangle(Palette.Brush(Palette.SageMist, 0.85), null, CellOf(hovered.Pos), 10, 10);

        if (_markerAlpha > 0.01)
        {
            using (dc.PushOpacity(_markerAlpha))
            {
                dc.DrawRectangle(Palette.Brush(Palette.CopperPale, 0.42), null, CellOf(_marker), 10, 10);
                var r = 14.5 + (1 - Ease.OutBack(_markerPop)) * 9;
                dc.DrawEllipse(Palette.Brush(Palette.CopperPale, 0.9), new Pen(Palette.CopperBrush, 2), _marker, r, r);
            }
        }

        foreach (var n in _order)
        {
            if (n.Name is null) continue;
            DrawNode(dc, n);
            DrawText(dc, n);
        }

        if (_keyboardFocus && Selected() is { } focus)
            dc.DrawEllipse(null, new Pen(Palette.ForestBrush, 1.2, new DashStyle(new[] { 1.0, 2.6 }, 0), PenLineCap.Round), focus.Pos, 19.5, 19.5);
    }

    private static void DrawNode(DrawingContext dc, Node n)
    {
        var scale = 0.4 + 0.6 * Ease.OutBack(n.Appear);
        var r = NodeRadius * scale;
        using var _ = dc.PushOpacity(Math.Min(1, n.Appear * 1.6));
        switch (n.P.Status)
        {
            case ProcedureStatus.Completed:
                dc.DrawEllipse(Palette.SageDeepBrush, null, n.Pos, r, r);
                var tick = new Pen(Palette.WhiteBrush, 1.8, null, PenLineCap.Round, PenLineJoin.Round);
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(n.Pos + new Vector(-4.1, 0.4) * scale, false);
                    c.LineTo(n.Pos + new Vector(-1.3, 3.2) * scale);
                    c.LineTo(n.Pos + new Vector(4.2, -3.1) * scale);
                    c.EndFigure(false);
                }
                dc.DrawGeometry(null, tick, g);
                break;
            case ProcedureStatus.Scheduled:
                dc.DrawEllipse(Palette.CopperBrush, null, n.Pos, r, r);
                dc.DrawEllipse(Palette.WhiteBrush, null, n.Pos, 2.8 * scale, 2.8 * scale);
                break;
            default:
                dc.DrawEllipse(Palette.PorcelainBrush, new Pen(Palette.CopperBrush, 1.5, new DashStyle(new[] { 2.2, 2.0 }, 0)), n.Pos, r, r);
                break;
        }
    }

    private void DrawText(DrawingContext dc, Node n)
    {
        using var _ = dc.PushOpacity(Math.Min(1, n.Appear * 1.6));
        if (_vertical)
        {
            var x = n.Pos.X + 24;
            var top = n.Pos.Y - 13;
            dc.DrawText(n.Name!, new Point(x, top));
            dc.DrawText(n.Cost!, new Point(Bounds.Width - 12 - n.Cost!.Width, top + 3));
            dc.DrawText(n.Teeth!, new Point(x, top + 22));
            // The date sits at the right of the second line when there is room for it.
            var whenX = Bounds.Width - 12 - n.When!.Width;
            if (whenX > x + n.Teeth!.Width + 10) dc.DrawText(n.When, new Point(whenX, top + 22 + (n.Teeth.Height - n.When.Height) / 2));
        }
        else
        {
            var x = n.Pos.X - NodeRadius;
            var y = n.Pos.Y + 21;
            dc.DrawText(n.Name!, new Point(x, y));
            y += _nameLines * NameLine + 3;
            dc.DrawText(n.Teeth!, new Point(x, y));
            y += LineHeight;
            dc.DrawText(n.When!, new Point(x, y + (LineHeight - n.When!.Height) / 2 - 1));
            y += LineHeight;
            dc.DrawText(n.Cost!, new Point(x, y));
        }
    }

    // ───────────────────────────── Input ─────────────────────────────

    private Node? HitTest(Point p) => _order.FirstOrDefault(n => HitCell(n).Contains(p));

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var hit = e.Pointer.Type == PointerType.Touch ? null : HitTest(e.GetPosition(this))?.P.Id;
        if (hit == _hover) return;
        _hover = hit;
        Cursor = hit is null ? Cursor.Default : new Cursor(StandardCursorType.Hand);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hover is null) return;
        _hover = null;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (State is null) return;
        var p = e.GetPosition(this);
        if (e.Pointer.Type == PointerType.Mouse)
        {
            Focus(NavigationMethod.Pointer);
            _keyboardFocus = false;
            Choose(HitTest(p));
            e.Handled = true;
        }
        else
            // A finger may be starting to scroll: decide when it lifts.
            _touchDown = p;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_touchDown is not { } down) return;
        _touchDown = null;
        var p = e.GetPosition(this);
        if (Math.Abs(p.X - down.X) + Math.Abs(p.Y - down.Y) > 12) return;
        Focus(NavigationMethod.Pointer);
        _keyboardFocus = false;
        Choose(HitTest(p));
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _touchDown = null;
    }

    private void Choose(Node? n)
    {
        SetCurrentValue(SelectedIdProperty, n?.P.Id);
        if (n is not null) StepActivated?.Invoke(this, EventArgs.Empty);
    }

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
        if (_order.Count == 0) return;
        var i = Selected() is { } s ? _order.IndexOf(s) : -1;
        switch (e.Key)
        {
            case Key.Left:
            case Key.Up:
                i = i < 0 ? _order.Count - 1 : Math.Max(0, i - 1);
                break;
            case Key.Right:
            case Key.Down:
                i = i < 0 ? 0 : Math.Min(_order.Count - 1, i + 1);
                break;
            case Key.Home:
                i = 0;
                break;
            case Key.End:
                i = _order.Count - 1;
                break;
            case Key.Enter:
            case Key.Space:
                if (i < 0) i = _order.FindIndex(n => n.P.Status != ProcedureStatus.Completed);
                if (i < 0) i = 0;
                break;
            case Key.Escape:
                SetCurrentValue(SelectedIdProperty, null);
                e.Handled = true;
                return;
            default:
                return;
        }
        _keyboardFocus = true;
        e.Handled = true;
        SetCurrentValue(SelectedIdProperty, _order[i].P.Id);
        InvalidateVisual();
    }
}
