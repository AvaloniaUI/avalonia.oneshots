using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using LinneaDental.Drawing;
using LinneaDental.Models;
using LinneaDental.Services;

namespace LinneaDental.Controls;

public enum ChartMode
{
    /// <summary>All 32 teeth from above, in natural upper and lower arches.</summary>
    Anatomical,
    /// <summary>The conventional odontogram: two rows of five-surface symbols with a side view of each tooth.</summary>
    Odontogram
}

/// <summary>
/// The interactive dental chart. Draws the current patient's teeth with their recorded conditions and
/// planned treatment, handles selection by pointer, touch and keyboard, and morphs between the anatomical
/// arches and the conventional odontogram.
/// </summary>
public sealed class DentalChartControl : Control
{
    public static readonly StyledProperty<AppState?> StateProperty =
        AvaloniaProperty.Register<DentalChartControl, AppState?>(nameof(State));

    public static readonly StyledProperty<ChartMode> ModeProperty =
        AvaloniaProperty.Register<DentalChartControl, ChartMode>(nameof(Mode));

    public static readonly StyledProperty<bool> ShowRecordedProperty =
        AvaloniaProperty.Register<DentalChartControl, bool>(nameof(ShowRecorded), true);

    public static readonly StyledProperty<bool> ShowPlannedProperty =
        AvaloniaProperty.Register<DentalChartControl, bool>(nameof(ShowPlanned), true);

    public static readonly StyledProperty<bool> IsInteractiveProperty =
        AvaloniaProperty.Register<DentalChartControl, bool>(nameof(IsInteractive), true);

    public static readonly StyledProperty<bool> CompactProperty =
        AvaloniaProperty.Register<DentalChartControl, bool>(nameof(Compact));

    public static readonly StyledProperty<IReadOnlyList<int>?> HighlightTeethProperty =
        AvaloniaProperty.Register<DentalChartControl, IReadOnlyList<int>?>(nameof(HighlightTeeth));

    public static readonly StyledProperty<DateTime?> AsOfProperty =
        AvaloniaProperty.Register<DentalChartControl, DateTime?>(nameof(AsOf));

    private readonly FrameAnimator _animator;
    private readonly Dictionary<int, double> _selectPop = new();
    private AppState? _subscribed;
    private double _modeT;
    private double _recordedT = 1;
    private double _plannedT = 1;
    private int? _hover;
    private int _cursor = 11;
    private bool _keyboardFocus;

    static DentalChartControl()
    {
        AffectsRender<DentalChartControl>(ShowRecordedProperty, ShowPlannedProperty, CompactProperty, HighlightTeethProperty, AsOfProperty);
        FocusableProperty.OverrideDefaultValue<DentalChartControl>(true);
    }

    public DentalChartControl()
    {
        _animator = new FrameAnimator(this, Tick);
        ClipToBounds = true;
    }

