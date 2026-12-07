using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.VisualTree;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using LinneaDental.Drawing;
using LinneaDental.Models;
using LinneaDental.Services;

namespace LinneaDental.Controls;

/// <summary>
/// The life of one tooth along a line: a node for every examination and every date on which something
/// was recorded, ending at today. Selecting a node sets <see cref="SelectedDate"/>, which the tooth
/// illustration and the record list follow.
/// </summary>
public sealed class ToothTimeline : Control
{
    public static readonly StyledProperty<AppState?> StateProperty =
        AvaloniaProperty.Register<ToothTimeline, AppState?>(nameof(State));

    public static readonly StyledProperty<int?> ToothProperty =
        AvaloniaProperty.Register<ToothTimeline, int?>(nameof(Tooth));

    /// <summary>The date being looked at. Null means today.</summary>
    public static readonly StyledProperty<DateTime?> SelectedDateProperty =
        AvaloniaProperty.Register<ToothTimeline, DateTime?>(nameof(SelectedDate), defaultBindingMode: BindingMode.TwoWay);

    private const double Spacing = 50;
    private const double Edge = 26;
    private readonly FrameAnimator _animator;
    private AppState? _subscribed;
    private List<Node> _nodes = new();
    private double _markerX = double.NaN;
    private int _hover = -1;

    private sealed record Node(DateTime? Date, string Label, List<Condition> Marks, bool IsExam);

    static ToothTimeline()
    {
        FocusableProperty.OverrideDefaultValue<ToothTimeline>(true);
        AffectsMeasure<ToothTimeline>(ToothProperty);
    }

    public ToothTimeline()
    {
        _animator = new FrameAnimator(this, Tick);
        Height = 74;
    }

    public AppState? State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    public int? Tooth
    {
        get => GetValue(ToothProperty);
        set => SetValue(ToothProperty, value);
    }

    public DateTime? SelectedDate
    {
        get => GetValue(SelectedDateProperty);
        set => SetValue(SelectedDateProperty, value);
    }

