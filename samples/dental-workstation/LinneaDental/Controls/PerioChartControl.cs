using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using LinneaDental.Drawing;
using LinneaDental.Models;
using LinneaDental.Services;

namespace LinneaDental.Controls;

/// <summary>
/// The periodontal chart. Both arches are drawn from the side with their roots, sitting in gum tissue
/// whose margin follows the recorded recession and whose pocket base lies the probing depth below it,
/// to scale. Around the teeth stand the measurement markers: three per aspect, buccal on the outer side
/// of each arch and palatal or lingual on the inner side. A marker's length and colour give the probing
/// depth and a red-brown dot at its foot means bleeding on probing.
///
/// Pointer and touch: press a marker to select its site, drag it away from the tooth to deepen it.
/// Keyboard: Left/Right move between sites, Up/Down or + and - change the depth, 1 to 9 set it,
/// Shift+Up/Down change the recession, B toggles bleeding, A swaps aspect, Tab goes to the next tooth,
/// Escape lets go of the site. With <see cref="Compare"/> on, a draggable divider wipes between the
/// <see cref="Earlier"/> record on its left and the <see cref="Later"/> record, which is the one edited.
/// </summary>
public sealed class PerioChartControl : Control
{
    public static readonly StyledProperty<AppState?> StateProperty =
        AvaloniaProperty.Register<PerioChartControl, AppState?>(nameof(State));

    public static readonly StyledProperty<Exam?> EarlierProperty =
        AvaloniaProperty.Register<PerioChartControl, Exam?>(nameof(Earlier));

    public static readonly StyledProperty<Exam?> LaterProperty =
        AvaloniaProperty.Register<PerioChartControl, Exam?>(nameof(Later));

    public static readonly StyledProperty<bool> CompareProperty =
        AvaloniaProperty.Register<PerioChartControl, bool>(nameof(Compare));

    public static readonly StyledProperty<double> SplitProperty =
        AvaloniaProperty.Register<PerioChartControl, double>(nameof(Split), 0.5, defaultBindingMode: BindingMode.TwoWay,
            coerce: (_, v) => double.IsNaN(v) ? 0.5 : Math.Clamp(v, 0, 1));