    /// <summary>The session the chart reads from and writes its selection to.</summary>
    public AppState? State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    public ChartMode Mode
    {
        get => GetValue(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    /// <summary>Show recorded findings, restorations and historical treatment.</summary>
    public bool ShowRecorded
    {
        get => GetValue(ShowRecordedProperty);
        set => SetValue(ShowRecordedProperty, value);
    }

    /// <summary>Show proposed and scheduled treatment as copper dashed marks.</summary>
    public bool ShowPlanned
    {
        get => GetValue(ShowPlannedProperty);
        set => SetValue(ShowPlannedProperty, value);
    }

    /// <summary>When false the chart is a picture only: no hover, selection or keyboard handling.</summary>
    public bool IsInteractive
    {
        get => GetValue(IsInteractiveProperty);
        set => SetValue(IsInteractiveProperty, value);
    }

    /// <summary>Smaller labels and no captions, for use as a secondary chart in other workspaces.</summary>
    public bool Compact
    {
        get => GetValue(CompactProperty);
        set => SetValue(CompactProperty, value);
    }

    /// <summary>Teeth to mark with a soft halo, for example the teeth shown in the open image.</summary>
    public IReadOnlyList<int>? HighlightTeeth
    {
        get => GetValue(HighlightTeethProperty);
        set => SetValue(HighlightTeethProperty, value);
    }

    /// <summary>Draw the chart as it stood on this date instead of today.</summary>
    public DateTime? AsOf
    {
        get => GetValue(AsOfProperty);
        set => SetValue(AsOfProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StateProperty) Subscribe();
        else if (change.Property == ModeProperty || change.Property == ShowRecordedProperty || change.Property == ShowPlannedProperty)
            _animator.Start();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Subscribe();
        _modeT = Mode == ChartMode.Odontogram ? 1 : 0;
        _recordedT = ShowRecorded ? 1 : 0;
        _plannedT = ShowPlanned ? 1 : 0;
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
        InvalidateVisual();
    }

    private void OnStateChanged(Change what)
    {
        if ((what & Change.Selection) != 0 && State is { } s)
        {
            foreach (var t in s.SelectedTeeth)
                if (!_selectPop.ContainsKey(t)) _selectPop[t] = 0;
            foreach (var t in _selectPop.Keys.Where(k => !s.SelectedTeeth.Contains(k)).ToList())
                _selectPop.Remove(t);
            if (s.PrimaryTooth is { } p) _cursor = p;
            _animator.Start();
        }
        InvalidateVisual();
    }

    private bool Tick(double dt)
    {
        var more = false;
        var modeTarget = Mode == ChartMode.Odontogram ? 1.0 : 0.0;
        if (Math.Abs(_modeT - modeTarget) > 0.0005) { _modeT = Ease.Approach(_modeT, modeTarget, dt, 0.55); more = true; }
        var recTarget = ShowRecorded ? 1.0 : 0.0;
        if (Math.Abs(_recordedT - recTarget) > 0.0005) { _recordedT = Ease.Approach(_recordedT, recTarget, dt, 0.3); more = true; }
        var planTarget = ShowPlanned ? 1.0 : 0.0;
        if (Math.Abs(_plannedT - planTarget) > 0.0005) { _plannedT = Ease.Approach(_plannedT, planTarget, dt, 0.3); more = true; }
        foreach (var t in _selectPop.Keys.ToList())
        {
            if (_selectPop[t] >= 1) continue;
            _selectPop[t] = Math.Min(1, _selectPop[t] + dt / 0.45);
            more = true;
        }
        InvalidateVisual();
        return more;
    }

    // ───────────────────────────── Layout ─────────────────────────────

    private readonly record struct Pose(Point Centre, Vector Distal, Vector Buccal, double Scale);

    private sealed class Layout
    {
        public readonly Dictionary<int, Pose> Anatomical = new();
        public readonly Dictionary<int, Rect> Box = new();
        public readonly Dictionary<int, Point> SideAnchor = new();
        public double SideScale;
        public double AnatomicalScale;
        public Point UpperCaption, LowerCaption;
        public Rect OdontogramBand;
        public double NumberSize;
    }

    private Layout ComputeLayout(Size size)
    {
        var l = new Layout();
        var pad = Compact ? 4.0 : 10.0;
        var w = Math.Max(40, size.Width - 2 * pad);
        var h = Math.Max(40, size.Height - 2 * pad);

        // Anatomical arches.
        var arrangement = w / h > 1.42 ? ArchArrangement.SideBySide : ArchArrangement.Stacked;
        var arch = ArchLayout.Get(arrangement);
        var scale = Math.Min(w / arch.Size.Width, h / arch.Size.Height);
        var ox = pad + (w - arch.Size.Width * scale) / 2;
        var oy = pad + (h - arch.Size.Height * scale) / 2;
        l.AnatomicalScale = scale;
        foreach (var (fdi, pose) in arch.Poses)
            l.Anatomical[fdi] = new Pose(new Point(ox + pose.Centre.X * scale, oy + pose.Centre.Y * scale), pose.Distal, pose.Buccal, scale);
        l.UpperCaption = new Point(ox + arch.UpperInterior.X * scale, oy + arch.UpperInterior.Y * scale);
        l.LowerCaption = new Point(ox + arch.LowerInterior.X * scale, oy + arch.LowerInterior.Y * scale);

        // Conventional odontogram: sixteen columns, roots outward, numbers on the midline.
        var gapMid = Compact ? 27.0 : 38.0;
        var cell = Math.Min(w / 16.0, 58);
        var sideH = Math.Min(cell * 2.25, (h - gapMid - 2 * cell) / 2);
        if (sideH < cell * 0.9)
        {
            // No room for the side views: the symbols alone, sized to the height that is left.
            sideH = 0;
            cell = Math.Max(8, Math.Min(cell, (h - gapMid - 14) / 2 / 0.84));
        }
        var box = cell * 0.84;
        var total = 2 * (sideH + box + 6) + gapMid;
        var top = pad + (h - total) / 2;
        var left = pad + (w - cell * 16) / 2;
        l.SideScale = sideH > 0 ? Math.Min(sideH / 27.5, cell * 0.92 / 11.0) : 0;
        l.NumberSize = Math.Clamp(cell * 0.3, 8.0, 12.5);
        for (var i = 0; i < 16; i++)
        {
            var cx = left + cell * (i + 0.5);
            var u = Teeth.Upper[i];
            var lo = Teeth.Lower[i];
            l.Box[u] = new Rect(cx - box / 2, top + sideH + 6, box, box);
            l.Box[lo] = new Rect(cx - box / 2, top + sideH + 6 + box + gapMid, box, box);
            // Cervical line of each side view: crown towards the symbol, roots away from it.
            l.SideAnchor[u] = new Point(cx, top + sideH - 10.8 * l.SideScale);
            l.SideAnchor[lo] = new Point(cx, top + sideH + 6 + box + gapMid + box + 6 + 10.8 * l.SideScale);
        }
        l.OdontogramBand = new Rect(left, top + sideH + 6 + box, cell * 16, gapMid);
        return l;
    }

    // ───────────────────────────── Rendering ─────────────────────────────

    public override void Render(DrawingContext dc)
    {
        base.Render(dc);
        var state = State;
        if (state is null || Bounds.Width < 10 || Bounds.Height < 10) return;
        // An invisible fill so the whole control receives pointer input.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));

        var l = ComputeLayout(Bounds.Size);
        var t = Ease.InOutCubic(_modeT);
        var pid = state.CurrentPatient.Id;
        var asOf = AsOf;
        var highlight = HighlightTeeth;

        if (t < 0.98 && !Compact) DrawArchCaptions(dc, l, 1 - t);
        if (t > 0.02) DrawOdontogramFurniture(dc, l, t);

        foreach (var fdi in Teeth.All)
        {
            var st = state.StateOf(pid, fdi, asOf);
            var planned = asOf is null && _plannedT > 0.01 ? state.PlannedStateOf(pid, fdi) : null;
            var a = l.Anatomical[fdi];
            var box = l.Box[fdi];
            var centre = Lerp(a.Centre, box.Center, t);
            var selected = state.SelectedTeeth.Contains(fdi);
            var isHighlighted = highlight is not null && highlight.Contains(fdi);

            // Anatomical layer, travelling towards the odontogram cell while it fades.
            if (t < 0.985)
            {
                var targetScale = box.Width / Math.Max(ToothArt.Dimensions(fdi).Width, ToothArt.Dimensions(fdi).Depth);
                var sc = Ease.Lerp(a.Scale, targetScale, t);
                var gridDistal = new Vector(Teeth.IsPatientRight(fdi) ? -1 : 1, 0);
                var gridBuccal = new Vector(0, Teeth.IsUpper(fdi) ? -1 : 1);
                var distal = Normalise(a.Distal * (1 - t) + gridDistal * t);
                var buccal = Normalise(a.Buccal * (1 - t) + gridBuccal * t);
                var m = ToothArt.OcclusalMatrix(centre, distal, buccal, sc);
                using (dc.PushOpacity(1 - t))
                {
                    if (isHighlighted) DrawHalo(dc, fdi, m, sc, Palette.CopperPale, 0.95);
                    if (selected) DrawSelection(dc, fdi, m, sc);
                    else if (_hover == fdi && IsInteractive) DrawHalo(dc, fdi, m, sc, Palette.Sage, 0.9);
                    using (dc.PushTransform(m))
                    {
                        ToothArt.DrawOcclusal(dc, fdi, st, sc, sc > 2.2, _recordedT);
                        if (planned is not null)
                            using (dc.PushOpacity(_plannedT))
                                ToothArt.DrawOcclusalPlan(dc, fdi, st, planned, sc);
                    }
                    if (_keyboardFocus && _cursor == fdi && IsInteractive)
                        using (dc.PushTransform(Matrix.CreateScale(1.3, 1.3) * m))
                            dc.DrawGeometry(null, new Pen(Palette.ForestBrush, 1.2 / sc / 1.3, new DashStyle(new[] { 1.0, 2.6 }, 0), PenLineCap.Round), ToothArt.OcclusalOutline(fdi));
                }
                if (t < 0.5 && (!Compact || sc > 3.4))
                {
                    var d = ToothArt.Dimensions(fdi);
                    var lp = a.Centre + a.Buccal * (d.Depth / 2 * a.Scale + (Compact ? 7 : 10));
                    using (dc.PushOpacity(1 - t * 2))
                        Palette.DrawCentred(dc, fdi.ToString(), selected ? Palette.SansSemiBold : Palette.Sans,
                            Compact ? 9 : Math.Clamp(a.Scale * 2.15, 9.5, 12.5), selected ? Palette.CopperBrush : Palette.MutedBrush, lp);
                }
            }

            // Odontogram layer.
            if (t > 0.015)
            {
                using (dc.PushOpacity(t))
                {
                    var shift = centre - box.Center;
                    using (dc.PushTransform(Matrix.CreateTranslation(shift.X, shift.Y)))
                    {
                        if (isHighlighted) dc.DrawRectangle(Palette.Brush(Palette.CopperPale, 0.9), null, box.Inflate(4), 6, 6);
                        DrawSymbol(dc, fdi, box, st, planned);
                        if (l.SideScale > 0)
                        {
                            var sm = ToothArt.SideMatrix(fdi, l.SideAnchor[fdi], l.SideScale);
                            using (dc.PushTransform(sm))
                            {
                                ToothArt.DrawSide(dc, fdi, st, l.SideScale, _recordedT);
                                if (planned is not null)
                                    using (dc.PushOpacity(_plannedT))
                                        ToothArt.DrawSidePlan(dc, fdi, st, planned, l.SideScale);
                            }
                        }
                        if (selected)
                        {
                            var pop = Ease.OutBack(_selectPop.TryGetValue(fdi, out var p) ? p : 1);
                            var grow = 3 + (1 - pop) * 8;
                            dc.DrawRectangle(Palette.Brush(Palette.CopperPale, 0.35), new Pen(Palette.CopperBrush, 2), box.Inflate(grow), 6, 6);
                        }
                        else if (_hover == fdi && IsInteractive)
                            dc.DrawRectangle(null, new Pen(Palette.SageStrongBrush, 1.6), box.Inflate(3), 6, 6);
                        if (_keyboardFocus && _cursor == fdi && IsInteractive)
                            dc.DrawRectangle(null, new Pen(Palette.ForestBrush, 1.2, new DashStyle(new[] { 1.0, 2.6 }, 0), PenLineCap.Round), box.Inflate(6.5), 8, 8);
                    }
                    var ny = Teeth.IsUpper(fdi) ? l.OdontogramBand.Top + l.OdontogramBand.Height * 0.3 : l.OdontogramBand.Bottom - l.OdontogramBand.Height * 0.3;
                    Palette.DrawCentred(dc, fdi.ToString(), selected ? Palette.SansSemiBold : Palette.Sans, l.NumberSize,
                        selected ? Palette.CopperBrush : Palette.MutedBrush, new Point(box.Center.X, ny));
                }
            }
        }
    }

    private void DrawArchCaptions(DrawingContext dc, Layout l, double opacity)
    {
        if (l.AnatomicalScale < 2.7) return;
        using var _ = dc.PushOpacity(opacity);
        var size = Math.Clamp(l.AnatomicalScale * 2.9, 11, 16);
        Palette.DrawCentred(dc, "Maxilla", Palette.SerifItalic, size, Palette.MutedBrush, l.UpperCaption);
        Palette.DrawCentred(dc, "upper arch", Palette.Sans, size * 0.62, Palette.FaintBrush, l.UpperCaption + new Vector(0, size * 1.05));
        Palette.DrawCentred(dc, "Mandible", Palette.SerifItalic, size, Palette.MutedBrush, l.LowerCaption);
        Palette.DrawCentred(dc, "lower arch", Palette.Sans, size * 0.62, Palette.FaintBrush, l.LowerCaption + new Vector(0, size * 1.05));
        // Orientation: the patient's right is on the viewer's left.
        var r = l.Anatomical[18].Centre;
        var lft = l.Anatomical[28].Centre;
        var off = 11.5 * l.AnatomicalScale;
        Palette.DrawCentred(dc, "R", Palette.SerifItalic, size * 0.95, Palette.FaintBrush, new Point(r.X + off, r.Y));
        Palette.DrawCentred(dc, "L", Palette.SerifItalic, size * 0.95, Palette.FaintBrush, new Point(lft.X - off, lft.Y));
    }

    private void DrawOdontogramFurniture(DrawingContext dc, Layout l, double opacity)
    {
        using var _ = dc.PushOpacity(opacity);
        var band = l.OdontogramBand;
        var pen = new Pen(Palette.Brush(Palette.Divider), 1);
        dc.DrawLine(pen, new Point(band.Left, band.Center.Y), new Point(band.Right, band.Center.Y));
        dc.DrawLine(pen, new Point(band.Center.X, band.Top - 40), new Point(band.Center.X, band.Bottom + 40));
        if (Compact || band.Left < 26) return;
        Palette.DrawCentred(dc, "R", Palette.SerifItalic, 13, Palette.FaintBrush, new Point(band.Left - 12, band.Center.Y));
        Palette.DrawCentred(dc, "L", Palette.SerifItalic, 13, Palette.FaintBrush, new Point(band.Right + 12, band.Center.Y));
    }

    private void DrawHalo(DrawingContext dc, int fdi, Matrix m, double scale, Color colour, double opacity)
    {
        using (dc.PushTransform(Matrix.CreateScale(1.2, 1.2) * m))
            dc.DrawGeometry(Palette.Brush(colour, opacity), null, ToothArt.OcclusalOutline(fdi));
    }

    private void DrawSelection(DrawingContext dc, int fdi, Matrix m, double scale)
    {
        var p = _selectPop.TryGetValue(fdi, out var v) ? v : 1;
        var pop = Ease.OutBack(p);
        var grow = 1.2 + (1 - pop) * 0.3;
        using (dc.PushTransform(Matrix.CreateScale(grow, grow) * m))
        {
            var outline = ToothArt.OcclusalOutline(fdi);
            dc.DrawGeometry(Palette.Brush(Palette.CopperPale, 0.75 * Math.Min(1, p * 2)), null, outline);
            // The ring sweeps around the tooth as it settles: one long dash whose length grows to the full outline.
            var d = ToothArt.Dimensions(fdi);
            var perimeter = Math.PI * (d.Width + d.Depth) / 2 * 1.08;
            var thickness = 2.0 / scale / grow;
            var sweep = Ease.OutCubic(p);
            var dash = sweep >= 0.999
                ? null
                : new DashStyle(new[] { Math.Max(0.01, perimeter * sweep / thickness), perimeter * 1.2 / thickness }, 0);
            dc.DrawGeometry(null, new Pen(Palette.CopperBrush, thickness, dash, PenLineCap.Round, PenLineJoin.Round), outline);
        }
    }

    /// <summary>The conventional five-surface symbol with its condition overlays.</summary>
    private void DrawSymbol(DrawingContext dc, int fdi, Rect box, ToothState st, ToothState? planned)
    {
        // Drawn in a 10 x 10 unit space so that patterns keep the same density at every size.
        var s = box.Width / 10.0;
        using var _ = dc.PushTransform(Matrix.CreateScale(s, s) * Matrix.CreateTranslation(box.X, box.Y));
        var outer = new Rect(0, 0, 10, 10);
        var inner = new Rect(3.1, 3.1, 3.8, 3.8);
        var line = new Pen(Palette.Brush(Palette.EnamelLine), 1.0 / s);

        if (st.Missing && !st.Implant)
        {
            dc.DrawRectangle(Palette.Brush(Palette.PaperDeep, 0.5), new Pen(Palette.Brush(Palette.Of(Condition.Missing)), 1.1 / s, new DashStyle(new[] { 3.0, 2.5 }, 0)), outer, 1.4, 1.4);
            var x = new Pen(Palette.Brush(Palette.Of(Condition.Missing)), 1.1 / s);
            dc.DrawLine(x, new Point(2.6, 2.6), new Point(7.4, 7.4));
            dc.DrawLine(x, new Point(2.6, 7.4), new Point(7.4, 2.6));
            if (planned is { Implant: true } && _plannedT > 0.01)
                dc.DrawEllipse(null, new Pen(Palette.CopperBrush, 1.3 / s, new DashStyle(new[] { 2.4, 2.0 }, 0)), new Point(5, 5), 4.2, 4.2);
            return;
        }

        var prosthetic = st.Crown || st.Implant;
        dc.DrawRectangle(Palette.Brush(prosthetic ? Color.Parse("#F6E8C4") : Palette.Enamel), null, outer, 1.4, 1.4);

        // Mesial faces the midline; buccal faces away from the line between the arches.
        var mesialLeft = !Teeth.IsPatientRight(fdi);
        var buccalTop = Teeth.IsUpper(fdi);
        Geometry Trapezoid(Point a, Point b, Point c, Point d) => ToothArt.Polygon(new[] { a, b, c, d });
        var topG = Trapezoid(outer.TopLeft, outer.TopRight, inner.TopRight, inner.TopLeft);
        var bottomG = Trapezoid(outer.BottomLeft, outer.BottomRight, inner.BottomRight, inner.BottomLeft);
        var leftG = Trapezoid(outer.TopLeft, inner.TopLeft, inner.BottomLeft, outer.BottomLeft);
        var rightG = Trapezoid(outer.TopRight, inner.TopRight, inner.BottomRight, outer.BottomRight);
        var centreG = new RectangleGeometry(inner);
        var regions = new Geometry[5];
        regions[0] = mesialLeft ? leftG : rightG;
        regions[1] = mesialLeft ? rightG : leftG;
        regions[2] = centreG;
        regions[3] = buccalTop ? topG : bottomG;
        regions[4] = buccalTop ? bottomG : topG;

        using (dc.PushGeometryClip(new RectangleGeometry(outer, 1.4, 1.4)))
        {
            if (_recordedT > 0.01)
                using (dc.PushOpacity(_recordedT))
                    for (var k = 0; k < 5; k++)
                        if (st.Surface[k] is { } cond)
                            ToothArt.FillPattern(dc, regions[k], cond, s);
            if (planned is not null && _plannedT > 0.01)
                using (dc.PushOpacity(_plannedT))
                    for (var k = 0; k < 5; k++)
                        if (planned.Surface[k] is not null && planned.Surface[k] != st.Surface[k])
                            dc.DrawGeometry(Palette.Brush(Palette.Copper, 0.28), new Pen(Palette.CopperBrush, 1.2 / s, new DashStyle(new[] { 2.0, 1.6 }, 0)), regions[k]);
        }

        dc.DrawLine(line, outer.TopLeft, inner.TopLeft);
        dc.DrawLine(line, outer.TopRight, inner.TopRight);
        dc.DrawLine(line, outer.BottomLeft, inner.BottomLeft);
        dc.DrawLine(line, outer.BottomRight, inner.BottomRight);
        dc.DrawRectangle(null, line, inner);
        dc.DrawRectangle(null, line, outer, 1.4, 1.4);

        if (_recordedT > 0.01)
        {
            using var o = dc.PushOpacity(_recordedT);
            if (prosthetic)
                dc.DrawRectangle(null, new Pen(Palette.Brush(Palette.Of(Condition.Crown)), 1.9 / s), outer.Deflate(0.9), 1.1, 1.1);
            if (st.Implant)
            {
                dc.DrawEllipse(Palette.Brush(Color.Parse("#D5DBE0")), new Pen(Palette.Brush(Palette.Of(Condition.Implant)), 1.0 / s), new Point(5, 5), 1.7, 1.7);
                using (dc.PushTransform(Matrix.CreateTranslation(5, 5)))
                    dc.DrawGeometry(Palette.Brush(Palette.Of(Condition.Implant)), null, ToothArt.RegularPolygon(6, 0.9));
            }
            if (st.RootCanal) dc.DrawEllipse(Palette.Brush(Palette.Of(Condition.RootCanal)), null, new Point(5, 5), 0.95, 0.95);
            if (st.Veneer)
            {
                var y = buccalTop ? 0.75 : 9.25;
                dc.DrawLine(new Pen(Palette.Brush(Palette.Of(Condition.Veneer)), 1.9 / s, null, PenLineCap.Round), new Point(1.6, y), new Point(8.4, y));
            }
            if (st.Fracture)
                dc.DrawGeometry(null, new Pen(Palette.Brush(Palette.Of(Condition.Fracture)), 1.4 / s, null, PenLineCap.Round, PenLineJoin.Round),
                    ToothArt.Polyline(new[] { new Point(1.6, 2.4), new Point(4, 4.2), new Point(3.6, 5.6), new Point(6.2, 6.4), new Point(5.9, 7.6), new Point(8.4, 8.6) }));
            if (st.Watch)
            {
                dc.DrawEllipse(Palette.Brush(Palette.Of(Condition.Watch), 0.3), new Pen(Palette.Brush(Palette.Of(Condition.Watch)), 1.1 / s), new Point(8.1, 1.9), 1.25, 1.25);
                dc.DrawEllipse(Palette.Brush(Palette.Of(Condition.Watch)), null, new Point(8.1, 1.9), 0.45, 0.45);
            }
        }

        if (planned is not null && _plannedT > 0.01)
        {
            using var o = dc.PushOpacity(_plannedT);
            var copper = new Pen(Palette.CopperBrush, 1.3 / s, new DashStyle(new[] { 2.4, 2.0 }, 0));
            if ((planned.Crown && !st.Crown) || (planned.Veneer && !st.Veneer) || (planned.RootCanal && !st.RootCanal))
                dc.DrawRectangle(null, copper, outer.Inflate(1.1), 2, 2);
            if (planned.Missing && !st.Missing)
            {
                dc.DrawLine(copper, new Point(1.5, 1.5), new Point(8.5, 8.5));
                dc.DrawLine(copper, new Point(1.5, 8.5), new Point(8.5, 1.5));
            }
        }
    }

    // ───────────────────────────── Input ─────────────────────────────

    private int? HitTest(Point p)
    {
        if (State is null) return null;
        var l = ComputeLayout(Bounds.Size);
        if (_modeT < 0.5)
        {
            int? best = null;
            var bestDistance = double.MaxValue;
            foreach (var fdi in Teeth.All)
            {
                var a = l.Anatomical[fdi];
                var m = ToothArt.OcclusalMatrix(a.Centre, a.Distal, a.Buccal, a.Scale);
                if (!m.TryInvert(out var inv)) continue;
                var local = p.Transform(inv);
                // A little forgiveness around each crown helps on touch screens.
                if (!ToothArt.HitOcclusal(fdi, local * 0.84)) continue;
                var dist = local.X * local.X + local.Y * local.Y;
                if (dist < bestDistance) { bestDistance = dist; best = fdi; }
            }
            return best;
        }
        foreach (var fdi in Teeth.All)
        {
            var box = l.Box[fdi];
            var column = Teeth.IsUpper(fdi)
                ? new Rect(box.X - 3, box.Y - (l.SideScale > 0 ? 27.5 * l.SideScale + 8 : 0), box.Width + 6, box.Height + (l.SideScale > 0 ? 27.5 * l.SideScale + 8 : 0) + 4)
                : new Rect(box.X - 3, box.Y - 4, box.Width + 6, box.Height + (l.SideScale > 0 ? 27.5 * l.SideScale + 8 : 0) + 4);
            if (column.Contains(p)) return fdi;
        }
        return null;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!IsInteractive) return;
        var hit = e.Pointer.Type == PointerType.Touch ? null : HitTest(e.GetPosition(this));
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
        if (!IsInteractive || State is null) return;
        Focus(NavigationMethod.Pointer);
        _keyboardFocus = false;
        var hit = HitTest(e.GetPosition(this));
        if (hit is { } fdi)
        {
            var additive = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Meta)) != 0;
            _cursor = fdi;
            State.SelectTooth(fdi, additive);
            e.Handled = true;
        }
        else if (!State.MultiSelect)
            State.ClearSelection();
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
        if (!IsInteractive || State is null) return;
        var upper = Teeth.IsUpper(_cursor);
        var arch = upper ? Teeth.Upper : Teeth.Lower;
        var i = Array.IndexOf(arch, _cursor);
        switch (e.Key)
        {
            case Key.Left:
                _cursor = arch[Math.Max(0, i - 1)];
                break;
            case Key.Right:
                _cursor = arch[Math.Min(15, i + 1)];
                break;
            case Key.Up:
                _cursor = Teeth.Upper[i];
                break;
            case Key.Down:
                _cursor = Teeth.Lower[i];
                break;
            case Key.Home:
                _cursor = arch[0];
                break;
            case Key.End:
                _cursor = arch[15];
                break;
            case Key.Enter:
            case Key.Space:
                State.SelectTooth(_cursor, (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Meta)) != 0);
                break;
            case Key.Escape:
                State.ClearSelection();
                break;
            default:
                return;
        }
        _keyboardFocus = true;
        e.Handled = true;
        InvalidateVisual();
    }

    private static Point Lerp(Point a, Point b, double t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    private static Vector Normalise(Vector v)
    {
        var len = Math.Sqrt(v.X * v.X + v.Y * v.Y);
        return len < 1e-9 ? new Vector(1, 0) : v / len;
    }
}
