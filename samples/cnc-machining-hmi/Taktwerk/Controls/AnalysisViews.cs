using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Taktwerk.Sim;

namespace Taktwerk.Controls;

/// <summary>
/// The analysis cursor shared by every chart. One instance, because there is one machine: each chart
/// overlay reads it, and whichever overlay is dragged writes it.
/// </summary>
public sealed class CursorLink
{
    public static readonly CursorLink Shared = new();

    public Machine? Machine { get; private set; }
    public double Cursor { get; private set; }
    public int SelectedSpan { get; private set; } = -1;

    /// <summary>Vertical range of each channel: load, power, vibration, temperature, feed.</summary>
    public double[] Min { get; } = { 0, 0, 0, 20, 0 };

    public double[] Max { get; } = { 125, 20, 4, 40, 4000 };

    /// <summary>Spacing of the time grid in minutes.</summary>
    public double StepMinutes { get; set; } = 5;

    /// <summary>Raised when anything an overlay draws has changed.</summary>
    public event Action? Changed;

    /// <summary>Raised when the user drags the cursor on a chart.</summary>
    public event Action<double>? Dragged;

    public void Attach(Machine machine)
    {
        Machine = machine;
        Changed?.Invoke();
    }

    public void Set(double cursor, int selectedSpan)
    {
        if (cursor == Cursor && selectedSpan == SelectedSpan) return;
        Cursor = cursor;
        SelectedSpan = selectedSpan;
        Changed?.Invoke();
    }

    public void Refresh() => Changed?.Invoke();
    public void Drag(double t) => Dragged?.Invoke(t);
}

/// <summary>
/// Sits in a chart's plot area and draws what the charts have in common: anomaly bands, the
/// programme clock and the draggable cursor with the channel's value at that instant.
/// </summary>
public sealed class ChartCursor : Control
{
    public static readonly StyledProperty<int> ChannelProperty = AvaloniaProperty.Register<ChartCursor, int>(nameof(Channel));
    public static readonly StyledProperty<string> TitleProperty = AvaloniaProperty.Register<ChartCursor, string>(nameof(Title), "");
    public static readonly StyledProperty<bool> ShowTimeProperty = AvaloniaProperty.Register<ChartCursor, bool>(nameof(ShowTime));
    public static readonly StyledProperty<string> FormatProperty = AvaloniaProperty.Register<ChartCursor, string>(nameof(Format), "0.0");
    public static readonly StyledProperty<Color> ColorProperty = AvaloniaProperty.Register<ChartCursor, Color>(nameof(Color), Color.FromUInt32(Ui.Ice));

    private bool _drag;

    /// <summary>0 load, 1 power, 2 vibration, 3 temperature, 4 feed.</summary>
    public int Channel
    {
        get => GetValue(ChannelProperty);
        set => SetValue(ChannelProperty, value);
    }

    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>Draws the time scale along the bottom edge. Set on the lowest chart.</summary>
    public bool ShowTime
    {
        get => GetValue(ShowTimeProperty);
        set => SetValue(ShowTimeProperty, value);
    }

    public string Format
    {
        get => GetValue(FormatProperty);
        set => SetValue(FormatProperty, value);
    }

