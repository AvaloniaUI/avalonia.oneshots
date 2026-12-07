using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Quartermaster.Drawing;
using Quartermaster.Models;

namespace Quartermaster.Controls;

/// <summary>
/// Stencil lettering made from the condensed heading face: each glyph outline has a narrow bridge cut out of it,
/// the way a physical marking stencil does.
/// </summary>
public static class Stencil
{
    static readonly Dictionary<(string, double), (Geometry? Geo, double W, double H)> Cache = new();

    public static (Geometry? Geo, double W, double H) Build(string text, double size)
    {
        if (Cache.TryGetValue((text, size), out var hit)) return hit;
        var group = new GeometryGroup { FillRule = FillRule.NonZero };
        double x = 0, track = size * .07, h = Ink.Ft("H", Ink.CondSemi, size, Ink.Charcoal).Height;
        foreach (char ch in text)
        {
            var ft = Ink.Ft(ch.ToString(), Ink.CondSemi, size, Ink.Charcoal);
            double adv = ft.WidthIncludingTrailingWhitespace;
            if (!char.IsWhiteSpace(ch))
            {
                Geometry? g = ft.BuildGeometry(new Point(x, 0));
                if (g != null)
                {
                    if (char.IsLetterOrDigit(ch))
                    {
                        var b = g.Bounds;
                        double t = Math.Max(1.0, size * .055);
                        var (across, at, from, to) = Bridge(char.ToUpperInvariant(ch));
                        var cut = across
                            ? new Rect(b.X + b.Width * from - 1, b.Y + b.Height * at - t / 2, b.Width * (to - from) + 2, t)
                            : new Rect(b.X + b.Width * at - t / 2, b.Y + b.Height * from - 1, t, b.Height * (to - from) + 2);
                        g = new CombinedGeometry(GeometryCombineMode.Exclude, g, new RectangleGeometry(cut));
                    }
                    group.Children.Add(g);
                }
            }
            x += adv + track;
        }
        var res = ((Geometry?)group, Math.Max(0, x - track), h);
        if (Cache.Count > 400) Cache.Clear();
        Cache[(text, size)] = res;
        return res;
    }

    /// <summary>
    /// Where the bridge goes for one character: across (a horizontal slit) or down (a vertical one), its position
    /// as a fraction of the glyph box, and the span it covers. Stems are parted from bowls and arms, and round
    /// letters are split top and bottom, as on a cut marking stencil.
    /// </summary>
    static (bool Across, double At, double From, double To) Bridge(char c) => c switch
    {
        'B' or 'D' or 'E' or 'F' or 'K' or 'L' or 'P' or 'R' => (false, .37, 0, 1),
        'A' => (false, .5, 0, .45),
        'I' or '1' => (true, .5, 0, 1),
        'T' => (true, .2, .25, .75),
        'Y' => (true, .55, 0, 1),
        'S' or 'Z' or '2' or '5' => (false, .5, .3, .7),
        '3' => (false, .5, .35, .65),
        '4' => (false, .45, 0, .72),
        '6' => (false, .5, .38, 1),
        '9' => (false, .5, 0, .62),
        '7' => (false, .5, .25, .8),
        _ => (false, .5, 0, 1),
    };

    /// <summary>Draws stencil text; align -1 left, 0 centre, 1 right. Returns the width.</summary>
    public static double Draw(DrawingContext dc, string text, double x, double y, double size, IBrush brush, int align = -1)
    {
        var (geo, w, _) = Build(text, size);
        if (geo == null) return 0;
        double ox = align == 0 ? x - w / 2 : align > 0 ? x - w : x;
        using (dc.PushTransform(Matrix.CreateTranslation(ox, y)))
            dc.DrawGeometry(brush, null, geo);
        return w;
    }
}

public class StencilText : Control
{
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<StencilText, string?>(nameof(Text));
    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<StencilText, double>(nameof(Size), 20);
    public static readonly StyledProperty<IBrush?> ForegroundProperty = AvaloniaProperty.Register<StencilText, IBrush?>(nameof(Foreground), Ink.Charcoal);

