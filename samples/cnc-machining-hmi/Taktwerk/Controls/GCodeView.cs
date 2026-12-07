using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Taktwerk.Sim;

namespace Taktwerk.Controls;

/// <summary>
/// Read-only programme listing with line numbers, syntax colouring, a section marker and an
/// execution indicator. Only the visible lines are laid out, so long programmes stay cheap.
/// </summary>
public sealed class GCodeView : Control
{
    public static readonly StyledProperty<Programme?> ProgrammeProperty =
        AvaloniaProperty.Register<GCodeView, Programme?>(nameof(Programme));

    public static readonly StyledProperty<int> CurrentLineProperty =
        AvaloniaProperty.Register<GCodeView, int>(nameof(CurrentLine));

    public static readonly StyledProperty<int> RangeStartProperty =
        AvaloniaProperty.Register<GCodeView, int>(nameof(RangeStart), -1);

    public static readonly StyledProperty<int> RangeEndProperty =
        AvaloniaProperty.Register<GCodeView, int>(nameof(RangeEnd), -1);

    public static readonly StyledProperty<bool> FollowProperty =
        AvaloniaProperty.Register<GCodeView, bool>(nameof(Follow), true);

    private const double RowH = 18, FontSize = 12.5, Gutter = 50;
    private readonly Dictionary<int, FormattedText> _cache = new();
    private readonly Dictionary<int, FormattedText> _numbers = new();
    private double _scroll, _hold, _lastClock, _lastPaint, _downY, _downScroll;
    private bool _pressed, _moved, _thumb;

    static GCodeView()
    {
        AffectsRender<GCodeView>(CurrentLineProperty, RangeStartProperty, RangeEndProperty);
    }

    public GCodeView()
    {
        ClipToBounds = true;
    }

    public Programme? Programme
    {
        get => GetValue(ProgrammeProperty);
        set => SetValue(ProgrammeProperty, value);
    }

    public int CurrentLine
    {
        get => GetValue(CurrentLineProperty);
        set => SetValue(CurrentLineProperty, value);
    }

    public int RangeStart
    {
        get => GetValue(RangeStartProperty);
        set => SetValue(RangeStartProperty, value);
    }

    public int RangeEnd
    {
        get => GetValue(RangeEndProperty);
        set => SetValue(RangeEndProperty, value);
    }

    public bool Follow
    {
        get => GetValue(FollowProperty);
        set => SetValue(FollowProperty, value);
    }

    public event Action<int>? LineActivated;

