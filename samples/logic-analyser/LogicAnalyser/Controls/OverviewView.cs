using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using LogicAnalyser.ViewModels;

namespace LogicAnalyser.Controls;

/// <summary>
/// Miniature map of the whole capture buffer. The activity of every channel is rasterised once
/// per capture into a bitmap; the viewport window on top of it can be dragged and resized.
/// </summary>
public sealed class OverviewView : Control
{
    public static readonly StyledProperty<MainViewModel?> ModelProperty =
        AvaloniaProperty.Register<OverviewView, MainViewModel?>(nameof(Model));

    private const double Pad = 3;
    private static readonly Cursor ResizeCursor = new(StandardCursorType.SizeWestEast);
    private static readonly Cursor MoveCursor = new(StandardCursorType.SizeAll);
    private static readonly Cursor ArrowCursor = new(StandardCursorType.Arrow);
    private static readonly IBrush Shade = Ui.B(Color.Parse("#070D1C"), 0.62);
    private static readonly IBrush Window = Ui.B(Ui.AccentColor, 0.07);
    private static readonly Pen WindowPen = new(Ui.Accent, 1);
    private static readonly Pen AmberPen = new(Ui.Amber, 1);
    private static readonly Pen CursorAPen = new(Ui.CursorA, 1);
    private static readonly Pen CursorBPen = new(Ui.CursorB, 1);

    private enum Drag { None, Move, Left, Right }

    private WriteableBitmap? _bitmap;
    private int _bitmapVersion = -1;
    private int _bitmapWidth, _bitmapHeight;
    private Drag _drag;
    private double _grabOffset;

    static OverviewView()
    {
        ClipToBoundsProperty.OverrideDefaultValue<OverviewView>(true);
        AffectsRender<OverviewView>(ModelProperty);
    }