    public static readonly StyledProperty<int> AspectProperty =
        AvaloniaProperty.Register<PerioChartControl, int>(nameof(Aspect), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<int> RegionProperty =
        AvaloniaProperty.Register<PerioChartControl, int>(nameof(Region), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<bool> HalvesOnlyProperty =
        AvaloniaProperty.Register<PerioChartControl, bool>(nameof(HalvesOnly));

    public static readonly StyledProperty<int> SelectedKeyProperty =
        AvaloniaProperty.Register<PerioChartControl, int>(nameof(SelectedKey), defaultBindingMode: BindingMode.TwoWay);

    // Millimetres of tooth the layout makes room for, and fixed pixel allowances.
    private const double CrownMm = 10.8;
    private const double RootMm = 16.5;
    private const double ToothMm = CrownMm + RootMm;
    private const double CellPadMm = 6;
    private const double HeaderH = 28;
    private const double BandH = 42;
    private const double ZonePad = 4;
    private const double BleedZone = 8;
    private const double Gutter = 18;
    private const double RidgeMm = 2.2;

    private static ImmutableSolidColorBrush Solid(Color c, double opacity = 1) => new(c, opacity);

    private static readonly IBrush GumUpperBrush = GumBrush(true);
    private static readonly IBrush GumLowerBrush = GumBrush(false);
    private static readonly IBrush PocketBrush = Palette.Brush(Palette.Mix(Palette.GumShade, Palette.Forest, 0.22), 0.42);
    private static readonly IPen MarginPen = new ImmutablePen(Solid(Palette.Mix(Palette.GumShade, Palette.Forest, 0.16)), 1.3, null, PenLineCap.Round, PenLineJoin.Round);
    private static readonly IPen MarginLightPen = new ImmutablePen(Solid(Palette.GumLight, 0.9), 2.4, null, PenLineCap.Round, PenLineJoin.Round);
    private static readonly IPen BasePen = new ImmutablePen(Solid(Palette.Mix(Palette.GumShade, Palette.Forest, 0.5), 0.85), 1, new ImmutableDashStyle(new[] { 2.5, 2.5 }, 0), PenLineCap.Round, PenLineJoin.Round);
    private static readonly IBrush BleedBrush = Palette.Brush(PerioEditing.BleedingColour);
    private static readonly IBrush SelectedColumnBrush = Palette.Brush(Palette.CopperPale, 0.5);
    private static readonly IBrush SelectedSiteBrush = Palette.Brush(Palette.CopperPale, 0.95);
    private static readonly IPen HairlinePen = new ImmutablePen(Solid(Palette.Divider), 1);
    private static readonly IPen FootPen = new ImmutablePen(Solid(Palette.Divider), 1.2, null, PenLineCap.Round);

    private readonly FrameAnimator _animator;
    private readonly PerioDividerThumb _thumb;
    private readonly double[][] _depth = { new double[PerioRecord.Sites], new double[PerioRecord.Sites] };
    private readonly double[][] _rec = { new double[PerioRecord.Sites], new double[PerioRecord.Sites] };
    private readonly Dictionary<int, ToothState[]> _states = new();
    private readonly Dictionary<(string, Typeface, double, Color), FormattedText> _text = new();
    private readonly Dictionary<Color, (IBrush Fill, IPen Stem, IPen Probe)> _depthInk = new();
    private readonly List<Point> _marginPts = new(80);
    private readonly List<Point> _basePts = new(80);
    private readonly List<(double X, double Margin, double Base, int Depth)> _probes = new(48);

    private AppState? _subscribed;
    private bool _snap = true;
    private bool _rendered;
    private int _patientId = -1;
    private double _compareT;
    private double _aspectT;
    private double _ringT = 1;
    private double _viewT = 1;
    private int _view;
    private Layout? _fromLayout;
    private double? _splitTarget;
    private int _hoverKey;
    private bool _hoverDivider;
    private bool _keyboardFocus;
    private int _dragKey;
    private bool _dragMoved;
    private double _dragStartY;
    private int _dragStartDepth;
    private bool _dragDivider;
    private double _dividerGrab;
    private (int Key, int Depth, int Recession, bool Bleeds) _selectedValues;

    static PerioChartControl()
    {
        FocusableProperty.OverrideDefaultValue<PerioChartControl>(true);
    }

    public PerioChartControl()
    {
        _animator = new FrameAnimator(this, Tick);
        ClipToBounds = true;
        // The chart draws its own focus marks, on the selected marker.
        FocusAdorner = null;
        _thumb = new PerioDividerThumb { IsVisible = false };
        _thumb.Dragged += x => SetSplitFromX(x);
        _thumb.Nudged += OnThumbNudged;
        LogicalChildren.Add(_thumb);
        VisualChildren.Add(_thumb);
    }

    /// <summary>The session: the tooth selection is shared with it and edits are reported to it.</summary>
    public AppState? State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    /// <summary>The record shown to the left of the divider while comparing.</summary>
    public Exam? Earlier
    {
        get => GetValue(EarlierProperty);
        set => SetValue(EarlierProperty, value);
    }

    /// <summary>The record on show, and the one that edits are written to.</summary>
    public Exam? Later
    {
        get => GetValue(LaterProperty);
        set => SetValue(LaterProperty, value);
    }

    public bool Compare
    {
        get => GetValue(CompareProperty);
        set => SetValue(CompareProperty, value);
    }

    /// <summary>Divider position across the chart, from 0 (far left) to 1 (far right).</summary>
    public double Split
    {
        get => GetValue(SplitProperty);
        set => SetValue(SplitProperty, value);
    }

    /// <summary>Which side of the teeth the gum tissue is drawn for: 0 buccal, 1 palatal and lingual.</summary>
    public int Aspect
    {
        get => GetValue(AspectProperty);
        set => SetValue(AspectProperty, value);
    }

    /// <summary>0 the whole mouth, 1 the patient's right side, 2 the patient's left side.</summary>
    public int Region
    {
        get => GetValue(RegionProperty);
        set => SetValue(RegionProperty, value);
    }

    /// <summary>Set on narrow layouts, where sixteen teeth across would be too small to use.</summary>
    public bool HalvesOnly
    {
        get => GetValue(HalvesOnlyProperty);
        set => SetValue(HalvesOnlyProperty, value);
    }

    /// <summary>The selected site as a <see cref="PerioEditing.Key"/>, or 0.</summary>
    public int SelectedKey
    {
        get => GetValue(SelectedKeyProperty);
        set => SetValue(SelectedKeyProperty, value);
    }

    private bool Comparing => Compare && PerioEditing.IsComplete(Earlier) && PerioEditing.IsComplete(Later);

    // ───────────────────────────── Lifetime ─────────────────────────────

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StateProperty) Subscribe();
        else if (change.Property == LaterProperty || change.Property == EarlierProperty)
        {
            if (Later is { } l && l.PatientId != _patientId)
            {
                _patientId = l.PatientId;
                _snap = true;
                _states.Clear();
            }
            if (change.Property == EarlierProperty && change.OldValue is null) SnapLayer(0);
            _selectedValues = ReadSelected();
            UpdateThumb();
            _animator.Start();
            InvalidateVisual();
        }
        else if (change.Property == CompareProperty)
        {
            UpdateThumb();
            _animator.Start();
        }
        else if (change.Property == AspectProperty)
        {
            _animator.Start();
        }
        else if (change.Property == SelectedKeyProperty)
        {
            _selectedValues = ReadSelected();
            // The selected site is shown in the record that is being edited.
            RevealSelected();
            _ringT = 0;
            _animator.Start();
            InvalidateVisual();
        }
        else if (change.Property == SplitProperty)
        {
            InvalidateArrange();
            InvalidateVisual();
        }
        else if (change.Property == RegionProperty || change.Property == HalvesOnlyProperty)
        {
            UpdateView();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Subscribe();
        _snap = true;
        _rendered = false;
        _compareT = Comparing ? 1 : 0;
        _aspectT = Aspect == 0 ? 0 : 1;
        _viewT = 1;
        _ringT = 1;
        UpdateThumb();
        UpdateView();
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
        _states.Clear();
        InvalidateVisual();
    }

    private void OnStateChanged(Change what)
    {
        if ((what & (Change.Chart | Change.Patient | Change.Data)) != 0) _states.Clear();
        if ((what & (Change.Patient | Change.Data)) != 0) _snap = true;
        if ((what & Change.Selection) != 0 && _view != 0 && State?.PrimaryTooth is { } tooth)
            SetCurrentValue(RegionProperty, Teeth.IsPatientRight(tooth) ? 1 : 2);
        // An edit to a site that the earlier record is covering: the divider steps aside to show it.
        if ((what & Change.Perio) != 0)
        {
            var before = _selectedValues;
            _selectedValues = ReadSelected();
            if (before.Key == _selectedValues.Key && before != _selectedValues) RevealSelected();
        }
        _animator.Start();
        InvalidateVisual();
    }

    private (int, int, int, bool) ReadSelected()
    {
        var key = SelectedKey;
        if (Later is not { } later || !PerioEditing.IsComplete(later) || !PerioEditing.IsKey(key)) return (0, 0, 0, false);
        var (fdi, site) = (PerioEditing.ToothOf(key), PerioEditing.SiteOf(key));
        return (key, later.Perio.Depth(fdi, site), later.Perio.Recede(fdi, site), later.Perio.Bleeds(fdi, site));
    }

    private void UpdateThumb()
    {
        _thumb.IsVisible = Comparing;
        InvalidateArrange();
    }

    private void UpdateView()
    {
        var region = Math.Clamp(Region, 0, 2);
        if (HalvesOnly && region == 0)
        {
            // Sixteen teeth do not fit: show the side that holds the selected tooth.
            SetCurrentValue(RegionProperty, State?.PrimaryTooth is { } t && !Teeth.IsPatientRight(t) ? 2 : 1);
            return;
        }
        if (region == _view) return;
        if (_rendered && Bounds.Width > 0)
        {
            _fromLayout = CurrentLayout(Bounds.Size);
            _viewT = 0;
        }
        _view = region;
        _animator.Start();
        InvalidateMeasure();
        InvalidateVisual();
    }

    private bool Tick(double dt)
    {
        var more = ApproachValues(dt);
        var arrange = false;

        var compareTarget = Comparing ? 1.0 : 0.0;
        if (Math.Abs(_compareT - compareTarget) > 0.0005)
        {
            _compareT = Ease.Approach(_compareT, compareTarget, dt, 0.42);
            more = arrange = true;
        }
        var aspectTarget = Aspect == 0 ? 0.0 : 1.0;
        if (Math.Abs(_aspectT - aspectTarget) > 0.0005)
        {
            _aspectT = Ease.Approach(_aspectT, aspectTarget, dt, 0.32);
            more = true;
        }
        if (_viewT < 1)
        {
            _viewT = Math.Min(1, _viewT + dt / 0.5);
            if (_viewT >= 1) _fromLayout = null;
            more = arrange = true;
        }
        if (_ringT < 1)
        {
            _ringT = Math.Min(1, _ringT + dt / 0.42);
            more = true;
        }
        if (_splitTarget is { } target)
        {
            var next = Split + (target - Split) * (1 - Math.Exp(-dt / 0.09));
            if (Math.Abs(target - next) < 0.003)
            {
                next = target;
                _splitTarget = null;
            }
            else more = true;
            SetCurrentValue(SplitProperty, next);
        }
        _thumb.Opacity = Ease.OutCubic(_compareT);
        if (arrange) InvalidateArrange();
        InvalidateVisual();
        return more;
    }

    private bool ApproachValues(double dt)
    {
        var more = false;
        var f = 1 - Math.Exp(-dt / 0.085);
        for (var layer = 0; layer < 2; layer++)
        {
            var exam = layer == 0 ? Earlier : Later;
            if (!PerioEditing.IsComplete(exam)) continue;
            var p = exam!.Perio;
            var d = _depth[layer];
            var r = _rec[layer];
            for (var i = 0; i < PerioRecord.Sites; i++)
            {
                double td = p.Depths[i] - '0', tr = p.Recession[i] - '0';
                if (d[i] != td)
                {
                    d[i] += (td - d[i]) * f;
                    if (Math.Abs(td - d[i]) < 0.02) d[i] = td;
                    else more = true;
                }
                if (r[i] != tr)
                {
                    r[i] += (tr - r[i]) * f;
                    if (Math.Abs(tr - r[i]) < 0.02) r[i] = tr;
                    else more = true;
                }
            }
        }
        return more;
    }

    private void SnapLayer(int layer)
    {
        var exam = layer == 0 ? Earlier : Later;
        if (!PerioEditing.IsComplete(exam)) return;
        for (var i = 0; i < PerioRecord.Sites; i++)
        {
            _depth[layer][i] = exam!.Perio.Depths[i] - '0';
            _rec[layer][i] = exam.Perio.Recession[i] - '0';
        }
    }

    private ToothState[] StatesFor(AppState state, Exam exam)
    {
        if (_states.TryGetValue(exam.Id, out var s)) return s;
        s = new ToothState[Teeth.All.Length];
        for (var i = 0; i < s.Length; i++) s[i] = state.StateOf(exam.PatientId, Teeth.All[i], exam.Date);
        _states[exam.Id] = s;
        return s;
    }

    // ───────────────────────────── Layout ─────────────────────────────

    private sealed class Layout
    {
        public double S, K, Strip, TipR, Digit;
        public double UpperOuter, UpperCej, UpperInner, BandTop, BandBottom, LowerInner, LowerCej, LowerOuter;
        public double DividerLeft, DividerRight;
        public readonly double[] Cx = new double[32];
        public readonly double[] Half = new double[32];

        public static Layout Lerp(Layout a, Layout b, double t)
        {
            static double L(double x, double y, double t) => x + (y - x) * t;
            var l = new Layout
            {
                S = L(a.S, b.S, t), K = L(a.K, b.K, t), Strip = L(a.Strip, b.Strip, t), TipR = L(a.TipR, b.TipR, t), Digit = L(a.Digit, b.Digit, t),
                UpperOuter = L(a.UpperOuter, b.UpperOuter, t), UpperCej = L(a.UpperCej, b.UpperCej, t), UpperInner = L(a.UpperInner, b.UpperInner, t),
                BandTop = L(a.BandTop, b.BandTop, t), BandBottom = L(a.BandBottom, b.BandBottom, t),
                LowerInner = L(a.LowerInner, b.LowerInner, t), LowerCej = L(a.LowerCej, b.LowerCej, t), LowerOuter = L(a.LowerOuter, b.LowerOuter, t),
                DividerLeft = L(a.DividerLeft, b.DividerLeft, t), DividerRight = L(a.DividerRight, b.DividerRight, t)
            };
            for (var i = 0; i < 32; i++)
            {
                l.Cx[i] = L(a.Cx[i], b.Cx[i], t);
                l.Half[i] = L(a.Half[i], b.Half[i], t);
            }
            return l;
        }
    }

    private static double HalfSum(int[] arch)
    {
        double sum = 0;
        for (var i = 0; i < 8; i++) sum += ToothArt.Dimensions(arch[i]).Width + CellPadMm;
        return sum;
    }

    /// <summary>The largest tooth scale (pixels per millimetre) at which every tooth still fits its cell.</summary>
    private static double WidthScale(double availW, int view, out double unitUpper, out double unitLower)
    {
        var halves = view == 0 ? 2 : 1;
        unitUpper = availW / (halves * HalfSum(Teeth.Upper));
        unitLower = availW / (halves * HalfSum(Teeth.Lower));
        var s = double.MaxValue;
        foreach (var fdi in Teeth.All)
        {
            var w = ToothArt.Dimensions(fdi).Width;
            s = Math.Min(s, ((w + CellPadMm) * (Teeth.IsUpper(fdi) ? unitUpper : unitLower) - 3) / w);
        }
        return s;
    }

    private static double IdealHeight(double width, int view)
    {
        var s = Math.Clamp(WidthScale(Math.Max(120, width) - Gutter - 6, view, out _, out _), 1.2, 5.4);
        return HeaderH + BandH + 4 + 2 * (ToothMm * s + 2 * ZonePad + 2 * 58);
    }

    private static Layout Compute(Size size, int view)
    {
        var l = new Layout();
        var w = Math.Max(120, size.Width);
        var h = Math.Max(240, size.Height);
        var availW = w - Gutter - 6;
        var sW = WidthScale(availW, view, out var unitUpper, out var unitLower);

        var perArch = (h - HeaderH - BandH - 4) / 2;
        var strip = Math.Clamp(perArch * 0.24, 46, 66);
        var sH = (perArch - 2 * strip - 2 * ZonePad) / ToothMm;
        var s = Math.Clamp(Math.Min(sH, sW), 1.2, 7.0);
        unitUpper = Math.Min(unitUpper, s * 1.35);
        unitLower = Math.Min(unitLower, s * 1.35);
        var toothH = ToothMm * s + 2 * ZonePad;
        strip = Math.Clamp((perArch - toothH) / 2, 34, 70);
        var top = HeaderH + Math.Max(0, (h - HeaderH - 4 - BandH - 2 * (toothH + 2 * strip)) / 2);

        l.S = s;
        l.Strip = strip;
        l.UpperOuter = top + strip;
        l.UpperCej = l.UpperOuter + ZonePad + RootMm * s;
        l.UpperInner = l.UpperOuter + toothH;
        l.BandTop = l.UpperInner + strip;
        l.BandBottom = l.BandTop + BandH;
        l.LowerInner = l.BandBottom + strip;
        l.LowerCej = l.LowerInner + ZonePad + CrownMm * s;
        l.LowerOuter = l.LowerInner + toothH;
        l.DividerLeft = Gutter - 2;
        l.DividerRight = w - 5;

        var centre = Gutter + availW / 2;
        var minHalf = double.MaxValue;
        Place(Teeth.Upper, unitUpper);
        Place(Teeth.Lower, unitLower);
        var pitch = minHalf * 0.6;
        l.Digit = Math.Clamp(pitch * 0.84, 8, 10.5);
        l.TipR = Math.Clamp(pitch * 0.27, 2.3, 3.4);
        l.K = Math.Max(1.2, (strip - BleedZone - l.TipR - 3 - l.Digit * 1.2) / 8.5);
        return l;

        void Place(int[] arch, double unit)
        {
            var halfW = HalfSum(arch) * unit;
            var x = view switch { 0 => centre - halfW, 1 => centre - halfW / 2, _ => centre - halfW * 1.5 };
            foreach (var fdi in arch)
            {
                var cell = (ToothArt.Dimensions(fdi).Width + CellPadMm) * unit;
                var i = Teeth.Index(fdi);
                l.Cx[i] = x + cell / 2;
                l.Half[i] = cell / 2;
                minHalf = Math.Min(minHalf, cell / 2);
                x += cell;
            }
        }
    }

    private Layout CurrentLayout(Size size)
    {
        var target = Compute(size, _view);
        return _fromLayout is not null && _viewT < 1 ? Layout.Lerp(_fromLayout, target, Ease.InOutCubic(_viewT)) : target;
    }

    private double DividerX(Layout l)
    {
        var x = l.DividerLeft + (l.DividerRight - l.DividerLeft) * Split;
        var off = l.DividerLeft - PerioDividerThumb.Extent;
        return off + (x - off) * Ease.InOutCubic(_compareT);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _thumb.Measure(new Size(PerioDividerThumb.Extent, PerioDividerThumb.Extent));
        var width = double.IsInfinity(availableSize.Width) ? 640 : availableSize.Width;
        // Given unlimited height (a stacked, scrolling page) the chart asks for what its width calls for.
        return new Size(0, double.IsInfinity(availableSize.Height) ? IdealHeight(width, _view) : 0);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var l = CurrentLayout(finalSize);
        var x = DividerX(l);
        var e = PerioDividerThumb.Extent;
        _thumb.Arrange(new Rect(x - e / 2, (l.BandTop + l.BandBottom) / 2 - e / 2, e, e));
        return finalSize;
    }

    /// <summary>Where a marker stands: its x, the y of its foot, and the direction (-1 up, +1 down) in which it grows.</summary>
    private static (double X, double Foot, double Dir) PinFrame(Layout l, int fdi, int site)
    {
        var i = Teeth.Index(fdi);
        var upper = Teeth.IsUpper(fdi);
        var outer = site < 3;
        var x = l.Cx[i] + (PerioEditing.VisualPosition(fdi, site % 3) - 1) * l.Half[i] * 0.6;
        var foot = upper ? (outer ? l.UpperOuter : l.UpperInner) : (outer ? l.LowerOuter : l.LowerInner);
        return (x, foot, upper == outer ? -1 : 1);
    }

    private double ShownDepth(int layer, int tooth, int index) =>
        _depth[layer][tooth * 6 + index] + (_depth[layer][tooth * 6 + index + 3] - _depth[layer][tooth * 6 + index]) * _aspectT;

    private double ShownRecession(int layer, int tooth, int index) =>
        _rec[layer][tooth * 6 + index] + (_rec[layer][tooth * 6 + index + 3] - _rec[layer][tooth * 6 + index]) * _aspectT;

    /// <summary>Gum margin and pocket base at one site of the aspect on show, in millimetres apical to the cervical line.</summary>
    private (double Margin, double Base) GumAt(int layer, int fdi, int index)
    {
        var i = Teeth.Index(fdi);
        var margin = (index == 1 ? -0.5 : -1.3) + ShownRecession(layer, i, index);
        var pocket = Math.Min(margin + ShownDepth(layer, i, index), ToothArt.Dimensions(fdi).RootLength - 0.8);
        return (margin, Math.Max(margin, pocket));
    }

    // ───────────────────────────── Rendering ─────────────────────────────

    public override void Render(DrawingContext dc)
    {
        base.Render(dc);
        var state = State;
        var size = Bounds.Size;
        if (state is null || size.Width < 40 || size.Height < 40) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(size));

        var later = Later;
        if (later is null || !PerioEditing.IsComplete(later))
        {
            Palette.DrawCentred(dc, "No periodontal record has been taken for this patient.", Palette.SerifItalic, 15, Palette.MutedBrush,
                new Point(size.Width / 2, size.Height / 2));
            return;
        }
        if (_snap)
        {
            SnapLayer(0);
            SnapLayer(1);
            _snap = false;
        }
        _rendered = true;

        var l = CurrentLayout(size);
        var comparing = _compareT > 0.001 && PerioEditing.IsComplete(Earlier);
        var divX = comparing ? DividerX(l) : -1000;
        var selected = PerioEditing.IsKey(SelectedKey) && PerioEditing.IsPresent(state, later, PerioEditing.ToothOf(SelectedKey)) ? SelectedKey : 0;

        DrawBand(dc, l, state, later);
        DrawSelectionBackdrop(dc, l, state, selected);

        if (comparing && divX > 0.5)
            DrawLayer(dc, l, state, 0, Earlier!, 0, Math.Min(divX, size.Width));
        if (divX < size.Width - 0.5)
            DrawLayer(dc, l, state, 1, later, Math.Max(0, divX), size.Width);

        DrawEdgeFades(dc, size);
        DrawCaptions(dc, l);
        if (_hoverKey != 0 && _hoverKey != selected) DrawHover(dc, l, divX);
        if (selected != 0) DrawSelection(dc, l, selected, divX);
        DrawHeader(dc, l, size, later, comparing ? Earlier : null, divX);
        if (comparing) DrawDivider(dc, l, size, divX);

        if (_keyboardFocus && selected == 0)
            dc.DrawRectangle(null, new Pen(Palette.SageStrongBrush, 1.2, new DashStyle(new[] { 1.0, 2.6 }, 0), PenLineCap.Round),
                new Rect(size).Deflate(1.5), 8, 8);
    }

