using System;
using System.Collections.Generic;
using System.Globalization;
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

/// <summary>How much of the diary the calendar shows at once.</summary>
public enum CalendarSpan
{
    Day,
    Week,
    Month
}

/// <summary>Date arithmetic and wording shared by the calendar and the appointments workspace.</summary>
public static class CalendarMath
{
    public const int Snap = 15;
    public const int OpenMinute = AppState.DayStartHour * 60;
    public const int CloseMinute = AppState.DayEndHour * 60;

    private static readonly CultureInfo En = CultureInfo.InvariantCulture;

    public static DateTime Monday(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    public static bool IsWeekend(DateTime d) => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    /// <summary>The day itself when the practice is open, otherwise the nearest working day in the given direction.</summary>
    public static DateTime WorkingDay(DateTime d, int direction = 1)
    {
        d = d.Date;
        while (IsWeekend(d)) d = d.AddDays(direction < 0 ? -1 : 1);
        return d;
    }

    /// <summary>The anchor of the previous or next period.</summary>
    public static DateTime Step(CalendarSpan span, DateTime anchor, int direction)
    {
        var dir = direction < 0 ? -1 : 1;
        return span switch
        {
            CalendarSpan.Day => WorkingDay(anchor.Date.AddDays(dir), dir),
            CalendarSpan.Week => Monday(anchor).AddDays(7 * dir),
            _ => WorkingDay(new DateTime(anchor.Year, anchor.Month, 1).AddMonths(dir))
        };
    }

    public static string Title(CalendarSpan span, DateTime anchor)
    {
        switch (span)
        {
            case CalendarSpan.Day:
                return anchor.ToString("dddd d MMMM yyyy", En);
            case CalendarSpan.Month:
                return anchor.ToString("MMMM yyyy", En);
            default:
                var mon = Monday(anchor);
                var fri = mon.AddDays(4);
                if (mon.Year != fri.Year) return mon.ToString("d MMMM yyyy", En) + " to " + fri.ToString("d MMMM yyyy", En);
                if (mon.Month != fri.Month) return mon.ToString("d MMMM", En) + " to " + fri.ToString("d MMMM yyyy", En);
                return mon.Day.ToString(En) + " to " + fri.ToString("d MMMM yyyy", En);
        }
    }

    public static string Time(DateTime t) => t.ToString("HH:mm", En);
    public static string Range(DateTime start, int minutes) => Time(start) + " to " + Time(start.AddMinutes(minutes));
    public static string ShortDay(DateTime d) => d.ToString("ddd d MMM", En);
    public static string LongDay(DateTime d) => d.ToString("dddd d MMMM", En);

    public static string Length(int minutes)
    {
        if (minutes < 60) return minutes + " minutes";
        var h = minutes / 60;
        var m = minutes % 60;
        var hours = h == 1 ? "1 hour" : h + " hours";
        return m == 0 ? hours : hours + " " + m;
    }

    public static int MinuteOfDay(DateTime t) => t.Hour * 60 + t.Minute;

    /// <summary>Keeps a start time inside opening hours for a visit of the given length.</summary>
    public static DateTime ClampStart(DateTime start, int minutes)
    {
        var latest = Math.Max(OpenMinute, CloseMinute - minutes);
        var m = Math.Clamp(MinuteOfDay(start), OpenMinute, latest);
        return start.Date.AddMinutes(m);
    }

    public static int SnapMinutes(double minutes) => (int)Math.Round(minutes / Snap) * Snap;
}

/// <summary>
/// The appointment diary, drawn by hand: a day with one column per practitioner and room, a working
/// week of narrow lanes, or a month of seed marks. Appointments are dragged to move them, dragged by
/// the lower edge to change their length, and driven from the keyboard; the three views morph into
/// each other and slide when the period changes.
/// </summary>
public sealed class CalendarControl : Control
{
    public static readonly StyledProperty<AppState?> StateProperty =
        AvaloniaProperty.Register<CalendarControl, AppState?>(nameof(State));

    public static readonly StyledProperty<CalendarSpan> ViewProperty =
        AvaloniaProperty.Register<CalendarControl, CalendarSpan>(nameof(View), CalendarSpan.Week, defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<DateTime> AnchorProperty =
        AvaloniaProperty.Register<CalendarControl, DateTime>(nameof(Anchor), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<Appointment?> SelectedProperty =
        AvaloniaProperty.Register<CalendarControl, Appointment?>(nameof(Selected), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<IReadOnlyList<int>?> VisiblePractitionersProperty =
        AvaloniaProperty.Register<CalendarControl, IReadOnlyList<int>?>(nameof(VisiblePractitioners));

    public static readonly StyledProperty<IReadOnlyList<AppointmentType>?> VisibleTypesProperty =
        AvaloniaProperty.Register<CalendarControl, IReadOnlyList<AppointmentType>?>(nameof(VisibleTypes));

    public static readonly StyledProperty<DateTime?> DraftStartProperty =
        AvaloniaProperty.Register<CalendarControl, DateTime?>(nameof(DraftStart));

    public static readonly StyledProperty<int> DraftMinutesProperty =
        AvaloniaProperty.Register<CalendarControl, int>(nameof(DraftMinutes), 30);

    public static readonly StyledProperty<int> DraftPractitionerIdProperty =
        AvaloniaProperty.Register<CalendarControl, int>(nameof(DraftPractitionerId));

    public static readonly StyledProperty<int> RevisionProperty =
        AvaloniaProperty.Register<CalendarControl, int>(nameof(Revision));

    private const int OpenMin = CalendarMath.OpenMinute;
    private const int CloseMin = CalendarMath.CloseMinute;
    private const double WeekendShare = 0.34;

    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);
    private static readonly Cursor ResizeCursor = new(StandardCursorType.SizeNorthSouth);
    private static readonly Cursor DragCursor = new(StandardCursorType.SizeAll);
    private static readonly Color AlertColor = Color.Parse("#B4533A");
    private static readonly IPen RulePen = new Pen(Palette.Brush(Palette.DividerSoft), 1).ToImmutable();
    private static readonly IPen HalfPen = new Pen(Palette.Brush(Palette.DividerSoft, 0.55), 1).ToImmutable();
    private static readonly IPen DayPen = new Pen(Palette.Brush(Palette.Divider), 1).ToImmutable();
    private static readonly IPen LanePen = new Pen(Palette.Brush(Palette.DividerSoft, 0.9), 1).ToImmutable();
    private static readonly IBrush MiddayBrush = Palette.Brush(Palette.SageMist, 0.55);
    private static readonly IBrush TodayBrush = Palette.Brush(Palette.White, 0.7);
    private static readonly IBrush HoverCellBrush = Palette.Brush(Palette.SageMist, 0.9);
    private static readonly IBrush WeekendBrush = Palette.Brush(Palette.PaperDeep, 0.38);
    private static readonly Dictionary<uint, IBrush> BrushCache = new();
    private static readonly Dictionary<TextKey, FormattedText> TextCache = new();

    private readonly FrameAnimator _animator;
    private readonly DispatcherTimer _clock;
    private AppState? _subscribed;
    private ScrollViewer? _scroller;
    private Scene? _scene;
    private Scene? _from;
    private Transition _kind;
    private double _t;
    private double _duration = 0.3;
    private int _slideDir = 1;
    private bool _pending;
    private bool _rendered;
    private bool _attached;
    private double _selectT = 1;
    private Appointment? _hover;
    private DateTime? _hoverDay;
    private DateTime _cursorDay;
    private bool _keyboardFocus;
    private bool _bringing;
    private Press? _press;
    private DragOp? _drag;

    private enum Transition { Blend, Settle, Slide, Fade }

    private readonly record struct TextKey(string Text, int Face, int Size, uint Colour, int Width);

    private sealed class DayGeo
    {
        public DateTime Date;
        public Rect R;
        public double[] LaneX = Array.Empty<double>();
        public double[] LaneW = Array.Empty<double>();
        public bool Weekend;
        public bool InMonth = true;
        public int Count;
    }

    private sealed class BlockGeo
    {
        public Appointment A = null!;
        public Rect R;
        public double Radius;
        public double Alpha;
        /// <summary>0 = a seed mark in the month grid, 1 = a block on the time grid.</summary>
        public double Detail;
        public int Day;
        public int Lane;

        public BlockGeo With(double alpha) => new() { A = A, R = R, Radius = Radius, Alpha = alpha, Detail = Detail, Day = Day, Lane = Lane };
    }

    private sealed class Scene
    {
        public CalendarSpan Span;
        public DateTime First;
        public DateTime Focus;
        public Size Size;
        public double AxisW;
        public double HeadH;
        public double Top;
        public double Bottom;
        public double Ppm = 1;
        public List<DayGeo> Days = new();
        public Dictionary<int, BlockGeo> Blocks = new();
        public IReadOnlyList<Practitioner> Practitioners = Array.Empty<Practitioner>();

        public bool IsTime => Span != CalendarSpan.Month;
        public double Y(double minuteOfDay) => Top + (minuteOfDay - OpenMin) * Ppm;
    }

    private sealed class Press
    {
        public Point Point;
        public bool Touch;
        public Appointment? Block;
        public bool SelectOnTap;
    }

    private sealed class DragOp
    {
        public Appointment A = null!;
        public IPointer? Pointer;
        public bool Resize;
        public bool Touch;
        public Point Origin;
        public double GrabMinutes;
        public bool Active;
        public DateTime Start;
        public int Minutes;
        public int PractitionerId;
        public Rect Ghost;
        public bool Clash;
    }

    static CalendarControl()
    {
        FocusableProperty.OverrideDefaultValue<CalendarControl>(true);
        ClipToBoundsProperty.OverrideDefaultValue<CalendarControl>(true);
        // The control draws its own keyboard-focus hairline; the theme's heavy adorner would sit on top of it.
        FocusAdornerProperty.OverrideDefaultValue<CalendarControl>(null);
        AffectsRender<CalendarControl>(DraftStartProperty, DraftMinutesProperty, DraftPractitionerIdProperty, RevisionProperty);
    }

    public CalendarControl()
    {
        _animator = new FrameAnimator(this, Tick);
        _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _clock.Tick += (_, _) => InvalidateVisual();
        AddHandler(RequestBringIntoViewEvent, OnBringIntoViewRequested);
    }

    /// <summary>Raised when an empty slot is clicked or tapped: the start time and the practitioner of the lane.</summary>
    public event Action<DateTime, int>? SlotPicked;

    /// <summary>Raised when the details of an appointment are asked for (Enter, or a double click).</summary>
    public event Action<Appointment>? OpenRequested;

    public AppState? State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    public CalendarSpan View
    {
        get => GetValue(ViewProperty);
        set => SetValue(ViewProperty, value);
    }

    /// <summary>A working day inside the period on show.</summary>
    public DateTime Anchor
    {
        get => GetValue(AnchorProperty);
        set => SetValue(AnchorProperty, value);
    }

    public Appointment? Selected
    {
        get => GetValue(SelectedProperty);
        set => SetValue(SelectedProperty, value);
    }

    /// <summary>Practitioner ids whose lanes are shown. Null shows everyone.</summary>
    public IReadOnlyList<int>? VisiblePractitioners
    {
        get => GetValue(VisiblePractitionersProperty);
        set => SetValue(VisiblePractitionersProperty, value);
    }

    /// <summary>Appointment types that are shown. Null shows every type.</summary>
    public IReadOnlyList<AppointmentType>? VisibleTypes
    {
        get => GetValue(VisibleTypesProperty);
        set => SetValue(VisibleTypesProperty, value);
    }

    /// <summary>Start of an appointment that is being composed; drawn as a dashed copper outline.</summary>
    public DateTime? DraftStart
    {
        get => GetValue(DraftStartProperty);
        set => SetValue(DraftStartProperty, value);
    }

    public int DraftMinutes
    {
        get => GetValue(DraftMinutesProperty);
        set => SetValue(DraftMinutesProperty, value);
    }

    public int DraftPractitionerId
    {
        get => GetValue(DraftPractitionerIdProperty);
        set => SetValue(DraftPractitionerIdProperty, value);
    }

    /// <summary>Bump to redraw after an appointment's text changed without a schedule notification.</summary>
    public int Revision
    {
        get => GetValue(RevisionProperty);
        set => SetValue(RevisionProperty, value);
    }

    /// <summary>Where an appointment is drawn, in the control's coordinates, or null when it is not on show.</summary>
    public Rect? BoundsOf(Appointment a) =>
        _scene is { } sc && sc.Blocks.TryGetValue(a.Id, out var g) && g.Alpha > 0.5 ? g.R : null;

    // ------------- Lifetime -------------

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StateProperty) Subscribe();
        else if (change.Property == ViewProperty || change.Property == VisiblePractitionersProperty)
        {
            InvalidateMeasure();
            Queue();
        }
        else if (change.Property == AnchorProperty)
        {
            _cursorDay = Anchor;
            Queue();
        }
        else if (change.Property == VisibleTypesProperty) Queue();
        else if (change.Property == SelectedProperty)
        {
            _selectT = 0;
            _animator.Start();
            InvalidateVisual();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Subscribe();
        _scene = null;
        _from = null;
        _rendered = false;
        _cursorDay = Anchor;
        _scroller = this.FindAncestorOfType<ScrollViewer>();
        if (_scroller is not null)
        {
            _scroller.ScrollChanged += OnScrolled;
            _scroller.SizeChanged += OnScrollerSized;
        }
        _clock.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        if (_subscribed is not null) _subscribed.Changed -= OnStateChanged;
        _subscribed = null;
        if (_scroller is not null)
        {
            _scroller.ScrollChanged -= OnScrolled;
            _scroller.SizeChanged -= OnScrollerSized;
        }
        _scroller = null;
        _clock.Stop();
        _animator.Stop();
        _drag = null;
        _press = null;
    }

    private void Subscribe()
    {
        if (ReferenceEquals(_subscribed, State)) return;
        if (_subscribed is not null) _subscribed.Changed -= OnStateChanged;
        _subscribed = _attached ? State : null;
        if (_subscribed is not null) _subscribed.Changed += OnStateChanged;
        _scene = null;
        _from = null;
        InvalidateVisual();
    }

    private void OnStateChanged(Change what)
    {
        if ((what & (Change.Schedule | Change.Data | Change.Patient | Change.Plan)) == 0) return;
        if ((what & Change.Data) != 0)
        {
            _drag = null;
            _hover = null;
            _scene = null;
            _from = null;
            InvalidateVisual();
            return;
        }
        Apply();
    }

    private void OnScrolled(object? sender, ScrollChangedEventArgs e) => InvalidateVisual();

    private void OnScrollerSized(object? sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) InvalidateMeasure();
    }

