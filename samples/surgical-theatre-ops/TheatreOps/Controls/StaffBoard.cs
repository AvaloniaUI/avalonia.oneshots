using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using TheatreOps.Models;

namespace TheatreOps.Controls;

/// <summary>
/// Staff profiles with a horizontal timeline each: shift, breaks, completed, current and
/// upcoming cases. Reads the same procedures as the schedule board, so edits there move here.
/// </summary>
public sealed class StaffBoard : Control
{
    public static readonly StyledProperty<Hospital?> HospitalProperty = AvaloniaProperty.Register<StaffBoard, Hospital?>(nameof(Hospital));
    public static readonly StyledProperty<double> NowProperty = AvaloniaProperty.Register<StaffBoard, double>(nameof(Now));
    public static readonly StyledProperty<StaffRole?> RoleFilterProperty = AvaloniaProperty.Register<StaffBoard, StaffRole?>(nameof(RoleFilter));
    public static readonly StyledProperty<StaffMember?> SelectedStaffProperty = AvaloniaProperty.Register<StaffBoard, StaffMember?>(nameof(SelectedStaff));
    public static readonly StyledProperty<ICommand?> SelectCommandProperty = AvaloniaProperty.Register<StaffBoard, ICommand?>(nameof(SelectCommand));
    public static readonly StyledProperty<ICommand?> OpenCommandProperty = AvaloniaProperty.Register<StaffBoard, ICommand?>(nameof(OpenCommand));

    public Hospital? Hospital { get => GetValue(HospitalProperty); set => SetValue(HospitalProperty, value); }
    public double Now { get => GetValue(NowProperty); set => SetValue(NowProperty, value); }
    public StaffRole? RoleFilter { get => GetValue(RoleFilterProperty); set => SetValue(RoleFilterProperty, value); }
    public StaffMember? SelectedStaff { get => GetValue(SelectedStaffProperty); set => SetValue(SelectedStaffProperty, value); }
    public ICommand? SelectCommand { get => GetValue(SelectCommandProperty); set => SetValue(SelectCommandProperty, value); }
    public ICommand? OpenCommand { get => GetValue(OpenCommandProperty); set => SetValue(OpenCommandProperty, value); }

    static StaffBoard()
    {
        AffectsRender<StaffBoard>(SelectedStaffProperty);
        AffectsMeasure<StaffBoard>(RoleFilterProperty, HospitalProperty);
        FocusableProperty.OverrideDefaultValue<StaffBoard>(true);
    }

    private const double RowH = 48;
    private const double GroupH = 30;
    private const double HeaderH = 30;
    private const double MinPxPerMinute = 0.62;
    private const double Start = Models.Hospital.DayStart;
    private const double End = Models.Hospital.DayEnd;