    private FormattedText Txt(string s, Typeface face, double size, Color colour)
    {
        var key = (s, face, Math.Round(size * 4) / 4, colour);
        if (_text.TryGetValue(key, out var ft)) return ft;
        if (_text.Count > 500) _text.Clear();
        ft = Palette.Text(s, face, key.Item3, new ImmutableSolidColorBrush(colour));
        _text[key] = ft;
        return ft;
    }

    private void Centred(DrawingContext dc, string s, Typeface face, double size, Color colour, Point centre)
    {
        var ft = Txt(s, face, size, colour);
        dc.DrawText(ft, new Point(centre.X - ft.Width / 2, centre.Y - ft.Height / 2));
    }

    private (IBrush Fill, IPen Stem, IPen Probe) Ink(int depth)
    {
        var c = Palette.OfDepth(depth);
        if (_depthInk.TryGetValue(c, out var ink)) return ink;
        var brush = Solid(c);
        ink = (brush, new ImmutablePen(brush, 2.2, null, PenLineCap.Round), new ImmutablePen(Solid(c, 0.95), 1.7, null, PenLineCap.Round));
        _depthInk[c] = ink;
        return ink;
    }

    private static IBrush GumBrush(bool upper) => new LinearGradientBrush
    {
        // The margin end of the tissue is dense; towards the root apices it thins into the paper.
        StartPoint = new RelativePoint(0.5, upper ? 1 : 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.5, upper ? 0 : 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Palette.WithAlpha(Palette.Gum, 0.94), 0),
            new GradientStop(Palette.WithAlpha(Palette.Gum, 0.86), 0.24),
            new GradientStop(Palette.WithAlpha(Palette.GumLight, 0.6), 0.68),
            new GradientStop(Palette.WithAlpha(Palette.GumLight, 0), 1)
        }
    }.ToImmutable();

    /// <summary>The midline band: FDI numbers for both arches either side of a hairline.</summary>
    private void DrawBand(DrawingContext dc, Layout l, AppState state, Exam later)
    {
        var mid = (l.BandTop + l.BandBottom) / 2;
        var left = Math.Min(l.Cx[0] - l.Half[0], l.Cx[16] - l.Half[16]);
        var right = Math.Max(l.Cx[15] + l.Half[15], l.Cx[31] + l.Half[31]);
        dc.DrawLine(HairlinePen, new Point(left, mid), new Point(right, mid));
        var centre = (l.Cx[7] + l.Half[7] + l.Cx[8] - l.Half[8]) / 2;
        dc.DrawLine(HairlinePen, new Point(centre, l.BandTop + 2), new Point(centre, l.BandBottom - 2));
        Centred(dc, "R", Palette.SerifItalic, 13, Palette.Faint, new Point(left - 11, mid));
        Centred(dc, "L", Palette.SerifItalic, 13, Palette.Faint, new Point(right + 11, mid));
        var size = Math.Clamp(l.Half[24] * 0.62, 9, 11.5);
        foreach (var fdi in Teeth.All)
        {
            var i = Teeth.Index(fdi);
            var picked = state.SelectedTeeth.Contains(fdi);
            var present = PerioEditing.IsPresent(state, later, fdi);
            var y = Teeth.IsUpper(fdi) ? l.BandTop + 11 : l.BandBottom - 11;
            Centred(dc, fdi.ToString(), picked ? Palette.SansSemiBold : Palette.Sans, size,
                picked ? Palette.Copper : present ? Palette.Muted : Palette.Faint, new Point(l.Cx[i], y));
        }
    }

    private void DrawSelectionBackdrop(DrawingContext dc, Layout l, AppState state, int selected)
    {
        foreach (var fdi in state.SelectedTeeth)
        {
            var i = Teeth.Index(fdi);
            var upper = Teeth.IsUpper(fdi);
            var top = upper ? l.UpperOuter - l.Strip + 3 : l.BandBottom - 21;
            var bottom = upper ? l.BandTop + 21 : l.LowerOuter + l.Strip - 3;
            dc.DrawRectangle(SelectedColumnBrush, null, new Rect(l.Cx[i] - l.Half[i] + 1, top, l.Half[i] * 2 - 2, bottom - top), 9, 9);
        }
        if (selected == 0) return;
        var (x, foot, dir) = PinFrame(l, PerioEditing.ToothOf(selected), PerioEditing.SiteOf(selected));
        var half = Math.Max(6, l.Half[Teeth.Index(PerioEditing.ToothOf(selected))] * 0.3);
        var y0 = Math.Min(foot + dir * 1.5, foot + dir * (l.Strip - 2));
        var y1 = Math.Max(foot + dir * 1.5, foot + dir * (l.Strip - 2));
        dc.DrawRectangle(SelectedSiteBrush, null, new Rect(x - half, y0, half * 2, y1 - y0), half, half);
    }

    private void DrawLayer(DrawingContext dc, Layout l, AppState state, int layer, Exam exam, double x0, double x1)
    {
        if (x1 - x0 < 0.5) return;
        var states = StatesFor(state, exam);
        using (dc.PushClip(new Rect(x0, 0, x1 - x0, Bounds.Height)))
        {
            DrawArch(dc, l, true, layer, states, x0, x1);
            DrawArch(dc, l, false, layer, states, x0, x1);
        }
        DrawPins(dc, l, layer, exam, states, x0, x1);
    }

    private void DrawArch(DrawingContext dc, Layout l, bool upper, int layer, ToothState[] states, double x0, double x1)
    {
        var arch = upper ? Teeth.Upper : Teeth.Lower;
        var cej = upper ? l.UpperCej : l.LowerCej;
        var ap = upper ? -1.0 : 1.0;
        var s = l.S;
        double Y(double mm) => cej + ap * mm * s;

        // Teeth first: the tissue lies over the necks of the crowns and the roots.
        foreach (var fdi in arch)
        {
            var i = Teeth.Index(fdi);
            if (l.Cx[i] + l.Half[i] < x0 - 30 || l.Cx[i] - l.Half[i] > x1 + 30) continue;
            using (dc.PushTransform(ToothArt.SideMatrix(fdi, new Point(l.Cx[i], cej), s)))
                ToothArt.DrawSide(dc, fdi, states[i], s);
        }

        // The gingival margin and the pocket base as two curves through the three sites of each tooth,
        // with a papilla rising between neighbours.
        _marginPts.Clear();
        _basePts.Clear();
        _probes.Clear();
        Span<double> margin = stackalloc double[3];
        Span<double> pocket = stackalloc double[3];
        double previousMargin = 0, previousBase = 0;
        var previousMissing = true;
        for (var n = 0; n < arch.Length; n++)
        {
            var fdi = arch[n];
            var i = Teeth.Index(fdi);
            var missing = states[i].Missing;
            for (var pos = 0; pos < 3; pos++)
            {
                if (missing)
                {
                    margin[pos] = pocket[pos] = RidgeMm;
                    continue;
                }
                (margin[pos], pocket[pos]) = GumAt(layer, fdi, PerioEditing.VisualPosition(fdi, pos));
            }
            var left = l.Cx[i] - l.Half[i];
            if (n == 0)
            {
                Add(left - 14, margin[0] + 3.2, margin[0] + 3.2);
                Add(left - 3, margin[0] + 0.5, Math.Max(margin[0] + 0.5, pocket[0]));
            }
            else if (previousMissing || missing)
            {
                Add(left, (previousMargin + margin[0]) / 2, (previousBase + pocket[0]) / 2);
            }
            else
            {
                var recession = (previousMargin + margin[0]) / 2 + 1.3;
                var tip = Math.Min(previousMargin, margin[0]) - 1.7 * Math.Clamp(1 - recession / 3.5, 0.2, 1);
                Add(left, tip, Math.Max(tip + 0.4, (previousBase + pocket[0]) / 2));
            }
            var spread = 0.34 * ToothArt.Dimensions(fdi).Width * s;
            for (var pos = 0; pos < 3; pos++)
            {
                var x = l.Cx[i] + (pos - 1) * spread;
                Add(x, margin[pos], pocket[pos]);
                if (!missing)
                {
                    var site = PerioEditing.VisualPosition(fdi, pos) + (_aspectT > 0.5 ? 3 : 0);
                    var exam = layer == 0 ? Earlier : Later;
                    _probes.Add((x, Y(margin[pos]), Y(pocket[pos]), exam!.Perio.Depth(fdi, site)));
                }
            }
            previousMargin = margin[2];
            previousBase = pocket[2];
            previousMissing = missing;
            if (n == arch.Length - 1)
            {
                var right = l.Cx[i] + l.Half[i];
                Add(right + 3, margin[2] + 0.5, Math.Max(margin[2] + 0.5, pocket[2]));
                Add(right + 14, margin[2] + 3.2, margin[2] + 3.2);
            }
        }

        var far = Y(RootMm + 0.6);
        var tissue = new StreamGeometry();
        using (var ctx = tissue.Open())
        {
            ctx.BeginFigure(_marginPts[0], true);
            Spline(ctx, _marginPts, false);
            ctx.LineTo(new Point(_marginPts[^1].X, far), true);
            ctx.LineTo(new Point(_marginPts[0].X, far), true);
            ctx.EndFigure(true);
        }
        dc.DrawGeometry(upper ? GumUpperBrush : GumLowerBrush, null, tissue);

        var band = new StreamGeometry();
        using (var ctx = band.Open())
        {
            ctx.BeginFigure(_marginPts[0], true);
            Spline(ctx, _marginPts, false);
            ctx.LineTo(_basePts[^1], true);
            Spline(ctx, _basePts, true);
            ctx.EndFigure(true);
        }
        dc.DrawGeometry(PocketBrush, null, band);

        var baseLine = new StreamGeometry();
        using (var ctx = baseLine.Open())
        {
            ctx.BeginFigure(_basePts[0], false);
            Spline(ctx, _basePts, false);
            ctx.EndFigure(false);
        }
        dc.DrawGeometry(null, BasePen, baseLine);

        var marginLine = new StreamGeometry();
        using (var ctx = marginLine.Open())
        {
            ctx.BeginFigure(_marginPts[0], false);
            Spline(ctx, _marginPts, false);
            ctx.EndFigure(false);
        }
        using (dc.PushTransform(Matrix.CreateTranslation(0, ap * 1.6)))
            dc.DrawGeometry(null, MarginLightPen, marginLine);
        dc.DrawGeometry(null, MarginPen, marginLine);

        // The probe at each site, from the margin to the base of the pocket.
        foreach (var p in _probes)
        {
            if (p.X < x0 - 2 || p.X > x1 + 2) continue;
            dc.DrawLine(Ink(p.Depth).Probe, new Point(p.X, p.Margin), new Point(p.X, p.Base));
        }

        void Add(double x, double marginMm, double baseMm)
        {
            _marginPts.Add(new Point(x, Y(marginMm)));
            _basePts.Add(new Point(x, Y(baseMm)));
        }
    }

    /// <summary>Appends a Catmull-Rom spline through the points to a figure that already stands at the first (or, reversed, the last) of them.</summary>
    private static void Spline(StreamGeometryContext ctx, List<Point> p, bool reversed)
    {
        var n = p.Count;
        Point At(int k) => p[reversed ? n - 1 - Math.Clamp(k, 0, n - 1) : Math.Clamp(k, 0, n - 1)];
        for (var k = 0; k < n - 1; k++)
        {
            Point p0 = At(k - 1), p1 = At(k), p2 = At(k + 1), p3 = At(k + 2);
            ctx.CubicBezierTo(p1 + (p2 - p0) / 6, p2 - (p3 - p1) / 6, p2, true);
        }
    }

    private void DrawPins(DrawingContext dc, Layout l, int layer, Exam exam, ToothState[] states, double x0, double x1)
    {
        var perio = exam.Perio;
        for (var aspect = 0; aspect < 2; aspect++)
        {
            // The markers of the aspect whose tissue is on show stand at full strength.
            var emphasis = aspect == 0 ? 1 - _aspectT : _aspectT;
            using var _ = dc.PushOpacity(0.58 + 0.42 * emphasis);
            foreach (var fdi in Teeth.All)
            {
                var i = Teeth.Index(fdi);
                if (states[i].Missing) continue;
                for (var index = 0; index < 3; index++)
                {
                    var site = aspect * 3 + index;
                    var (x, foot, dir) = PinFrame(l, fdi, site);
                    if (x < x0 || x >= x1) continue;
                    var depth = perio.Depth(fdi, site);
                    var ink = Ink(depth);
                    var start = foot + dir * BleedZone;
                    var tip = start + dir * _depth[layer][i * 6 + site] * l.K;
                    dc.DrawLine(FootPen, new Point(x - 2.5, start), new Point(x + 2.5, start));
                    dc.DrawLine(ink.Stem, new Point(x, start), new Point(x, tip));
                    dc.DrawEllipse(ink.Fill, null, new Point(x, tip), l.TipR, l.TipR);
                    if (perio.Bleeds(fdi, site))
                        dc.DrawEllipse(BleedBrush, null, new Point(x, foot + dir * 3.8), 2.6, 2.6);
                    Centred(dc, depth.ToString(), Palette.SansSemiBold, l.Digit, Palette.OfDepth(depth),
                        new Point(x, tip + dir * (l.TipR + 2.5 + l.Digit * 0.55)));
                }
            }
        }
    }

    private Point TipOf(Layout l, int key, double divX)
    {
        var fdi = PerioEditing.ToothOf(key);
        var site = PerioEditing.SiteOf(key);
        var (x, foot, dir) = PinFrame(l, fdi, site);
        var layer = x < divX ? 0 : 1;
        return new Point(x, foot + dir * (BleedZone + _depth[layer][Teeth.Index(fdi) * 6 + site] * l.K));
    }

    private void DrawHover(DrawingContext dc, Layout l, double divX)
    {
        var c = TipOf(l, _hoverKey, divX);
        dc.DrawEllipse(null, new Pen(Palette.SageStrongBrush, 1.5), c, l.TipR + 4.5, l.TipR + 4.5);
    }

    private void DrawSelection(DrawingContext dc, Layout l, int key, double divX)
    {
        var fdi = PerioEditing.ToothOf(key);
        var site = PerioEditing.SiteOf(key);
        var c = TipOf(l, key, divX);
        var pop = Ease.OutBack(_ringT);
        var r = l.TipR + 5 + (1 - pop) * 7;
        const double thickness = 2.0;
        // The ring is drawn around the marker as it settles: one dash that grows to the full circle.
        var sweep = Ease.OutCubic(_ringT);
        var perimeter = 2 * Math.PI * r;
        var dash = sweep >= 0.999 ? null : new DashStyle(new[] { Math.Max(0.01, perimeter * sweep / thickness), perimeter * 1.2 / thickness }, 0);
        dc.DrawEllipse(null, new Pen(Palette.CopperBrush, thickness, dash, PenLineCap.Round), c, r, r);
        if (_keyboardFocus)
            dc.DrawEllipse(null, new Pen(Palette.ForestBrush, 1.2, new DashStyle(new[] { 1.0, 2.6 }, 0), PenLineCap.Round), c, r + 3.5, r + 3.5);

        // The same site on the illustration, when its aspect is the one on show.
        var showing = _aspectT > 0.5 ? 1 : 0;
        if (site / 3 != showing) return;
        var i = Teeth.Index(fdi);
        var layer = c.X < divX ? 0 : 1;
        var (margin, pocket) = GumAt(layer, fdi, site % 3);
        var cej = Teeth.IsUpper(fdi) ? l.UpperCej : l.LowerCej;
        var ap = Teeth.IsUpper(fdi) ? -1.0 : 1.0;
        var x = l.Cx[i] + (PerioEditing.VisualPosition(fdi, site % 3) - 1) * 0.34 * ToothArt.Dimensions(fdi).Width * l.S;
        var a = new Point(x, cej + ap * margin * l.S);
        var b = new Point(x, cej + ap * pocket * l.S);
        using (dc.PushOpacity(Math.Min(1, _ringT * 2)))
        {
            dc.DrawLine(new Pen(Palette.WhiteBrush, 4.6, null, PenLineCap.Round), a, b);
            dc.DrawLine(new Pen(Palette.CopperBrush, 2.4, null, PenLineCap.Round), a, b);
            dc.DrawEllipse(Palette.WhiteBrush, new Pen(Palette.CopperBrush, 1.6), b, 2.6, 2.6);
        }
    }

    private void DrawEdgeFades(DrawingContext dc, Size size)
    {
        // A neighbouring tooth may show at the edge when one side of the mouth is on show: let it fade into the paper.
        var top = HeaderH;
        dc.DrawRectangle(EdgeFade(true), null, new Rect(0, top, Gutter + 14, size.Height - top));
        dc.DrawRectangle(EdgeFade(false), null, new Rect(size.Width - 16, top, 16, size.Height - top));
    }

    private static readonly IBrush LeftFade = Fade(true);
    private static readonly IBrush RightFade = Fade(false);
    private static IBrush EdgeFade(bool left) => left ? LeftFade : RightFade;

    private static IBrush Fade(bool left) => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(left ? 0 : 1, 0.5, RelativeUnit.Relative),
        EndPoint = new RelativePoint(left ? 1 : 0, 0.5, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Palette.WithAlpha(Palette.Porcelain, 0.97), 0),
            new GradientStop(Palette.WithAlpha(Palette.Porcelain, 0.9), 0.5),
            new GradientStop(Palette.WithAlpha(Palette.Porcelain, 0), 1)
        }
    }.ToImmutable();

    private void DrawCaptions(DrawingContext dc, Layout l)
    {
        var buccal = Palette.Mix(Palette.Copper, Palette.Faint, _aspectT);
        var inner = Palette.Mix(Palette.Faint, Palette.Copper, _aspectT);
        Caption(dc, "BUCCAL", l.UpperOuter - l.Strip / 2, buccal);
        Caption(dc, "PALATAL", l.UpperInner + l.Strip / 2, inner);
        Caption(dc, "LINGUAL", l.LowerInner - l.Strip / 2, inner);
        Caption(dc, "BUCCAL", l.LowerOuter + l.Strip / 2, buccal);
    }

    private void Caption(DrawingContext dc, string text, double y, Color colour)
    {
        var ft = Txt(text, Palette.SansSemiBold, 8.5, colour);
        using (dc.PushTransform(Matrix.CreateRotation(-Math.PI / 2) * Matrix.CreateTranslation(8, y)))
            dc.DrawText(ft, new Point(-ft.Width / 2, -ft.Height / 2));
    }

    private void DrawHeader(DrawingContext dc, Layout l, Size size, Exam later, Exam? earlier, double divX)
    {
        const double y = HeaderH / 2 - 2;
        if (earlier is not null)
        {
            using (dc.PushClip(new Rect(0, 0, Math.Max(0, divX - 8), HeaderH)))
            using (dc.PushOpacity(Ease.OutCubic(_compareT)))
            {
                var tag = Txt("EARLIER", Palette.SansSemiBold, 9, Palette.Faint);
                var date = Txt(earlier.Date.ToString("d MMMM yyyy"), Palette.SerifItalic, 14.5, Palette.Muted);
                dc.DrawText(date, new Point(Gutter, y - date.Height / 2));
                dc.DrawText(tag, new Point(Gutter + date.Width + 8, y - tag.Height / 2 + 1));
            }
        }
        using (dc.PushClip(new Rect(Math.Max(0, divX + 8), 0, size.Width, HeaderH)))
        {
            var tag = Txt(earlier is not null ? "LATER" : "RECORDED", Palette.SansSemiBold, 9, Palette.Faint);
            var date = Txt(later.Date.ToString("d MMMM yyyy"), Palette.SerifItalic, 14.5, Palette.ForestSoft);
            var right = size.Width - 6;
            dc.DrawText(date, new Point(right - date.Width, y - date.Height / 2));
            dc.DrawText(tag, new Point(right - date.Width - 8 - tag.Width, y - tag.Height / 2 + 1));
        }
    }

    private void DrawDivider(DrawingContext dc, Layout l, Size size, double x)
    {
        using var _ = dc.PushOpacity(Ease.OutCubic(_compareT));
        var top = new Point(x, 3);
        var bottom = new Point(x, size.Height - 3);
        var strong = _dragDivider || _hoverDivider;
        dc.DrawLine(new Pen(Palette.Brush(Palette.Porcelain, 0.85), 5), top, bottom);
        dc.DrawLine(new Pen(strong ? Palette.CopperBrush : Palette.ForestSoftBrush, strong ? 1.8 : 1.3), top, bottom);
        dc.DrawGeometry(strong ? Palette.CopperBrush : Palette.ForestSoftBrush, null,
            ToothArt.Polygon(new[] { new Point(x - 5, 3), new Point(x + 5, 3), new Point(x, 10) }));
    }

    // ───────────────────────────── Input ─────────────────────────────

    private readonly record struct Hit(int Fdi, int Site, bool OnMarker);

    private Hit? HitTest(Point p, Layout l)
    {
        bool upper;
        int zone; // 0 outer markers, 1 the teeth, 2 inner markers, 3 the tooth number
        var mid = (l.BandTop + l.BandBottom) / 2;
        if (p.Y >= l.UpperOuter - l.Strip - 4 && p.Y < l.BandTop)
        {
            upper = true;
            zone = p.Y < l.UpperOuter ? 0 : p.Y < l.UpperInner ? 1 : 2;
        }
        else if (p.Y >= l.BandBottom && p.Y <= l.LowerOuter + l.Strip + 4)
        {
            upper = false;
            zone = p.Y < l.LowerInner ? 2 : p.Y < l.LowerOuter ? 1 : 0;
        }
        else if (p.Y >= l.BandTop && p.Y < l.BandBottom)
        {
            upper = p.Y < mid;
            zone = 3;
        }
        else return null;

        foreach (var fdi in upper ? Teeth.Upper : Teeth.Lower)
        {
            var i = Teeth.Index(fdi);
            if (Math.Abs(p.X - l.Cx[i]) > l.Half[i]) continue;
            if (zone == 3) return new Hit(fdi, -1, false);
            var aspect = zone == 0 ? 0 : zone == 2 ? 1 : Aspect == 0 ? 0 : 1;
            var pitch = zone == 1 ? 0.34 * ToothArt.Dimensions(fdi).Width * l.S : l.Half[i] * 0.6;
            var pos = (int)Math.Clamp(Math.Round((p.X - l.Cx[i]) / pitch) + 1, 0, 2);
            return new Hit(fdi, aspect * 3 + PerioEditing.VisualPosition(fdi, pos), zone != 1);
        }
        return null;
    }

    private void Select(int key)
    {
        if (State is not { } state) return;
        var fdi = PerioEditing.ToothOf(key);
        SetCurrentValue(SelectedKeyProperty, key);
        SetCurrentValue(AspectProperty, PerioEditing.SiteOf(key) / 3);
        if (_view != 0) SetCurrentValue(RegionProperty, Teeth.IsPatientRight(fdi) ? 1 : 2);
        if (!(state.SelectedTeeth.Count == 1 && state.SelectedTeeth[0] == fdi)) state.SetSelection(new[] { fdi });
    }

    private void SetSplitFromX(double x)
    {
        var l = CurrentLayout(Bounds.Size);
        _splitTarget = null;
        SetCurrentValue(SplitProperty, (x - l.DividerLeft) / Math.Max(1, l.DividerRight - l.DividerLeft));
    }

    private void OnThumbNudged(double delta)
    {
        _splitTarget = null;
        SetCurrentValue(SplitProperty, double.IsNegativeInfinity(delta) ? 0 : double.IsPositiveInfinity(delta) ? 1 : Split + delta);
    }

    /// <summary>Moves the divider just to the left of the selected tooth when the earlier record is covering it.</summary>
    private void RevealSelected()
    {
        if (!Comparing || !PerioEditing.IsKey(SelectedKey) || Bounds.Width < 40) return;
        var fdi = PerioEditing.ToothOf(SelectedKey);
        // Measure against the layout the chart is heading for: selecting a tooth on the other half of the
        // mouth also pages the chart across, and that change may arrive after this one.
        var l = Compute(Bounds.Size, _view == 0 ? 0 : Teeth.IsPatientRight(fdi) ? 1 : 2);
        var (x, _, _) = PinFrame(l, fdi, PerioEditing.SiteOf(SelectedKey));
        if (x >= DividerX(l)) return;
        var i = Teeth.Index(fdi);
        var wanted = l.Cx[i] - l.Half[i] - 6;
        _splitTarget = Math.Clamp((wanted - l.DividerLeft) / Math.Max(1, l.DividerRight - l.DividerLeft), 0, 1);
        _animator.Start();
    }

    private bool OverDivider(Point p, Layout l, bool touch)
    {
        if (!Comparing || _compareT < 0.9) return false;
        var dx = Math.Abs(p.X - DividerX(l));
        // The line itself for a mouse; for a finger, the wider tab at the top of it (the grip is a control of its own).
        return p.Y < HeaderH ? dx <= 22 : !touch && dx <= 6;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (State is not { } state || Later is not { } later || !PerioEditing.IsComplete(later)) return;
        var p = e.GetPosition(this);
        var l = CurrentLayout(Bounds.Size);
        Focus(NavigationMethod.Pointer);
        _keyboardFocus = false;

        if (OverDivider(p, l, e.Pointer.Type == PointerType.Touch))
        {
            _dragDivider = true;
            _dividerGrab = p.X - DividerX(l);
            e.Pointer.Capture(this);
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (HitTest(p, l) is not { } hit)
        {
            SetCurrentValue(SelectedKeyProperty, 0);
            state.ClearSelection();
            return;
        }
        if (hit.Site < 0 || !PerioEditing.IsPresent(state, later, hit.Fdi))
        {
            SetCurrentValue(SelectedKeyProperty, 0);
            if (!(state.SelectedTeeth.Count == 1 && state.SelectedTeeth[0] == hit.Fdi)) state.SetSelection(new[] { hit.Fdi });
            return;
        }
        var key = PerioEditing.Key(hit.Fdi, hit.Site);
        Select(key);
        var (x, _, _) = PinFrame(l, hit.Fdi, hit.Site);
        if (hit.OnMarker && !(Comparing && x < DividerX(l)))
        {
            // A marker on the record being edited: a vertical drag from here changes its depth.
            _dragKey = key;
            _dragMoved = false;
            _dragStartY = p.Y;
            _dragStartDepth = later.Perio.Depth(hit.Fdi, hit.Site);
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_dragDivider)
        {
            SetSplitFromX(p.X - _dividerGrab);
            e.Handled = true;
            return;
        }
        var l = CurrentLayout(Bounds.Size);
        if (_dragKey != 0 && State is { } state && Later is { } later)
        {
            var dy = p.Y - _dragStartY;
            if (!_dragMoved && Math.Abs(dy) < 4) return;
            _dragMoved = true;
            var (_, _, dir) = PinFrame(l, PerioEditing.ToothOf(_dragKey), PerioEditing.SiteOf(_dragKey));
            // The marker follows the pointer, a little geared down so that single millimetres are easy to set.
            var mm = _dragStartDepth + (int)Math.Round(dy * dir / Math.Max(l.K, 6.5));
            PerioEditing.SetDepth(state, later, _dragKey, mm);
            e.Handled = true;
            return;
        }

        if (e.Pointer.Type == PointerType.Touch) return;
        var overDivider = OverDivider(p, l, false);
        var hover = 0;
        if (!overDivider && State is { } s && Later is { } exam && PerioEditing.IsComplete(exam) &&
            HitTest(p, l) is { Site: >= 0 } hit && PerioEditing.IsPresent(s, exam, hit.Fdi))
            hover = PerioEditing.Key(hit.Fdi, hit.Site);
        if (hover == _hoverKey && overDivider == _hoverDivider) return;
        _hoverKey = hover;
        _hoverDivider = overDivider;
        Cursor = overDivider ? new Cursor(StandardCursorType.SizeWestEast) : hover != 0 ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragDivider && _dragKey == 0) return;
        _dragDivider = false;
        _dragKey = 0;
        e.Pointer.Capture(null);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragDivider = false;
        _dragKey = 0;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hoverKey == 0 && !_hoverDivider) return;
        _hoverKey = 0;
        _hoverDivider = false;
        InvalidateVisual();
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
        if (State is not { } state || Later is not { } later || !PerioEditing.IsComplete(later)) return;
        var key = PerioEditing.IsKey(SelectedKey) && PerioEditing.IsPresent(state, later, PerioEditing.ToothOf(SelectedKey)) ? SelectedKey : 0;
        var shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
        var fdi = PerioEditing.ToothOf(key);
        var site = PerioEditing.SiteOf(key);

        if (key == 0)
        {
            // Nothing selected yet: any navigation key picks up the first site.
            if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Enter or Key.Space or Key.Home or Key.End)) return;
            var first = PerioEditing.First(state, later, Aspect == 0 ? 0 : 1);
            if (first == 0) return;
            Select(first);
        }
        else
        {
            switch (e.Key)
            {
                case Key.Left:
                    Select(PerioEditing.Step(state, later, key, -1));
                    break;
                case Key.Right:
                    Select(PerioEditing.Step(state, later, key, 1));
                    break;
                case Key.Home:
                    Select(EndOfArch(state, later, key, -1));
                    break;
                case Key.End:
                    Select(EndOfArch(state, later, key, 1));
                    break;
                case Key.Up when shift:
                    PerioEditing.SetRecession(state, later, key, later.Perio.Recede(fdi, site) + 1);
                    break;
                case Key.Down when shift:
                    PerioEditing.SetRecession(state, later, key, later.Perio.Recede(fdi, site) - 1);
                    break;
                case Key.Up or Key.Add or Key.OemPlus:
                    PerioEditing.SetDepth(state, later, key, later.Perio.Depth(fdi, site) + 1);
                    break;
                case Key.Down or Key.Subtract or Key.OemMinus:
                    PerioEditing.SetDepth(state, later, key, later.Perio.Depth(fdi, site) - 1);
                    break;
                case >= Key.D1 and <= Key.D9:
                    PerioEditing.SetDepth(state, later, key, e.Key - Key.D0);
                    break;
                case >= Key.NumPad1 and <= Key.NumPad9:
                    PerioEditing.SetDepth(state, later, key, e.Key - Key.NumPad0);
                    break;
                case Key.B:
                    PerioEditing.SetBleeding(state, later, key, !later.Perio.Bleeds(fdi, site));
                    break;
                case Key.A:
                    Select(PerioEditing.Key(fdi, (site + 3) % 6));
                    break;
                case Key.Tab:
                    var next = PerioEditing.StepTooth(state, later, key, shift ? -1 : 1);
                    // Past the last tooth the key is left alone, so the focus moves on as usual.
                    if (next == key) return;
                    Select(next);
                    break;
                case Key.Escape:
                    SetCurrentValue(SelectedKeyProperty, 0);
                    break;
                default:
                    return;
            }
        }
        _keyboardFocus = true;
        e.Handled = true;
        InvalidateVisual();
    }

    private static int EndOfArch(AppState state, Exam exam, int key, int direction)
    {
        while (true)
        {
            var next = PerioEditing.Step(state, exam, key, direction);
            if (next == key) return key;
            key = next;
        }
    }
}