    public MainViewModel? Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != ModelProperty) return;
        if (change.OldValue is MainViewModel old) old.Redraw -= InvalidateVisual;
        if (change.NewValue is MainViewModel m) m.Redraw += InvalidateVisual;
    }

    private double MapWidth => Math.Max(1, Bounds.Width - 2 * Pad);

    private double XOf(MainViewModel m, double sample) => Pad + sample / m.Capture.SampleCount * MapWidth;

    private double SampleOf(MainViewModel m, double x) => Math.Clamp((x - Pad) / MapWidth, 0, 1) * m.Capture.SampleCount;

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        ctx.FillRectangle(Ui.Recess, new Rect(0, 0, w, h));
        var m = Model;
        if (m == null || w < 20 || h < 8) return;
        var cap = m.Capture;

        int bw = (int)Math.Max(8, Math.Round(MapWidth)), bh = (int)Math.Max(4, Math.Round(h - 2 * Pad));
        if (_bitmap == null || _bitmapVersion != m.OverviewVersion || bw != _bitmapWidth || bh != _bitmapHeight)
        {
            BuildBitmap(m, bw, bh);
            _bitmapVersion = m.OverviewVersion;
        }
        if (_bitmap != null) ctx.DrawImage(_bitmap, new Rect(0, 0, bw, bh), new Rect(Pad, Pad, MapWidth, h - 2 * Pad));

        // Decode errors along the top edge
        foreach (var t in m.AllTransactions)
        {
            if (!t.IsError) continue;
            double x = Math.Floor(XOf(m, t.Start));
            ctx.FillRectangle(Ui.Red, new Rect(x, 0, 2, 4));
        }

        double xa = XOf(m, m.ViewStart), xb = XOf(m, m.ViewEnd);
        if (xb - xa < 3)
        {
            double c = (xa + xb) / 2;
            xa = c - 1.5;
            xb = c + 1.5;
        }
        ctx.FillRectangle(Shade, new Rect(0, 0, Math.Max(0, xa), h));
        ctx.FillRectangle(Shade, new Rect(xb, 0, Math.Max(0, w - xb), h));
        var win = new Rect(Math.Round(xa) + 0.5, 0.5, Math.Max(2, Math.Round(xb - xa) - 1), h - 1);
        ctx.DrawRectangle(Window, WindowPen, win);
        if (win.Width > 14)
        {
            ctx.FillRectangle(Ui.Accent, new Rect(win.X, h / 2 - 6, 2, 12));
            ctx.FillRectangle(Ui.Accent, new Rect(win.Right - 2, h / 2 - 6, 2, 12));
        }

        double xt = Math.Round(XOf(m, m.TriggerDragSample ?? cap.TriggerSample)) + 0.5;
        ctx.DrawLine(AmberPen, new Point(xt, 0), new Point(xt, h));
        foreach (var b in m.Bookmarks)
        {
            double x = Math.Round(XOf(m, cap.SampleOf(b.Time)));
            ctx.FillRectangle(b.Brush, new Rect(x - 1, h - 6, 3, 6));
        }
        if (m.CursorsVisible)
        {
            double ca = Math.Round(XOf(m, cap.SampleOf(m.CursorATime))) + 0.5, cb = Math.Round(XOf(m, cap.SampleOf(m.CursorBTime))) + 0.5;
            ctx.DrawLine(CursorAPen, new Point(ca, 0), new Point(ca, 7));
            ctx.DrawLine(CursorBPen, new Point(cb, 0), new Point(cb, 7));
        }
    }

    private static int Pack(Color c, double k) =>
        unchecked((int)(0xFF000000u | ((uint)(c.R * k) << 16) | ((uint)(c.G * k) << 8) | (uint)(c.B * k)));

    private void BuildBitmap(MainViewModel m, int bw, int bh)
    {
        var cap = m.Capture;
        var pixels = new int[bw * bh];
        int background = unchecked((int)0xFF0B1528);
        Array.Fill(pixels, background);

        int rows = 0;
        foreach (var c in m.ChannelList) if (c.IsVisible) rows++;
        if (rows > 0)
        {
            double rowH = (double)bh / rows;
            double perPx = (double)cap.SampleCount / bw;
            int r = 0;
            foreach (var c in m.ChannelList)
            {
                if (!c.IsVisible) continue;
                int y0 = (int)Math.Floor(r * rowH), y1 = Math.Max(y0 + 1, (int)Math.Floor((r + 1) * rowH) - (rowH >= 3 ? 1 : 0));
                r++;
                if (!c.IsEnabled) continue;
                var d = cap.Channels[c.Index];
                int busy = Pack(c.Color, 0.95), high = Pack(c.Color, 0.42), low = Pack(c.Color, 0.13);
                int idx = 0;
                bool level = d.Initial;
                for (int x = 0; x < bw; x++)
                {
                    int sEnd = (int)Math.Floor((x + 1) * perPx);
                    int next = idx < d.Edges.Length && d.Edges[idx] < sEnd ? d.LowerBound(sEnd, idx) : idx;
                    int k = next - idx;
                    idx = next;
                    int colour = k > 0 ? busy : level ? high : low;
                    if ((k & 1) != 0) level = !level;
                    for (int y = y0; y < y1 && y < bh; y++) pixels[y * bw + x] = colour;
                }
            }
        }

        if (_bitmap == null || bw != _bitmapWidth || bh != _bitmapHeight)
        {
            _bitmap?.Dispose();
            _bitmap = new WriteableBitmap(new PixelSize(bw, bh), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
            _bitmapWidth = bw;
            _bitmapHeight = bh;
        }
        using var fb = _bitmap.Lock();
        for (int y = 0; y < bh; y++)
            Marshal.Copy(pixels, y * bw, fb.Address + y * fb.RowBytes, bw);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var m = Model;
        if (m == null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        double x = e.GetPosition(this).X;
        double xa = XOf(m, m.ViewStart), xb = XOf(m, m.ViewEnd);
        bool wide = xb - xa > 16;

        if (wide && Math.Abs(x - xa) <= 6) _drag = Drag.Left;
        else if (wide && Math.Abs(x - xb) <= 6) _drag = Drag.Right;
        else
        {
            _drag = Drag.Move;
            if (x < xa || x > xb)
            {
                double span = m.ViewEnd - m.ViewStart;
                m.SetView(SampleOf(m, x) - span / 2, m.SamplesPerPixel);
                xa = XOf(m, m.ViewStart);
            }
            _grabOffset = x - xa;
        }
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var m = Model;
        if (m == null) return;
        double x = e.GetPosition(this).X;
        double xa = XOf(m, m.ViewStart), xb = XOf(m, m.ViewEnd);

        switch (_drag)
        {
            case Drag.Move:
                m.SetView(SampleOf(m, x - _grabOffset), m.SamplesPerPixel);
                break;
            case Drag.Left:
            {
                double end = m.ViewEnd;
                double start = Math.Min(SampleOf(m, x), end - m.MinSpp * m.PlotWidth);
                m.SetView(start, (end - start) / m.PlotWidth);
                break;
            }
            case Drag.Right:
            {
                double start = m.ViewStart;
                double end = Math.Max(SampleOf(m, x), start + m.MinSpp * m.PlotWidth);
                m.SetView(start, (end - start) / m.PlotWidth);
                break;
            }
            default:
                bool wide = xb - xa > 16;
                Cursor = wide && (Math.Abs(x - xa) <= 6 || Math.Abs(x - xb) <= 6) ? ResizeCursor
                    : x >= xa && x <= xb ? MoveCursor : ArrowCursor;
                break;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _drag = Drag.None;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _drag = Drag.None;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var m = Model;
        if (m == null) return;
        double sample = SampleOf(m, e.GetPosition(this).X);
        double x = Math.Clamp((sample - m.ViewStart) / m.SamplesPerPixel, 0, m.PlotWidth);
        m.ZoomAt(Math.Pow(0.74, e.Delta.Y), x, true);
        e.Handled = true;
    }
}
