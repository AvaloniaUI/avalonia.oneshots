using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Quartermaster.Drawing;
using Quartermaster.Models;

namespace Quartermaster.Controls;

public sealed record BoardRow(Asset Asset, IReadOnlyList<MaintTask> Tasks);

/// <summary>
/// The maintenance scheduling board. Assets run down the side, days run across. Bars can be dragged to another
/// date or stretched by their right edge; empty space pans the calendar. Used twice: once as the fixed date
/// header and once as the scrolling body, both bound to the same start day and day width.
/// </summary>
public class ScheduleBoard : Control
{
    public static readonly StyledProperty<IReadOnlyList<BoardRow>?> RowsProperty =
        AvaloniaProperty.Register<ScheduleBoard, IReadOnlyList<BoardRow>?>(nameof(Rows));
    public static readonly StyledProperty<double> StartDayProperty =
        AvaloniaProperty.Register<ScheduleBoard, double>(nameof(StartDay), -7, defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);
    public static readonly StyledProperty<double> DayWidthProperty = AvaloniaProperty.Register<ScheduleBoard, double>(nameof(DayWidth), 22);
    public static readonly StyledProperty<MaintTask?> SelectedProperty =
        AvaloniaProperty.Register<ScheduleBoard, MaintTask?>(nameof(Selected), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);
    public static readonly StyledProperty<bool> HeaderOnlyProperty = AvaloniaProperty.Register<ScheduleBoard, bool>(nameof(HeaderOnly));
    public static readonly StyledProperty<DataStore?> StoreProperty = AvaloniaProperty.Register<ScheduleBoard, DataStore?>(nameof(Store));
    public static readonly StyledProperty<int> RevisionProperty = AvaloniaProperty.Register<ScheduleBoard, int>(nameof(Revision));

    public const double RowH = 26, HeadH = 42;
    int _mode; // 1 pan, 2 move, 3 resize
    Point _origin;
    double _origStartDay, _dragStart;
    int _dragDays;
    MaintTask? _drag;
    bool _moved;

    static ScheduleBoard()
    {
        AffectsRender<ScheduleBoard>(RowsProperty, StartDayProperty, DayWidthProperty, SelectedProperty, RevisionProperty);
        AffectsMeasure<ScheduleBoard>(RowsProperty, HeaderOnlyProperty);
    }

    public IReadOnlyList<BoardRow>? Rows { get => GetValue(RowsProperty); set => SetValue(RowsProperty, value); }
    public double StartDay { get => GetValue(StartDayProperty); set => SetValue(StartDayProperty, value); }
    public double DayWidth { get => GetValue(DayWidthProperty); set => SetValue(DayWidthProperty, value); }
    public MaintTask? Selected { get => GetValue(SelectedProperty); set => SetValue(SelectedProperty, value); }
    public bool HeaderOnly { get => GetValue(HeaderOnlyProperty); set => SetValue(HeaderOnlyProperty, value); }
    public DataStore? Store { get => GetValue(StoreProperty); set => SetValue(StoreProperty, value); }
    public int Revision { get => GetValue(RevisionProperty); set => SetValue(RevisionProperty, value); }

    double LabelW => Bounds.Width < 560 ? 86 : 178;
    double X(double day) => LabelW + (day - StartDay) * DayWidth;
    static double Off(DateTime d) => (d - DataStore.Today).TotalDays;

    protected override Size MeasureOverride(Size availableSize)
    {
        double w = double.IsInfinity(availableSize.Width) ? 900 : availableSize.Width;
        return new Size(w, HeaderOnly ? HeadH : Math.Max(RowH, (Rows?.Count ?? 0) * RowH));
    }