    static StencilText()
    {
        AffectsRender<StencilText>(TextProperty, SizeProperty, ForegroundProperty);
        AffectsMeasure<StencilText>(TextProperty, SizeProperty);
    }

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public double Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        var (_, w, h) = Stencil.Build(Text ?? "", Size);
        return new Size(Math.Min(w, availableSize.Width), h);
    }

    public override void Render(DrawingContext dc)
    {
        if (string.IsNullOrEmpty(Text)) return;
        var (_, w, _) = Stencil.Build(Text, Size);
        double k = w > Bounds.Width && w > 0 ? Bounds.Width / w : 1;
        using (dc.PushTransform(Matrix.CreateScale(k, 1)))
            Stencil.Draw(dc, Text, 0, 0, Size, Foreground ?? Ink.Charcoal);
    }
}

/// <summary>A side-profile technical illustration of one equipment model, drawn to the shared scale frame.</summary>
public class EquipmentIllustration : Control
{
    public static readonly StyledProperty<EquipModel?> ModelProperty = AvaloniaProperty.Register<EquipmentIllustration, EquipModel?>(nameof(Model));
    public static readonly StyledProperty<bool> ShowCalloutsProperty = AvaloniaProperty.Register<EquipmentIllustration, bool>(nameof(ShowCallouts));
    public static readonly StyledProperty<bool> ShowGridProperty = AvaloniaProperty.Register<EquipmentIllustration, bool>(nameof(ShowGrid));
    public static readonly StyledProperty<bool> SilhouetteProperty = AvaloniaProperty.Register<EquipmentIllustration, bool>(nameof(Silhouette));
    public static readonly StyledProperty<IBrush?> TintProperty = AvaloniaProperty.Register<EquipmentIllustration, IBrush?>(nameof(Tint));

    readonly Tween _tween = new();
    double _p = 1;

    static EquipmentIllustration() =>
        AffectsRender<EquipmentIllustration>(ModelProperty, ShowCalloutsProperty, ShowGridProperty, SilhouetteProperty, TintProperty);