    private void OnBringIntoViewRequested(object? sender, RequestBringIntoViewEventArgs e)
    {
        // Taking focus must not make the page jump under the pointer; only our own requests scroll.
        if (!_bringing && ReferenceEquals(e.TargetObject, this)) e.Handled = true;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (_pending) return;
        if (_from is not null)
        {
            var to = Build(View, Anchor, e.NewSize);
            if (to is null) _from = null;
            _scene = to;
        }
        else _scene = null;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var w = double.IsInfinity(availableSize.Width) ? ContentWidth() : availableSize.Width;
        var h = double.IsInfinity(availableSize.Height) ? 620 : availableSize.Height;
        return new Size(w, h);
    }

    /// <summary>
    /// The width asked for inside a horizontal scroller. While the diary fits the viewport at its tightest
    /// it asks for no more than that; once it has to scroll anyway, it takes room to be comfortable.
    /// </summary>
    private double ContentWidth()
    {
        var lanes = Math.Max(1, VisibleLaneCount());
        var viewport = _scroller?.Bounds.Width ?? 0;
        switch (View)
        {
            case CalendarSpan.Week:
                var tight = 56 + 5 * Math.Max(84, lanes * 34 + 10);
                return viewport <= 0 || viewport >= tight ? tight : 56 + 5 * Math.Max(110, lanes * 46 + 10);
            case CalendarSpan.Day:
                return 44 + Math.Max(232, lanes * 72);
            default:
                return 320;
        }
    }

    private int VisibleLaneCount()
    {
        if (State is not { } s) return 4;
        var vis = VisiblePractitioners;
        return vis is null ? s.Data.Practitioners.Count : s.Data.Practitioners.Count(p => vis.Contains(p.Id));
    }

    // ------------- Scenes -------------

    private void Queue()
    {
        if (_pending) return;
        _pending = true;
        Dispatcher.UIThread.Post(() =>
        {
            if (!_pending) return;
            Apply();
        }, DispatcherPriority.Render);
    }

    /// <summary>Builds the scene for the current properties and animates to it from what is on screen.</summary>
    private void Apply()
    {
        _pending = false;
        var to = Build(View, Anchor, Bounds.Size);
        var cur = Current();
        InvalidateVisual();
        if (to is null || cur is null || !_rendered)
        {
            _scene = to;
            _from = null;
            return;
        }
        var same = cur.Span == to.Span && cur.First == to.First && (to.Span != CalendarSpan.Day || cur.Focus == to.Focus);
        if (same && _from is not null && _kind == Transition.Slide)
        {
            // A refresh that lands while the period is still sliding in: keep sliding, towards the fresh scene.
            _scene = to;
            return;
        }
        if (same)
        {
            _kind = to.IsTime ? Transition.Blend : Transition.Settle;
            _duration = 0.26;
        }
        else if (cur.IsTime && to.IsTime && cur.First == to.First && cur.Span != to.Span)
        {
            _kind = Transition.Blend;
            _duration = 0.38;
        }
        else if (cur.Span == to.Span)
        {
            _kind = Transition.Slide;
            _slideDir = to.Focus >= cur.Focus ? 1 : -1;
            _duration = 0.34;
        }
        else
        {
            _kind = Transition.Fade;
            _duration = 0.4;
        }
        _from = cur;
        _scene = to;
        _t = 0;
        _animator.Start();
    }

    /// <summary>What is on screen at this moment: the scene itself, or the in-between of a running transition.</summary>
    private Scene? Current()
    {
        if (_scene is null) return null;
        if (_from is null || _kind == Transition.Slide) return _scene;
        return Lerp(_from, _scene, Eased());
    }

    private double Eased() => _kind == Transition.Settle ? Ease.OutCubic(_t) : Ease.InOutCubic(_t);

    private bool Tick(double dt)
    {
        var more = false;
        if (_from is not null)
        {
            _t += dt / _duration;
            if (_t >= 1) _from = null;
            else more = true;
        }
        if (_selectT < 1)
        {
            _selectT = Math.Min(1, _selectT + dt / 0.24);
            more |= _selectT < 1;
        }
        InvalidateVisual();
        return more;
    }

    private Scene? Build(CalendarSpan span, DateTime anchor, Size size)
    {
        if (State is not { } s || size.Width < 60 || size.Height < 120) return null;
        anchor = CalendarMath.WorkingDay(anchor == default ? s.Today : anchor);
        return span == CalendarSpan.Month ? BuildMonth(s, anchor, size) : BuildTime(s, span, anchor, size);
    }

    private static Dictionary<DateTime, List<Appointment>> ByDay(AppState s, DateTime from, DateTime to)
    {
        var map = new Dictionary<DateTime, List<Appointment>>();
        foreach (var a in s.Data.Appointments)
        {
            var d = a.Start.Date;
            if (d < from || d >= to) continue;
            if (!map.TryGetValue(d, out var l)) map[d] = l = new List<Appointment>();
            l.Add(a);
        }
        return map;
    }