    (MaintTask? Task, bool Edge) Hit(Point p)
    {
        var rows = Rows;
        if (HeaderOnly || rows == null || p.X < LabelW) return (null, false);
        int r = (int)(p.Y / RowH);
        if (r < 0 || r >= rows.Count) return (null, false);
        var tasks = rows[r].Tasks;
        for (int i = tasks.Count - 1; i >= 0; i--)
        {
            var t = tasks[i];
            double x0 = X(Off(t.Start)), x1 = Math.Max(x0 + 9, X(Off(t.Start) + t.Days));
            if (t.Type == TaskType.Milestone) { x0 -= 3; x1 = x0 + DayWidth + 6; }
            if (p.X >= x0 - 1 && p.X <= x1 + 2)
                return (t, t.Type != TaskType.Milestone && t.State != TaskState.Completed && p.X >= x1 - 7);
        }
        return (null, false);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetPosition(this);
        _origin = p;
        _origStartDay = StartDay;
        _moved = false;
        var (t, edge) = Hit(p);
        if (t != null)
        {
            SetCurrentValue(SelectedProperty, t);
            if (t.State != TaskState.Completed)
            {
                _drag = t;
                _dragStart = Off(t.Start);
                _dragDays = t.Days;
                _mode = edge ? 3 : 2;
            }
            else _mode = 0;
        }
        else _mode = 1;
        if (_mode != 0) e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_mode == 0)
        {
            var (t, edge) = Hit(p);
            Cursor = t == null ? Cursor.Default : new Cursor(edge ? StandardCursorType.SizeWestEast : StandardCursorType.Hand);
            return;
        }
        double dx = p.X - _origin.X;
        if (Math.Abs(dx) > 3) _moved = true;
        if (_mode == 1) SetCurrentValue(StartDayProperty, Math.Clamp(_origStartDay - dx / DayWidth, -380, 200));
        else if (_drag != null)
        {
            int dd = (int)Math.Round(dx / DayWidth);
            if (_mode == 2) _dragStart = Off(_drag.Start) + dd;
            else _dragDays = Math.Max(1, _drag.Days + dd);
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag != null && _moved && Store != null)
        {
            var start = DataStore.Today.AddDays(Math.Round(_dragStart));
            if (start != _drag.Start || _dragDays != _drag.Days) Store.MoveTask(_drag, start, _dragDays);
        }
        _drag = null;
        _mode = 0;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        double d = Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) ? e.Delta.X : e.KeyModifiers.HasFlag(KeyModifiers.Shift) || HeaderOnly ? e.Delta.Y : 0;
        if (d == 0) return;
        SetCurrentValue(StartDayProperty, Math.Clamp(StartDay - d * 60 / DayWidth, -380, 200));
        e.Handled = true;
    }

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height, lw = LabelW, dw = DayWidth;
        if (w < 40) return;
        int d0 = (int)Math.Floor(StartDay), d1 = (int)Math.Ceiling(StartDay + (w - lw) / dw);
        if (HeaderOnly) { RenderHeader(dc, w, lw, dw, d0, d1); return; }

        dc.DrawRectangle(Ink.Paper, null, new Rect(0, 0, w, h));
        var rows = Rows;
        int n = rows?.Count ?? 0;
        using (dc.PushClip(new Rect(lw, 0, w - lw, h)))
        {
            for (int r = 1; r < n; r += 2) dc.DrawRectangle(Ink.B("#12404A2A"), null, new Rect(lw, r * RowH, w - lw, RowH));
            for (int d = d0; d <= d1; d++)
            {
                var date = DataStore.Today.AddDays(d);
                double x = Math.Round(X(d));
                if (dw >= 5 && date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                    dc.DrawRectangle(Ink.B("#1C404A2A"), null, new Rect(x, 0, dw, h));
                if (date.Day == 1) dc.DrawLine(Ink.Pen(Ink.OliveLight, 1.5), new Point(x + .5, 0), new Point(x + .5, h));
                else if (date.DayOfWeek == DayOfWeek.Monday || dw >= 18)
                    dc.DrawLine(Ink.Pen(Ink.B(date.DayOfWeek == DayOfWeek.Monday ? "#38404A2A" : "#16404A2A"), 1), new Point(x + .5, 0), new Point(x + .5, h));
            }
            for (int r = 0; r < n; r++)
            {
                double y = r * RowH;
                dc.DrawLine(Ink.Pen(Ink.B("#26404A2A"), 1), new Point(lw, y + RowH - .5), new Point(w, y + RowH - .5));
                foreach (var t in rows![r].Tasks)
                {
                    double so = t == _drag ? _dragStart : Off(t.Start);
                    int days = t == _drag ? _dragDays : t.Days;
                    if (so > d1 + 1 || so + days < d0 - 1) continue;
                    DrawBar(dc, t, X(so), Math.Max(9, days * dw), y);
                }
            }
            double tx = Math.Round(X(0)) + .5;
            dc.DrawRectangle(Ink.B("#22C2551B"), null, new Rect(tx, 0, dw, h));
            dc.DrawLine(Ink.Pen(Ink.Orange, 2), new Point(tx, 0), new Point(tx, h));
        }

        dc.DrawRectangle(Ink.PaperDeep, null, new Rect(0, 0, lw, h));
        for (int r = 0; r < n; r++)
        {
            var a = rows![r].Asset;
            double y = r * RowH;
            dc.DrawRectangle(Ink.Status(a.Status), null, new Rect(0, y + 1, 4, RowH - 2));
            dc.Text(a.Id, 9, y + 6, Ink.MonoMed, 11, Ink.Charcoal);
            if (lw > 120) dc.Text(Ink.Trim(a.Model.Name, Ink.CondReg, 12.5, lw - 86), 80, y + 5, Ink.CondReg, 12.5, Ink.Muted);
            dc.DrawLine(Ink.Pen(Ink.B("#40404A2A"), 1), new Point(0, y + RowH - .5), new Point(lw, y + RowH - .5));
        }
        dc.DrawLine(Ink.Pen(Ink.Olive, 1.5), new Point(lw - .5, 0), new Point(lw - .5, h));
        if (n == 0) dc.Text("NO WORK PERIODS MATCH THE CURRENT FILTERS", lw + 14, 5, Ink.MonoReg, 11, Ink.Muted);
    }

    void DrawBar(DrawingContext dc, MaintTask t, double x, double bw, double y)
    {
        var fill = Ink.Task(t.Type);
        bool sel = t == Selected, done = t.State == TaskState.Completed;
        if (t.Type == TaskType.Milestone)
        {
            double cx = x + DayWidth / 2, cy = y + RowH / 2, r = 7;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(cx, cy - r), true);
                c.LineTo(new Point(cx + r, cy)); c.LineTo(new Point(cx, cy + r)); c.LineTo(new Point(cx - r, cy));
                c.EndFigure(true);
            }
            dc.DrawGeometry(done ? Ink.Faint : Ink.Charcoal, sel ? Ink.Pen(Ink.Orange, 2) : null, g);
            return;
        }
        var rect = new Rect(x, y + 4, bw, RowH - 9);
        using (dc.PushOpacity(done ? .42 : t == _drag ? .8 : 1))
        {
            dc.DrawRectangle(fill, null, rect);
            if (t.State == TaskState.InProgress) dc.DrawRectangle(Ink.B("#38FFFFFF"), null, new Rect(rect.X, rect.Y, rect.Width, 4));
            if (t.State == TaskState.AwaitingParts)
                using (dc.PushClip(rect))
                    for (double hx = rect.X - rect.Height; hx < rect.Right; hx += 7)
                        dc.DrawLine(Ink.Pen(Ink.B("#B0F6F1DF"), 2), new Point(hx, rect.Bottom), new Point(hx + rect.Height, rect.Y));
            if (bw > 58)
                using (dc.PushClip(rect))
                    dc.Text(bw > 150 ? $"{t.Id} · {t.Title.ToUpperInvariant()}" : t.Id, rect.X + 5, rect.Y + 2, Ink.MonoMed, 9.5, Ink.White);
        }
        if (sel)
        {
            dc.DrawRectangle(null, Ink.Pen(Ink.Charcoal, 2), rect.Inflate(1.5));
            if (!done)
            {
                dc.DrawRectangle(Ink.Charcoal, null, new Rect(rect.Right - 4, rect.Y, 5, rect.Height));
                dc.DrawLine(Ink.Pen(Ink.White, 1), new Point(rect.Right - 1.5, rect.Y + 4), new Point(rect.Right - 1.5, rect.Bottom - 4));
            }
        }
    }

    void RenderHeader(DrawingContext dc, double w, double lw, double dw, int d0, int d1)
    {
        dc.DrawRectangle(Ink.Olive, null, new Rect(0, 0, w, HeadH));
        using (dc.PushClip(new Rect(lw, 0, w - lw, HeadH)))
        {
            dc.DrawRectangle(Ink.OliveDark, null, new Rect(lw, 0, w - lw, 20));
            bool first = true;
            for (int d = d0; d <= d1; d++)
            {
                var date = DataStore.Today.AddDays(d);
                double x = Math.Round(X(d));
                if (date.Day == 1 || first)
                {
                    if (date.Day == 1) dc.DrawLine(Ink.Pen(Ink.OlivePale, 1), new Point(x + .5, 0), new Point(x + .5, HeadH));
                    // a month's name pins to the left edge until the next month pushes it out
                    double next = X(d + DateTime.DaysInMonth(date.Year, date.Month) - date.Day + 1);
                    string label = $"{DataStore.MonthLabels[date.Month - 1]} {date.Year}";
                    double lx = Math.Max(x + 5, lw + 5);
                    if (lx + 62 < next || date.Day == 1) dc.Text(label, lx, 3, Ink.CondSemi, 13, Ink.White);
                    first = false;
                }
                if (dw >= 15)
                {
                    bool we = date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
                    dc.Text(date.Day.ToString("D2"), x + dw / 2, 25, Ink.MonoReg, 9.5, d == 0 ? Ink.Lamp : we ? Ink.OlivePale : Ink.White, 0);
                }
                else if (date.DayOfWeek == DayOfWeek.Monday)
                {
                    dc.DrawLine(Ink.Pen(Ink.OliveLight, 1), new Point(x + .5, 20), new Point(x + .5, HeadH));
                    if (dw * 7 >= 24) dc.Text(date.Day.ToString("D2"), x + 3, 25, Ink.MonoReg, 9.5, Ink.White);
                }
            }
            double tx = Math.Round(X(0));
            dc.DrawRectangle(Ink.Orange, null, new Rect(tx, HeadH - 4, Math.Max(3, dw), 4));
        }
        dc.Text(lw > 120 ? "ASSET · WORK PERIODS" : "ASSET", 9, 13, Ink.CondSemi, 13.5, Ink.White);
        dc.DrawLine(Ink.Pen(Ink.OlivePale, 1), new Point(lw - .5, 0), new Point(lw - .5, HeadH));
    }
}