    public EquipModel? Model { get => GetValue(ModelProperty); set => SetValue(ModelProperty, value); }
    public bool ShowCallouts { get => GetValue(ShowCalloutsProperty); set => SetValue(ShowCalloutsProperty, value); }
    public bool ShowGrid { get => GetValue(ShowGridProperty); set => SetValue(ShowGridProperty, value); }
    public bool Silhouette { get => GetValue(SilhouetteProperty); set => SetValue(SilhouetteProperty, value); }
    public IBrush? Tint { get => GetValue(TintProperty); set => SetValue(TintProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // Only the large annotated drawing animates; catalogue thumbnails stay still so paging is instant.
        if (change.Property == ModelProperty && ShowCallouts && change.NewValue != null && VisualRoot != null)
            _tween.Run(520, p => { _p = p; InvalidateVisual(); });
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _tween.Stop();
        _p = 1;
    }

    public override void Render(DrawingContext dc)
    {
        var m = Model;
        double w = Bounds.Width, h = Bounds.Height;
        if (m == null || w < 8 || h < 8) return;
        bool big = ShowCallouts;
        double padX = big ? 26 : 4, padTop = big ? 30 : 3, padBottom = big ? 34 : 4;
        if (ShowGrid)
        {
            Ink.Grid(dc, new Rect(0, 0, w, h), big ? 10 : 8);
            if (big) Ink.Corners(dc, new Rect(4.5, 4.5, w - 9, h - 9), Ink.Olive);
        }
        double s = Math.Min((w - padX * 2) / EquipmentArt.FrameW, (h - padTop - padBottom) / EquipmentArt.FrameH);
        if (s <= 0) return;
        double ox = (w - m.Length * s) / 2, ground = h - padBottom;
        double dh = EquipmentArt.DrawnHeight(m);
        double body = Math.Min(1, _p / .7), notes = Math.Clamp((_p - .45) / .55, 0, 1);

        if (ShowGrid)
            dc.DrawLine(Ink.Pen(Ink.Faint, 1), new Point(big ? 14 : 0, Math.Round(ground) + .5), new Point(w - (big ? 14 : 0), Math.Round(ground) + .5));

        using (dc.PushOpacity(body))
        using (dc.PushTransform(Matrix.CreateTranslation((1 - body) * -26, 0)))
            EquipmentArt.Draw(new Art(dc, s, ox, ground, Silhouette ? ArtMode.Silhouette : ArtMode.Profile, m.Category, Tint), m);

        if (!big || Silhouette) return;

        // dimension lines
        var dim = Ink.Pen(Ink.Muted, 1);
        using (dc.PushOpacity(notes))
        {
            double y = ground + 16, x0 = ox, x1 = ox + m.Length * s;
            dc.DrawLine(dim, new Point(x0, y), new Point(x0 + (x1 - x0) * notes, y));
            dc.DrawLine(dim, new Point(x0, y - 4), new Point(x0, y + 4));
            dc.DrawLine(dim, new Point(x1, y - 4), new Point(x1, y + 4));
            dc.Text($"LENGTH {m.Length:0.00} M", (x0 + x1) / 2, y + 3, Ink.MonoReg, 9.5, Ink.Muted, 0);
            double xr = Math.Min(w - 12, x1 + 14), yt = ground - dh * s;
            dc.DrawLine(dim, new Point(xr, ground), new Point(xr, ground - (ground - yt) * notes));
            dc.DrawLine(dim, new Point(xr - 4, ground), new Point(xr + 4, ground));
            dc.DrawLine(dim, new Point(xr - 4, yt), new Point(xr + 4, yt));
            using (dc.PushTransform(Matrix.CreateRotation(-Math.PI / 2) * Matrix.CreateTranslation(xr + 4, (ground + yt) / 2)))
                dc.Text($"H {dh:0.00} M", 0, 0, Ink.MonoReg, 9.5, Ink.Muted, 0);
        }

        // annotation leaders draw themselves on
        var leader = Ink.Pen(Ink.Orange, 1);
        var calls = EquipmentArt.Callouts(m);
        for (int i = 0; i < calls.Length; i++)
        {
            double t = Math.Clamp(notes * 1.6 - i * .25, 0, 1);
            if (t <= 0) continue;
            var a = new Point(ox + calls[i].X * m.Length * s, ground - calls[i].Y * dh * s);
            // a label that would run off the left edge is led out to the right instead
            double lw = Ink.Ft(calls[i].Label, Ink.MonoMed, 9.5, Ink.Charcoal).Width;
            bool right = calls[i].X > .5 || a.X - 34 - lw < 2;
            double ly = Math.Max(11, Math.Min(a.Y - 20, padTop - 6 + i * 13));
            var elbow = new Point(a.X + (right ? 14 : -14), ly);
            var end = new Point(elbow.X + (right ? 16 : -16), ly);
            dc.DrawEllipse(Ink.Orange, null, a, 2.5, 2.5);
            dc.DrawLine(leader, a, new Point(a.X + (elbow.X - a.X) * t, a.Y + (elbow.Y - a.Y) * t));
            if (t > .6)
            {
                dc.DrawLine(leader, elbow, end);
                using (dc.PushOpacity((t - .6) / .4))
                    dc.Text(calls[i].Label, end.X + (right ? 4 : -4), ly, Ink.MonoMed, 9.5, Ink.Charcoal, right ? -1 : 1, true);
            }
        }
    }
}

public class PartIllustration : Control
{
    public static readonly StyledProperty<PartKind> KindProperty = AvaloniaProperty.Register<PartIllustration, PartKind>(nameof(Kind));
    static PartIllustration() => AffectsRender<PartIllustration>(KindProperty);
    public PartKind Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }

    public override void Render(DrawingContext dc)
    {
        var r = new Rect(Bounds.Size);
        dc.DrawRectangle(Ink.Paper, Ink.Pen(Ink.SandDark, 1), r.Deflate(.5));
        Ink.Grid(dc, r.Deflate(1), 6);
        PartArt.Draw(dc, Kind, r.Deflate(Math.Min(r.Width, r.Height) * .12));
    }
}

public sealed record TimelineStep(string Label, string Date, bool Done, bool Current);