    private Scene BuildTime(AppState s, CalendarSpan span, DateTime anchor, Size size)
    {
        var pr = s.Data.Practitioners;
        var n = pr.Count;
        var vis = VisiblePractitioners;
        var types = VisibleTypes;
        var weight = new double[n];
        double total = 0;
        for (var i = 0; i < n; i++)
        {
            weight[i] = vis is null || vis.Contains(pr[i].Id) ? 1 : 0;
            total += weight[i];
        }

        var sc = new Scene { Span = span, First = CalendarMath.Monday(anchor), Focus = anchor, Size = size, Practitioners = pr };
        sc.AxisW = size.Width < 560 ? 44 : 56;
        sc.HeadH = 62;
        sc.Top = sc.HeadH + 10;
        sc.Bottom = size.Height - 12;
        sc.Ppm = Math.Max(0.25, (sc.Bottom - sc.Top) / (CloseMin - OpenMin));
        var gl = sc.AxisW;
        var gr = size.Width - 1;
        var focus = Math.Clamp((anchor - sc.First).Days, 0, 4);
        var byDay = ByDay(s, sc.First, sc.First.AddDays(5));

        for (var d = 0; d < 5; d++)
        {
            double x, w;
            if (span == CalendarSpan.Week)
            {
                w = (gr - gl) / 5;
                x = gl + d * w;
            }
            else if (d < focus) { x = gl; w = 0; }
            else if (d == focus) { x = gl; w = gr - gl; }
            else { x = gr; w = 0; }

            var date = sc.First.AddDays(d);
            var day = new DayGeo { Date = date, R = new Rect(x, 0, w, size.Height), LaneX = new double[n], LaneW = new double[n] };
            var pad = Math.Min(span == CalendarSpan.Week ? 5 : 0, w / 2);
            var inner = Math.Max(0, w - 2 * pad);
            var lx = x + pad;
            for (var i = 0; i < n; i++)
            {
                var lw = total > 0 ? inner * weight[i] / total : 0;
                day.LaneX[i] = lx;
                day.LaneW[i] = lw;
                lx += lw;
            }
            sc.Days.Add(day);

            if (!byDay.TryGetValue(date, out var list)) continue;
            for (var i = 0; i < n; i++)
            {
                var id = pr[i].Id;
                var lane = list.Where(a => a.PractitionerId == id).OrderBy(a => a.Start).ThenBy(a => a.Id).ToList();
                if (lane.Count == 0) continue;
                if (weight[i] > 0)
                    day.Count += lane.Count(a => a.Status != AppointmentStatus.Cancelled && (types is null || types.Contains(a.Type)));
                LayLane(sc, day, d, i, lane, types);
            }
        }
        return sc;
    }

    /// <summary>Places the appointments of one lane, side by side where they overlap.</summary>
    private static void LayLane(Scene sc, DayGeo day, int dayIndex, int lane, List<Appointment> items, IReadOnlyList<AppointmentType>? types)
    {
        var ends = new List<DateTime>();
        var cluster = new List<(Appointment a, int col)>();
        var clusterEnd = DateTime.MinValue;

        void Flush()
        {
            var cols = Math.Max(1, ends.Count);
            var lw = day.LaneW[lane];
            foreach (var (a, col) in cluster)
            {
                var w = lw / cols;
                var x = day.LaneX[lane] + col * w;
                var start = Math.Clamp(CalendarMath.MinuteOfDay(a.Start), OpenMin, CloseMin);
                var r = new Rect(x + 1.5, sc.Y(start) + 1, Math.Max(0, w - 3), Math.Max(9, a.Minutes * sc.Ppm - 2));
                var shown = lw > 0.5 && (types is null || types.Contains(a.Type));
                sc.Blocks[a.Id] = new BlockGeo { A = a, R = r, Radius = 5, Alpha = shown ? 1 : 0, Detail = 1, Day = dayIndex, Lane = lane };
            }
            cluster.Clear();
            ends.Clear();
        }

        foreach (var a in items)
        {
            if (cluster.Count > 0 && a.Start >= clusterEnd) Flush();
            var col = ends.FindIndex(e => e <= a.Start);
            if (col < 0)
            {
                col = ends.Count;
                ends.Add(a.End);
            }
            else ends[col] = a.End;
            cluster.Add((a, col));
            if (a.End > clusterEnd) clusterEnd = a.End;
        }
        Flush();
    }

    private Scene BuildMonth(AppState s, DateTime anchor, Size size)
    {
        var pr = s.Data.Practitioners;
        var vis = VisiblePractitioners;
        var types = VisibleTypes;
        var first = CalendarMath.Monday(new DateTime(anchor.Year, anchor.Month, 1));
        var last = new DateTime(anchor.Year, anchor.Month, DateTime.DaysInMonth(anchor.Year, anchor.Month));
        var weeks = (CalendarMath.Monday(last) - first).Days / 7 + 1;

        var sc = new Scene { Span = CalendarSpan.Month, First = first, Focus = anchor, Size = size, Practitioners = pr };
        sc.HeadH = 30;
        sc.Top = sc.HeadH;
        sc.Bottom = size.Height - 4;
        var unit = (size.Width - 1) / (5 + 2 * WeekendShare);
        var rowH = (sc.Bottom - sc.Top) / weeks;
        var byDay = ByDay(s, first, first.AddDays(weeks * 7));
        var dot = Math.Clamp(Math.Min(unit / 15, (rowH - 40) / 6), 4.5, 10);
        var gap = Math.Max(2.5, dot * 0.5);
        var padX = unit < 90 ? 6 : 10;
        const double headRoom = 32;

        for (var r = 0; r < weeks; r++)
        {
            for (var c = 0; c < 7; c++)
            {
                var date = first.AddDays(r * 7 + c);
                var weekend = c >= 5;
                var x = c < 5 ? c * unit : 5 * unit + (c - 5) * unit * WeekendShare;
                var w = weekend ? unit * WeekendShare : unit;
                var cell = new Rect(x, sc.Top + r * rowH, w, rowH);
                var day = new DayGeo { Date = date, R = cell, Weekend = weekend, InMonth = date.Month == anchor.Month };
                sc.Days.Add(day);
                if (weekend || !byDay.TryGetValue(date, out var list)) continue;

                var shown = list
                    .Where(a => (vis is null || vis.Contains(a.PractitionerId)) && (types is null || types.Contains(a.Type)))
                    .OrderBy(a => a.Type).ThenBy(a => a.Start).ThenBy(a => a.Id).ToList();
                day.Count = shown.Count(a => a.Status != AppointmentStatus.Cancelled);
                var perRow = Math.Max(1, (int)((w - 2 * padX + gap) / (dot + gap)));
                var rows = Math.Max(1, (int)((rowH - headRoom - 7 + gap) / (dot + gap)));
                for (var i = 0; i < shown.Count; i++)
                {
                    var row = i / perRow;
                    var col = i % perRow;
                    var fits = row < rows;
                    if (!fits) { row = rows - 1; col = perRow - 1; }
                    var rect = new Rect(cell.X + padX + col * (dot + gap), cell.Y + headRoom + row * (dot + gap), dot, dot);
                    sc.Blocks[shown[i].Id] = new BlockGeo
                    {
                        A = shown[i], R = rect, Radius = dot / 2, Alpha = fits ? (day.InMonth ? 1 : 0.45) : 0, Detail = 0, Day = sc.Days.Count - 1
                    };
                }
            }
        }
        return sc;
    }

    private static double L(double a, double b, double e) => a + (b - a) * e;

    private static Rect L(Rect a, Rect b, double e) => new(L(a.X, b.X, e), L(a.Y, b.Y, e), L(a.Width, b.Width, e), L(a.Height, b.Height, e));

    private static Scene Lerp(Scene a, Scene b, double e)
    {
        var sc = new Scene
        {
            Span = e < 0.5 ? a.Span : b.Span, First = b.First, Focus = b.Focus, Size = b.Size, Practitioners = b.Practitioners,
            AxisW = L(a.AxisW, b.AxisW, e), HeadH = L(a.HeadH, b.HeadH, e), Top = L(a.Top, b.Top, e), Bottom = L(a.Bottom, b.Bottom, e), Ppm = L(a.Ppm, b.Ppm, e)
        };
        var aligned = a.IsTime && b.IsTime && a.First == b.First && a.Days.Count == b.Days.Count &&
                      a.Practitioners.Count == b.Practitioners.Count;
        if (aligned)
        {
            for (var i = 0; i < b.Days.Count; i++)
            {
                var da = a.Days[i];
                var db = b.Days[i];
                var n = db.LaneX.Length;
                var day = new DayGeo { Date = db.Date, R = L(da.R, db.R, e), Count = db.Count, LaneX = new double[n], LaneW = new double[n] };
                for (var k = 0; k < n; k++)
                {
                    day.LaneX[k] = L(da.LaneX[k], db.LaneX[k], e);
                    day.LaneW[k] = L(da.LaneW[k], db.LaneW[k], e);
                }
                sc.Days.Add(day);
            }
        }
        else sc.Days = b.Days;

        foreach (var (id, gb) in b.Blocks)
        {
            if (a.Blocks.TryGetValue(id, out var ga))
                sc.Blocks[id] = new BlockGeo
                {
                    A = gb.A, R = L(ga.R, gb.R, e), Radius = L(ga.Radius, gb.Radius, e), Alpha = L(ga.Alpha, gb.Alpha, e),
                    Detail = L(ga.Detail, gb.Detail, e), Day = gb.Day, Lane = gb.Lane
                };
            else sc.Blocks[id] = gb.With(gb.Alpha * e);
        }
        foreach (var (id, ga) in a.Blocks)
            if (!b.Blocks.ContainsKey(id)) sc.Blocks[id] = ga.With(ga.Alpha * (1 - e));
        return sc;
    }

    // ------------- Drawing -------------

    private static IBrush B(Color c, double alpha = 1)
    {
        var a = (byte)Math.Clamp(Math.Round(c.A * alpha), 0, 255);
        var key = ((uint)a << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
        if (BrushCache.TryGetValue(key, out var b)) return b;
        if (BrushCache.Count > 4096) BrushCache.Clear();
        b = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B)).ToImmutable();
        BrushCache[key] = b;
        return b;
    }

