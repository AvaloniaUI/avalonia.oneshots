using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using InfusionPumpSim.Services;
using InfusionPumpSim.Simulation;
using InfusionPumpSim.ViewModels;

namespace InfusionPumpSim.Controls;

/// <summary>
/// The miniature session timeline: elapsed time, a tick for every equipment event and a
/// draggable cursor that scrubs the session history.
/// </summary>
public class SessionTimeline : Control
{
    public static readonly StyledProperty<IReadOnlyList<TimelineMark>?> MarksProperty =
        AvaloniaProperty.Register<SessionTimeline, IReadOnlyList<TimelineMark>?>(nameof(Marks));
    public static readonly StyledProperty<double> DurationProperty =
        AvaloniaProperty.Register<SessionTimeline, double>(nameof(Duration), 1);
    public static readonly StyledProperty<double> PositionProperty =
        AvaloniaProperty.Register<SessionTimeline, double>(nameof(Position), 1, defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<bool> IsLiveProperty =
        AvaloniaProperty.Register<SessionTimeline, bool>(nameof(IsLive), true);

    private static readonly IBrush TrackBrush = Palette.Solid("#DCE2E1");
    private static readonly IBrush FillBrush = Palette.Solid(Palette.TealColor, 0.38);
    private static readonly IPen InfoPen = new Pen(Palette.Solid(Palette.InkColor, 0.3), 1);
    private static readonly IPen WarnPen = new Pen(Palette.Amber, 2.6, null, PenLineCap.Round);
    private static readonly IPen CritPen = new Pen(Palette.Red, 2.6, null, PenLineCap.Round);
    private const double Pad = 10;
    private bool _dragging;

    static SessionTimeline()
    {
        AffectsRender<SessionTimeline>(MarksProperty, DurationProperty, PositionProperty, IsLiveProperty);
        FocusableProperty.OverrideDefaultValue<SessionTimeline>(true);
    }

    public IReadOnlyList<TimelineMark>? Marks { get => GetValue(MarksProperty); set => SetValue(MarksProperty, value); }
    public double Duration { get => GetValue(DurationProperty); set => SetValue(DurationProperty, value); }
    public double Position { get => GetValue(PositionProperty); set => SetValue(PositionProperty, value); }
    public bool IsLive { get => GetValue(IsLiveProperty); set => SetValue(IsLiveProperty, value); }

    private void Seek(Point p)
    {
        double span = Math.Max(1, Bounds.Width - Pad * 2);
        SetCurrentValue(PositionProperty, Math.Clamp((p.X - Pad) / span, 0, 1));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _dragging = true;
        e.Pointer.Capture(this);
        Seek(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging) Seek(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        double step = e.Key switch { Key.Left => -0.03, Key.Right => 0.03, Key.Home => -1, Key.End => 1, _ => 0 };
        if (step == 0) return;
        SetCurrentValue(PositionProperty, Math.Clamp(Position + step, 0, 1));
        e.Handled = true;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsFocusedProperty) InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        context.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (w < Pad * 3) return;
        double span = w - Pad * 2;
        double mid = h / 2;
        double pos = Math.Clamp(Position, 0, 1);

        context.DrawRectangle(TrackBrush, null, new Rect(Pad, mid - 4, span, 8), 4, 4);
        context.DrawRectangle(FillBrush, null, new Rect(Pad, mid - 4, span * pos, 8), 4, 4);

        var marks = Marks;
        double duration = Math.Max(1, Duration);
        if (marks != null)
        {
            // Quiet events first so warnings and alarms always stay visible on top.
            foreach (var m in marks)
            {
                if (m.Severity != Severity.Info) continue;
                double x = Pad + span * Math.Clamp(m.Time / duration, 0, 1);
                context.DrawLine(InfoPen, new Point(x, mid - 4), new Point(x, mid + 4));
            }
            foreach (var m in marks)
            {
                if (m.Severity == Severity.Info) continue;
                double x = Pad + span * Math.Clamp(m.Time / duration, 0, 1);
                double reach = m.Severity == Severity.Critical ? 9 : 7;
                context.DrawLine(m.Severity == Severity.Critical ? CritPen : WarnPen,
                    new Point(x, mid - reach), new Point(x, mid + reach));
            }
        }

        var c = new Point(Pad + span * pos, mid);
        if (IsFocused) context.DrawEllipse(null, new Pen(Palette.Solid(Palette.TealColor, 0.35), 3), c, 11, 11);
        context.DrawEllipse(IsLive ? Palette.Teal : Palette.White, new Pen(IsLive ? Palette.White : Palette.Ink, 2), c, 7.5, 7.5);
    }
}

/// <summary>
/// The profile timeline. Each stage is a bar whose height is its rate and whose width is its
/// duration. Drag a bar up or down to change the rate, drag its right edge to change the time.
/// </summary>
public class ProfileTimelineEditor : Control
{
    public static readonly StyledProperty<IList<SegmentViewModel>?> SegmentsProperty =
        AvaloniaProperty.Register<ProfileTimelineEditor, IList<SegmentViewModel>?>(nameof(Segments));
    public static readonly StyledProperty<int> SelectedIndexProperty =
        AvaloniaProperty.Register<ProfileTimelineEditor, int>(nameof(SelectedIndex), 0, defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<double> MaxRateProperty =
        AvaloniaProperty.Register<ProfileTimelineEditor, double>(nameof(MaxRate), ChannelSim.MaxRate);
    public static readonly StyledProperty<double> PlayheadProperty =
        AvaloniaProperty.Register<ProfileTimelineEditor, double>(nameof(Playhead));
    public static readonly StyledProperty<Color> AccentProperty =
        AvaloniaProperty.Register<ProfileTimelineEditor, Color>(nameof(Accent), Palette.TealColor);
    public static readonly StyledProperty<int> RevisionProperty =
        AvaloniaProperty.Register<ProfileTimelineEditor, int>(nameof(Revision));
    public static readonly StyledProperty<ICommand?> CommitCommandProperty =
        AvaloniaProperty.Register<ProfileTimelineEditor, ICommand?>(nameof(CommitCommand));

    private static readonly Typeface NumFace = new(new FontFamily(AppFonts.Numeric));
    private static readonly Typeface NumBold = new(new FontFamily(AppFonts.Numeric), FontStyle.Normal, FontWeight.SemiBold);
    private static readonly IBrush PlotBrush = Palette.Solid("#EEF2F1");
    private static readonly IPen GridPen = new Pen(Palette.Solid(Palette.InkColor, 0.1), 1);
    private static readonly IPen GripPen = new Pen(Palette.Solid(Palette.InkColor, 0.45), 1.2);

    private enum DragMode { None, Rate, Time }

    private DragMode _mode;
    private int _dragIndex;
    private Point _start;
    private double _startMinutes;
    private double _pxPerMinute;
    private bool _changed;

    static ProfileTimelineEditor()
    {
        AffectsRender<ProfileTimelineEditor>(SegmentsProperty, SelectedIndexProperty, MaxRateProperty,
            PlayheadProperty, AccentProperty, RevisionProperty);
        FocusableProperty.OverrideDefaultValue<ProfileTimelineEditor>(true);
    }

    public IList<SegmentViewModel>? Segments { get => GetValue(SegmentsProperty); set => SetValue(SegmentsProperty, value); }
    public int SelectedIndex { get => GetValue(SelectedIndexProperty); set => SetValue(SelectedIndexProperty, value); }
    public double MaxRate { get => GetValue(MaxRateProperty); set => SetValue(MaxRateProperty, value); }
    public double Playhead { get => GetValue(PlayheadProperty); set => SetValue(PlayheadProperty, value); }
    public Color Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public int Revision { get => GetValue(RevisionProperty); set => SetValue(RevisionProperty, value); }
    public ICommand? CommitCommand { get => GetValue(CommitCommandProperty); set => SetValue(CommitCommandProperty, value); }

    private Rect Plot => new(34, 16, Math.Max(10, Bounds.Width - 44), Math.Max(10, Bounds.Height - 40));

    private double TotalMinutes()
    {
        double t = 0;
        var segs = Segments;
        if (segs != null)
            foreach (var s in segs) t += s.Minutes;
        return Math.Max(1, t);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var segs = Segments;
        if (segs == null || segs.Count == 0) return;
        Focus();
        var p = e.GetPosition(this);
        var plot = Plot;
        double total = TotalMinutes();
        _pxPerMinute = plot.Width / total;
        _start = p;
        _changed = false;
        _mode = DragMode.None;

        double t = 0;
        for (int i = 0; i < segs.Count; i++)
        {
            double x0 = plot.Left + t * _pxPerMinute;
            t += segs[i].Minutes;
            double x1 = plot.Left + t * _pxPerMinute;
            if (Math.Abs(p.X - x1) <= 11)
            {
                _mode = DragMode.Time;
                _dragIndex = i;
                _startMinutes = segs[i].Minutes;
                SetCurrentValue(SelectedIndexProperty, i);
                break;
            }
            if (p.X >= x0 && p.X < x1)
            {
                _mode = DragMode.Rate;
                _dragIndex = i;
                SetCurrentValue(SelectedIndexProperty, i);
                break;
            }
        }

        if (_mode != DragMode.None)
        {
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var segs = Segments;
        if (_mode == DragMode.None || segs == null || _dragIndex >= segs.Count) return;
        var p = e.GetPosition(this);
        var seg = segs[_dragIndex];
        if (_mode == DragMode.Time)
        {
            double minutes = _startMinutes + (p.X - _start.X) / Math.Max(0.01, _pxPerMinute);
            minutes = Math.Clamp(Math.Round(minutes / 5) * 5, 5, 240);
            if (minutes != seg.Minutes)
            {
                seg.Minutes = minutes;
                _changed = true;
            }
        }
        else if (Math.Abs(p.Y - _start.Y) > 3 || _changed)
        {
            var plot = Plot;
            double rate = Math.Clamp(Math.Round(MaxRate * (plot.Bottom - p.Y) / plot.Height), 0, MaxRate);
            if (rate != seg.Rate)
            {
                seg.Rate = rate;
                _changed = true;
            }
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_mode == DragMode.None) return;
        _mode = DragMode.None;
        e.Pointer.Capture(null);
        if (_changed) Commit();
    }

    private void Commit()
    {
        if (CommitCommand?.CanExecute(null) == true) CommitCommand.Execute(null);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var segs = Segments;
        if (segs == null || segs.Count == 0) return;
        int i = Math.Clamp(SelectedIndex, 0, segs.Count - 1);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        switch (e.Key)
        {
            case Key.Left when shift:
                segs[i].Minutes = Math.Clamp(segs[i].Minutes - 5, 5, 240);
                Commit();
                break;
            case Key.Right when shift:
                segs[i].Minutes = Math.Clamp(segs[i].Minutes + 5, 5, 240);
                Commit();
                break;
            case Key.Left:
                SetCurrentValue(SelectedIndexProperty, Math.Max(0, i - 1));
                break;
            case Key.Right:
                SetCurrentValue(SelectedIndexProperty, Math.Min(segs.Count - 1, i + 1));
                break;
            case Key.Up:
                segs[i].Rate = Math.Clamp(segs[i].Rate + 5, 0, MaxRate);
                Commit();
                break;
            case Key.Down:
                segs[i].Rate = Math.Clamp(segs[i].Rate - 5, 0, MaxRate);
                Commit();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsFocusedProperty) InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        context.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        var segs = Segments;
        if (segs == null || w < 80 || h < 70) return;

        var plot = Plot;
        var accent = Accent;
        double maxRate = Math.Max(1, MaxRate);
        context.DrawRectangle(PlotBrush, IsFocused ? new Pen(Palette.Solid(accent, 0.6), 1.5) : null, plot, 8, 8);

        for (int k = 0; k <= 4; k++)
        {
            double value = maxRate * k / 4;
            double y = plot.Bottom - plot.Height * k / 4;
            if (k > 0 && k < 4) context.DrawLine(GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            var ft = Text(value.ToString("0", CultureInfo.InvariantCulture), 9.5, Palette.InkSoft, NumFace);
            context.DrawText(ft, new Point(plot.Left - 6 - ft.Width, y - ft.Height / 2));
        }

        double total = TotalMinutes();
        double px = plot.Width / total;
        int selected = SelectedIndex;
        double t = 0;
        for (int i = 0; i < segs.Count; i++)
        {
            var seg = segs[i];
            double x0 = plot.Left + t * px;
            t += seg.Minutes;
            double x1 = plot.Left + t * px;
            double barH = plot.Height * Math.Clamp(seg.Rate / maxRate, 0, 1);
            bool sel = i == selected;
            double top = plot.Bottom - barH;

            if (barH > 0.5)
            {
                var bar = new Rect(x0 + 1.5, top, Math.Max(1, x1 - x0 - 3), barH);
                using (context.PushClip(plot))
                    context.DrawRectangle(Palette.Solid(accent, sel ? 0.46 : 0.22), null, bar, 4, 4);
            }
            context.DrawLine(new Pen(Palette.Solid(accent, seg.Rate > 0 ? 1 : 0.45), sel ? 3 : 2, null, PenLineCap.Round),
                new Point(x0 + 3, top), new Point(x1 - 3, top));

            double mid = (x0 + x1) / 2;
            if (x1 - x0 >= 24)
            {
                var rate = Text(seg.Rate.ToString("0.#", CultureInfo.InvariantCulture), 10.5, Palette.Ink, NumBold);
                double ry = top - rate.Height - (sel ? 8 : 3);
                if (ry < plot.Top + 1) ry = top + (sel ? 9 : 4);
                context.DrawText(rate, new Point(mid - rate.Width / 2, ry));
            }
            if (x1 - x0 >= 30)
            {
                var time = Text(seg.Minutes.ToString("0", CultureInfo.InvariantCulture) + " min", 9.5,
                    sel ? Palette.Ink : Palette.InkSoft, NumFace);
                context.DrawText(time, new Point(mid - time.Width / 2, plot.Bottom + 5));
            }

            // the right edge is the grip that changes this stage's duration
            context.DrawRectangle(sel ? Palette.Solid(accent) : Palette.White, GripPen,
                new Rect(x1 - 3, plot.Top + plot.Height / 2 - 11, 6, 22), 3, 3);
            if (sel)
                context.DrawEllipse(Palette.White, new Pen(Palette.Solid(accent), 2.2), new Point(mid, top), 5.5, 5.5);
        }

        double playhead = Playhead;
        if (playhead > 0 && playhead < 1)
        {
            double x = plot.Left + plot.Width * playhead;
            context.DrawLine(new Pen(Palette.Ink, 1.5), new Point(x, plot.Top - 4), new Point(x, plot.Bottom));
            var tri = new StreamGeometry();
            using (var g = tri.Open())
            {
                g.BeginFigure(new Point(x - 5, plot.Top - 10), true);
                g.LineTo(new Point(x + 5, plot.Top - 10));
                g.LineTo(new Point(x, plot.Top - 3));
                g.EndFigure(true);
            }
            context.DrawGeometry(Palette.Ink, null, tri);
        }
    }

    private static FormattedText Text(string text, double size, IBrush brush, Typeface face) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush);
}