/// <summary>Delivery progress: a ruled line with a node per stage, horizontal when there is room and vertical when not.</summary>
public class StepTimeline : Control
{
    public static readonly StyledProperty<IReadOnlyList<TimelineStep>?> StepsProperty =
        AvaloniaProperty.Register<StepTimeline, IReadOnlyList<TimelineStep>?>(nameof(Steps));
    static StepTimeline()
    {
        AffectsRender<StepTimeline>(StepsProperty);
        AffectsMeasure<StepTimeline>(StepsProperty);
    }
    public IReadOnlyList<TimelineStep>? Steps { get => GetValue(StepsProperty); set => SetValue(StepsProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        int n = Steps?.Count ?? 0;
        double w = double.IsInfinity(availableSize.Width) ? 520 : availableSize.Width;
        return new Size(w, w < 430 ? n * 28 + 4 : 58);
    }

    public override void Render(DrawingContext dc)
    {
        var steps = Steps;
        if (steps == null || steps.Count == 0) return;
        double w = Bounds.Width;
        int n = steps.Count;
        bool vertical = w < 430;
        var done = Ink.Pen(Ink.Olive, 3);
        var todo = Ink.Pen(Ink.SandDark, 3);
        for (int i = 0; i < n; i++)
        {
            Point c = vertical ? new Point(11, 14 + i * 28) : new Point(w * (i + .5) / n, 14);
            if (i < n - 1)
            {
                Point c2 = vertical ? new Point(11, 14 + (i + 1) * 28) : new Point(w * (i + 1.5) / n, 14);
                dc.DrawLine(steps[i + 1].Done ? done : todo, c, c2);
            }
        }
        for (int i = 0; i < n; i++)
        {
            var s = steps[i];
            Point c = vertical ? new Point(11, 14 + i * 28) : new Point(w * (i + .5) / n, 14);
            dc.DrawRectangle(s.Current ? Ink.Orange : s.Done ? Ink.Olive : Ink.Paper, Ink.Pen(s.Done || s.Current ? Ink.Charcoal : Ink.Faint, 1.5),
                new Rect(c.X - 7, c.Y - 7, 14, 14));
            if (s.Done && !s.Current)
            {
                dc.DrawLine(Ink.Pen(Ink.White, 1.8), new Point(c.X - 3.5, c.Y), new Point(c.X - 1, c.Y + 3));
                dc.DrawLine(Ink.Pen(Ink.White, 1.8), new Point(c.X - 1, c.Y + 3), new Point(c.X + 4, c.Y - 3.5));
            }
            var fg = s.Done || s.Current ? Ink.Charcoal : Ink.Faint;
            if (vertical)
            {
                dc.Text(s.Label, 28, c.Y - 7, Ink.CondSemi, 13, fg);
                dc.Text(s.Date, w - 2, c.Y - 6, Ink.MonoReg, 10, Ink.Muted, 1);
            }
            else
            {
                dc.Text(s.Label, c.X, 25, Ink.CondSemi, 13, fg, 0);
                dc.Text(s.Date, c.X, 41, Ink.MonoReg, 9.5, Ink.Muted, 0);
            }
        }
    }
}

/// <summary>
/// Twelve reporting months with a selectable range (two handles) and an inspection cursor.
/// Every analysis chart reads the same three values, which is what keeps them synchronised.
/// </summary>
public class TimeRangeStrip : Control
{
    public static readonly StyledProperty<int> RangeStartProperty = AvaloniaProperty.Register<TimeRangeStrip, int>(nameof(RangeStart), 0, defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);
    public static readonly StyledProperty<int> RangeEndProperty = AvaloniaProperty.Register<TimeRangeStrip, int>(nameof(RangeEnd), 11, defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);
    public static readonly StyledProperty<int> CursorMonthProperty = AvaloniaProperty.Register<TimeRangeStrip, int>(nameof(CursorMonth), 11, defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);
    public static readonly StyledProperty<IReadOnlyList<double>?> ValuesProperty = AvaloniaProperty.Register<TimeRangeStrip, IReadOnlyList<double>?>(nameof(Values));

    int _drag; // 1 start handle, 2 end handle, 3 cursor

    static TimeRangeStrip() => AffectsRender<TimeRangeStrip>(RangeStartProperty, RangeEndProperty, CursorMonthProperty, ValuesProperty);

    public TimeRangeStrip() => Cursor = new Cursor(StandardCursorType.Hand);

