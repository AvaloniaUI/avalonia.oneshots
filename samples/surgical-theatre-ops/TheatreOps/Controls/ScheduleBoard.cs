using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using TheatreOps.Models;
using TheatreOps.ViewModels;

namespace TheatreOps.Controls;

public sealed record CaseMoveRequest(Procedure Procedure, Theatre Theatre, double Start);
public sealed record CaseResizeRequest(Procedure Procedure, double Minutes);

/// <summary>
/// The twelve-lane surgical scheduling board. Fully custom drawn: ruled timeline, theatre gutter,
/// phase-coded procedure blocks, live progress, conflicts, and drag / resize / pan / zoom.
/// </summary>
public sealed class ScheduleBoard : Control
{
    public static readonly StyledProperty<Hospital?> HospitalProperty = AvaloniaProperty.Register<ScheduleBoard, Hospital?>(nameof(Hospital));
    public static readonly StyledProperty<double> NowProperty = AvaloniaProperty.Register<ScheduleBoard, double>(nameof(Now));
    public static readonly StyledProperty<ScheduleFilter?> FilterProperty = AvaloniaProperty.Register<ScheduleBoard, ScheduleFilter?>(nameof(Filter));
    public static readonly StyledProperty<Procedure?> SelectedProcedureProperty = AvaloniaProperty.Register<ScheduleBoard, Procedure?>(nameof(SelectedProcedure));
    public static readonly StyledProperty<double> ZoomProperty = AvaloniaProperty.Register<ScheduleBoard, double>(nameof(Zoom), 2.2);
    public static readonly StyledProperty<FocusRequest?> FocusRequestProperty = AvaloniaProperty.Register<ScheduleBoard, FocusRequest?>(nameof(FocusRequest));
    public static readonly StyledProperty<bool> IsCompactProperty = AvaloniaProperty.Register<ScheduleBoard, bool>(nameof(IsCompact));
    public static readonly StyledProperty<ICommand?> SelectCommandProperty = AvaloniaProperty.Register<ScheduleBoard, ICommand?>(nameof(SelectCommand));
    public static readonly StyledProperty<ICommand?> MoveCommandProperty = AvaloniaProperty.Register<ScheduleBoard, ICommand?>(nameof(MoveCommand));
    public static readonly StyledProperty<ICommand?> ResizeCommandProperty = AvaloniaProperty.Register<ScheduleBoard, ICommand?>(nameof(ResizeCommand));

    public Hospital? Hospital { get => GetValue(HospitalProperty); set => SetValue(HospitalProperty, value); }
    public double Now { get => GetValue(NowProperty); set => SetValue(NowProperty, value); }
    public ScheduleFilter? Filter { get => GetValue(FilterProperty); set => SetValue(FilterProperty, value); }
    public Procedure? SelectedProcedure { get => GetValue(SelectedProcedureProperty); set => SetValue(SelectedProcedureProperty, value); }
    public double Zoom { get => GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }
    public FocusRequest? FocusRequest { get => GetValue(FocusRequestProperty); set => SetValue(FocusRequestProperty, value); }
    public bool IsCompact { get => GetValue(IsCompactProperty); set => SetValue(IsCompactProperty, value); }
    public ICommand? SelectCommand { get => GetValue(SelectCommandProperty); set => SetValue(SelectCommandProperty, value); }
    public ICommand? MoveCommand { get => GetValue(MoveCommandProperty); set => SetValue(MoveCommandProperty, value); }
    public ICommand? ResizeCommand { get => GetValue(ResizeCommandProperty); set => SetValue(ResizeCommandProperty, value); }

    static ScheduleBoard()
    {
        AffectsRender<ScheduleBoard>(NowProperty, FilterProperty, SelectedProcedureProperty, IsCompactProperty);
        FocusableProperty.OverrideDefaultValue<ScheduleBoard>(true);
    }

    private const double RulerHeight = 40;
    private double Gutter => IsCompact ? 62 : 136;
    private double MinLane => IsCompact ? 64 : 70;

    // Animated block geometry in model space (lane index, start minute, end minute).
    private sealed class BlockAnim
    {
        public double Lane, Start, End, Opacity = 1;
        public double TargetLane, TargetStart, TargetEnd, TargetOpacity = 1;
        public CasePhase LastPhase;
        public double FlashAt = -1;
        public bool Known;
    }

    private readonly Dictionary<Procedure, BlockAnim> _anims = new();
    private double _offsetX, _offsetY, _targetOffsetX = double.NaN, _targetOffsetY = double.NaN;
    private bool _frameRequested;
    private DateTime _epoch = DateTime.UtcNow;
    private double Seconds => (DateTime.UtcNow - _epoch).TotalSeconds;