    private readonly List<(StaffMember? Staff, StaffRole Role, double Y)> _rows = new();
    private readonly List<(Rect Rect, Procedure Procedure)> _hits = new();
    private double _profile = 220;
    private double _ppm = 1;
    private Point? _hover;
    private bool _frameRequested;
    private ScrollViewer? _viewport;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _viewport = this.FindAncestorOfType<ScrollViewer>();
        if (_viewport != null) _viewport.SizeChanged += OnViewportSizeChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_viewport != null) _viewport.SizeChanged -= OnViewportSizeChanged;
        _viewport = null;
    }

    private void OnViewportSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) > 0.5) InvalidateMeasure();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == NowProperty)
        {
            if (_frameRequested || !IsEffectivelyVisible) return;
            var top = TopLevel.GetTopLevel(this);
            if (top == null) { InvalidateVisual(); return; }
            _frameRequested = true;
            top.RequestAnimationFrame(_ => { _frameRequested = false; InvalidateVisual(); });
        }
    }

    private static string RoleTitle(StaffRole r) => r switch
    {
        StaffRole.Surgeon => "Surgeons",
        StaffRole.Anaesthetist => "Anaesthetists",
        StaffRole.ScrubNurse => "Scrub practitioners",
        StaffRole.CirculatingNurse => "Circulating nurses & ODPs",
        _ => "Theatre support"
    };

    private double _measuredAvail;

    private double ProfileWidth(double width) => width < 640 ? 120 : 220;

    protected override Size MeasureOverride(Size availableSize)
    {
        _rows.Clear();
        var h = Hospital;
        var y = HeaderH;
        if (h != null)
        {
            foreach (var group in h.Staff.Where(s => RoleFilter == null || s.Role == RoleFilter).GroupBy(s => s.Role).OrderBy(g => g.Key))
            {
                _rows.Add((null, group.Key, y));
                y += GroupH;
                foreach (var s in group.OrderBy(s => s.Speciality?.Code).ThenBy(s => s.Name))
                {
                    _rows.Add((s, s.Role, y));
                    y += RowH;
                }
            }
        }
        var avail = availableSize.Width;
        if (double.IsInfinity(avail)) avail = _viewport?.Bounds.Width is > 0 and var vw ? vw : 1100;
        _measuredAvail = avail;
        var width = Math.Max(avail, ProfileWidth(avail) + (End - Start) * MinPxPerMinute);
        return new Size(width, y + 10);
    }

    private double X(double minute) => _profile + (minute - Start) * _ppm;

    public override void Render(DrawingContext dc)
    {
        var h = Hospital;
        var size = Bounds.Size;
        if (h == null || size.Width < 50) return;
        _profile = ProfileWidth(_measuredAvail > 0 ? _measuredAvail : size.Width);
        _ppm = (size.Width - _profile - 8) / (End - Start);
        _hits.Clear();
        var now = Now;
        var narrow = _profile < 200;

        dc.FillRectangle(Palette.PaperBrush, new Rect(size));

        for (var m = Start; m <= End; m += 60)
        {
            var x = X(m);
            dc.DrawLine(Draw.Pen(Palette.RuleFaint, 1), new Point(x, HeaderH - 6), new Point(x, size.Height));
            if (m < End && (_ppm * 60 > 44 || ((int)(m / 60)) % 2 == 0))
                Draw.TextAt(dc, Clock.Format(m), x + 3, 8, 11, Palette.Muted, FontWeight.SemiBold, display: true);
        }
        dc.DrawLine(Draw.Pen(Palette.Cobalt, 1.4), new Point(0, HeaderH - 0.5), new Point(size.Width, HeaderH - 0.5));

        StaffMember? hoverStaff = null;
        if (_hover is { } hp)
            hoverStaff = _rows.FirstOrDefault(r => r.Staff != null && hp.Y >= r.Y && hp.Y < r.Y + RowH).Staff;

        foreach (var (s, role, y) in _rows)
        {
            if (s == null)
            {
                Draw.Fill(dc, new Rect(0, y, size.Width, GroupH), Palette.CornflowerLight);
                var count = h.Staff.Count(x => x.Role == role);
                var busy = h.Staff.Count(x => { if (x.Role != role) return false; h.StaffActivityAt(x, now, out var p); return p != null; });
                Draw.TextAt(dc, RoleTitle(role).ToUpperInvariant(), 12, y + 8, 11, Palette.Cobalt, FontWeight.Bold);
                Draw.TextAt(dc, $"{busy} of {count} in theatre now", size.Width - 12, y + 8, 11, Palette.Muted, align: TextAlignment.Right);
                continue;
            }

            var selected = s == SelectedStaff;
            if (selected) Draw.Fill(dc, new Rect(0, y, size.Width, RowH), Palette.Cornflower);
            else if (s == hoverStaff) Draw.Fill(dc, new Rect(0, y, size.Width, RowH), Palette.WithAlpha(Palette.Cornflower, 0.45));

            // Profile
            var spec = s.Speciality?.Color ?? Palette.Cobalt;
            var activity = h.StaffActivityAt(s, now, out var currentCase);
            var circle = new Point(26, y + RowH / 2);
            dc.DrawEllipse(Palette.Brush(currentCase != null ? spec : Palette.Paper), Draw.Pen(spec, 1.6), circle, 15, 15);
            Draw.TextAt(dc, s.Initials, circle.X, circle.Y - 8, 11, currentCase != null ? Palette.Paper : spec, FontWeight.Bold, display: true, align: TextAlignment.Center);
            Draw.TextAt(dc, narrow ? s.ShortName : s.Name, 48, y + 8, 13, Palette.Ink, FontWeight.Bold, maxWidth: _profile - 54);
            var sub = narrow ? (s.Speciality?.Code ?? s.Grade) : $"{s.Grade}{(s.Speciality != null ? " · " + s.Speciality.Code : "")} · {activity}";
            Draw.TextAt(dc, sub, 48, y + 26, 11, activity.StartsWith("Theatre") ? Palette.Cobalt : Palette.Muted, maxWidth: _profile - 54);

            // Timeline lane
            var laneTop = y + 8;
            var laneH = RowH - 16;
            var shift = new Rect(X(s.ShiftStart), laneTop + laneH * 0.35, Math.Max(0, X(s.ShiftEnd) - X(s.ShiftStart)), laneH * 0.3);
            Draw.Fill(dc, shift, Palette.CornflowerLight);
            dc.DrawLine(Draw.Pen(Palette.CornflowerDeep, 1), shift.BottomLeft, shift.BottomRight);
            dc.DrawLine(Draw.Pen(Palette.Muted, 1.2), new Point(shift.Left, laneTop + 2), new Point(shift.Left, laneTop + laneH - 2));
            dc.DrawLine(Draw.Pen(Palette.Muted, 1.2), new Point(shift.Right, laneTop + 2), new Point(shift.Right, laneTop + laneH - 2));

            foreach (var b in s.Breaks)
            {
                var r = new Rect(X(b.Start), laneTop + 3, Math.Max(2, (b.End - b.Start) * _ppm), laneH - 6);
                Draw.Fill(dc, r, Palette.ApricotSoft);
                Draw.Hatch(dc, r, Palette.WithAlpha(Palette.Apricot, 0.7), 5, 0.8);
                if (r.Width > 34) Draw.TextAt(dc, b.Label.ToUpperInvariant(), r.X + 3, r.Y + r.Height / 2 - 6, 9, Palette.ApricotDeep, FontWeight.Bold, maxWidth: r.Width - 5);
            }

            var assignments = h.AssignmentsFor(s).ToList();
            for (var i = 0; i < assignments.Count; i++)
            {
                var p = assignments[i];
                var x0 = X(p.EffectiveStart);
                var x1 = X(p.HandoverEnd);
                var r = new Rect(x0, laneTop, Math.Max(3, x1 - x0), laneH);
                var c = p.Speciality.Color;
                var phase = p.PhaseAt(now);
                var past = phase == CasePhase.Complete || (phase == CasePhase.Cleaning);
                var future = phase == CasePhase.Scheduled;
                if (past)
                    Draw.Fill(dc, r, Palette.Mix(c, Palette.Paper, 0.6));
                else if (future)
                {
                    Draw.Fill(dc, r, Palette.Mix(c, Palette.Paper, 0.82));
                    dc.DrawRectangle(null, Draw.Pen(c, 1.4), r.Deflate(0.7));
                }
                else
                {
                    Draw.Fill(dc, r, Palette.Mix(c, Palette.Paper, 0.55));
                    var done = new Rect(r.X, r.Y, Math.Clamp((now - p.EffectiveStart) * _ppm, 0, r.Width), r.Height);
                    Draw.Fill(dc, done, c);
                }

                var overlap = assignments.Any(o => o != p && o.EffectiveStart < p.HandoverEnd && p.EffectiveStart < o.HandoverEnd);
                var clash = overlap || (p.HasTeamConflict && p.ConflictNotes.Any(n => n.StartsWith(s.ShortName)));
                if (clash)
                {
                    dc.DrawRectangle(null, Draw.Pen(Palette.Alert, 2), r.Inflate(1));
                    Draw.Fill(dc, new Rect(r.Right - 8, r.Y - 1, 9, 9), Palette.Alert);
                }

                if (r.Width > 40)
                {
                    var ink = future ? Palette.Ink : Palette.Paper;
                    Draw.TextAt(dc, $"T{p.Theatre.Code} · {p.Name}", r.X + 5, r.Y + laneH / 2 - 7, 11, ink, FontWeight.Bold, maxWidth: r.Width - 10);
                }
                _hits.Add((r, p));
            }

            dc.DrawLine(Draw.Pen(Palette.RuleFaint, 0.8), new Point(0, y + RowH), new Point(size.Width, y + RowH));
            if (selected) Draw.Fill(dc, new Rect(0, y, 4, RowH), Palette.Cobalt);
        }

        dc.DrawLine(Draw.Pen(Palette.Rule, 1), new Point(_profile - 0.5, HeaderH), new Point(_profile - 0.5, size.Height));

        var nx = X(now);
        dc.DrawLine(Draw.Pen(Palette.Apricot, 2), new Point(nx, HeaderH - 4), new Point(nx, size.Height));
        var ft = Draw.Text(Clock.Format(now), 11, Palette.Paper, FontWeight.Bold, true);
        var pill = new Rect(nx - ft.Width / 2 - 6, 4, ft.Width + 12, 19);
        if (pill.Right > size.Width) pill = pill.Translate(new Vector(size.Width - pill.Right, 0));
        dc.DrawRectangle(Palette.ApricotBrush, null, pill, 3, 3);
        dc.DrawText(ft, new Point(pill.X + 6, pill.Y + 3));

        if (_hover is { } hv && _hits.FirstOrDefault(x => x.Rect.Contains(hv)) is { Procedure: { } hp2 } hit)
        {
            var text = $"{hp2.Id} · {hp2.Name} · {hp2.Theatre.Name} · {Clock.Format(hp2.EffectiveStart)}–{Clock.Format(hp2.HandoverEnd)}";
            var tf = Draw.Text(text, 11, Palette.Paper, FontWeight.Bold);
            var x = Math.Clamp(hit.Rect.X, 4, Math.Max(4, size.Width - tf.Width - 18));
            var yy = hit.Rect.Y - 26 < HeaderH ? hit.Rect.Bottom + 4 : hit.Rect.Y - 26;
            dc.DrawRectangle(Palette.InkBrush, null, new Rect(x, yy, tf.Width + 14, 22), 3, 3);
            dc.DrawText(tf, new Point(x + 7, yy + 4));
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _hover = e.GetPosition(this);
        Cursor = new Cursor(StandardCursorType.Hand);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = null;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var pt = e.GetPosition(this);
        var hit = _hits.FirstOrDefault(x => x.Rect.Contains(pt));
        var row = _rows.FirstOrDefault(r => r.Staff != null && pt.Y >= r.Y && pt.Y < r.Y + RowH);
        if (row.Staff != null && SelectCommand?.CanExecute(row.Staff) == true) SelectCommand.Execute(row.Staff);
        if (hit.Procedure != null && OpenCommand?.CanExecute(hit.Procedure) == true) OpenCommand.Execute(hit.Procedure);
        e.Handled = row.Staff != null;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var people = _rows.Where(r => r.Staff != null).Select(r => r.Staff!).ToList();
        if (people.Count == 0) return;
        var i = SelectedStaff == null ? -1 : people.IndexOf(SelectedStaff);
        var next = e.Key switch { Key.Down => Math.Min(people.Count - 1, i + 1), Key.Up => Math.Max(0, i - 1), _ => -2 };
        if (next >= 0 && SelectCommand?.CanExecute(people[next]) == true)
        {
            SelectCommand.Execute(people[next]);
            e.Handled = true;
        }
    }
}