    private int? Current => Tooth ?? State?.PrimaryTooth;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StateProperty) Subscribe();
        else if (change.Property == ToothProperty) Rebuild();
        else if (change.Property == SelectedDateProperty) { _animator.Start(); InvalidateVisual(); }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Subscribe();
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
        Rebuild();
    }

    private void OnStateChanged(Change what)
    {
        if ((what & (Change.Selection | Change.Chart | Change.Patient | Change.Data)) != 0) Rebuild();
    }

    private void Rebuild()
    {
        var nodes = new List<Node>();
        if (State is { } s && Current is { } fdi)
        {
            var pid = s.CurrentPatient.Id;
            var exams = s.ExamsFor(pid).Select(e => e.Date.Date).ToHashSet();
            var records = s.RecordsFor(pid, fdi).ToList();
            foreach (var date in s.TimelineFor(pid, fdi))
            {
                if (date >= s.Today) continue;
                var marks = records.Where(r => r.Date.Date == date).Select(r => r.Condition).Distinct().ToList();
                nodes.Add(new Node(date, date.ToString("MMM yy"), marks, exams.Contains(date)));
            }
            var today = records.Where(r => r.Date.Date >= s.Today).Select(r => r.Condition).Distinct().ToList();
            nodes.Add(new Node(null, "Today", today, false));
        }
        _nodes = nodes;
        _markerX = double.NaN;
        InvalidateMeasure();
        InvalidateVisual();
        // When the line is longer than its viewport, start at the selected end.
        Avalonia.Threading.Dispatcher.UIThread.Post(RevealSelection, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    protected override Size MeasureOverride(Size available)
    {
        var need = Edge * 2 + Math.Max(0, _nodes.Count - 1) * Spacing;
        var w = double.IsInfinity(available.Width) ? need : Math.Max(need, available.Width);
        return new Size(w, 74);
    }

    private double XOf(int i)
    {
        var n = _nodes.Count;
        if (n <= 1) return Bounds.Width / 2;
        return Edge + (Bounds.Width - 2 * Edge) * i / (n - 1);
    }

    private int SelectedIndex
    {
        get
        {
            var d = SelectedDate;
            if (d is null) return _nodes.Count - 1;
            var i = _nodes.FindIndex(n => n.Date == d.Value.Date);
            return i < 0 ? _nodes.Count - 1 : i;
        }
    }

    private bool Tick(double dt)
    {
        if (_nodes.Count == 0) return false;
        var target = XOf(SelectedIndex);
        if (double.IsNaN(_markerX)) _markerX = target;
        var diff = target - _markerX;
        if (Math.Abs(diff) < 0.4) { _markerX = target; InvalidateVisual(); return false; }
        _markerX += diff * Math.Min(1, dt * 14);
        InvalidateVisual();
        return true;
    }

    public override void Render(DrawingContext dc)
    {
        base.Render(dc);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        if (_nodes.Count == 0) return;
        const double y = 26;
        var sel = SelectedIndex;
        if (double.IsNaN(_markerX)) _markerX = XOf(sel);

        dc.DrawLine(new Pen(Palette.Brush(Palette.Divider), 1.5), new Point(XOf(0), y), new Point(XOf(_nodes.Count - 1), y));
        // The part of the line already travelled, up to the selected date.
        dc.DrawLine(new Pen(Palette.SageStrongBrush, 2), new Point(XOf(0), y), new Point(_markerX, y));
        dc.DrawEllipse(Palette.Brush(Palette.CopperPale, 0.9), new Pen(Palette.CopperBrush, 1.6), new Point(_markerX, y), 12, 12);

        for (var i = 0; i < _nodes.Count; i++)
        {
            var n = _nodes[i];
            var x = XOf(i);
            var has = n.Marks.Count > 0;
            var r = has ? 5.2 : 3.6;
            if (i == _hover && i != sel) dc.DrawEllipse(Palette.Brush(Palette.Sage, 0.55), null, new Point(x, y), 10, 10);
            dc.DrawEllipse(has ? Palette.SageDeepBrush : Palette.WhiteBrush, new Pen(has ? Palette.SageDeepBrush : Palette.SageStrongBrush, 1.4), new Point(x, y), r, r);
            // Small ticks in the colour of what was recorded on that date.
            var tx = x - (n.Marks.Count * 7 - 2) / 2.0;
            foreach (var c in n.Marks)
            {
                dc.DrawRectangle(Palette.Brush(Palette.Of(c)), null, new Rect(tx, 6, 5, 5), 1.5, 1.5);
                tx += 7;
            }
            Palette.DrawCentred(dc, n.Label, i == sel ? Palette.SansSemiBold : Palette.Sans, 10.5,
                i == sel ? Palette.CopperBrush : Palette.MutedBrush, new Point(x, y + 23));
            if (n.IsExam)
                Palette.DrawCentred(dc, "exam", Palette.Sans, 9, Palette.FaintBrush, new Point(x, y + 36));
        }
    }

    private int HitTest(Point p)
    {
        var best = -1;
        var bestDistance = Spacing / 2 + 2;
        for (var i = 0; i < _nodes.Count; i++)
        {
            var d = Math.Abs(XOf(i) - p.X);
            if (d < bestDistance) { bestDistance = d; best = i; }
        }
        return best;
    }

    private void Select(int i)
    {
        if (i < 0 || i >= _nodes.Count) return;
        SetCurrentValue(SelectedDateProperty, _nodes[i].Date);
        _animator.Start();
        RevealSelection();
    }

    private void RevealSelection()
    {
        if (_nodes.Count == 0 || Bounds.Width <= 0) return;
        // Scroll only the timeline's own horizontal viewport. BringIntoView would also scroll the page,
        // which pulls a stacked layout away from the chart every time a tooth is selected.
        if (this.FindAncestorOfType<ScrollViewer>() is not { } viewer) return;
        var max = Math.Max(0, viewer.Extent.Width - viewer.Viewport.Width);
        if (max <= 0) return;
        var x = XOf(SelectedIndex);
        var offset = viewer.Offset.X;
        if (x - Edge < offset) offset = x - Edge;
        else if (x + Edge > offset + viewer.Viewport.Width) offset = x + Edge - viewer.Viewport.Width;
        viewer.Offset = new Vector(Math.Clamp(offset, 0, max), viewer.Offset.Y);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var hit = e.Pointer.Type == PointerType.Touch ? -1 : HitTest(e.GetPosition(this));
        if (hit == _hover) return;
        _hover = hit;
        Cursor = hit < 0 ? Cursor.Default : new Cursor(StandardCursorType.Hand);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = -1;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus(NavigationMethod.Pointer);
        Select(HitTest(e.GetPosition(this)));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.Key)
        {
            case Key.Left: Select(Math.Max(0, SelectedIndex - 1)); break;
            case Key.Right: Select(Math.Min(_nodes.Count - 1, SelectedIndex + 1)); break;
            case Key.Home: Select(0); break;
            case Key.End: Select(_nodes.Count - 1); break;
            default: return;
        }
        e.Handled = true;
    }
}