    private static FormattedText T(string s, int face, double size, Color c, double alpha = 1, double maxWidth = 0)
    {
        var a = (byte)Math.Clamp(Math.Round(255 * alpha), 0, 255);
        var colour = ((uint)a << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
        var key = new TextKey(s, face, (int)Math.Round(size * 10), colour, maxWidth <= 0 ? 0 : (int)Math.Max(4, maxWidth));
        if (TextCache.TryGetValue(key, out var ft)) return ft;
        if (TextCache.Count > 2400) TextCache.Clear();
        var typeface = face switch
        {
            1 => Palette.SansMedium,
            2 => Palette.SansSemiBold,
            3 => Palette.Serif,
            4 => Palette.SerifMedium,
            5 => Palette.SerifItalic,
            _ => Palette.Sans
        };
        ft = Palette.Text(s, typeface, size, B(c, alpha));
        if (key.Width > 0)
        {
            ft.MaxTextWidth = key.Width;
            ft.MaxLineCount = 1;
            ft.Trimming = TextTrimming.CharacterEllipsis;
        }
        TextCache[key] = ft;
        return ft;
    }

    private const int Sans = 0, SansMedium = 1, SansSemi = 2, Serif = 3, SerifMedium = 4, SerifItalic = 5;

    private double ScrollX => _scroller?.Offset.X ?? 0;

    private (double left, double right) VisibleX()
    {
        var l = ScrollX;
        var w = _scroller is { } sv && sv.Viewport.Width > 0 ? sv.Viewport.Width : Bounds.Width;
        return (l, Math.Min(Bounds.Width, l + w));
    }

    public override void Render(DrawingContext dc)
    {
        if (State is null) return;
        if (!_pending && (_scene is null || _scene.Size != Bounds.Size))
        {
            _scene = Build(View, Anchor, Bounds.Size);
            _from = null;
        }
        var sc = _scene;
        if (sc is null) return;
        // The whole surface takes pointer input, including the gaps between appointments.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));

        if (_from is null)
        {
            DrawUnder(dc, sc);
            DrawBlocks(dc, sc);
            DrawOver(dc, sc);
            DrawOverlays(dc, sc);
        }
        else
        {
            var e = Eased();
            switch (_kind)
            {
                case Transition.Blend:
                {
                    var mid = Lerp(_from, sc, e);
                    DrawUnder(dc, mid);
                    DrawBlocks(dc, mid);
                    DrawOver(dc, mid);
                    DrawOverlays(dc, mid);
                    break;
                }
                case Transition.Settle:
                {
                    var mid = Lerp(_from, sc, e);
                    DrawUnder(dc, sc);
                    DrawBlocks(dc, mid);
                    DrawOver(dc, sc);
                    DrawOverlays(dc, mid);
                    break;
                }
                case Transition.Fade:
                {
                    var mid = Lerp(_from, sc, e);
                    using (dc.PushOpacity(1 - e))
                    {
                        DrawUnder(dc, _from);
                        DrawOver(dc, _from);
                    }
                    using (dc.PushOpacity(e))
                    {
                        DrawUnder(dc, sc);
                        DrawOver(dc, sc);
                    }
                    DrawBlocks(dc, mid);
                    DrawOverlays(dc, mid);
                    break;
                }
                default:
                {
                    var w = sc.Size.Width;
                    var left = sc.IsTime ? sc.AxisW : 0;
                    if (sc.IsTime) DrawRules(dc, sc);
                    using (dc.PushClip(new Rect(left + ScrollX, 0, Math.Max(0, w - left), sc.Size.Height)))
                    {
                        using (dc.PushOpacity(1 - e))
                        using (dc.PushTransform(Matrix.CreateTranslation(-_slideDir * e * w * 0.5, 0)))
                        {
                            DrawDays(dc, _from);
                            DrawBlocks(dc, _from);
                        }
                        using (dc.PushOpacity(e))
                        using (dc.PushTransform(Matrix.CreateTranslation(_slideDir * (1 - e) * w * 0.5, 0)))
                        {
                            DrawDays(dc, sc);
                            DrawBlocks(dc, sc);
                        }
                    }
                    DrawOver(dc, sc);
                    break;
                }
            }
        }

        if (_keyboardFocus)
            dc.DrawRectangle(null, new Pen(B(Palette.Copper, 0.55), 1), new Rect(0.5, 0.5, Bounds.Width - 1, Bounds.Height - 1), 6, 6);
        _rendered = true;
    }

    private void DrawUnder(DrawingContext dc, Scene sc)
    {
        if (sc.IsTime) DrawRules(dc, sc);
        DrawDays(dc, sc);
    }

    /// <summary>Hour rules and the midday band: the part of the time grid that stays put when days slide.</summary>
    private static void DrawRules(DrawingContext dc, Scene sc)
    {
        var left = sc.AxisW;
        var right = sc.Size.Width;
        dc.DrawRectangle(MiddayBrush, null, new Rect(left, sc.Y(12 * 60), right - left, sc.Ppm * 60));
        for (var h = AppState.DayStartHour; h <= AppState.DayEndHour; h++)
        {
            var y = Math.Round(sc.Y(h * 60)) + 0.5;
            dc.DrawLine(RulePen, new Point(left - 5, y), new Point(right, y));
            if (h < AppState.DayEndHour && sc.Ppm * 30 >= 22)
            {
                var half = Math.Round(sc.Y(h * 60 + 30)) + 0.5;
                dc.DrawLine(HalfPen, new Point(left, half), new Point(right, half));
            }
        }
    }

    private void DrawDays(DrawingContext dc, Scene sc)
    {
        if (sc.IsTime) DrawTimeDays(dc, sc);
        else DrawMonthCells(dc, sc);
    }

    private void DrawTimeDays(DrawingContext dc, Scene sc)
    {
        var s = State!;
        var headRule = Math.Round(sc.HeadH) + 0.5;
        dc.DrawLine(DayPen, new Point(sc.AxisW, headRule), new Point(sc.Size.Width, headRule));

        foreach (var day in sc.Days)
        {
            var w = day.R.Width;
            if (w < 1.5) continue;
            var x = day.R.X;
            var today = day.Date == s.Today;
            if (today) dc.DrawRectangle(TodayBrush, null, new Rect(x, sc.HeadH, w, sc.Bottom - sc.HeadH + 6));
            if (x > sc.AxisW + 1)
            {
                var sx = Math.Round(x) + 0.5;
                dc.DrawLine(DayPen, new Point(sx, 8), new Point(sx, sc.Bottom + 6));
            }

            var fade = Math.Clamp((w - 24) / 60, 0, 1);
            if (fade <= 0.02) continue;
            using (dc.PushClip(new Rect(x, 0, w, sc.Size.Height)))
            {
                if (fade < 0.99)
                {
                    using (dc.PushOpacity(fade)) DrawDayHead(dc, sc, day, today);
                }
                else DrawDayHead(dc, sc, day, today);
            }

            // Now.
            if (today)
            {
                var now = DateTime.Now;
                var m = CalendarMath.MinuteOfDay(now);
                if (now.Date == s.Today && m >= OpenMin && m <= CloseMin)
                {
                    var y = Math.Round(sc.Y(m)) + 0.5;
                    dc.DrawLine(new Pen(Palette.CopperBrush, 1.2), new Point(x, y), new Point(x + w, y));
                    dc.DrawEllipse(Palette.CopperBrush, null, new Point(x + 1, y), 3, 3);
                }
            }
        }
    }

    private static void DrawDayHead(DrawingContext dc, Scene sc, DayGeo day, bool today)
    {
        var pr = sc.Practitioners;
        var x = day.R.X;
        var w = day.R.Width;

        // Lane separators and headers.
        var firstLane = double.NaN;
        for (var i = 0; i < pr.Count && i < day.LaneW.Length; i++)
        {
            var lw = day.LaneW[i];
            if (lw < 1.5) continue;
            var lx = day.LaneX[i];
            if (double.IsNaN(firstLane)) firstLane = lx;
            else
            {
                var sx = Math.Round(lx) + 0.5;
                dc.DrawLine(LanePen, new Point(sx, sc.HeadH - 26), new Point(sx, sc.Bottom + 2));
            }
            DrawLaneHead(dc, pr[i], lx, lw, sc.HeadH);
        }
        if (double.IsNaN(firstLane)) firstLane = x + 6;

        // The day itself.
        var left = firstLane + (w >= 320 ? 9 : 4);
        var ink = today ? Palette.Copper : Palette.Forest;
        var wide = w >= 320;
        var num = T(day.Date.Day.ToString(CultureInfo.InvariantCulture), SerifMedium, wide ? 22 : 20, ink);
        dc.DrawText(num, new Point(left, wide ? 3 : 5));
        var baseline = (wide ? 3 : 5) + num.Baseline;
        var weekday = day.Date.ToString(wide ? "dddd" : "ddd", CultureInfo.InvariantCulture).ToUpperInvariant();
        var name = T(weekday, SansSemi, wide ? 10 : 9.5, today ? Palette.Copper : Palette.Muted);
        dc.DrawText(name, new Point(left + num.Width + 7, baseline - name.Baseline));
        var afterX = left + num.Width + 7 + name.Width + 10;
        if (today && wide)
        {
            var mark = T("· TODAY", SansSemi, 10, Palette.Copper);
            dc.DrawText(mark, new Point(afterX - 4, baseline - mark.Baseline));
            afterX += mark.Width + 8;
        }
        var visits = T(day.Count == 1 ? "1 visit" : day.Count + " visits", Sans, 10.5, Palette.Faint);
        var vx = x + w - visits.Width - (w >= 320 ? 10 : 8);
        if (vx > afterX) dc.DrawText(visits, new Point(vx, baseline - visits.Baseline));
    }

    private static void DrawLaneHead(DrawingContext dc, Practitioner p, double lx, double lw, double headH)
    {
        var y1 = headH - 27;
        var y2 = headH - 14;
        if (lw >= 150)
        {
            var name = T(p.Name, SansMedium, 12, Palette.Forest, 1, lw - 14);
            dc.DrawText(name, new Point(lx + 9, y1 - 1));
            var detail = T(p.Room + " · " + p.Role, Sans, 10.5, Palette.Muted, 1, lw - 14);
            dc.DrawText(detail, new Point(lx + 9, y2 + 1));
        }
        else if (lw >= 74)
        {
            var name = T(p.Initials, SansSemi, 10.5, Palette.ForestSoft);
            dc.DrawText(name, new Point(lx + 8, y1));
            var room = T(p.Room, Sans, 9.5, Palette.Muted, 1, lw - 12);
            dc.DrawText(room, new Point(lx + 8, y2));
        }
        else if (lw >= 16)
        {
            var name = T(p.Initials, SansSemi, 10.5, Palette.ForestSoft);
            dc.DrawText(name, new Point(lx + (lw - name.Width) / 2, y1));
            var word = p.Room.Split(' ')[0];
            var room = T(word, Sans, 9, Palette.Muted);
            if (room.Width <= lw - 4) dc.DrawText(room, new Point(lx + (lw - room.Width) / 2, y2));
        }
    }

    private void DrawMonthCells(DrawingContext dc, Scene sc)
    {
        var s = State!;
        var w = sc.Size.Width;
        var rule = Math.Round(sc.HeadH) + 0.5;
        dc.DrawLine(DayPen, new Point(0, rule), new Point(w, rule));
        for (var i = 0; i < sc.Days.Count; i++)
        {
            var day = sc.Days[i];
            var r = day.R;
            var row = i / 7;
            var col = i % 7;
            if (row == 0)
            {
                var name = day.Date.ToString("ddd", CultureInfo.InvariantCulture).ToUpperInvariant();
                if (r.Width < 34) name = name.Substring(0, 1);
                var head = T(name, SansSemi, 9.5, day.Weekend ? Palette.Faint : Palette.Muted);
                dc.DrawText(head, new Point(r.X + (r.Width < 90 ? 6 : 10), 9));
            }
            if (day.Weekend) dc.DrawRectangle(WeekendBrush, null, r);
            else if (day.Date == s.Today) dc.DrawRectangle(TodayBrush, null, r);
            if (!day.Weekend && _hoverDay == day.Date && _from is null) dc.DrawRectangle(HoverCellBrush, null, r);

            if (col > 0)
            {
                var x = Math.Round(r.X) + 0.5;
                dc.DrawLine(RulePen, new Point(x, r.Y), new Point(x, r.Bottom));
            }
            if (row > 0 && col == 0)
            {
                var y = Math.Round(r.Y) + 0.5;
                dc.DrawLine(RulePen, new Point(0, y), new Point(w, y));
            }

            var today = day.Date == s.Today;
            var ink = today ? Palette.Copper : day.Weekend || !day.InMonth ? Palette.Faint : Palette.Forest;
            var padX = r.Width < 90 ? 6 : 10;
            var num = T(day.Date.Day.ToString(CultureInfo.InvariantCulture), day.Weekend ? Serif : SerifMedium, day.Weekend ? 13 : 16, ink);
            dc.DrawText(num, new Point(r.X + padX, r.Y + 5));
            var after = r.X + padX + num.Width + 5;
            if (!day.Weekend && (day.Date.Day == 1 || i == 0) && r.Width >= 70)
            {
                var month = T(day.Date.ToString("MMM", CultureInfo.InvariantCulture).ToUpperInvariant(), SansSemi, 9, today ? Palette.Copper : Palette.Muted);
                dc.DrawText(month, new Point(after, r.Y + 5 + num.Baseline - month.Baseline));
                after += month.Width + 6;
            }
            if (!day.Weekend && day.Count > 0)
            {
                var text = r.Width >= 124 ? (day.Count == 1 ? "1 visit" : day.Count + " visits") : day.Count.ToString(CultureInfo.InvariantCulture);
                var count = T(text, Sans, 10, Palette.Faint);
                var cx = r.Right - count.Width - padX + 2;
                if (cx > after) dc.DrawText(count, new Point(cx, r.Y + 5 + num.Baseline - count.Baseline));
            }
        }
    }

    /// <summary>The time axis, drawn over the blocks so that it stays readable while the diary is scrolled sideways.</summary>
    private void DrawOver(DrawingContext dc, Scene sc)
    {
        if (!sc.IsTime) return;
        var s = State!;
        var ox = ScrollX;
        if (ox > 0.5) dc.DrawRectangle(Palette.PorcelainBrush, null, new Rect(ox - 1, 0, sc.AxisW - 4, sc.Size.Height));
        var right = ox + sc.AxisW - 10;
        for (var h = AppState.DayStartHour; h <= AppState.DayEndHour; h++)
        {
            var label = T(h.ToString("00", CultureInfo.InvariantCulture) + ":00", Sans, 10, Palette.Muted);
            dc.DrawText(label, new Point(right - label.Width, sc.Y(h * 60) - label.Height / 2));
        }
        var now = DateTime.Now;
        var m = CalendarMath.MinuteOfDay(now);
        if (now.Date == s.Today && m >= OpenMin && m <= CloseMin && sc.Days.Any(d => d.Date == s.Today && d.R.Width > 20))
        {
            var label = T(CalendarMath.Time(now), SansSemi, 10, Palette.Copper);
            var y = sc.Y(m) - label.Height / 2;
            dc.DrawRectangle(Palette.PorcelainBrush, null, new Rect(right - label.Width - 3, y - 1, label.Width + 6, label.Height + 2), 3, 3);
            dc.DrawText(label, new Point(right - label.Width, y));
        }
    }

    private void DrawBlocks(DrawingContext dc, Scene sc)
    {
        var dragging = _drag is { Active: true } d ? d.A : null;
        var selected = Selected;
        BlockGeo? top = null;
        foreach (var g in sc.Blocks.Values)
        {
            if (ReferenceEquals(g.A, selected)) { top = g; continue; }
            DrawBlock(dc, g, ReferenceEquals(g.A, dragging) ? 0.35 : 1);
        }
        if (top is not null) DrawBlock(dc, top, ReferenceEquals(top.A, dragging) ? 0.35 : 1);
    }

    private void DrawBlock(DrawingContext dc, BlockGeo g, double alphaMul = 1, DateTime? startOverride = null, int? minutesOverride = null)
    {
        var a = g.A;
        var r = g.R;
        var start = startOverride ?? a.Start;
        var minutes = minutesOverride ?? a.Minutes;
        var alpha = g.Alpha * alphaMul;
        if (alpha < 0.02 || r.Width < 1.2 || r.Height < 1.2) return;
        var c = Palette.Of(a.Type);
        var cancelled = a.Status == AppointmentStatus.Cancelled;
        var noShow = a.Status == AppointmentStatus.NoShow;
        var done = a.Status == AppointmentStatus.Completed;
        var deep = SpineOf(a.Type);

        if (g.Detail < 0.5)
        {
            // A seed in the month grid.
            if (cancelled || noShow) dc.DrawRectangle(null, new Pen(B(deep, alpha * 0.7), 1), r.Deflate(0.5), g.Radius, g.Radius);
            else dc.DrawRectangle(B(c, alpha * (done ? 0.55 : 1)), null, r, g.Radius, g.Radius);
            return;
        }

        var text = alpha * Math.Clamp(g.Detail * 2 - 1, 0, 1);
        var fill = FillOf(a.Type);
        dc.DrawRectangle(B(fill, alpha * (cancelled || noShow ? 0.3 : done ? 0.6 : 1)), null, r, g.Radius, g.Radius);
        if (r.Width < 5 || text < 0.03) return;

        if (cancelled && r.Width > 8)
        {
            using (dc.PushClip(r.Deflate(1)))
            {
                var pen = new Pen(B(deep, text * 0.3), 1);
                for (var o = -r.Height; o < r.Width; o += 6)
                    dc.DrawLine(pen, new Point(r.X + o, r.Bottom), new Point(r.X + o + r.Height, r.Y));
            }
        }
        if (noShow)
            dc.DrawRectangle(null, new Pen(B(AlertColor, text * 0.75), 1, new DashStyle(new double[] { 3, 2.5 }, 0)), r.Deflate(0.5), g.Radius, g.Radius);

        // The spine: a darker stroke of the same botanical colour down the left edge.
        if (r.Height >= 12 && r.Width >= 20)
            dc.DrawLine(new Pen(B(deep, text * (cancelled || noShow ? 0.4 : 0.75)), 2.4, null, PenLineCap.Round), new Point(r.X + 3.2, r.Y + 4), new Point(r.X + 3.2, r.Bottom - 4));

        var w = r.Width;
        var h = r.Height;
        // Below 38 px the lamp moves under the initials; from 70 px there is room for a surname, from 150 for the full name.
        var compact = w < 38;
        var stacked = compact && h >= 27;
        var hasMark = w >= 20;
        var padL = w < 70 ? (w < 20 ? 3 : compact ? 6 : 8) : 11;
        var markX = r.Right - (compact ? 7 : 9);
        var markY = h < 22 ? r.Y + h / 2 : r.Y + (compact ? 8 : 10);
        if (stacked)
        {
            markX = r.X + padL + 4.5;
            markY = r.Y + 21.5;
        }
        var textW = w - padL - (!hasMark || stacked ? 3 : compact ? 12 : 17);
        if (State is not { } s || s.Data.Patients.FirstOrDefault(p => p.Id == a.PatientId) is not { } patient)
        {
            if (hasMark) DrawStatus(dc, a.Status, new Point(markX, markY), text, compact ? 0.72 : 1);
            return;
        }
        var quiet = cancelled || noShow;
        var ink = quiet ? Palette.ForestSoft : Palette.Forest;
        var inkAlpha = text * (quiet ? 0.75 : 1);
        using var clip = dc.PushClip(new Rect(r.X, r.Y, r.Width, r.Height));

        if (textW >= 11)
        {
            FormattedText name;
            if (w >= 150) name = T(patient.FullName, SerifMedium, 13.5, ink, inkAlpha, textW);
            else if (w >= 70 && T(patient.Last, SerifMedium, 12.5, ink, inkAlpha).Width <= textW) name = T(patient.Last, SerifMedium, 12.5, ink, inkAlpha);
            else name = T(Initials(patient), SansSemi, w < 20 ? 9.5 : compact ? 10 : 10.5, ink, inkAlpha);
            var single = h < name.Height + 13;
            var ny = single ? r.Y + (h - name.Height) / 2 : r.Y + 3.5;
            if (h >= name.Height - 1)
            {
                dc.DrawText(name, new Point(r.X + padL, ny));
                if (cancelled)
                {
                    var sy = Math.Round(ny + name.Height * 0.56) + 0.5;
                    dc.DrawLine(new Pen(B(ink, inkAlpha * 0.8), 1), new Point(r.X + padL, sy), new Point(r.X + padL + Math.Min(name.Width, textW), sy));
                }
                var range = CalendarMath.Range(start, minutes);
                var clock = CalendarMath.Time(start);
                if (single)
                {
                    // A short visit on a wide lane: the time sits on the same line, to the right.
                    if (w >= 100)
                    {
                        foreach (var candidate in w >= 150 ? new[] { range + " · " + Labels.Of(a.Type), range, clock } : new[] { clock })
                        {
                            var aside = T(candidate, Sans, 10.5, Palette.ForestSoft, inkAlpha);
                            var ax = markX - 12 - aside.Width;
                            if (ax <= r.X + padL + name.Width + 10) continue;
                            dc.DrawText(aside, new Point(ax, r.Y + (h - aside.Height) / 2));
                            break;
                        }
                    }
                }
                else if (!stacked)
                {
                    var y = ny + name.Height - 1;
                    var line = w >= 150 ? range + " · " + Labels.Of(a.Type) : w >= 100 ? clock + " · " + minutes + " min" : clock;
                    var time = T(line, Sans, w >= 70 ? 10.5 : 9.5, Palette.ForestSoft, inkAlpha, w - padL - 4);
                    if (y + time.Height <= r.Bottom - 1) dc.DrawText(time, new Point(r.X + padL, y));
                    y += time.Height + 1;
                    if (w >= 150 && a.Note.Length > 0)
                    {
                        var note = T(a.Note, SerifItalic, 12, Palette.ForestSoft, inkAlpha, w - padL - 8);
                        if (y + note.Height <= r.Bottom - 2) dc.DrawText(note, new Point(r.X + padL, y));
                    }
                }
            }
        }
        if (hasMark) DrawStatus(dc, a.Status, new Point(markX, markY), text, compact ? 0.72 : 1);
        if (w >= 250)
        {
            var label = T(Labels.Of(a.Status), Sans, 10.5, Palette.ForestSoft, inkAlpha);
            dc.DrawText(label, new Point(markX - 9 - label.Width, markY - label.Height / 2));
        }
    }

    private static readonly Dictionary<AppointmentType, (Color fill, Color spine)> Tones = new();

    private static double Luminance(Color c)
    {
        static double Lin(byte v)
        {
            var x = v / 255.0;
            return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }

    /// <summary>The botanical colour of a type, softened towards porcelain until forest type reads clearly on it.</summary>
    private static (Color fill, Color spine) ToneOf(AppointmentType type)
    {
        if (Tones.TryGetValue(type, out var tone)) return tone;
        var c = Palette.Of(type);
        var t = 0.16;
        var fill = Palette.Mix(c, Palette.White, t);
        while (Luminance(fill) < 0.37 && t < 0.6)
        {
            t += 0.04;
            fill = Palette.Mix(c, Palette.White, t);
        }
        var spine = Luminance(c) < 0.25 ? c : Palette.Mix(c, Palette.Forest, 0.38);
        return Tones[type] = (fill, spine);
    }

    private static Color FillOf(AppointmentType type) => ToneOf(type).fill;
    private static Color SpineOf(AppointmentType type) => ToneOf(type).spine;

    private static string Initials(Patient p) =>
        (p.First.Length > 0 ? p.First.Substring(0, 1) : "") + (p.Last.Length > 0 ? p.Last.Substring(0, 1) : "");

    /// <summary>The status lamp: a small porcelain disc carrying a mark in the colour of the status.</summary>
    private static void DrawStatus(DrawingContext dc, AppointmentStatus status, Point c, double alpha, double k = 1)
    {
        if (alpha < 0.03) return;
        var col = Palette.Of(status);
        var disc = 5.4 * k;
        var white = B(Palette.White, alpha * 0.92);
        switch (status)
        {
            case AppointmentStatus.Completed:
            {
                dc.DrawEllipse(B(Palette.SageDeep, alpha), null, c, disc, disc);
                var pen = new Pen(B(Palette.White, alpha), 1.4 * k, null, PenLineCap.Round, PenLineJoin.Round);
                dc.DrawLine(pen, new Point(c.X - 2.5 * k, c.Y + 0.2 * k), new Point(c.X - 0.8 * k, c.Y + 1.9 * k));
                dc.DrawLine(pen, new Point(c.X - 0.8 * k, c.Y + 1.9 * k), new Point(c.X + 2.5 * k, c.Y - 1.7 * k));
                return;
            }
            case AppointmentStatus.Booked:
                dc.DrawEllipse(white, null, c, disc, disc);
                dc.DrawEllipse(null, new Pen(B(Palette.Muted, alpha), 1.1), c, 2.7 * k, 2.7 * k);
                return;
            case AppointmentStatus.Confirmed:
                dc.DrawEllipse(white, null, c, disc, disc);
                dc.DrawEllipse(B(col, alpha), null, c, 3 * k, 3 * k);
                return;
            case AppointmentStatus.Arrived:
                dc.DrawEllipse(white, new Pen(B(col, alpha), 1), c, disc, disc);
                dc.DrawEllipse(B(col, alpha), null, c, 3 * k, 3 * k);
                return;
            case AppointmentStatus.InChair:
                dc.DrawEllipse(B(col, alpha), null, c, disc, disc);
                dc.DrawEllipse(B(Palette.White, alpha), null, c, 1.9 * k, 1.9 * k);
                return;
            case AppointmentStatus.Cancelled:
            {
                dc.DrawEllipse(white, new Pen(B(col, alpha), 1), c, disc, disc);
                var pen = new Pen(B(Palette.Muted, alpha), 1.2, null, PenLineCap.Round);
                dc.DrawLine(pen, new Point(c.X - 2.4 * k, c.Y + 2.4 * k), new Point(c.X + 2.4 * k, c.Y - 2.4 * k));
                return;
            }
            default:
            {
                dc.DrawEllipse(white, new Pen(B(col, alpha), 1), c, disc, disc);
                var pen = new Pen(B(col, alpha), 1.3, null, PenLineCap.Round);
                dc.DrawLine(pen, new Point(c.X - 2.1 * k, c.Y - 2.1 * k), new Point(c.X + 2.1 * k, c.Y + 2.1 * k));
                dc.DrawLine(pen, new Point(c.X - 2.1 * k, c.Y + 2.1 * k), new Point(c.X + 2.1 * k, c.Y - 2.1 * k));
                return;
            }
        }
    }

    /// <summary>The draft outline, the month cursor, and the hover and selection outlines.</summary>
    private void DrawMarks(DrawingContext dc, Scene sc)
    {
        // The appointment being composed in the side panel.
        if (sc.IsTime && Selected is null && DraftStart is { } ds && DraftRect(sc, ds, DraftMinutes, DraftPractitionerId) is { } dr)
        {
            dc.DrawRectangle(B(Palette.CopperPale, 0.45), new Pen(Palette.CopperBrush, 1.2, new DashStyle(new double[] { 4, 3 }, 0)), dr, 5, 5);
            if (dr.Height >= 16 && dr.Width >= 34)
            {
                var label = T(dr.Width >= 120 ? "New · " + CalendarMath.Range(ds, DraftMinutes) : "New", SansSemi, 10, Palette.Copper, 1, dr.Width - 10);
                dc.DrawText(label, new Point(dr.X + 7, dr.Y + (dr.Height < 26 ? (dr.Height - label.Height) / 2 : 4)));
            }
        }

        if (sc.Span == CalendarSpan.Month)
        {
            if (_keyboardFocus && sc.Days.FirstOrDefault(d => d.Date == _cursorDay) is { } cell)
                dc.DrawRectangle(null, new Pen(Palette.CopperBrush, 1.5), cell.R.Deflate(2), 5, 5);
            // The selected visit keeps a copper ring around its seed.
            if (Selected is { } chosen && sc.Blocks.TryGetValue(chosen.Id, out var seed) && seed.Alpha > 0.05)
            {
                var ring = seed.R.Inflate(2.5);
                dc.DrawRectangle(null, new Pen(B(Palette.Copper, seed.Alpha), 1.4), ring, ring.Height / 2, ring.Height / 2);
            }
            return;
        }

        if (_hover is { } hv && !ReferenceEquals(hv, Selected) && _drag is null && sc.Blocks.TryGetValue(hv.Id, out var hg) && hg.Alpha > 0.5)
            dc.DrawRectangle(null, new Pen(B(Palette.Forest, 0.4), 1), hg.R.Inflate(0.5), hg.Radius + 0.5, hg.Radius + 0.5);

        if (Selected is { } sel && sc.Blocks.TryGetValue(sel.Id, out var sg) && sg.Alpha > 0.05 && sg.R.Width > 3 && !(_drag is { Active: true }))
        {
            var pop = Ease.OutBack(_selectT);
            var grow = 0.5 + 1.6 * pop;
            var pen = new Pen(B(Palette.Copper, sg.Alpha * Math.Min(1, _selectT * 2.5)), 1.6);
            dc.DrawRectangle(null, pen, sg.R.Inflate(grow), sg.Radius + grow, sg.Radius + grow);
            if (sg.Detail > 0.9 && sg.R.Width >= 22)
            {
                // The grip on the lower edge: drag it to change the length.
                var gy = Math.Round(sg.R.Bottom + grow) + 0.5;
                var gx = Math.Round(sg.R.X + sg.R.Width / 2);
                var half = Math.Min(9, sg.R.Width / 2 - 4);
                dc.DrawRectangle(B(Palette.White, sg.Alpha), new Pen(B(Palette.Copper, sg.Alpha), 1.2), new Rect(gx - half, gy - 3, half * 2, 6), 3, 3);
            }
        }
    }

    private void DrawOverlays(DrawingContext dc, Scene sc)
    {
        var s = State!;
        var idle = _from is null;

        // Outlines stay clear of the time axis, which holds its place while the days scroll beneath it.
        var left = sc.IsTime && ScrollX > 0.5 ? ScrollX + sc.AxisW - 5 : 0;
        using (dc.PushClip(new Rect(left, 0, Math.Max(0, sc.Size.Width - left), sc.Size.Height)))
            DrawMarks(dc, sc);
        if (sc.Span == CalendarSpan.Month) return;

        if (_drag is { Active: true } d && idle)
        {
            var ghost = new BlockGeo { A = d.A, R = d.Ghost, Radius = 5, Alpha = 0.94, Detail = 1 };
            DrawBlock(dc, ghost, 1, d.Start, d.Minutes);
            var edge = d.Clash ? AlertColor : Palette.Copper;
            dc.DrawRectangle(null, new Pen(B(edge), 1.6), d.Ghost.Inflate(1.5), 6.5, 6.5);
            var pr = s.Data.Practitioners.FirstOrDefault(p => p.Id == d.PractitionerId);
            var line1 = d.Resize
                ? CalendarMath.Length(d.Minutes) + " · until " + CalendarMath.Time(d.Start.AddMinutes(d.Minutes))
                : CalendarMath.ShortDay(d.Start) + " · " + CalendarMath.Range(d.Start, d.Minutes);
            var line2 = (d.Resize ? "" : pr is null ? "" : pr.Initials + " · " + pr.Room) + (d.Clash ? (d.Resize ? "" : " · ") + "overlaps another visit" : "");
            DrawPill(dc, line1, line2.Length > 0 ? line2 : null, d.Ghost);
        }
        else if (_hover is { } hov && _drag is null && idle && sc.Blocks.TryGetValue(hov.Id, out var g2) && g2.Alpha > 0.5 && (g2.R.Width < 150 || g2.R.Height < 30))
        {
            var patient = s.Data.Patients.FirstOrDefault(p => p.Id == hov.PatientId);
            if (patient is not null)
                DrawPill(dc, patient.FullName, CalendarMath.Range(hov.Start, hov.Minutes) + " · " + Labels.Of(hov.Type) + " · " + Labels.Of(hov.Status), g2.R);
        }
    }

    private void DrawPill(DrawingContext dc, string line1, string? line2, Rect near)
    {
        var t1 = T(line1, SerifMedium, 13, Palette.White);
        var t2 = line2 is null ? null : T(line2, Sans, 10.5, Palette.White, 0.82);
        var w = Math.Max(t1.Width, t2?.Width ?? 0) + 22;
        var h = t1.Height + (t2?.Height ?? 0) + 11;
        var (vl, vr) = VisibleX();
        var x = Math.Clamp(near.X + near.Width / 2 - w / 2, vl + 4, Math.Max(vl + 4, vr - w - 4));
        var y = near.Y - h - 7;
        if (y < 3) y = Math.Min(Bounds.Height - h - 3, near.Bottom + 7);
        dc.DrawRectangle(B(Palette.Forest, 0.96), null, new Rect(x, y, w, h), 7, 7);
        dc.DrawText(t1, new Point(x + 11, y + 5));
        if (t2 is not null) dc.DrawText(t2, new Point(x + 11, y + 5 + t1.Height));
    }

    private static Rect? DraftRect(Scene sc, DateTime start, int minutes, int practitionerId)
    {
        var day = sc.Days.FirstOrDefault(d => d.Date == start.Date);
        if (day is null || day.R.Width < 2) return null;
        for (var i = 0; i < sc.Practitioners.Count && i < day.LaneW.Length; i++)
        {
            if (sc.Practitioners[i].Id != practitionerId) continue;
            if (day.LaneW[i] < 6) return null;
            var m = Math.Clamp(CalendarMath.MinuteOfDay(start), OpenMin, CloseMin);
            return new Rect(day.LaneX[i] + 1.5, sc.Y(m) + 1, day.LaneW[i] - 3, Math.Max(9, minutes * sc.Ppm - 2));
        }
        return null;
    }

    // ------------- Hit testing -------------

    private BlockGeo? HitBlock(Scene sc, Point p)
    {
        if (!sc.IsTime) return null;
        if (Selected is { } sel && sc.Blocks.TryGetValue(sel.Id, out var sg) && sg.Alpha > 0.5 && sg.R.Inflate(new Thickness(1, 1, 1, 7)).Contains(p))
            return sg;
        BlockGeo? best = null;
        foreach (var g in sc.Blocks.Values)
        {
            if (g.Alpha < 0.5 || g.R.Width < 3) continue;
            if (g.R.Inflate(0.8).Contains(p)) best = g;
        }
        return best;
    }

    private static bool InResizeZone(BlockGeo g, Point p, bool touch)
    {
        var zone = touch ? 16 : Math.Min(7, g.R.Height * 0.3);
        return p.Y >= g.R.Bottom - zone;
    }

    private static (DayGeo day, int lane)? HitLane(Scene sc, Point p, bool clamp)
    {
        DayGeo? day = null;
        var bestDist = double.MaxValue;
        foreach (var d in sc.Days)
        {
            if (d.R.Width < 2) continue;
            var dist = p.X < d.R.X ? d.R.X - p.X : p.X > d.R.Right ? p.X - d.R.Right : 0;
            if (dist < bestDist) { bestDist = dist; day = d; }
        }
        if (day is null || (!clamp && bestDist > 0)) return null;
        var lane = -1;
        bestDist = double.MaxValue;
        for (var i = 0; i < day.LaneW.Length; i++)
        {
            if (day.LaneW[i] < 2) continue;
            var l = day.LaneX[i];
            var r = l + day.LaneW[i];
            var dist = p.X < l ? l - p.X : p.X > r ? p.X - r : 0;
            if (dist < bestDist) { bestDist = dist; lane = i; }
        }
        return lane < 0 ? null : (day, lane);
    }

    private static DayGeo? HitCell(Scene sc, Point p) =>
        sc.Span == CalendarSpan.Month ? sc.Days.FirstOrDefault(d => !d.Weekend && d.R.Contains(p)) : null;

    // ------------- Pointer -------------

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (State is null || _scene is not { } sc) return;
        var point = e.GetCurrentPoint(this);
        var touch = e.Pointer.Type == PointerType.Touch;
        if (!touch && !point.Properties.IsLeftButtonPressed) return;
        var p = point.Position;
        Focus(NavigationMethod.Pointer);
        _keyboardFocus = false;
        _press = new Press { Point = p, Touch = touch };
        _hover = null;

        if (sc.IsTime && HitBlock(sc, p) is { } g)
        {
            _press.Block = g.A;
            var already = ReferenceEquals(Selected, g.A);
            if (touch && !already)
            {
                // A first tap selects; the gesture stays free to scroll the page.
                _press.SelectOnTap = true;
            }
            else
            {
                if (!already) SetCurrentValue(SelectedProperty, g.A);
                _drag = new DragOp
                {
                    A = g.A, Pointer = e.Pointer, Touch = touch, Origin = p, Resize = InResizeZone(g, p, touch),
                    GrabMinutes = (p.Y - g.R.Y + 1) / sc.Ppm, Start = g.A.Start, Minutes = g.A.Minutes, PractitionerId = g.A.PractitionerId, Ghost = g.R
                };
                e.Pointer.Capture(this);
                if (touch) e.PreventGestureRecognition();
                e.Handled = true;
                if (!touch && e.ClickCount == 2)
                {
                    _drag = null;
                    e.Pointer.Capture(null);
                    OpenRequested?.Invoke(g.A);
                }
            }
        }
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (State is null || _scene is not { } sc) return;
        var p = e.GetPosition(this);

        if (_drag is { } d)
        {
            if (!d.Active)
            {
                var dx = p.X - d.Origin.X;
                var dy = p.Y - d.Origin.Y;
                if (dx * dx + dy * dy < (d.Touch ? 36 : 16)) return;
                d.Active = true;
                _from = null;
                Cursor = d.Resize ? ResizeCursor : DragCursor;
            }
            UpdateDrag(sc, d, p);
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (e.Pointer.Type == PointerType.Touch) return;
        if (sc.IsTime)
        {
            var g = HitBlock(sc, p);
            var hit = g?.A;
            Cursor = g is null ? Cursor.Default : InResizeZone(g, p, false) ? ResizeCursor : HandCursor;
            if (ReferenceEquals(hit, _hover)) return;
            _hover = hit;
        }
        else
        {
            var cell = HitCell(sc, p)?.Date;
            Cursor = cell is null ? Cursor.Default : HandCursor;
            if (cell == _hoverDay) return;
            _hoverDay = cell;
        }
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hover is null && _hoverDay is null) return;
        _hover = null;
        _hoverDay = null;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var press = _press;
        _press = null;
        if (State is not { } s || _scene is not { } sc) return;
        var p = e.GetPosition(this);

        if (_drag is { } d)
        {
            _drag = null;
            e.Pointer.Capture(null);
            Cursor = Cursor.Default;
            if (d.Active) Commit(s, sc, d);
            // A second tap on the selected appointment, without dragging it, opens its details.
            else if (d.Touch) OpenRequested?.Invoke(d.A);
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (press is null) return;
        var moved = Math.Abs(p.X - press.Point.X) + Math.Abs(p.Y - press.Point.Y);
        if (moved > (press.Touch ? 12 : 5)) return;

        if (sc.Span == CalendarSpan.Month)
        {
            if (HitCell(sc, p) is { } cell) OpenDay(cell.Date);
            return;
        }
        if (press.SelectOnTap && press.Block is { } tapped)
        {
            SetCurrentValue(SelectedProperty, tapped);
            return;
        }
        if (press.Block is not null) return;
        if (p.Y < sc.Top || p.Y > sc.Bottom || p.X < sc.AxisW) return;
        if (HitLane(sc, p, false) is not { } lane) return;
        var minute = (int)Math.Floor(((p.Y - sc.Top) / sc.Ppm + OpenMin) / CalendarMath.Snap) * CalendarMath.Snap;
        minute = Math.Clamp(minute, OpenMin, CloseMin - CalendarMath.Snap);
        if (Selected is not null) SetCurrentValue(SelectedProperty, null);
        SlotPicked?.Invoke(lane.day.Date.AddMinutes(minute), sc.Practitioners[lane.lane].Id);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _press = null;
        if (_drag is null) return;
        _drag = null;
        Cursor = Cursor.Default;
        InvalidateVisual();
    }

    private void UpdateDrag(Scene sc, DragOp d, Point p)
    {
        var s = State!;
        if (!sc.Blocks.TryGetValue(d.A.Id, out var g)) return;
        if (d.Resize)
        {
            var startMin = CalendarMath.MinuteOfDay(d.A.Start);
            var len = CalendarMath.SnapMinutes((p.Y - sc.Top) / sc.Ppm + OpenMin - startMin);
            len = Math.Clamp(len, CalendarMath.Snap, Math.Max(CalendarMath.Snap, Math.Min(240, CloseMin - startMin)));
            d.Minutes = len;
            d.Start = d.A.Start;
            d.PractitionerId = d.A.PractitionerId;
            d.Ghost = new Rect(g.R.X, g.R.Y, g.R.Width, Math.Max(9, len * sc.Ppm - 2));
        }
        else
        {
            if (HitLane(sc, p, true) is not { } lane) return;
            var minute = CalendarMath.SnapMinutes((p.Y - sc.Top) / sc.Ppm + OpenMin - d.GrabMinutes);
            minute = Math.Clamp(minute, OpenMin, Math.Max(OpenMin, CloseMin - d.A.Minutes));
            d.Start = lane.day.Date.AddMinutes(minute);
            d.PractitionerId = sc.Practitioners[lane.lane].Id;
            d.Minutes = d.A.Minutes;
            d.Ghost = new Rect(lane.day.LaneX[lane.lane] + 1.5, sc.Y(minute) + 1, Math.Max(4, lane.day.LaneW[lane.lane] - 3), Math.Max(9, d.A.Minutes * sc.Ppm - 2));
        }
        var end = d.Start.AddMinutes(d.Minutes);
        d.Clash = s.AppointmentsOn(d.Start, d.PractitionerId)
            .Any(o => !ReferenceEquals(o, d.A) && o.Status != AppointmentStatus.Cancelled && o.Start < end && o.End > d.Start);
    }

    private static void Commit(AppState s, Scene sc, DragOp d)
    {
        // Start the settling animation from where the ghost was dropped.
        if (sc.Blocks.TryGetValue(d.A.Id, out var g)) g.R = d.Ghost;
        if (d.Resize)
        {
            if (d.Minutes != d.A.Minutes) s.ResizeAppointment(d.A, d.Minutes);
        }
        else if (d.Start != d.A.Start || d.PractitionerId != d.A.PractitionerId)
            s.MoveAppointment(d.A, d.Start, d.PractitionerId);
    }

    private void OpenDay(DateTime date)
    {
        SetCurrentValue(AnchorProperty, CalendarMath.WorkingDay(date));
        SetCurrentValue(ViewProperty, CalendarSpan.Day);
    }

    // ------------- Keyboard -------------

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
        if (State is not { } s || _scene is not { } sc) return;
        var mods = e.KeyModifiers;
        var nudge = (mods & (KeyModifiers.Alt | KeyModifiers.Shift)) != 0;
        var plain = (mods & (KeyModifiers.Control | KeyModifiers.Meta | KeyModifiers.Alt)) == 0;
        var handled = true;
        switch (e.Key)
        {
            case Key.Escape:
                if (_drag is { } dragging)
                {
                    _drag = null;
                    _press = null;
                    dragging.Pointer?.Capture(null);
                    Cursor = Cursor.Default;
                }
                else if (Selected is not null) SetCurrentValue(SelectedProperty, null);
                else handled = false;
                break;
            case Key.D when plain:
                SetCurrentValue(ViewProperty, CalendarSpan.Day);
                break;
            case Key.W when plain:
                SetCurrentValue(ViewProperty, CalendarSpan.Week);
                break;
            case Key.M when plain:
                SetCurrentValue(ViewProperty, CalendarSpan.Month);
                break;
            case Key.PageUp:
                SetCurrentValue(AnchorProperty, CalendarMath.Step(View, Anchor, -1));
                break;
            case Key.PageDown:
                SetCurrentValue(AnchorProperty, CalendarMath.Step(View, Anchor, 1));
                break;
            case Key.Home:
                SetCurrentValue(AnchorProperty, CalendarMath.WorkingDay(s.Today));
                break;
            case Key.Left:
            case Key.Right:
            case Key.Up:
            case Key.Down:
            {
                var dx = e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : 0;
                var dy = e.Key == Key.Up ? -1 : e.Key == Key.Down ? 1 : 0;
                if (sc.Span == CalendarSpan.Month) MoveCursor(dx, dy);
                else if (nudge && Selected is { } a) Nudge(s, sc, a, dx, dy);
                else MoveSelection(sc, dx, dy);
                break;
            }
            case Key.Enter:
            case Key.Space:
                if (sc.Span == CalendarSpan.Month) OpenDay(_cursorDay);
                else if (Selected is { } open) OpenRequested?.Invoke(open);
                else MoveSelection(sc, 0, 1);
                break;
            case Key.Delete:
            case Key.Back:
                if (Selected is { } gone && sc.IsTime) s.SetAppointmentStatus(gone, AppointmentStatus.Cancelled);
                else handled = false;
                break;
            case Key.Add:
            case Key.OemPlus:
                if (Selected is { } longer && sc.IsTime) Lengthen(s, longer, CalendarMath.Snap);
                else handled = false;
                break;
            case Key.Subtract:
            case Key.OemMinus:
                if (Selected is { } shorter && sc.IsTime) Lengthen(s, shorter, -CalendarMath.Snap);
                else handled = false;
                break;
            default:
                handled = false;
                break;
        }
        if (!handled) return;
        e.Handled = true;
        _keyboardFocus = true;
        InvalidateVisual();
    }

    private static void Lengthen(AppState s, Appointment a, int by)
    {
        var room = CloseMin - CalendarMath.MinuteOfDay(a.Start);
        var minutes = Math.Clamp(a.Minutes + by, CalendarMath.Snap, Math.Max(CalendarMath.Snap, Math.Min(240, room)));
        if (minutes != a.Minutes) s.ResizeAppointment(a, minutes);
    }

    private void MoveCursor(int dx, int dy)
    {
        var day = _cursorDay == default ? Anchor : _cursorDay;
        if (dx != 0) day = CalendarMath.WorkingDay(day.AddDays(dx), dx);
        if (dy != 0) day = day.AddDays(7 * dy);
        _cursorDay = day;
        if (day.Month != Anchor.Month || day.Year != Anchor.Year)
        {
            SetCurrentValue(AnchorProperty, day);
            _cursorDay = day;
        }
    }

    private void Choose(Scene sc, BlockGeo g)
    {
        SetCurrentValue(SelectedProperty, g.A);
        _bringing = true;
        this.BringIntoView(g.R.Inflate(new Thickness(sc.AxisW + 16, 24, 24, 24)));
        _bringing = false;
    }

    private void MoveSelection(Scene sc, int dx, int dy)
    {
        var shown = sc.Blocks.Values.Where(g => g.Alpha > 0.5 && g.R.Width > 3).ToList();
        if (shown.Count == 0) return;
        BlockGeo? cur = null;
        if (Selected is { } a && sc.Blocks.TryGetValue(a.Id, out var found) && found.Alpha > 0.5) cur = found;
        if (cur is null)
        {
            var now = DateTime.Now;
            var ordered = shown.OrderBy(g => g.A.Start.Date).ThenBy(g => g.A.Start).ThenBy(g => g.Lane).ToList();
            Choose(sc, ordered.FirstOrDefault(g => g.A.End >= now) ?? ordered[0]);
            return;
        }
        if (dy != 0)
        {
            var lane = shown.Where(g => g.Day == cur.Day && g.Lane == cur.Lane).OrderBy(g => g.A.Start).ThenBy(g => g.A.Id).ToList();
            var i = lane.IndexOf(cur) + dy;
            if (i >= 0 && i < lane.Count) Choose(sc, lane[i]);
            return;
        }
        var n = sc.Practitioners.Count;
        int day = cur.Day, col = cur.Lane;
        for (var guard = 0; guard < 5 * n; guard++)
        {
            col += dx;
            if (col < 0) { day--; col = n - 1; }
            else if (col >= n) { day++; col = 0; }
            if (day < 0 || day >= sc.Days.Count || sc.Days[day].R.Width < 2) return;
            var here = shown.Where(g => g.Day == day && g.Lane == col).ToList();
            if (here.Count == 0) continue;
            var at = cur.A.Start.TimeOfDay;
            Choose(sc, here.OrderBy(g => Math.Abs((g.A.Start.TimeOfDay - at).TotalMinutes)).First());
            return;
        }
    }

    private static void Nudge(AppState s, Scene sc, Appointment a, int dx, int dy)
    {
        if (!sc.Blocks.TryGetValue(a.Id, out var g)) return;
        if (dy != 0)
        {
            var start = CalendarMath.ClampStart(a.Start.AddMinutes(CalendarMath.Snap * dy), a.Minutes);
            if (start.Date == a.Start.Date && start != a.Start) s.MoveAppointment(a, start, a.PractitionerId);
            return;
        }
        var n = sc.Practitioners.Count;
        int day = g.Day, col = g.Lane;
        for (var guard = 0; guard < 5 * n; guard++)
        {
            col += dx;
            if (col < 0) { day--; col = n - 1; }
            else if (col >= n) { day++; col = 0; }
            if (day < 0 || day >= sc.Days.Count || sc.Days[day].R.Width < 2) return;
            if (sc.Days[day].LaneW[col] < 2) continue;
            s.MoveAppointment(a, sc.Days[day].Date + a.Start.TimeOfDay, sc.Practitioners[col].Id);
            return;
        }
    }
}
