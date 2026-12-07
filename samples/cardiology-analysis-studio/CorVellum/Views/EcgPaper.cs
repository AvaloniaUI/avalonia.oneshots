using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using CorVellum.Model;

namespace CorVellum.Views;

public sealed class EcgPaper : Control
{
    public Recording? Record { get; set; }
    public int Channels { get; set; } = 12;
    public int Expanded { get; set; } = -1;
    public int SelectedLead { get; set; } = 1;
    public double Start { get; set; }
    public double Zoom { get; set; } = 1;
    public double Speed { get; set; } = 25;
    public double Gain { get; set; } = 10;
    public double First { get; set; }
    public double Second { get; set; }
    public double CursorTime { get; set; } = double.NaN;
    public string Mode { get; set; } = "QT";
    public bool Calipers { get; set; } = true;
    public Observation? Highlight { get; set; }
    public event Action? Changed;
    public event Action? LeadExpanded;
    public event Action<double>? Picked;
    private int _drag;
    private double _pressX, _origin, _dragOffset;
    private int _column;
    private readonly Avalonia.Threading.DispatcherTimer _zoomTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private double _fromZoom, _toZoom = 1, _anchor, _fraction;
    private DateTime _zoomStart;
    public bool Inspecting { get; private set; }
    public EcgPaper()
    {
        _zoomTimer.Tick += (_, _) =>
        {
            double progress = Math.Clamp((DateTime.UtcNow - _zoomStart).TotalMilliseconds / 135, 0, 1);
            Zoom = _fromZoom + (_toZoom - _fromZoom) * (1 - Math.Pow(1 - progress, 3));
            Start = Math.Clamp(_anchor - VisibleSeconds * _fraction, 0, Recording.Duration - VisibleSeconds);
            if (progress >= 1) _zoomTimer.Stop();
            InvalidateVisual(); Changed?.Invoke();
        };
        DetachedFromVisualTree += (_, _) => _zoomTimer.Stop();
    }
    private (Recording?, double, double, double, double, int, int, int, Size) _cacheKey;
    private DrawingGroup? _sheet;
    private int Columns => Channels == 12 && Expanded < 0 && Bounds.Width >= 540 ? 2 : 1;
    private int Rows => Expanded >= 0 ? 1 : Channels / Columns;
    private double W => Bounds.Width;
    private double H => Bounds.Height;
    private double Cell => W / Columns;
    private double Scale => 3.78 * Speed * Zoom;
    private double StripHeight => 56;
    private double RowHeight => (H - StripHeight - 24) / Rows;
    private int LeadAt(Point p) => Expanded >= 0 ? Expanded : p.Y >= Rows * RowHeight ? 1 : Math.Clamp((int)(p.Y / RowHeight), 0, Rows - 1) + Math.Min(Columns - 1, (int)(p.X / Cell)) * Rows;
    private double TimeAt(double x, int col) => Start + (x - col * Cell - 34) / Scale;
    private double X(double t, int col) => col * Cell + 34 + (t - Start) * Scale;
    public double VisibleSeconds => Math.Max(.3, (Cell - 38) / Scale);
    protected override Size MeasureOverride(Size available)
    {
        int rows = Expanded >= 0 ? 1 : Channels == 12 && available.Width >= 540 ? 6 : Channels;
        return new Size(0, Math.Max(260, 80 + rows * 55));
    }
    public void Range(string mode, double? at = null)
    {
        if (Record is null) return;
        Mode = mode;
        (First, Second) = Record.Measure(mode, Record.Nearest(at ?? (Start + VisibleSeconds * .42)));
        Calipers = true;
        InvalidateVisual();
    }
    public void Magnify(double multiplier, double fraction = .5)
    {
        _fraction = fraction;
        _anchor = Start + VisibleSeconds * fraction;
        _fromZoom = Zoom;
        _toZoom = Math.Clamp((_zoomTimer.IsEnabled ? _toZoom : Zoom) * multiplier, .35, 5);
        _zoomStart = DateTime.UtcNow;
        _zoomTimer.Start();
    }
    public override void Render(DrawingContext c)
    {
        if (Record == null || W < 45 || RowHeight < 1) return;
        var key = (Record, Start, Zoom, Speed, Gain, Channels, Expanded, SelectedLead, Bounds.Size);
        if (_sheet == null || _cacheKey != key)
        {
            _cacheKey = key;
            _sheet = new DrawingGroup();
            using var dc = _sheet.Open();
            DrawBackground(dc);
        }
        using (c.PushClip(new Rect(Bounds.Size)))
        {
            _sheet.Draw(c);
            for (int col = 0; col < Columns; col++)
            {
                using var clip = c.PushClip(new Rect(col * Cell, 0, Cell, Rows * RowHeight));
                if (Highlight is { } h && h.Exam == Record.Exam)
                {
                    double left = X(h.Start, col), right = X(h.End, col);
                    c.FillRectangle(Ink.B("#239F800A"), new Rect(left, 0, Math.Max(2, right - left), Rows * RowHeight));
                }
                if (double.IsFinite(CursorTime))
                    Ink.Line(c, X(CursorTime, col), 0, X(CursorTime, col), H - 24, "#9962779D", 1);
                if (Calipers) DrawCalipers(c, col);
            }
            if (double.IsFinite(CursorTime)) Ink.Line(c, X(CursorTime, 0), Rows * RowHeight, X(CursorTime, 0), H - 24, Ink.Blue);
        }
    }
    private void DrawBackground(DrawingContext c)
    {
        c.FillRectangle(Ink.B("#FBF4EB"), new Rect(Bounds.Size));
        double mm = 3.78 * Zoom;
        int j = 0;
        for (double x = 0; x < W; x += mm, j++) Ink.Line(c, x, 0, x, H - 24, j % 5 == 0 ? "#DDB4AB" : "#EDD4C9", j % 5 == 0 ? .68 : .43);
        j = 0;
        for (double y = 0; y < H - 24; y += mm, j++) Ink.Line(c, 0, y, W, y, j % 5 == 0 ? "#DDB4AB" : "#EDD4C9", j % 5 == 0 ? .68 : .43);
        for (int col = 0; col < Columns; col++)
        {
            for (int row = 0; row < Rows; row++)
            {
                int lead = Expanded >= 0 ? Expanded : col * Rows + row;
                double top = row * RowHeight;
                double left = col * Cell;
                using var clip = c.PushClip(new Rect(left, top, Cell, RowHeight));
                if (row > 0) Ink.Line(c, left, top, left + Cell, top, "#74C69689", .8);
                DrawTrace(c, Record!, lead, Start, left + 34, Cell - 38, top + RowHeight * (lead is 3 or 6 or 7 ? .42 : .73), Scale, Gain * mm, Ink.Wine, 1.35);
                Ink.Label(c, Recording.Leads[lead], left + 7, top + 4, 11, lead == SelectedLead ? Ink.Blue : Ink.Wine);
            }
            if (col > 0) Ink.Line(c, col * Cell, 0, col * Cell, Rows * RowHeight, "#C79689");
        }
        double strip = Rows * RowHeight;
        Ink.Line(c, 0, strip, W, strip, "#B9887A", 1);
        Ink.Label(c, "II", 7, strip + 3, 11, Ink.Wine);
        Ink.Label(c, "RHYTHM", 7, strip + 20, 7, Ink.Sub);
        using (c.PushClip(new Rect(0, strip, W, StripHeight)))
            DrawTrace(c, Record!, 1, Start, 34, W - 38, strip + StripHeight * .75, Scale, Gain * mm, Ink.Wine, 1.45);
        c.FillRectangle(Ink.B("#F5EFE4"), new Rect(0, H - 24, W, 24));
        Ink.Line(c, 0, H - 24, W, H - 24, "#C9B7A9");
        for (int i = (int)Math.Ceiling(Start); X(i, 0) < W; i++)
        {
            double x = X(i, 0);
            Ink.Line(c, x, H - 24, x, H - 20, "#AB9789");
            if (Scale >= 52 || i % 2 == 0) Ink.Label(c, i.ToString("0") + " s", x + 3, H - 20, 8, Ink.Sub);
        }
    }
    internal static void DrawTrace(DrawingContext c, Recording rec, int lead, double start, double x0, double width, double baseline, double pxPerSec, double gain, string color, double stroke = 1.2)
    {
        if (width <= 1 || pxPerSec <= 0) return;
        var line = new StreamGeometry();
        using (var ctx = line.Open())
        {
            ctx.BeginFigure(new(x0, baseline - rec.Voltage(lead, start) * gain), false);
            // Draw a min/max envelope when several samples fall in one pixel, preserving narrow R peaks.
            double step = Math.Max(.55, pxPerSec / Recording.SampleRate);
            double span = step / pxPerSec;
            for (double x = step; x <= width; x += step)
            {
                double t = start + x / pxPerSec;
                if (t > Recording.Duration) break;
                if (span < .0035) { ctx.LineTo(new(x0 + x, baseline - rec.Voltage(lead, t) * gain)); continue; }
                double lo = rec.Voltage(lead, t), hi = lo;
                int samples = Math.Min(6, (int)Math.Ceiling(span * Recording.SampleRate));
                for (int s = 1; s < samples; s++)
                {
                    double v = rec.Voltage(lead, t - span * s / samples);
                    lo = Math.Min(lo, v); hi = Math.Max(hi, v);
                }
                if (span > .013)
                {
                    int b = rec.Index(t);
                    double peak = rec.Peak(b);
                    if (peak >= t - span) { double v = rec.Voltage(lead, peak); hi = Math.Max(hi, v); lo = Math.Min(lo, v); }
                }
                ctx.LineTo(new(x0 + x - step * .35, baseline - hi * gain));
                ctx.LineTo(new(x0 + x, baseline - lo * gain));
            }
            ctx.EndFigure(false);
        }
        c.DrawGeometry(null, Ink.P(color, stroke), line);
    }
    private void DrawCalipers(DrawingContext c, int col)
    {
        int row = Expanded >= 0 ? 0 : SelectedLead % Rows;
        double a = X(First, col), b = X(Second, col);
        if (Math.Max(a, b) < col * Cell + 2 || Math.Min(a, b) > (col + 1) * Cell - 2) return;
        double top = row * RowHeight;
        double y = top + RowHeight * .28;
        foreach (double x in new[] { a, b })
        {
            for (double k = 0; k < Rows * RowHeight; k += 7) Ink.Line(c, x, k, x, k + 3, "#695479A2", .75);
        }
        if (Expanded < 0 && SelectedLead / Rows != col) return;
        c.FillRectangle(Ink.B("#11325C91"), new Rect(Math.Min(a, b), top, Math.Abs(a - b), RowHeight));
        Ink.Line(c, a, y, b, y, Ink.Blue);
        foreach (var x in new[] { a, b })
        {
            Ink.Line(c, x, top + 3, x, top + RowHeight - 3, Ink.Blue, 1);
            c.DrawEllipse(Ink.B(Ink.Paper), Ink.P(Ink.Blue), new Point(x, y), 2.6, 2.6);
        }
        string label = Mode == "Amplitude" ? Math.Abs(Record!.Voltage(SelectedLead, Second) - Record.Voltage(SelectedLead, First)).ToString("0.00") + " mV" : Mode + " " + ((int)Math.Round(Math.Abs(Second - First) * 1000)) + " ms";
        double lx = Math.Clamp(Math.Max(a, b) + 5, col * Cell + 2, (col + 1) * Cell - 84);
        c.FillRectangle(Ink.B("#EDF3F3"), new Rect(lx, top + 2, label.Length * 5.4 + 8, 15));
        Ink.Label(c, label, lx + 3, top + 2, 9, Ink.Blue);
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (Record == null) return;
        var p = e.GetPosition(this); _pressX = p.X; _origin = Start;
        _column = p.Y >= Rows * RowHeight ? 0 : Math.Clamp((int)(p.X / Cell), 0, Columns - 1);
        int lead = LeadAt(p);
        double t = TimeAt(p.X, _column);
        if (e.ClickCount >= 2)
        {
            Expanded = Expanded == lead ? -1 : lead; SelectedLead = lead; Range(Mode, t); LeadExpanded?.Invoke(); Changed?.Invoke(); e.Handled = true; return;
        }
        _drag = Calipers && Math.Abs(X(First, _column) - p.X) < 9 ? 1 : Calipers && Math.Abs(X(Second, _column) - p.X) < 9 ? 2 : 3;
        _dragOffset = _drag == 1 ? First - t : Second - t;
        if (_drag == 3) { SelectedLead = lead; CursorTime = t; }
        e.Pointer.Capture(this); InvalidateVisual(); e.Handled = true;
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var p = e.GetPosition(this); Inspecting = true;
        if (_drag == 1 || _drag == 2)
        {
            double t = Recording.Snap(Math.Clamp(TimeAt(p.X, _column) + _dragOffset, 0, Recording.Duration));
            if (_drag == 1) First = t; else Second = t;
        }
        else if (_drag == 3) Start = Math.Clamp(_origin + (_pressX - p.X) / Scale, 0, Recording.Duration - VisibleSeconds);
        else CursorTime = TimeAt(p.X, p.Y >= Rows * RowHeight ? 0 : Math.Clamp((int)(p.X / Cell), 0, Columns - 1));
        InvalidateVisual(); if (_drag != 0) Changed?.Invoke();
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_drag == 3 && Math.Abs(e.GetPosition(this).X - _pressX) < 4)
        {
            double t = Math.Clamp(TimeAt(_pressX, _column), 0, Recording.Duration - .01);
            if (Calipers) Range(Mode, t);
            Picked?.Invoke(t);
        }
        _drag = 0; e.Pointer.Capture(null); Changed?.Invoke(); InvalidateVisual();
    }
    protected override void OnPointerExited(PointerEventArgs e) { Inspecting = false; if (_drag == 0) { CursorTime = double.NaN; InvalidateVisual(); } }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        var p = e.GetPosition(this);
        if (Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) || (e.KeyModifiers & KeyModifiers.Shift) != 0)
            Start = Math.Clamp(Start - (e.Delta.X != 0 ? e.Delta.X : e.Delta.Y) * VisibleSeconds * .12, 0, Recording.Duration - VisibleSeconds);
        else Magnify(Math.Exp(.13 * e.Delta.Y), Math.Clamp(((p.Y >= Rows * RowHeight ? p.X : p.X % Cell) - 34) / Math.Max(1, Cell - 38), 0, Columns));
        Changed?.Invoke(); InvalidateVisual(); e.Handled = true;
    }
}