    // Interaction state
    private enum DragMode { None, Pending, Move, Resize, Pan }
    private DragMode _mode;
    private Procedure? _dragCase;
    private Point _pressPoint;
    private double _pressOffsetX, _pressOffsetY;
    private double _grabMinuteOffset;
    private Theatre? _ghostTheatre;
    private double _ghostStart, _ghostDuration;
    private bool _pendingResize;
    private Procedure? _hover;

    private double Ppm => Math.Max(0.5, Zoom);
    private double ContentWidth => (Hospital.DayEnd - Hospital.DayStart) * Ppm;
    private double LaneHeight => Math.Max(MinLane, (Bounds.Height - RulerHeight) / 12.0);
    private double ContentHeight => LaneHeight * 12;
    private double ViewWidth => Math.Max(1, Bounds.Width - Gutter);
    private double ViewHeight => Math.Max(1, Bounds.Height - RulerHeight);

    private double X(double minute) => Gutter + (minute - Hospital.DayStart) * Ppm - _offsetX;
    private double Minute(double x) => (x - Gutter + _offsetX) / Ppm + Hospital.DayStart;
    private double LaneTop(double lane) => RulerHeight + lane * LaneHeight - _offsetY;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == HospitalProperty)
        {
            if (change.OldValue is Hospital oldH) oldH.Changed -= OnModelChanged;
            if (change.NewValue is Hospital newH) newH.Changed += OnModelChanged;
            _anims.Clear();
            InvalidateVisual();
        }
        else if (change.Property == ZoomProperty)
        {
            var old = change.GetOldValue<double>();
            var centre = (_offsetX + ViewWidth / 2) / Math.Max(0.5, old);
            _offsetX = centre * Ppm - ViewWidth / 2;
            _targetOffsetX = double.NaN;
            ClampOffsets();
            InvalidateVisual();
        }
        else if (change.Property == FocusRequestProperty && change.NewValue is FocusRequest fr)
        {
            ApplyFocus(fr);
        }
        else if (change.Property == NowProperty || change.Property == FilterProperty)
        {
            RequestFrame();
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (e.PreviousSize.Width < 1 && FocusRequest != null) ApplyFocus(FocusRequest);
        ClampOffsets();
    }

    private void OnModelChanged() => RequestFrame();

    private void ApplyFocus(FocusRequest fr)
    {
        if (Bounds.Width < 1) return;
        if (fr.Procedure is { } p && Hospital is { } h)
        {
            var lane = h.Theatres.IndexOf(p.Theatre);
            _targetOffsetX = (p.EffectiveStart - Hospital.DayStart) * Ppm - ViewWidth * 0.3;
            _targetOffsetY = Math.Max(0, lane * LaneHeight - ViewHeight / 2 + LaneHeight / 2);
        }
        else
        {
            _targetOffsetX = (Now - Hospital.DayStart) * Ppm - ViewWidth * 0.3;
        }
        RequestFrame();
    }

    private void ClampOffsets()
    {
        var maxX = Math.Max(0, ContentWidth - ViewWidth);
        var maxY = Math.Max(0, ContentHeight - ViewHeight);
        _offsetX = Math.Clamp(_offsetX, 0, maxX);
        _offsetY = Math.Clamp(_offsetY, 0, maxY);
    }

    private void RequestFrame()
    {
        if (_frameRequested) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) { InvalidateVisual(); return; }
        _frameRequested = true;
        top.RequestAnimationFrame(_ =>
        {
            _frameRequested = false;
            InvalidateVisual();
        });
    }

    // ---------------------------------------------------------------- Rendering

    public override void Render(DrawingContext dc)
    {
        var h = Hospital;
        var bounds = new Rect(Bounds.Size);
        dc.FillRectangle(Palette.ChalkBrush, bounds);
        if (h == null || bounds.Width < 10) return;

        var animating = StepAnimations(h);
        var now = Now;
        var lh = LaneHeight;
        var filter = Filter ?? ScheduleFilter.All;
        var t0 = Seconds;

        using (dc.PushClip(bounds))
        {
            var plot = new Rect(Gutter, RulerHeight, Math.Max(0, bounds.Width - Gutter), Math.Max(0, bounds.Height - RulerHeight));
            using (dc.PushClip(plot))
            {
                // Lanes
                for (var i = 0; i < h.Theatres.Count; i++)
                {
                    var y = LaneTop(i);
                    if (y > bounds.Height || y + lh < RulerHeight) continue;
                    var laneRect = new Rect(Gutter, y, plot.Width, lh);
                    Draw.Fill(dc, laneRect, i % 2 == 0 ? Palette.Paper : Palette.Chalk);
                }

                // After-session shading
                var sx = X(Hospital.SessionEnd);
                if (sx < bounds.Width)
                    Draw.Hatch(dc, new Rect(sx, RulerHeight, bounds.Width - sx, plot.Height), Palette.RuleFaint, 9, 1);

                // Fine timeline rules
                for (var m = Hospital.DayStart; m <= Hospital.DayEnd; m += 15)
                {
                    var x = X(m);
                    if (x < Gutter - 1 || x > bounds.Width + 1) continue;
                    var hour = Math.Abs(m % 60) < 0.01;
                    dc.DrawLine(Draw.Pen(hour ? Palette.Rule : Palette.RuleFaint, hour ? 1 : 0.6), new Point(Math.Round(x) + 0.5, RulerHeight), new Point(Math.Round(x) + 0.5, bounds.Height));
                }

                // Lane separators
                for (var i = 0; i <= h.Theatres.Count; i++)
                {
                    var y = Math.Round(LaneTop(i)) + 0.5;
                    dc.DrawLine(Draw.Pen(Palette.Rule, 1), new Point(Gutter, y), new Point(bounds.Width, y));
                }

                // Past shading
                var nx = X(now);
                if (nx > Gutter)
                    dc.FillRectangle(Palette.Brush(Palette.WithAlpha(Palette.Cornflower, 0.28)), new Rect(Gutter, RulerHeight, Math.Min(nx, bounds.Width) - Gutter, plot.Height));

                // Turnaround gaps and blocks
                for (var i = 0; i < h.Theatres.Count; i++)
                {
                    var t = h.Theatres[i];
                    var cases = t.Cases.OrderBy(c => c.EffectiveStart).ToList();
                    for (var k = 1; k < cases.Count; k++)
                        DrawTurnaround(dc, cases[k - 1], cases[k], i, now);
                }

                foreach (var t in h.Theatres)
                foreach (var c in t.Cases)
                {
                    if (c == _dragCase && _mode is DragMode.Move or DragMode.Resize) continue;
                    DrawCase(dc, c, now, filter, t0);
                }

                if (_dragCase != null && _mode is DragMode.Move or DragMode.Resize)
                {
                    DrawCase(dc, _dragCase, now, filter, t0, ghostOrigin: true);
                    DrawGhost(dc, h);
                }

                // Theatre status filter dims non-matching lanes
                if (filter.Status != "All theatres")
                {
                    for (var i = 0; i < h.Theatres.Count; i++)
                    {
                        if (filter.TheatreMatches(h.Theatres[i], now)) continue;
                        dc.FillRectangle(Palette.Brush(Palette.WithAlpha(Palette.Chalk, 0.72)), new Rect(Gutter, LaneTop(i), plot.Width, lh));
                    }
                }

                // Now line
                if (nx >= Gutter && nx <= bounds.Width)
                {
                    dc.DrawLine(Draw.Pen(Palette.CobaltDeep, 2), new Point(nx, RulerHeight), new Point(nx, bounds.Height));
                    dc.DrawLine(Draw.Pen(Palette.WithAlpha(Palette.Apricot, 0.5), 6), new Point(nx, RulerHeight), new Point(nx, RulerHeight + 4));
                }
            }

            DrawRuler(dc, h, bounds, now);
            DrawGutter(dc, h, bounds, now, filter);
        }

        if (animating || _anims.Values.Any(a => a.FlashAt >= 0 && t0 - a.FlashAt < 1.2))
            RequestFrame();
    }

    private bool StepAnimations(Hospital h)
    {
        var animating = false;
        var now = Now;
        var filter = Filter ?? ScheduleFilter.All;
        var t = Seconds;
        foreach (var th in h.Theatres)
        {
            var lane = h.Theatres.IndexOf(th);
            foreach (var c in th.Cases)
            {
                if (!_anims.TryGetValue(c, out var a))
                {
                    a = new BlockAnim();
                    _anims[c] = a;
                }

                a.TargetLane = lane;
                a.TargetStart = c.EffectiveStart;
                a.TargetEnd = c.EffectiveEnd;
                a.TargetOpacity = filter.CaseMatches(c) ? 1 : 0.18;
                var phase = c.PhaseAt(now);
                if (!a.Known)
                {
                    a.Lane = a.TargetLane;
                    a.Start = a.TargetStart;
                    a.End = a.TargetEnd;
                    a.Opacity = a.TargetOpacity;
                    a.LastPhase = phase;
                    a.Known = true;
                }
                else if (phase != a.LastPhase)
                {
                    a.LastPhase = phase;
                    a.FlashAt = t;
                }

                const double k = 0.22;
                if (Math.Abs(a.Lane - a.TargetLane) > 0.002 || Math.Abs(a.Start - a.TargetStart) > 0.05 || Math.Abs(a.End - a.TargetEnd) > 0.05 || Math.Abs(a.Opacity - a.TargetOpacity) > 0.01)
                {
                    a.Lane += (a.TargetLane - a.Lane) * k;
                    a.Start += (a.TargetStart - a.Start) * k;
                    a.End += (a.TargetEnd - a.End) * k;
                    a.Opacity += (a.TargetOpacity - a.Opacity) * k;
                    animating = true;
                }
                else
                {
                    a.Lane = a.TargetLane;
                    a.Start = a.TargetStart;
                    a.End = a.TargetEnd;
                    a.Opacity = a.TargetOpacity;
                }
            }
        }

        if (!double.IsNaN(_targetOffsetX))
        {
            var maxX = Math.Max(0, ContentWidth - ViewWidth);
            var target = Math.Clamp(_targetOffsetX, 0, maxX);
            _offsetX += (target - _offsetX) * 0.2;
            if (Math.Abs(target - _offsetX) < 0.5) { _offsetX = target; _targetOffsetX = double.NaN; }
            else animating = true;
        }

        if (!double.IsNaN(_targetOffsetY))
        {
            var maxY = Math.Max(0, ContentHeight - ViewHeight);
            var target = Math.Clamp(_targetOffsetY, 0, maxY);
            _offsetY += (target - _offsetY) * 0.2;
            if (Math.Abs(target - _offsetY) < 0.5) { _offsetY = target; _targetOffsetY = double.NaN; }
            else animating = true;
        }

        return animating;
    }

    private Rect CaseRect(BlockAnim a)
    {
        var lh = LaneHeight;
        var y = LaneTop(a.Lane) + 6;
        var x0 = X(a.Start);
        var x1 = X(a.End);
        return new Rect(x0 + 1, y, Math.Max(4, x1 - x0 - 2), lh - 12);
    }

    private void DrawTurnaround(DrawingContext dc, Procedure prev, Procedure next, int lane, double now)
    {
        var gap = next.EffectiveStart - prev.EffectiveEnd;
        if (gap < 1) return;
        var x0 = X(prev.EffectiveEnd);
        var x1 = X(next.EffectiveStart);
        if (x1 < Gutter || x0 > Bounds.Width) return;
        var y = LaneTop(lane) + LaneHeight - 12;
        var pen = Draw.Pen(Palette.CornflowerDeep, 1);
        dc.DrawLine(pen, new Point(x0 + 2, y), new Point(x1 - 2, y));
        dc.DrawLine(pen, new Point(x0 + 2, y - 3), new Point(x0 + 2, y + 3));
        dc.DrawLine(pen, new Point(x1 - 2, y - 3), new Point(x1 - 2, y + 3));
        if (x1 - x0 > 30)
            Draw.TextAt(dc, $"{gap:0}′", (x0 + x1) / 2, LaneTop(lane) + LaneHeight / 2 - 8, 10, Palette.Muted, FontWeight.Medium, true, 0, TextAlignment.Center);
    }

    private void DrawCase(DrawingContext dc, Procedure c, double now, ScheduleFilter filter, double t0, bool ghostOrigin = false)
    {
        if (!_anims.TryGetValue(c, out var a)) return;
        var r = CaseRect(a);
        if (r.Right < Gutter || r.Left > Bounds.Width || r.Bottom < RulerHeight || r.Top > Bounds.Height) return;
        var spec = c.Speciality.Color;
        var opacity = ghostOrigin ? 0.35 : a.Opacity;

        using (dc.PushOpacity(opacity))
        {
            // Planned position ghost when the case has slipped.
            var slip = c.SlipMinutes;
            if (slip >= 5 && !ghostOrigin)
            {
                var gx0 = X(c.Start);
                var gr = new Rect(gx0 + 1, r.Top + 3, Math.Max(4, X(c.PlannedEnd) - gx0 - 2), r.Height - 6);
                dc.DrawRectangle(null, Draw.Pen(Palette.Alert, 1, dashed: true), gr);
                dc.DrawLine(Draw.Pen(Palette.Alert, 1), new Point(gr.Left, r.Center.Y), new Point(r.Left, r.Center.Y));
            }

            var scale = r.Width / Math.Max(1, c.EffectiveEnd - c.EffectiveStart);
            double Px(double m) => r.Left + (m - c.EffectiveStart) * scale;

            Draw.Fill(dc, r, Palette.Paper);
            var prep = new Rect(r.Left, r.Top, Math.Max(0, Px(c.SurgeryStart) - r.Left), r.Height);
            var plannedEnd = c.SurgeryStart + c.DurationMinutes;
            var surgery = new Rect(prep.Right, r.Top, Math.Max(0, Px(Math.Min(plannedEnd, c.SurgeryEnd)) - prep.Right), r.Height);
            var over = new Rect(surgery.Right, r.Top, Math.Max(0, Px(c.SurgeryEnd) - surgery.Right), r.Height);
            var handover = new Rect(Px(c.SurgeryEnd), r.Top, Math.Max(0, Px(c.HandoverEnd) - Px(c.SurgeryEnd)), r.Height);
            var clean = new Rect(handover.Right, r.Top, Math.Max(0, r.Right - handover.Right), r.Height);

            Draw.Fill(dc, prep, Palette.Mix(Palette.Paper, spec, 0.07));
            Draw.Hatch(dc, prep, Palette.WithAlpha(spec, 0.35), 5, 0.8);
            Draw.Fill(dc, surgery, Palette.Mix(Palette.Paper, spec, 0.14));
            if (over.Width > 0)
            {
                Draw.Fill(dc, over, Palette.AlertSoft);
                Draw.Hatch(dc, over, Palette.WithAlpha(Palette.Alert, 0.5), 4, 1);
            }
            Draw.Fill(dc, handover, Palette.Mix(Palette.Paper, spec, 0.06));
            Draw.Dots(dc, handover, Palette.WithAlpha(spec, 0.55));
            Draw.Fill(dc, clean, Palette.ApricotSoft);
            Draw.Hatch(dc, clean, Palette.WithAlpha(Palette.Apricot, 0.55), 5, 0.8, reverse: true);

            // Segment dividers
            var divider = Draw.Pen(Palette.WithAlpha(spec, 0.35), 1);
            foreach (var x in new[] { prep.Right, handover.Left, clean.Left })
                if (x > r.Left + 1 && x < r.Right - 1) dc.DrawLine(divider, new Point(x, r.Top), new Point(x, r.Bottom));

            // Progress fill
            var progress = c.Progress(now);
            if (progress > 0)
            {
                var pw = r.Width * progress;
                dc.FillRectangle(Palette.Brush(Palette.WithAlpha(spec, 0.22)), new Rect(r.Left, r.Top, pw, r.Height));
                dc.FillRectangle(Palette.Brush(spec), new Rect(r.Left, r.Bottom - 3, pw, 3));
            }

            // Coloured vertical band
            dc.FillRectangle(Palette.Brush(spec), new Rect(r.Left, r.Top, Math.Min(5, r.Width), r.Height));

            var selected = c == SelectedProcedure;
            var border = c.HasConflict ? Draw.Pen(Palette.Alert, 1.6) : selected ? Draw.Pen(Palette.Cobalt, 2) : Draw.Pen(Palette.WithAlpha(spec, 0.45), 1);
            dc.DrawRectangle(null, border, r);
            if (selected && c.HasConflict) dc.DrawRectangle(null, Draw.Pen(Palette.Cobalt, 1.5), r.Inflate(3));
            if (c == _hover && !selected) dc.DrawRectangle(null, Draw.Pen(Palette.Cobalt, 1), r.Inflate(1.5));

            if (c.HasConflict)
            {
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    ctx.BeginFigure(new Point(r.Right - 14, r.Top), true);
                    ctx.LineTo(new Point(r.Right, r.Top));
                    ctx.LineTo(new Point(r.Right, r.Top + 14));
                    ctx.EndFigure(true);
                }
                dc.DrawGeometry(Palette.AlertBrush, null, g);
            }

            // Text
            var tx = r.Left + 9;
            var tw = r.Width - 14;
            if (tw > 26)
            {
                using (dc.PushClip(r))
                {
                    var durText = Clock.Duration(c.ActualDuration);
                    var durW = tw > 120 ? Draw.Text(durText, 11, Palette.Cobalt, FontWeight.Medium, true).Width + 6 : 0;
                    if (durW > 0)
                        Draw.TextAt(dc, durText, r.Right - 6 - (c.HasConflict ? 10 : 0), r.Top + 4, 11, Palette.Cobalt, FontWeight.Medium, true, 0, TextAlignment.Right);
                    var compactLane = LaneHeight < 70;
                    Draw.TextAt(dc, $"{c.Id} · {c.Patient.Initials} {c.Patient.Age}", tx, r.Top + 4, 10, Palette.Muted, FontWeight.Bold, false, Math.Max(1, tw - durW));
                    Draw.TextAt(dc, c.Name, tx, r.Top + 17, 12.5, Palette.Ink, FontWeight.Bold, false, tw);
                    if (!compactLane || r.Height > 50)
                        Draw.TextAt(dc, c.TeamLine, tx, r.Top + 33, 11, Palette.CobaltMid, FontWeight.Normal, false, tw);
                }
            }

            // Status change flash
            if (a.FlashAt >= 0)
            {
                var e = (t0 - a.FlashAt) / 1.1;
                if (e < 1)
                {
                    var inflate = 2 + Draw.Ease(e) * 9;
                    dc.DrawRectangle(null, Draw.Pen(Palette.WithAlpha(spec, 0.8 * (1 - e)), 2.5), r.Inflate(inflate));
                }
                else a.FlashAt = -1;
            }
        }
    }

    private void DrawGhost(DrawingContext dc, Hospital h)
    {
        if (_dragCase == null || _ghostTheatre == null) return;
        var lane = h.Theatres.IndexOf(_ghostTheatre);
        var c = _dragCase;
        var total = c.PrepMinutes + _ghostDuration + c.HandoverMinutes + c.CleaningMinutes;
        var x0 = X(_ghostStart);
        var x1 = X(_ghostStart + total);
        var r = new Rect(x0 + 1, LaneTop(lane) + 6, Math.Max(4, x1 - x0 - 2), LaneHeight - 12);

        var clash = _ghostTheatre.Cases.Any(o => o != c && _ghostStart < o.PlannedEnd && _ghostStart + total > o.Start);
        var col = clash ? Palette.Alert : Palette.Cobalt;
        dc.FillRectangle(Palette.Brush(Palette.WithAlpha(c.Speciality.Color, 0.22)), r);
        dc.FillRectangle(Palette.Brush(c.Speciality.Color), new Rect(r.Left, r.Top, 5, r.Height));
        dc.DrawRectangle(null, Draw.Pen(col, 2, dashed: true), r);
        Draw.TextAt(dc, c.Name, r.Left + 10, r.Top + 17, 12.5, Palette.Ink, FontWeight.Bold, false, Math.Max(1, r.Width - 16));

        var label = _mode == DragMode.Resize
            ? $"Surgery {Clock.Duration(_ghostDuration)}"
            : $"{_ghostTheatre.Name} · {Clock.Format(_ghostStart)}{(clash ? " · overlap" : "")}";
        var ft = Draw.Text(label, 11, Palette.Paper, FontWeight.Bold);
        var pill = new Rect(r.Left, r.Top - 22, ft.Width + 14, 18);
        if (pill.Top < RulerHeight) pill = new Rect(r.Left, r.Bottom + 4, pill.Width, pill.Height);
        dc.DrawRectangle(Palette.Brush(col), null, pill, 9, 9);
        dc.DrawText(ft, new Point(pill.Left + 7, pill.Top + 2));
    }

    private void DrawRuler(DrawingContext dc, Hospital h, Rect bounds, double now)
    {
        var ruler = new Rect(0, 0, bounds.Width, RulerHeight);
        Draw.Fill(dc, ruler, Palette.Chalk);
        using (dc.PushClip(new Rect(Gutter, 0, Math.Max(0, bounds.Width - Gutter), RulerHeight)))
        {
            var step = Ppm < 1.3 ? 120 : 60;
            for (var m = Hospital.DayStart; m <= Hospital.DayEnd; m += 15)
            {
                var x = Math.Round(X(m)) + 0.5;
                if (x < Gutter - 40 || x > bounds.Width + 40) continue;
                var hour = Math.Abs(m % 60) < 0.01;
                var half = Math.Abs(m % 30) < 0.01;
                var len = hour ? 12 : half ? 7 : 4;
                dc.DrawLine(Draw.Pen(hour ? Palette.Cobalt : Palette.Rule, 1), new Point(x, RulerHeight - len), new Point(x, RulerHeight));
                if (hour && Math.Abs(m % step) < 0.01)
                    Draw.TextAt(dc, Clock.Format(m), x + 4, 8, 13, Palette.Cobalt, FontWeight.Medium, true);
            }

            var nx = X(now);
            if (nx >= Gutter - 30 && nx <= bounds.Width + 30)
            {
                var label = Clock.Format(now);
                var ft = Draw.Text(label, 11.5, Palette.Paper, FontWeight.SemiBold, true);
                var pill = new Rect(nx - ft.Width / 2 - 8, 6, ft.Width + 16, 20);
                dc.DrawRectangle(Palette.Brush(Palette.ApricotDeep), null, pill, 10, 10);
                dc.DrawText(ft, new Point(pill.Left + 8, pill.Top + 2));
                dc.DrawLine(Draw.Pen(Palette.CobaltDeep, 2), new Point(nx, pill.Bottom), new Point(nx, RulerHeight));
            }
        }
        dc.DrawLine(Draw.Pen(Palette.Cobalt, 1.2), new Point(0, RulerHeight - 0.5), new Point(bounds.Width, RulerHeight - 0.5));
    }

    private void DrawGutter(DrawingContext dc, Hospital h, Rect bounds, double now, ScheduleFilter filter)
    {
        var g = new Rect(0, RulerHeight, Gutter, bounds.Height - RulerHeight);
        Draw.Fill(dc, g, Palette.Paper);
        Draw.Fill(dc, new Rect(0, 0, Gutter, RulerHeight), Palette.Paper);
        Draw.TextAt(dc, IsCompact ? "OR" : "THEATRE", 12, 13, 10, Palette.Muted, FontWeight.Bold);
        using (dc.PushClip(g))
        {
            for (var i = 0; i < h.Theatres.Count; i++)
            {
                var t = h.Theatres[i];
                var y = LaneTop(i);
                if (y > bounds.Height || y + LaneHeight < RulerHeight) continue;
                var snap = h.Snapshot(t, now);
                var dim = filter.Status != "All theatres" && !filter.TheatreMatches(t, now);
                using (dc.PushOpacity(dim ? 0.35 : 1))
                {
                    var spec = t.Speciality.Color;
                    dc.FillRectangle(Palette.Brush(spec), new Rect(0, y + 1, 6, LaneHeight - 1));
                    var statusCol = Palette.StatusColor(snap.Status);
                    var numberSize = IsCompact ? 26 : Math.Min(40, LaneHeight * 0.56);
                    Draw.TextAt(dc, t.Code, 13, y + (LaneHeight - numberSize * 1.25) / 2 - (IsCompact ? 6 : 0), numberSize, Palette.Cobalt, FontWeight.Light, true);
                    if (IsCompact)
                    {
                        Draw.TextAt(dc, t.Speciality.Code, 14, y + LaneHeight / 2 + 10, 9.5, spec, FontWeight.Bold);
                    }
                    else
                    {
                        var tx = 13 + numberSize * 1.32;
                        Draw.TextAt(dc, t.Speciality.Code, tx, y + LaneHeight / 2 - 20, 12, spec, FontWeight.Bold, true);
                        var label = (snap.Status == TheatreStatus.Handover ? "Handover" : Palette.StatusLabel(snap.Status)).ToUpperInvariant();
                        var ft = Draw.Text(label, 8.5, Palette.StatusInk(snap.Status), FontWeight.Bold, false, Gutter - tx - 6);
                        var pill = new Rect(tx - 1, y + LaneHeight / 2 - 2, Math.Min(Gutter - tx - 4, ft.Width + 10), 16);
                        dc.DrawRectangle(Palette.Brush(statusCol), Draw.Pen(Palette.Rule, 0.8), pill, 3, 3);
                        dc.DrawText(ft, new Point(pill.Left + 5, pill.Top + 2.5));
                        Draw.TextAt(dc, $"{snap.Completed}/{t.Cases.Count} done", tx, y + LaneHeight / 2 + 17, 9.5, Palette.Muted, FontWeight.Normal);
                    }
                }
                var sep = Math.Round(y + LaneHeight) + 0.5;
                dc.DrawLine(Draw.Pen(Palette.Rule, 1), new Point(0, sep), new Point(Gutter, sep));
            }
        }
        dc.DrawLine(Draw.Pen(Palette.Cobalt, 1.2), new Point(Gutter - 0.5, 0), new Point(Gutter - 0.5, bounds.Height));
    }

    // ---------------------------------------------------------------- Interaction

    private Procedure? HitTest(Point p, out bool nearRightEdge)
    {
        nearRightEdge = false;
        var h = Hospital;
        if (h == null || p.X < Gutter || p.Y < RulerHeight) return null;
        foreach (var t in h.Theatres)
        foreach (var c in t.Cases)
        {
            if (!_anims.TryGetValue(c, out var a)) continue;
            var r = CaseRect(a);
            if (r.Contains(p))
            {
                var surgeryEndX = X(c.SurgeryEnd);
                nearRightEdge = Math.Abs(p.X - surgeryEndX) < 8 || (r.Right - p.X < 8 && r.Width > 30);
                return c;
            }
        }
        return null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Hospital == null) return;
        var p = e.GetPosition(this);
        Focus();
        _pressPoint = p;
        _pressOffsetX = _offsetX;
        _pressOffsetY = _offsetY;
        _targetOffsetX = _targetOffsetY = double.NaN;
        _dragCase = HitTest(p, out _pendingResize);
        _mode = DragMode.Pending;
        if (_dragCase != null) _grabMinuteOffset = Minute(p.X) - _dragCase.Start;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var h = Hospital;
        if (h == null) return;
        var p = e.GetPosition(this);

        if (_mode == DragMode.None)
        {
            var hit = HitTest(p, out var edge);
            if (hit != _hover) { _hover = hit; InvalidateVisual(); }
            Cursor = hit == null ? Cursor.Default : edge ? new Cursor(StandardCursorType.SizeWestEast) : new Cursor(StandardCursorType.Hand);
            return;
        }

        var dx = p.X - _pressPoint.X;
        var dy = p.Y - _pressPoint.Y;
        if (_mode == DragMode.Pending)
        {
            if (Math.Abs(dx) < 4 && Math.Abs(dy) < 4) return;
            var touch = e.Pointer.Type == PointerType.Touch;
            _mode = _dragCase == null ? DragMode.Pan : _pendingResize ? DragMode.Resize : (touch && Math.Abs(dx) < Math.Abs(dy) * 0.6 && ContentHeight > ViewHeight ? DragMode.Pan : DragMode.Move);
            if (_mode == DragMode.Pan) _dragCase = null;
        }

        switch (_mode)
        {
            case DragMode.Pan:
                _offsetX = _pressOffsetX - dx;
                _offsetY = _pressOffsetY - dy;
                ClampOffsets();
                InvalidateVisual();
                break;
            case DragMode.Move when _dragCase != null:
            {
                var lane = (int)Math.Clamp(Math.Floor((p.Y - RulerHeight + _offsetY) / LaneHeight), 0, h.Theatres.Count - 1);
                _ghostTheatre = h.Theatres[lane];
                _ghostStart = Math.Round((Minute(p.X) - _grabMinuteOffset) / 5) * 5;
                _ghostStart = Math.Clamp(_ghostStart, Hospital.DayStart, Hospital.DayEnd - 30);
                _ghostDuration = _dragCase.DurationMinutes;
                AutoScroll(p);
                InvalidateVisual();
                break;
            }
            case DragMode.Resize when _dragCase != null:
            {
                _ghostTheatre = _dragCase.Theatre;
                _ghostStart = _dragCase.Start;
                var surgeryEnd = Minute(p.X);
                _ghostDuration = Math.Max(10, Math.Round((surgeryEnd - _dragCase.SurgeryStart) / 5) * 5);
                AutoScroll(p);
                InvalidateVisual();
                break;
            }
        }
    }

    private void AutoScroll(Point p)
    {
        if (p.X > Bounds.Width - 24) _offsetX += 8;
        else if (p.X < Gutter + 24) _offsetX -= 8;
        ClampOffsets();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var h = Hospital;
        var mode = _mode;
        var c = _dragCase;
        _mode = DragMode.None;
        e.Pointer.Capture(null);
        if (h == null) return;

        if (mode == DragMode.Pending)
        {
            SelectCommand?.Execute(c);
        }
        else if (mode == DragMode.Move && c != null && _ghostTheatre != null)
        {
            if (_anims.TryGetValue(c, out var a))
            {
                // Start the settle animation from where the block was dropped.
                a.Lane = h.Theatres.IndexOf(_ghostTheatre);
                a.Start = _ghostStart;
                a.End = _ghostStart + c.TotalPlanned;
            }
            MoveCommand?.Execute(new CaseMoveRequest(c, _ghostTheatre, _ghostStart));
            SelectCommand?.Execute(c);
        }
        else if (mode == DragMode.Resize && c != null)
        {
            ResizeCommand?.Execute(new CaseResizeRequest(c, _ghostDuration));
        }

        _dragCase = null;
        _ghostTheatre = null;
        RequestFrame();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _mode = DragMode.None;
        _dragCase = null;
        _ghostTheatre = null;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hover != null) { _hover = null; InvalidateVisual(); }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (ctrl)
        {
            var p = e.GetPosition(this);
            var minute = Minute(p.X);
            var zoom = Math.Clamp(Zoom * (e.Delta.Y > 0 ? 1.15 : 1 / 1.15), 0.9, 6);
            SetCurrentValue(ZoomProperty, zoom);
            _offsetX = (minute - Hospital.DayStart) * Ppm - (p.X - Gutter);
            ClampOffsets();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var dx = shift ? e.Delta.Y : e.Delta.X;
        var dy = shift ? 0 : e.Delta.Y;
        if (Math.Abs(dx) > 0.001) _offsetX -= dx * 50;
        if (Math.Abs(dy) > 0.001)
        {
            if (ContentHeight > ViewHeight + 1) _offsetY -= dy * 50;
            else _offsetX -= dy * 50;
        }
        _targetOffsetX = _targetOffsetY = double.NaN;
        ClampOffsets();
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && _mode != DragMode.None)
        {
            _mode = DragMode.None;
            _dragCase = null;
            _ghostTheatre = null;
            InvalidateVisual();
            e.Handled = true;
        }
        else if (e.Key == Key.Right) { _targetOffsetX = _offsetX + 120; RequestFrame(); e.Handled = true; }
        else if (e.Key == Key.Left) { _targetOffsetX = _offsetX - 120; RequestFrame(); e.Handled = true; }
    }
}