    private int Count => Programme?.Lines.Length ?? 0;
    private double Rows => Math.Max(1, Bounds.Height / RowH);
    private double MaxScroll => Math.Max(0, Count - Rows + 1);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ProgrammeProperty)
        {
            _cache.Clear();
            _scroll = 0;
            _hold = 0;
            InvalidateVisual();
        }
        else if (change.Property == RangeStartProperty && RangeStart >= 0 && !Follow)
        {
            _scroll = Math.Clamp(RangeStart - 2, 0, MaxScroll);
        }
        else if (change.Property == FollowProperty && Follow)
        {
            _hold = 0;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        FrameClock.Tick += OnTick;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        FrameClock.Tick -= OnTick;
    }

    private void OnTick(double clock)
    {
        double dt = Math.Clamp(clock - _lastClock, 0, 0.1);
        _lastClock = clock;
        if (Count == 0 || !IsEffectivelyVisible) return;
        bool changed = false;
        if (Follow && !_pressed && clock > _hold)
        {
            double target = Math.Clamp(CurrentLine - Rows * 0.38, 0, MaxScroll);
            double d = target - _scroll;
            if (Math.Abs(d) > 0.01)
            {
                _scroll = Math.Abs(d) > 160 ? target : _scroll + d * (1 - Math.Exp(-dt * 11));
                changed = true;
            }
        }

        // The execution marker pulses, so repaint at a modest rate even when nothing scrolls.
        if (changed || clock - _lastPaint > 0.08)
        {
            _lastPaint = clock;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        context.FillRectangle(Ui.Brush(Ui.Graphite1), new Rect(0, 0, w, h));
        context.FillRectangle(Ui.Brush(Ui.Graphite2), new Rect(0, 0, Gutter, h));
        context.DrawLine(Ui.Pen(Ui.Line, 1), new Point(Gutter + 0.5, 0), new Point(Gutter + 0.5, h));
        var prog = Programme;
        if (prog == null || prog.Lines.Length == 0) return;
        if (_cache.Count > 260) _cache.Clear();
        if (_numbers.Count > 260) _numbers.Clear();

        _scroll = Math.Clamp(_scroll, 0, MaxScroll);
        int first = (int)Math.Floor(_scroll);
        double y0 = -(_scroll - first) * RowH;
        int cur = CurrentLine, r0 = RangeStart, r1 = RangeEnd;
        double pulse = 0.5 + 0.5 * Math.Sin(FrameClock.Now * 5.2);

        for (int i = first; i < prog.Lines.Length; i++)
        {
            double y = y0 + (i - first) * RowH;
            if (y > h) break;
            string line = prog.Lines[i];
            bool header = line.Length > 1 && line[0] == 'N' && line.Contains("(OP");
            if (header) context.FillRectangle(Ui.Brush(Ui.Orange, 0.10), new Rect(Gutter + 1, y, w, RowH));
            if (i >= r0 && i < r1)
            {
                context.FillRectangle(Ui.Brush(Ui.Ice, 0.045), new Rect(Gutter + 1, y, w, RowH));
                context.FillRectangle(Ui.Brush(Ui.Ice, 0.8), new Rect(Gutter - 2, y, 2, RowH));
            }

            if (i == cur)
            {
                context.FillRectangle(Ui.Brush(Ui.Orange, 0.16 + 0.10 * pulse), new Rect(0, y, w, RowH));
                context.FillRectangle(Ui.Brush(Ui.Orange), new Rect(0, y, 3, RowH));
                double m = y + RowH / 2;
                context.DrawGeometry(Ui.Brush(Ui.Orange, 0.6 + 0.4 * pulse), null,
                    Ui.Polygon(new Point(Gutter + 5, m - 4.5), new Point(Gutter + 11, m), new Point(Gutter + 5, m + 4.5)));
            }

            if (!_numbers.TryGetValue(i, out var num))
            {
                num = Ui.Text((i + 1).ToString(Geo.Inv), Ui.Mono(), 10.5, Ui.Brush(Ui.Dim));
                _numbers[i] = num;
            }

            context.DrawText(num, new Point(Gutter - 7 - num.Width, y + 3));
            if (line.Length == 0) continue;
            if (!_cache.TryGetValue(i, out var ft))
            {
                ft = Layout(line, header);
                _cache[i] = ft;
            }

            context.DrawText(ft, new Point(Gutter + 16, y + 1));
        }

        // Scroll position
        double max = MaxScroll;
        if (max > 0)
        {
            double th = Math.Max(24, h * Rows / (Count + 1));
            double ty = (h - th) * _scroll / max;
            context.FillRectangle(Ui.Brush(Ui.Graphite0, 0.6), new Rect(w - 7, 0, 7, h));
            context.FillRectangle(Ui.Brush(_thumb ? Ui.Orange : Ui.Graphite5), new Rect(w - 6, ty, 5, th));
            double cy = (h - 3) * Math.Clamp(cur / (double)Count, 0, 1);
            context.FillRectangle(Ui.Brush(Ui.Orange), new Rect(w - 7, cy, 7, 2));
        }
    }

    private static FormattedText Layout(string line, bool header)
    {
        var ft = Ui.Text(line, Ui.Mono(header ? FontWeight.SemiBold : FontWeight.Normal), FontSize, Ui.Brush(Ui.Fg));
        int i = 0;
        while (i < line.Length)
        {
            if (line[i] == ' ')
            {
                i++;
                continue;
            }

            if (line[i] == '(')
            {
                ft.SetForegroundBrush(Ui.Brush(header ? Ui.Orange : Ui.Dim), i, line.Length - i);
                break;
            }

            int j = line.IndexOf(' ', i);
            if (j < 0) j = line.Length;
            ft.SetForegroundBrush(Ui.Brush(Colour(line, i, j)), i, j - i);
            i = j;
        }

        return ft;
    }

    private static uint Colour(string s, int a, int b)
    {
        char c = s[a];
        switch (c)
        {
            case 'N':
            case 'T':
                return Ui.Orange;
            case 'G':
            {
                int n = 0;
                for (int k = a + 1; k < b && char.IsDigit(s[k]); k++) n = n * 10 + (s[k] - '0');
                return n == 0 ? Ui.Amber : n <= 3 ? Ui.Cyan : n is >= 81 and <= 84 ? Ui.Cyan : Ui.Ice;
            }
            case 'M':
                return 0xFFFF8F5A;
            case 'S':
            case 'F':
                return Ui.Green;
            case 'X':
            case 'Y':
            case 'Z':
                return Ui.Ice;
            case 'O':
                return Ui.Fg;
            case '%':
                return Ui.Dim;
            default:
                return 0xFFAEB8C2;
        }
    }

    // ------------------------------------------------------------------ input

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (MaxScroll <= 0) return;
        _scroll = Math.Clamp(_scroll - e.Delta.Y * 3, 0, MaxScroll);
        _hold = FrameClock.Now + 4;
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetPosition(this);
        _pressed = true;
        _moved = false;
        _thumb = p.X > Bounds.Width - 16;
        _downY = p.Y;
        _downScroll = _scroll;
        e.Pointer.Capture(this);
        e.Handled = true;
        if (_thumb) ThumbTo(p.Y);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_pressed) return;
        var p = e.GetPosition(this);
        if (_thumb)
        {
            ThumbTo(p.Y);
            return;
        }

        if (Math.Abs(p.Y - _downY) > 5) _moved = true;
        if (!_moved) return;
        _scroll = Math.Clamp(_downScroll - (p.Y - _downY) / RowH, 0, MaxScroll);
        _hold = FrameClock.Now + 4;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_pressed) return;
        _pressed = false;
        e.Pointer.Capture(null);
        if (!_moved && !_thumb)
        {
            var p = e.GetPosition(this);
            int line = (int)Math.Floor(_scroll + p.Y / RowH);
            if (line >= 0 && line < Count) LineActivated?.Invoke(line);
        }

        _thumb = false;
        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _pressed = false;
        _thumb = false;
    }

    private void ThumbTo(double y)
    {
        double h = Bounds.Height;
        _scroll = Math.Clamp(y / Math.Max(1, h), 0, 1) * MaxScroll;
        _hold = FrameClock.Now + 4;
        InvalidateVisual();
    }
}