    public Color Color
    {
        get => GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    public ChartCursor()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.SizeWestEast);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        CursorLink.Shared.Changed += InvalidateVisual;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        CursorLink.Shared.Changed -= InvalidateVisual;
    }

    public static double Value(Machine m, int channel, double t)
    {
        var r = m.Read(t, false);
        return channel switch
        {
            0 => r.Load,
            1 => r.Power,
            2 => r.Vib,
            3 => r.Temp,
            _ => r.Feed
        };
    }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        context.FillRectangle(Brushes.Transparent, new Rect(0, 0, w, h));
        var link = CursorLink.Shared;
        var m = link.Machine;
        if (m == null || m.Prog.Moves.Length == 0 || w < 4) return;
        double total = m.Total;
        double X(double t) => t / total * w;

        int ch = Math.Clamp(Channel, 0, 4);
        double lo = link.Min[ch], hi = link.Max[ch];

        // Legend and scale, drawn here so every chart keeps an identical plot area
        var title = Ui.Text(Title, Ui.Display(), 13, new SolidColorBrush(Color));
        context.DrawText(title, new Point(6, 2));
        var scale = Ui.Text(string.Create(Geo.Inv, $"{lo:0.#} – {hi:0.#}"), Ui.Mono(), 10, Ui.Brush(Ui.Dim));
        context.DrawText(scale, new Point(12 + title.Width, 4));
        if (ShowTime)
        {
            double step = Math.Max(0.5, link.StepMinutes);
            for (double mnt = step; mnt * 60 < total - 20; mnt += step)
            {
                var tl = Ui.Text(string.Create(Geo.Inv, $"{mnt:0} min"), Ui.Mono(), 9.5, Ui.Brush(Ui.Dim));
                var at = new Point(X(mnt * 60) + 3, h - tl.Height - 1);
                context.FillRectangle(Ui.Brush(Ui.Graphite0, 0.72), new Rect(at.X - 2, at.Y, tl.Width + 4, tl.Height));
                context.DrawText(tl, at);
            }
        }

        // Operation boundaries
        foreach (var op in m.Prog.Ops)
            if (op.Index > 0)
                context.DrawLine(Ui.Pen(0x24FFFFFF, 1), new Point(X(op.T0), 0), new Point(X(op.T0), h));

        // Anomalies
        for (int i = 0; i < m.Tele.Spans.Length; i++)
        {
            var s = m.Tele.Spans[i];
            double x0 = X(s.T0), x1 = Math.Max(x0 + 3, X(s.T1));
            bool sel = i == link.SelectedSpan;
            context.FillRectangle(Ui.Brush(Ui.Amber, sel ? 0.30 : 0.14), new Rect(x0, 0, x1 - x0, h));
            context.FillRectangle(Ui.Brush(Ui.Amber), new Rect(x0, 0, x1 - x0, 2));
            if (sel) context.DrawRectangle(null, Ui.Pen(Ui.Amber, 1), new Rect(x0 + 0.5, 0.5, x1 - x0 - 1, h - 1));
        }

        // Programme clock
        double px = X(m.Time);
        context.DrawLine(new Pen(Ui.Brush(Ui.Cyan, 0.75), 1, new DashStyle(new double[] { 3, 3 }, 0)), new Point(px, 0), new Point(px, h));

        // Cursor with the value of this channel
        double cx = X(link.Cursor);
        context.DrawLine(Ui.Pen(Ui.Orange, 1.5), new Point(cx, 0), new Point(cx, h));
        double v = Value(m, Channel, link.Cursor);
        double span = Math.Max(1e-9, hi - lo);
        double cy = h * (1 - Math.Clamp((v - lo) / span, 0, 1));
        context.DrawEllipse(Ui.Brush(Ui.Graphite0), new Pen(new SolidColorBrush(Color), 2), new Point(cx, cy), 4, 4);
        var ft = Ui.Text(v.ToString(Format, Geo.Inv), Ui.Mono(FontWeight.SemiBold), 11, Ui.Brush(Ui.Graphite0));
        double lw = ft.Width + 8, lx = cx + 7;
        if (lx + lw > w) lx = cx - 7 - lw;
        double ly = Math.Clamp(cy - 8, 1, h - 17);
        context.FillRectangle(Ui.Brush(Ui.Orange), new Rect(lx, ly, lw, 16));
        context.DrawText(ft, new Point(lx + 4, ly + 0.5));
    }

    private void DragTo(PointerEventArgs e)
    {
        var m = CursorLink.Shared.Machine;
        if (m == null || Bounds.Width < 4) return;
        CursorLink.Shared.Drag(Math.Clamp(e.GetPosition(this).X / Bounds.Width, 0, 1) * m.Total);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _drag = true;
        e.Pointer.Capture(this);
        e.Handled = true;
        DragTo(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_drag) DragTo(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _drag = false;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _drag = false;
    }
}

/// <summary>
/// Plan view of the part showing where the tool was at the analysis cursor, the path that led
/// there and where each anomaly happened.
/// </summary>
public sealed class PositionMap : Control
{
    private ProjectDef? _project;
    private WriteableBitmap? _bitmap;
    private const int Bw = 240, Bh = 160;

    public PositionMap()
    {
        ClipToBounds = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        CursorLink.Shared.Changed += InvalidateVisual;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        CursorLink.Shared.Changed -= InvalidateVisual;
    }