    public int RangeStart { get => GetValue(RangeStartProperty); set => SetValue(RangeStartProperty, value); }
    public int RangeEnd { get => GetValue(RangeEndProperty); set => SetValue(RangeEndProperty, value); }
    public int CursorMonth { get => GetValue(CursorMonthProperty); set => SetValue(CursorMonthProperty, value); }
    public IReadOnlyList<double>? Values { get => GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width, 64);

    double Cell => Bounds.Width / 12;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        double x = e.GetPosition(this).X, y = e.GetPosition(this).Y;
        double xs = RangeStart * Cell, xe = (RangeEnd + 1) * Cell;
        if (y > 44 || Math.Abs(x - (CursorMonth + .5) * Cell) < 9 && y < 14) _drag = 3;
        else if (Math.Abs(x - xs) < 11) _drag = 1;
        else if (Math.Abs(x - xe) < 11) _drag = 2;
        else _drag = 3;
        e.Pointer.Capture(this);
        Track(x);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_drag != 0) Track(e.GetPosition(this).X);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _drag = 0;
        e.Pointer.Capture(null);
    }

    void Track(double x)
    {
        if (Cell <= 0) return;
        if (_drag == 1) SetCurrentValue(RangeStartProperty, Math.Clamp((int)Math.Round(x / Cell), 0, RangeEnd - 1));
        else if (_drag == 2) SetCurrentValue(RangeEndProperty, Math.Clamp((int)Math.Round(x / Cell) - 1, RangeStart + 1, 11));
        else SetCurrentValue(CursorMonthProperty, Math.Clamp((int)(x / Cell), 0, 11));
        if (CursorMonth < RangeStart) SetCurrentValue(CursorMonthProperty, RangeStart);
        if (CursorMonth > RangeEnd) SetCurrentValue(CursorMonthProperty, RangeEnd);
    }

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, cell = Cell;
        if (w < 20) return;
        var band = new Rect(0, 14, w, 30);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        dc.DrawRectangle(Ink.PaperDeep, null, band);
        dc.DrawRectangle(Ink.B("#B7BB93"), null, new Rect(RangeStart * cell, 14, (RangeEnd - RangeStart + 1) * cell, 30));
        var vals = Values;
        double max = 1;
        if (vals != null) foreach (var v in vals) max = Math.Max(max, v);
        for (int i = 0; i < 12; i++)
        {
            bool inRange = i >= RangeStart && i <= RangeEnd;
            if (vals != null && i < vals.Count)
            {
                double bh = 24 * vals[i] / max;
                dc.DrawRectangle(inRange ? Ink.Olive : Ink.Faint, null, new Rect(i * cell + cell * .2, 42 - bh, cell * .6, bh));
            }
            dc.DrawLine(Ink.Pen(Ink.B("#40404A2A"), 1), new Point(Math.Round(i * cell) + .5, 14), new Point(Math.Round(i * cell) + .5, 44));
            dc.Text(cell < 34 ? DataStore.MonthLabels[i][..1] : DataStore.MonthLabels[i], (i + .5) * cell, 47, Ink.MonoMed, 10, inRange ? Ink.Charcoal : Ink.Faint, 0);
        }
        dc.DrawRectangle(null, Ink.Pen(Ink.Olive, 1), new Rect(.5, 14.5, w - 1, 29));
        foreach (double hx in new[] { RangeStart * cell, (RangeEnd + 1) * cell })
        {
            double x = Math.Clamp(hx, 3, w - 3);
            dc.DrawRectangle(Ink.OliveDark, null, new Rect(x - 3, 10, 6, 38));
            dc.DrawLine(Ink.Pen(Ink.White, 1), new Point(x, 22), new Point(x, 36));
        }
        double cx = (CursorMonth + .5) * cell;
        dc.DrawLine(Ink.Pen(Ink.Orange, 2), new Point(cx, 6), new Point(cx, 46));
        var tri = new StreamGeometry();
        using (var c = tri.Open())
        {
            c.BeginFigure(new Point(cx - 6, 0), true);
            c.LineTo(new Point(cx + 6, 0));
            c.LineTo(new Point(cx, 9));
            c.EndFigure(true);
        }
        dc.DrawGeometry(Ink.Orange, null, tri);
    }
}
