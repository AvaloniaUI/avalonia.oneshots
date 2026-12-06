using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using LogicAnalyser.Models;
using LogicAnalyser.ViewModels;

namespace LogicAnalyser.Controls;

/// <summary>
/// The waveform timeline: ruler, sixteen traces, decoder lanes, cursors, trigger and bookmarks.
/// Everything is drawn directly; the level of detail follows the zoom.
/// </summary>
public sealed class WaveformView : Control
{
    public static readonly StyledProperty<MainViewModel?> ModelProperty =
        AvaloniaProperty.Register<WaveformView, MainViewModel?>(nameof(Model));

    private const double RulerH = 26;
    private const double ScrollW = 9;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static readonly Cursor CrossCursor = new(StandardCursorType.Cross);
    private static readonly Cursor ResizeCursor = new(StandardCursorType.SizeWestEast);
    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);
    private static readonly Cursor MoveCursor = new(StandardCursorType.SizeNorthSouth);
    private static readonly Cursor ArrowCursor = new(StandardCursorType.Arrow);

    private static readonly Pen CursorAPen = new(Ui.CursorA, 1);
    private static readonly Pen CursorBPen = new(Ui.CursorB, 1);
    private static readonly Pen TriggerPen = new(Ui.Amber, 1, new DashStyle(new double[] { 5, 4 }, 0));
    private static readonly Pen CrossPen = new(Ui.B(Color.Parse("#C9D6EA"), 0.55), 1);
    private static readonly Pen CrossFaintPen = new(Ui.B(Color.Parse("#C9D6EA"), 0.16), 1);
    private static readonly Pen MeasurePen = new(Ui.TextBright, 1);
    private static readonly Pen SelectPen = new(Ui.TextBright, 1.5);
    private static readonly Pen HoverPen = new(Ui.Accent, 1);
    private static readonly Pen AccentPen = new(Ui.Accent, 1);
    private static readonly Pen SamplePen = new(Ui.B(Color.Parse("#2A3C5E"), 0.35), 1);
    private static readonly IBrush CursorBand = Ui.B(Ui.AccentColor, 0.045);
    private static readonly IBrush LaneBg = Ui.B(Color.Parse("#050A16"), 0.55);
    private static readonly IBrush HoverBand = Ui.B(Color.Parse("#FFFFFF"), 0.028);
    private static readonly IBrush BoxBg = Ui.B(Color.Parse("#0B1528"), 0.96);
    private static readonly IBrush SegText = Ui.B("#EEF4FF");

    private enum Drag { None, Pan, CursorA, CursorB, Trigger, Bookmark, PendingReorder, Reorder, VScroll }

    private Drag _drag;
    private Point _dragStart, _last, _pointer;
    private bool _moved, _inside;
    private double _scrollStart;
    private Segment? _pressSeg;
    private ChannelViewModel? _dragChannel;
    private BusGroupViewModel? _dragGroup;
    private int _dragLane;
    private bool _dragIsLane;
    private BookmarkViewModel? _dragBookmark;

    private WaveRow? _hoverRow;
    private double _hoverSample;
    private bool _hoverSnapped;
    private Segment? _hoverSeg;
    private bool _pulseValid, _pulseClosed;
    private double _pulseA, _pulseB;
    private string _pulseText = "";

    static WaveformView()
    {
        FocusableProperty.OverrideDefaultValue<WaveformView>(true);
        ClipToBoundsProperty.OverrideDefaultValue<WaveformView>(true);
        AffectsRender<WaveformView>(ModelProperty);
    }

    public MainViewModel? Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    private double Gutter => Bounds.Width < 640 ? 84 : 138;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != ModelProperty) return;
        if (change.OldValue is MainViewModel old) old.Redraw -= InvalidateVisual;
        if (change.NewValue is MainViewModel m)
        {
            m.Redraw += InvalidateVisual;
            UpdateViewport();
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateViewport();
    }

    private void UpdateViewport()
    {
        if (Model == null || Bounds.Width < 10 || Bounds.Height < 10) return;
        Model.SetViewport(Bounds.Width - Gutter - ScrollW, Bounds.Height - RulerH);
    }

    // ───────────────────────── Rendering ─────────────────────────

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        ctx.FillRectangle(Ui.Bg0, new Rect(0, 0, w, h));
        var m = Model;
        if (m == null || w < 60 || h < 40) return;

        double g = Gutter, pw = m.PlotWidth, x0 = g, x1 = g + pw;
        var cap = m.Capture;
        double spp = m.SamplesPerPixel, vs = m.ViewStart, ve = vs + pw * spp;
        var plot = new Rect(x0, RulerH, pw, h - RulerH);

        // Ruler background and time grid
        ctx.FillRectangle(Ui.Panel, new Rect(0, 0, w, RulerH));
        double secPerPx = spp / cap.SampleRate;
        double step = NiceStep(secPerPx * 104, out int div);
        double tLeft = cap.TimeOf(vs);
        long k0 = (long)Math.Floor(tLeft / step);

        using (ctx.PushClip(new Rect(x0, 0, pw, h)))
        {
            for (long k = k0; ; k++)
            {
                double t = k * step;
                double x = x0 + (cap.SampleOf(t) - vs) / spp;
                if (x > x1) break;
                for (int j = 1; j < div; j++)
                {
                    double xm = Math.Round(x + j * step / div / secPerPx) + 0.5;
                    if (xm < x0 || xm > x1) continue;
                    ctx.DrawLine(Ui.GridMinor, new Point(xm, RulerH), new Point(xm, h));
                    ctx.DrawLine(Ui.TickPen, new Point(xm, RulerH - 4), new Point(xm, RulerH));
                }
                if (x < x0 - 1) continue;
                double xr = Math.Round(x) + 0.5;
                ctx.DrawLine(Ui.GridMajor, new Point(xr, RulerH), new Point(xr, h));
                ctx.DrawLine(Ui.TickPen, new Point(xr, RulerH - 9), new Point(xr, RulerH));
                ctx.DrawText(Ui.Txt(Fmt.Tick(t, step), Ui.Text, 10.5), new Point(xr + 4, 2));
            }

            // Individual sample boundaries once they are far enough apart
            if (spp <= 1.0 / 8)
            {
                for (double s = Math.Ceiling(vs); s <= ve; s++)
                {
                    double xs = Math.Round(x0 + (s - vs) / spp) + 0.5;
                    ctx.DrawLine(SamplePen, new Point(xs, RulerH), new Point(xs, h));
                }
            }
        }

        // Rows: traces and decoder lanes
        using (ctx.PushClip(plot))
        {
            foreach (var row in m.Rows)
            {
                double y = RulerH + row.Top - m.ScrollY;
                if (y + row.Height < RulerH || y > h) continue;
                var band = new Rect(x0, y, pw, row.Height);
                if (row.IsLane) ctx.FillRectangle(LaneBg, band);
                if (ReferenceEquals(row, _hoverRow) && _inside) ctx.FillRectangle(HoverBand, band);
                if (row.IsLane) DrawLane(ctx, m, row, x0, y, pw);
                else if (row.Channel != null) DrawTrace(ctx, m, row.Channel, x0, y, row.Height, pw);
                double yl = Math.Round(y + row.Height) - 0.5;
                ctx.DrawLine(Ui.RowLine, new Point(x0, yl), new Point(x1, yl));
            }
        }

        DrawGutter(ctx, m, g, h);

        // Markers that span the plot
        using (ctx.PushClip(new Rect(x0, 0, pw, h)))
        {
            foreach (var b in m.Bookmarks)
            {
                double x = Math.Round(x0 + (cap.SampleOf(b.Time) - vs) / spp) + 0.5;
                if (x < x0 - 200 || x > x1 + 2) continue;
                var style = Ui.Trace(b.Color);
                ctx.DrawLine(style.Dim, new Point(x, RulerH), new Point(x, h));
                var name = Ui.Txt(b.Name, Ui.Dark, 11, Ui.SansBold);
                ctx.FillRectangle(style.Solid, new Rect(x - 0.5, RulerH - 13, name.Width + 8, 13));
                ctx.DrawText(name, new Point(x + 3.5, RulerH - 13.5));
            }

            double trig = m.TriggerDragSample ?? cap.TriggerSample;
            double xt = Math.Round(x0 + (trig - vs) / spp) + 0.5;
            if (xt >= x0 - 8 && xt <= x1 + 8)
            {
                ctx.DrawLine(TriggerPen, new Point(xt, RulerH), new Point(xt, h));
                ctx.FillRectangle(Ui.Amber, new Rect(xt - 6.5, RulerH - 13, 13, 13));
                ctx.DrawText(Ui.Txt("T", Ui.Dark, 11, Ui.SansBold), new Point(xt - 2.6, RulerH - 13.5));
            }

            if (m.CursorsVisible)
            {
                double xa = Math.Round(x0 + (cap.SampleOf(m.CursorATime) - vs) / spp) + 0.5;
                double xb = Math.Round(x0 + (cap.SampleOf(m.CursorBTime) - vs) / spp) + 0.5;
                double lo = Math.Max(x0, Math.Min(xa, xb)), hi = Math.Min(x1, Math.Max(xa, xb));
                if (hi > lo) ctx.FillRectangle(CursorBand, new Rect(lo, RulerH, hi - lo, h - RulerH));
                DrawCursor(ctx, xa, h, CursorAPen, Ui.CursorA, "A");
                DrawCursor(ctx, xb, h, CursorBPen, Ui.CursorB, "B");
            }
        }

        // Ruler frame and the units of the current zoom level
        ctx.FillRectangle(Ui.Panel, new Rect(0, 0, g, RulerH));
        ctx.DrawText(Ui.Txt(Fmt.Duration(step) + "/div", Ui.TextDim, 10.5), new Point(8, 6));
        ctx.FillRectangle(Ui.Panel, new Rect(x1, 0, w - x1, RulerH));
        ctx.DrawLine(Ui.LinePen, new Point(0, RulerH - 0.5), new Point(w, RulerH - 0.5));
        ctx.DrawLine(Ui.LinePen, new Point(g - 0.5, 0), new Point(g - 0.5, h));

        DrawScrollbar(ctx, m, x1, h);
        if (_inside && _drag != Drag.Reorder && _drag != Drag.VScroll) DrawCrosshair(ctx, m, x0, x1, h);
    }

    private static double NiceStep(double raw, out int div)
    {
        double p = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        double f = raw / p;
        double nice = f <= 1 ? 1 : f <= 2 ? 2 : f <= 5 ? 5 : 10;
        div = nice == 2 ? 4 : 5;
        return nice * p;
    }

    private static void DrawCursor(DrawingContext ctx, double x, double h, Pen pen, IBrush brush, string label)
    {
        ctx.DrawLine(pen, new Point(x, RulerH - 13), new Point(x, h));
        ctx.FillRectangle(brush, new Rect(x - 6.5, RulerH - 13, 13, 13));
        ctx.DrawText(Ui.Txt(label, Ui.Dark, 11, Ui.SansBold), new Point(x - 3, RulerH - 13.5));
    }

    private void DrawTrace(DrawingContext ctx, MainViewModel m, ChannelViewModel ch, double x0, double top, double height, double pw)
    {
        var style = Ui.Trace(ch.Color);
        double yHi = Math.Round(top + 5) + 0.5, yLo = Math.Round(top + height - 6) + 0.5;
        if (ch.IsHighlighted) ctx.FillRectangle(style.Band, new Rect(x0, top, pw, height));

        if (!ch.IsEnabled)
        {
            double ym = Math.Round(top + height / 2) + 0.5;
            ctx.DrawLine(style.Dim, new Point(x0, ym), new Point(x0 + pw, ym));
            ctx.DrawText(Ui.Txt("NOT ACQUIRED", Ui.TextFaint, 10), new Point(x0 + 8, top + 6));
            return;
        }

        var d = m.Capture.Channels[ch.Index];
        double spp = m.SamplesPerPixel, vs = m.ViewStart;
        int sFirst = (int)Math.Floor(vs);
        int sLast = (int)Math.Min(int.MaxValue - 4, Math.Ceiling(vs + pw * spp));
        int i0 = d.LowerBound(sFirst + 1);
        int i1 = d.LowerBound(sLast + 1);
        bool level = d.LevelBefore(i0);
        int n = i1 - i0;

        var geo = new StreamGeometry();
        using (var gc = geo.Open())
        {
            double y = level ? yHi : yLo;
            gc.BeginFigure(new Point(x0, y), false);
            if (n <= pw * 0.6)
            {
                // Few enough edges to draw each one exactly where it happened.
                bool fill = n < 420;
                double xPrev = x0;
                for (int i = i0; i < i1; i++)
                {
                    double x = x0 + (d.Edges[i] - vs) / spp;
                    if (spp > 0.5) x = Math.Round(x) + 0.5;
                    if (fill && level && x > xPrev) ctx.FillRectangle(style.Fill, new Rect(xPrev, yHi, x - xPrev, yLo - yHi));
                    gc.LineTo(new Point(x, y));
                    level = !level;
                    y = level ? yHi : yLo;
                    gc.LineTo(new Point(x, y));
                    xPrev = x;
                }
                if (fill && level) ctx.FillRectangle(style.Fill, new Rect(xPrev, yHi, x0 + pw - xPrev, yLo - yHi));
            }
            else
            {
                // More edges than pixels: one column per pixel, activity drawn as a solid band.
                int idx = i0;
                double runStart = -1;
                for (int px = 0; px < pw; px++)
                {
                    int sEnd = (int)Math.Floor(vs + (px + 1) * spp) + 1;
                    int k = 0;
                    if (idx < i1 && d.Edges[idx] < sEnd)
                    {
                        int next = d.LowerBound(sEnd, idx);
                        k = next - idx;
                        idx = next;
                    }
                    double x = x0 + px + 0.5;
                    if (k >= 2)
                    {
                        if (runStart < 0) runStart = x0 + px;
                    }
                    else if (runStart >= 0)
                    {
                        ctx.FillRectangle(style.Dense, new Rect(runStart, yHi, x0 + px - runStart, yLo - yHi));
                        runStart = -1;
                    }
                    if (k == 0) continue;
                    gc.LineTo(new Point(x, y));
                    if (k >= 2)
                    {
                        gc.LineTo(new Point(x, yHi));
                        gc.LineTo(new Point(x, yLo));
                    }
                    if ((k & 1) != 0) level = !level;
                    y = level ? yHi : yLo;
                    gc.LineTo(new Point(x, y));
                }
                if (runStart >= 0) ctx.FillRectangle(style.Dense, new Rect(runStart, yHi, x0 + pw - runStart, yLo - yHi));
            }
            gc.LineTo(new Point(x0 + pw, y));
            gc.EndFigure(false);
        }

        ctx.DrawGeometry(null, ch.IsHighlighted ? style.GlowStrong : style.Glow, geo);
        ctx.DrawGeometry(null, style.Core, geo);
    }

    private void DrawLane(DrawingContext ctx, MainViewModel m, WaveRow row, double x0, double top, double pw)
    {
        var res = row.Group?.Result;
        if (res == null || row.Lane >= res.Lanes.Length) return;
        var segs = res.Lanes[row.Lane];
        if (segs.Count == 0)
        {
            string note = res.Status.Length > 0 ? res.Status : "NO ACTIVITY DECODED";
            if (row.Lane == 0) ctx.DrawText(Ui.Txt(note, Ui.TextFaint, 10), new Point(x0 + 8, top + 4));
            return;
        }

        double spp = m.SamplesPerPixel, vs = m.ViewStart, ve = vs + pw * spp;
        bool hex = m.IsHex;
        int lo = 0, hi = segs.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            if (segs[mid].End <= vs) lo = mid + 1;
            else hi = mid;
        }

        double yT = Math.Round(top + 3) + 0.5, yB = Math.Round(top + row.Height - 4) + 0.5;
        int lastPx = int.MinValue;
        for (int i = lo; i < segs.Count; i++)
        {
            var s = segs[i];
            if (s.Start > ve) break;
            double xa = Math.Max(x0 - 3, x0 + (s.Start - vs) / spp);
            double xb = Math.Min(x0 + pw + 3, x0 + (s.End - vs) / spp);
            double width = xb - xa;
            var style = Ui.Kinds[(int)s.Kind];
            bool selected = ReferenceEquals(s, m.SelectedSegment);
            bool inTx = s.Tx != null && ReferenceEquals(s.Tx, m.SelectedTx);

            if (width < 2.5)
            {
                int px = (int)xa;
                if (px == lastPx && !s.IsError) continue;
                lastPx = px;
                ctx.FillRectangle(style.Solid, new Rect(px, yT + (s.IsError ? 0 : 2), 1, yB - yT - (s.IsError ? 0 : 4)));
                continue;
            }

            var rect = new Rect(Math.Round(xa) + 0.5, yT, Math.Max(1, Math.Round(width) - 1), yB - yT);
            ctx.FillRectangle(style.Fill[selected ? 2 : inTx ? 1 : 0], rect);
            if (s.IsError && width > 7)
            {
                using (ctx.PushClip(rect))
                {
                    for (double hx = rect.X - rect.Height; hx < rect.Right; hx += 6)
                        ctx.DrawLine(style.Hatch, new Point(hx, rect.Bottom), new Point(hx + rect.Height, rect.Y));
                }
            }
            ctx.DrawRectangle(null, selected ? SelectPen : ReferenceEquals(s, _hoverSeg) ? HoverPen : style.Stroke, rect);

            if (width < 9) continue;
            var text = Ui.Txt(s.Label(hex, false), SegText, 10.5, Ui.MonoMedium);
            if (text.Width + 5 > width && s.Bits > 0) text = Ui.Txt(s.Label(hex, true), SegText, 10.5, Ui.MonoMedium);
            if (text.Width + 3 > width) continue;
            double visA = Math.Max(rect.X, x0), visB = Math.Min(rect.Right, x0 + pw);
            double tx = visB - visA >= text.Width + 4 ? visA + (visB - visA - text.Width) / 2 : rect.X + (rect.Width - text.Width) / 2;
            ctx.DrawText(text, new Point(tx, top + (row.Height - text.Height) / 2 - 0.5));
        }
    }

    private void DrawGutter(DrawingContext ctx, MainViewModel m, double g, double h)
    {
        ctx.FillRectangle(Ui.Panel, new Rect(0, RulerH, g, h - RulerH));
        bool wide = g > 100;
        using (ctx.PushClip(new Rect(0, RulerH, g - 1, h - RulerH)))
        {
            foreach (var row in m.Rows)
            {
                double y = RulerH + row.Top - m.ScrollY;
                if (y + row.Height < RulerH || y > h) continue;
                bool dragged = _drag == Drag.Reorder && (row.IsLane
                    ? _dragIsLane && row.Group == _dragGroup
                    : !_dragIsLane && row.Channel == _dragChannel);
                if (dragged) ctx.FillRectangle(Ui.PanelHi, new Rect(0, y, g, row.Height));

                if (row.IsLane && row.Group != null)
                {
                    var grp = row.Group;
                    ctx.FillRectangle(Ui.Recess, new Rect(0, y, g, row.Height));
                    double cy = y + row.Height / 2;
                    if (row.Lane == 0)
                    {
                        var tri = new StreamGeometry();
                        using (var gc = tri.Open())
                        {
                            if (grp.IsCollapsed)
                            {
                                gc.BeginFigure(new Point(6, cy - 4), true);
                                gc.LineTo(new Point(11, cy));
                                gc.LineTo(new Point(6, cy + 4));
                            }
                            else
                            {
                                gc.BeginFigure(new Point(4.5, cy - 2.5), true);
                                gc.LineTo(new Point(12.5, cy - 2.5));
                                gc.LineTo(new Point(8.5, cy + 3));
                            }
                            gc.EndFigure(true);
                        }
                        ctx.DrawGeometry(grp.HasError ? Ui.Red : Ui.Accent, null, tri);
                    }
                    string label = row.Lane == 0 ? grp.Name : row.Group.Result != null && row.Lane < row.Group.Result.LaneNames.Length
                        ? row.Group.Result.LaneNames[row.Lane] : "";
                    var ft = Ui.Txt(label, row.Lane == 0 ? Ui.Accent : Ui.TextDim, 12.5, Ui.SansBold);
                    ctx.DrawText(ft, new Point(17, y + (row.Height - ft.Height) / 2));
                    if (wide && row.Lane == 0)
                    {
                        string tag = BusGroupViewModel.DecoderShort[(int)grp.Decoder];
                        var tt = Ui.Txt(tag, Ui.TextFaint, 9.5);
                        ctx.FillRectangle(Ui.Recess, new Rect(g - tt.Width - 10, y + 1, tt.Width + 10, row.Height - 2));
                        ctx.DrawText(tt, new Point(g - tt.Width - 6, y + (row.Height - tt.Height) / 2));
                    }
                }
                else if (row.Channel != null)
                {
                    var ch = row.Channel;
                    var style = Ui.Trace(ch.Color);
                    ctx.FillRectangle(style.Solid, new Rect(0, y + 1, ch.IsHighlighted ? 5 : 3, row.Height - 2));
                    double nameX = 9;
                    if (row.Group != null)
                    {
                        ctx.DrawLine(Ui.LineHiPen, new Point(8.5, y), new Point(8.5, y + row.Height));
                        nameX = 14;
                    }
                    if (wide)
                    {
                        var tag = Ui.Txt(ch.Tag, Ui.TextFaint, 9.5);
                        ctx.DrawText(tag, new Point(nameX, y + (row.Height - tag.Height) / 2));
                        nameX += 25;
                    }
                    var name = Ui.Txt(ch.Name, ch.IsHighlighted ? Ui.TextBright : ch.IsEnabled ? Ui.Text : Ui.TextFaint, 13, Ui.Sans);
                    using (ctx.PushClip(new Rect(nameX, y, g - nameX - 20, row.Height)))
                        ctx.DrawText(name, new Point(nameX, y + (row.Height - name.Height) / 2));

                    // Logic state at the crosshair (or cursor A)
                    var box = new Rect(g - 17.5, Math.Round(y + (row.Height - 13) / 2) + 0.5, 12, 12);
                    if (ch.IsEnabled && ch.StateHigh)
                    {
                        ctx.FillRectangle(style.Solid, box);
                        ctx.DrawText(Ui.Txt("1", Ui.Dark, 10, Ui.MonoMedium), new Point(box.X + 3, box.Y - 0.5));
                    }
                    else
                    {
                        ctx.DrawRectangle(Ui.Recess, Ui.LineHiPen, box);
                        ctx.DrawText(Ui.Txt(ch.IsEnabled ? "0" : "-", Ui.TextDim, 10, Ui.MonoMedium), new Point(box.X + 3, box.Y - 0.5));
                    }
                }

                double yl = Math.Round(y + row.Height) - 0.5;
                ctx.DrawLine(Ui.RowLine, new Point(0, yl), new Point(g, yl));
                if (dragged) ctx.DrawRectangle(null, AccentPen, new Rect(0.5, y + 0.5, g - 2, row.Height - 1));
            }
        }
    }

    private static void DrawScrollbar(DrawingContext ctx, MainViewModel m, double x, double h)
    {
        double vh = h - RulerH;
        ctx.FillRectangle(Ui.Recess, new Rect(x, RulerH, ScrollW, vh));
        ctx.DrawLine(Ui.LinePen, new Point(x + 0.5, RulerH), new Point(x + 0.5, h));
        if (m.ContentHeight <= m.ViewHeight + 0.5) return;
        double th = Math.Max(18, vh * m.ViewHeight / m.ContentHeight);
        double ty = RulerH + (vh - th) * m.ScrollY / (m.ContentHeight - m.ViewHeight);
        ctx.FillRectangle(Ui.LineHi, new Rect(x + 2, ty, ScrollW - 3, th));
    }

    private void DrawCrosshair(DrawingContext ctx, MainViewModel m, double x0, double x1, double h)
    {
        var cap = m.Capture;
        double spp = m.SamplesPerPixel, vs = m.ViewStart;
        double x = Math.Round(x0 + (_hoverSample - vs) / spp) + 0.5;
        if (x < x0 || x > x1) return;

        ctx.DrawLine(CrossPen, new Point(x, RulerH), new Point(x, h));
        if (_pointer.Y > RulerH)
        {
            double yc = Math.Round(_pointer.Y) + 0.5;
            ctx.DrawLine(CrossFaintPen, new Point(x0, yc), new Point(x1, yc));
        }

        // Time read-out riding on the ruler
        var time = Ui.Txt(Fmt.Time(cap.TimeOf(_hoverSample)), Ui.Dark, 10.5, Ui.MonoMedium);
        double bx = Math.Clamp(x - time.Width / 2 - 4, x0, x1 - time.Width - 8);
        ctx.FillRectangle(_hoverSnapped ? Ui.Accent : Ui.Text, new Rect(bx, 0, time.Width + 8, 13));
        ctx.DrawText(time, new Point(bx + 4, -0.5));

        var row = _hoverRow;
        if (row == null) return;
        double ry = RulerH + row.Top - m.ScrollY;

        if (_hoverSnapped)
        {
            double cy = ry + row.Height / 2;
            var mark = new StreamGeometry();
            using (var gc = mark.Open())
            {
                gc.BeginFigure(new Point(x, cy - 4.5), true);
                gc.LineTo(new Point(x + 4.5, cy));
                gc.LineTo(new Point(x, cy + 4.5));
                gc.LineTo(new Point(x - 4.5, cy));
                gc.EndFigure(true);
            }
            ctx.DrawGeometry(Ui.Bg0, AccentPen, mark);
        }

        if (_drag != Drag.None && _drag != Drag.CursorA && _drag != Drag.CursorB) return;

        if (!row.IsLane && _pulseValid && _pulseText.Length > 0)
        {
            // Dimension line across the pulse under the pointer, with its measurements
            double xa = Math.Max(x0, x0 + (_pulseA - vs) / spp), xb = Math.Min(x1, x0 + (_pulseB - vs) / spp);
            double ym = Math.Round(ry + row.Height / 2) + 0.5;
            if (_pulseClosed && xb - xa > 3)
            {
                ctx.DrawLine(MeasurePen, new Point(xa, ym), new Point(xb, ym));
                ctx.DrawLine(MeasurePen, new Point(Math.Round(xa) + 0.5, ym - 4), new Point(Math.Round(xa) + 0.5, ym + 4));
                ctx.DrawLine(MeasurePen, new Point(Math.Round(xb) - 0.5, ym - 4), new Point(Math.Round(xb) - 0.5, ym + 4));
            }
            var ft = Ui.Txt(_pulseText, Ui.TextBright, 10.5, Ui.MonoMedium);
            double lx = Math.Clamp(_pointer.X + 12, x0 + 2, Math.Max(x0 + 2, x1 - ft.Width - 12));
            double ly = ry - 17 < RulerH ? ry + row.Height + 2 : ry - 17;
            var box = new Rect(Math.Round(lx) + 0.5, Math.Round(ly) + 0.5, ft.Width + 10, 15);
            ctx.DrawRectangle(BoxBg, Ui.LineHiPen, box);
            ctx.DrawText(ft, new Point(box.X + 5, box.Y + 0.5));
        }
        else if (row.IsLane && _hoverSeg != null && _drag == Drag.None)
        {
            DrawSegmentInfo(ctx, m, _hoverSeg, x0, x1, h);
        }
    }

    private void DrawSegmentInfo(DrawingContext ctx, MainViewModel m, Segment s, double x0, double x1, double h)
    {
        var cap = m.Capture;
        var style = Ui.Kinds[(int)s.Kind];
        var lines = new List<FormattedText> { Ui.Txt(s.Title.Length > 0 ? s.Title : s.Kind.ToString().ToUpperInvariant(), style.Solid, 12.5, Ui.SansBold) };
        if (s.Bits > 0)
        {
            string value = Fmt.Value(s.Value, s.Bits, true, true) + "  ·  " + s.Value.ToString(Inv);
            if (s.Bits <= 8) value += "  ·  " + Convert.ToString(s.Value, 2).PadLeft(s.Bits, '0') + "b";
            lines.Add(Ui.Txt(value, Ui.TextBright, 11, Ui.MonoMedium));
        }
        if (s.Detail.Length > 0)
            foreach (string part in s.Detail.Split('\n'))
                lines.Add(Ui.Txt(part, Ui.Text, 10.5));
        lines.Add(Ui.Txt(Fmt.Time(cap.TimeOf(s.Start)) + "   for " + Fmt.Duration((s.End - s.Start) / cap.SampleRate), Ui.TextDim, 10.5));
        if (s.Tx != null)
        {
            string tx = "TXN #" + s.Tx.Index.ToString("0000", Inv) + "  " + s.Tx.Event;
            lines.Add(Ui.Txt(tx, s.Tx.IsError ? Ui.Red : Ui.TextDim, 10.5));
        }

        double bw = 0, bh = 8;
        foreach (var l in lines)
        {
            bw = Math.Max(bw, l.Width);
            bh += l.Height + 1;
        }
        bw = Math.Min(bw + 16, Math.Max(120, x1 - x0 - 8));
        double bx = _pointer.X + 14, by = _pointer.Y + 16;
        if (bx + bw > x1 - 2) bx = Math.Max(x0 + 2, _pointer.X - bw - 10);
        if (by + bh > h - 2) by = Math.Max(RulerH + 2, _pointer.Y - bh - 10);
        var box = new Rect(Math.Round(bx) + 0.5, Math.Round(by) + 0.5, bw, bh);
        ctx.DrawRectangle(BoxBg, style.Stroke, box);
        ctx.FillRectangle(style.Solid, new Rect(box.X, box.Y, 3, box.Height));
        using (ctx.PushClip(box))
        {
            double ty = box.Y + 4;
            foreach (var l in lines)
            {
                ctx.DrawText(l, new Point(box.X + 10, ty));
                ty += l.Height + 1;
            }
        }
    }

    // ───────────────────────── Hit testing helpers ─────────────────────────

    private double SampleAtX(MainViewModel m, double x) =>
        Math.Clamp(m.ViewStart + (x - Gutter) * m.SamplesPerPixel, 0, m.Capture.SampleCount);

    private double XOf(MainViewModel m, double sample) => Gutter + (sample - m.ViewStart) / m.SamplesPerPixel;

    private WaveRow? RowAtPoint(MainViewModel m, Point p) => p.Y >= RulerH ? m.RowAt(p.Y - RulerH + m.ScrollY) : null;

    private static Segment? SegmentAt(MainViewModel m, WaveRow row, double sample)
    {
        var res = row.Group?.Result;
        if (!row.IsLane || res == null || row.Lane >= res.Lanes.Length) return null;
        var segs = res.Lanes[row.Lane];
        int lo = 0, hi = segs.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            if (segs[mid].End <= sample) lo = mid + 1;
            else hi = mid;
        }
        double reach = 3 * m.SamplesPerPixel;
        if (lo < segs.Count && segs[lo].Start <= sample + reach) return segs[lo];
        if (lo > 0 && segs[lo - 1].End >= sample - reach) return segs[lo - 1];
        return null;
    }

    private int CursorNear(MainViewModel m, double x)
    {
        if (!m.CursorsVisible) return -1;
        double da = Math.Abs(x - XOf(m, m.Capture.SampleOf(m.CursorATime)));
        double db = Math.Abs(x - XOf(m, m.Capture.SampleOf(m.CursorBTime)));
        if (da > 7 && db > 7) return -1;
        return da <= db ? 0 : 1;
    }

    private BookmarkViewModel? BookmarkFlagAt(MainViewModel m, Point p)
    {
        if (p.Y > RulerH) return null;
        foreach (var b in m.Bookmarks)
        {
            double x = XOf(m, m.Capture.SampleOf(b.Time));
            double width = Ui.Txt(b.Name, Ui.Dark, 11, Ui.SansBold).Width + 8;
            if (p.X >= x - 3 && p.X <= x + width) return b;
        }
        return null;
    }

    // ───────────────────────── Pointer input ─────────────────────────

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var m = Model;
        if (m == null) return;
        Focus();
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed && !point.Properties.IsMiddleButtonPressed) return;
        var p = point.Position;
        _dragStart = _last = _pointer = p;
        _moved = false;
        _pressSeg = null;
        _drag = Drag.None;
        double g = Gutter;

        if (p.X >= g + m.PlotWidth)
        {
            if (p.Y >= RulerH && m.ContentHeight > m.ViewHeight)
            {
                double vh = Bounds.Height - RulerH;
                double th = Math.Max(18, vh * m.ViewHeight / m.ContentHeight);
                double ty = RulerH + (vh - th) * m.ScrollY / (m.ContentHeight - m.ViewHeight);
                if (p.Y < ty || p.Y > ty + th)
                    m.SetScrollY((p.Y - RulerH - th / 2) / Math.Max(1, vh - th) * (m.ContentHeight - m.ViewHeight));
                _scrollStart = m.ScrollY;
                _drag = Drag.VScroll;
            }
        }
        else if (p.X < g)
        {
            var row = RowAtPoint(m, p);
            if (row != null)
            {
                _dragIsLane = row.IsLane;
                _dragChannel = row.IsLane ? null : row.Channel;
                _dragGroup = row.Group;
                _dragLane = row.Lane;
                _drag = Drag.PendingReorder;
            }
        }
        else
        {
            // Cursor A rests on the trigger by default: in the ruler the trigger marker wins,
            // below it the cursor line does, so both stay reachable.
            bool onTrigger = p.Y < RulerH && Math.Abs(p.X - XOf(m, m.Capture.TriggerSample)) <= 6;
            int cursor = onTrigger ? -1 : CursorNear(m, p.X);
            if (cursor >= 0 && e.ClickCount < 2) _drag = cursor == 0 ? Drag.CursorA : Drag.CursorB;
            else if (p.Y < RulerH)
            {
                var b = onTrigger ? null : BookmarkFlagAt(m, p);
                if (b != null)
                {
                    _dragBookmark = b;
                    _drag = Drag.Bookmark;
                }
                else if (onTrigger) _drag = Drag.Trigger;
                else _drag = Drag.Pan;
            }
            else
            {
                if (e.ClickCount == 2 && _pulseValid && _pulseClosed)
                {
                    m.SetCursors(_pulseA, _pulseB);
                    e.Handled = true;
                    return;
                }
                var row = RowAtPoint(m, p);
                if (row != null) _pressSeg = SegmentAt(m, row, SampleAtX(m, p.X));
                _drag = Drag.Pan;
            }
        }

        if (_drag == Drag.None) return;
        e.Pointer.Capture(this);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var m = Model;
        if (m == null) return;
        var p = e.GetPosition(this);
        _pointer = p;
        _inside = true;

        if (_drag != Drag.None)
        {
            double dx = p.X - _last.X, dy = p.Y - _last.Y;
            if (!_moved && (Math.Abs(p.X - _dragStart.X) > 4 || Math.Abs(p.Y - _dragStart.Y) > 4)) _moved = true;
            switch (_drag)
            {
                case Drag.Pan:
                    if (_moved)
                    {
                        m.PanByPixels(-dx);
                        if (m.ContentHeight > m.ViewHeight) m.ScrollBy(-dy);
                    }
                    break;
                case Drag.CursorA:
                case Drag.CursorB:
                    m.SetCursor(_drag == Drag.CursorA ? 0 : 1, m.Snap(SampleAtX(m, p.X), RowAtPoint(m, p), out _));
                    break;
                case Drag.Trigger:
                    m.DragTrigger(Math.Round(SampleAtX(m, p.X)));
                    break;
                case Drag.Bookmark:
                    if (_dragBookmark != null) m.MoveBookmark(_dragBookmark, m.Snap(SampleAtX(m, p.X), null, out _));
                    break;
                case Drag.PendingReorder:
                    if (_moved) _drag = Drag.Reorder;
                    break;
                case Drag.Reorder:
                    var row = m.FindRow(_dragChannel, _dragGroup, _dragLane);
                    if (row != null) m.DragReorder(row, p.Y - RulerH + m.ScrollY);
                    break;
                case Drag.VScroll:
                    double vh = Bounds.Height - RulerH;
                    double th = Math.Max(18, vh * m.ViewHeight / Math.Max(1, m.ContentHeight));
                    m.SetScrollY(_scrollStart + (p.Y - _dragStart.Y) / Math.Max(1, vh - th) * (m.ContentHeight - m.ViewHeight));
                    break;
            }
            _last = p;
        }

        UpdateHover(m, p);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var m = Model;
        var drag = _drag;
        _drag = Drag.None;
        e.Pointer.Capture(null);
        if (m == null) return;

        switch (drag)
        {
            case Drag.Pan:
                if (!_moved && _pressSeg != null) m.SelectSegment(_pressSeg);
                break;
            case Drag.Trigger:
                m.DropTrigger();
                break;
            case Drag.PendingReorder:
                if (_dragIsLane && _dragGroup != null) _dragGroup.IsCollapsed = !_dragGroup.IsCollapsed;
                break;
            case Drag.Reorder:
                m.EndReorder();
                break;
        }
        _pressSeg = null;
        _dragBookmark = null;
        UpdateHover(m, e.GetPosition(this));
        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_drag == Drag.Reorder) Model?.EndReorder();
        if (_drag == Drag.Trigger) Model?.DropTrigger();
        _drag = Drag.None;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_drag != Drag.None) return;
        _inside = false;
        _hoverRow = null;
        _hoverSeg = null;
        _pulseValid = false;
        Model?.ClearPulse();
        Model?.SetHover(null, "");
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var m = Model;
        if (m == null) return;
        var p = e.GetPosition(this);
        var d = e.Delta;
        bool ctrl = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        bool shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;

        if (p.X < Gutter || ctrl) m.ScrollBy(-d.Y * 44);
        else if (shift || Math.Abs(d.X) > Math.Abs(d.Y)) m.PanByPixels(-(Math.Abs(d.X) > Math.Abs(d.Y) ? d.X : d.Y) * 70);
        else m.ZoomAt(Math.Pow(0.74, d.Y), Math.Clamp(p.X - Gutter, 0, m.PlotWidth), true);

        UpdateHover(m, p);
        e.Handled = true;
    }

    private void UpdateHover(MainViewModel m, Point p)
    {
        double g = Gutter;
        var cap = m.Capture;
        bool inPlot = p.X >= g && p.X <= g + m.PlotWidth && p.Y >= 0 && p.Y <= Bounds.Height;
        if (!inPlot)
        {
            _hoverRow = RowAtPoint(m, p);
            _hoverSeg = null;
            _pulseValid = false;
            _inside = false;
            m.ClearPulse();
            m.SetHover(null, "");
            if (_drag == Drag.None)
                Cursor = p.X < g && p.Y >= RulerH && _hoverRow != null ? MoveCursor : ArrowCursor;
            return;
        }

        _inside = true;
        var row = RowAtPoint(m, p);
        double raw = SampleAtX(m, p.X);
        double s = m.Snap(raw, row, out bool snapped);
        _hoverRow = row;
        _hoverSample = s;
        _hoverSnapped = snapped;
        _hoverSeg = row is { IsLane: true } ? SegmentAt(m, row, raw) : null;
        _pulseValid = false;
        _pulseText = "";

        string state = "";
        if (row is { IsLane: false, Channel: { IsEnabled: true } ch })
        {
            var d = cap.Channels[ch.Index];
            int idx = d.LowerBound((int)Math.Floor(raw) + 1);
            bool level = d.LevelBefore(idx);
            bool hasA = idx > 0, hasB = idx < d.Edges.Length;
            state = "   " + ch.Name + " = " + (level ? "1" : "0");
            if (hasA || hasB)
            {
                _pulseValid = true;
                _pulseClosed = hasA && hasB;
                _pulseA = hasA ? d.Edges[idx - 1] : 0;
                _pulseB = hasB ? d.Edges[idx] : cap.SampleCount;
                double width = _pulseClosed ? (_pulseB - _pulseA) / cap.SampleRate : 0;
                double period = 0, duty = 0;
                if (_pulseClosed)
                {
                    if (idx + 1 < d.Edges.Length) period = (d.Edges[idx + 1] - _pulseA) / cap.SampleRate;
                    else if (idx >= 2) period = (_pulseB - d.Edges[idx - 2]) / cap.SampleRate;
                    if (period > 0) duty = level ? width / period : 1 - width / period;
                    _pulseText = "W " + Fmt.Duration(width);
                    if (period > 0)
                        _pulseText += "   T " + Fmt.Duration(period) + "   " + Fmt.Frequency(1 / period) + "   D " + (duty * 100).ToString("0.0", Inv) + " %";
                }
                m.SetPulse(ch.Name + (level ? "  HIGH" : "  LOW"), width, period, duty);
            }
            else m.ClearPulse();
        }
        else m.ClearPulse();

        m.SetHover(s, "T " + Fmt.Time(cap.TimeOf(s)) + state + (snapped ? "   SNAP" : ""));

        if (_drag != Drag.None) return;
        if (CursorNear(m, p.X) >= 0) Cursor = ResizeCursor;
        else if (p.Y < RulerH)
            Cursor = BookmarkFlagAt(m, p) != null || Math.Abs(p.X - XOf(m, cap.TriggerSample)) <= 8 ? ResizeCursor : ArrowCursor;
        else Cursor = _hoverSeg != null ? HandCursor : CrossCursor;
    }
}