    private static Vec3 PosAt(Programme prog, double t)
    {
        ref readonly var mv = ref prog.Moves[prog.FindMove(t)];
        double f = mv.T1 > mv.T0 ? Math.Clamp((t - mv.T0) / (mv.T1 - mv.T0), 0, 1) : 1;
        return Vec3.Lerp(mv.A, mv.B, f);
    }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        context.FillRectangle(Ui.Brush(Ui.Graphite1), new Rect(0, 0, w, h));
        var link = CursorLink.Shared;
        var m = link.Machine;
        if (m == null || m.Prog.Moves.Length == 0 || w < 30 || h < 30) return;
        var p = m.Project;
        if (!ReferenceEquals(p, _project))
        {
            _bitmap?.Dispose();
            _project = p;
            _bitmap = TimelineView.ToBitmap(Preview.RenderTarget(p, Bw, Bh), Bw, Bh);
        }

        // The preview bitmap and this control share one mapping from work coordinates
        double k = Math.Min((w - 12) / Bw, (h - 12) / Bh);
        double dw = Bw * k, dh = Bh * k, dx = (w - dw) / 2, dy = (h - dh) / 2;
        double mmPerPx = Math.Max(p.SizeX / (Bw - 4), p.SizeY / (Bh - 4));
        Point Map(Vec3 v) => new(dx + (v.X / mmPerPx + Bw / 2.0) * k, dy + (Bh / 2.0 - v.Y / mmPerPx) * k);

        // Grid
        for (double g = -200; g <= 200; g += 20)
        {
            var a = Map(new Vec3(g, 0, 0));
            var b = Map(new Vec3(0, g, 0));
            if (a.X > 0 && a.X < w) context.DrawLine(Ui.Pen(0x12FFFFFF, 1), new Point(a.X, 0), new Point(a.X, h));
            if (b.Y > 0 && b.Y < h) context.DrawLine(Ui.Pen(0x12FFFFFF, 1), new Point(0, b.Y), new Point(w, b.Y));
        }

        if (_bitmap != null)
            using (context.PushOpacity(0.8))
                context.DrawImage(_bitmap, new Rect(0, 0, Bw, Bh), new Rect(dx, dy, dw, dh));

        // Path over the two minutes before the cursor
        double t = link.Cursor;
        var trail = new StreamGeometry();
        using (var g = trail.Open())
        {
            bool open = false;
            for (int i = 80; i >= 0; i--)
            {
                double tt = t - i * 1.5;
                if (tt < 0) continue;
                var pt = Map(PosAt(m.Prog, tt));
                if (!open)
                {
                    g.BeginFigure(pt, false);
                    open = true;
                }
                else
                {
                    g.LineTo(pt);
                }
            }

            if (open) g.EndFigure(false);
        }

        context.DrawGeometry(null, Ui.Pen(Ui.Brush(Ui.Cyan, 0.8).Color.ToUInt32(), 1.2), trail);

        // Anomalies
        for (int i = 0; i < m.Tele.Spans.Length; i++)
        {
            var s = m.Tele.Spans[i];
            var c = Map(s.Pos);
            bool sel = i == link.SelectedSpan;
            double r = sel ? 7 : 5;
            context.DrawGeometry(Ui.Brush(Ui.Amber, sel ? 1 : 0.55), Ui.Pen(Ui.Graphite0, 1),
                Ui.Polygon(new Point(c.X, c.Y - r), new Point(c.X + r, c.Y), new Point(c.X, c.Y + r), new Point(c.X - r, c.Y)));
        }

        // Tool at the cursor
        var tp = PosAt(m.Prog, t);
        var tc = Map(tp);
        var tool = ToolLibrary.T(m.Prog.Moves[m.Prog.FindMove(t)].Tool);
        double tr = Math.Max(3, tool.Radius / mmPerPx * k);
        context.DrawEllipse(Ui.Brush(Ui.Orange, 0.25), Ui.Pen(Ui.Orange, 1.5), tc, tr, tr);
        context.DrawLine(Ui.Pen(Ui.Orange, 1), new Point(tc.X - tr - 5, tc.Y), new Point(tc.X + tr + 5, tc.Y));
        context.DrawLine(Ui.Pen(Ui.Orange, 1), new Point(tc.X, tc.Y - tr - 5), new Point(tc.X, tc.Y + tr + 5));

        var txt = Ui.Text(string.Create(Geo.Inv, $"X{tp.X,8:0.000}  Y{tp.Y,8:0.000}  Z{tp.Z,8:0.000}"), Ui.Mono(), 10.5, Ui.Brush(Ui.Ice));
        context.FillRectangle(Ui.Brush(Ui.Graphite0, 0.78), new Rect(0, h - txt.Height - 8, w, txt.Height + 8));
        context.DrawText(txt, new Point(6, h - txt.Height - 4));
    }
}
