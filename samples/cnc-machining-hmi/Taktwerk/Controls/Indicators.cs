using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Taktwerk.Sim;

namespace Taktwerk.Controls;

/// <summary>
/// A numeric readout whose digits roll like a mechanical counter while the value moves.
/// </summary>
public sealed class DroDigits : Control
{
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<DroDigits, double>(nameof(Value));
    public static readonly StyledProperty<int> DecimalsProperty = AvaloniaProperty.Register<DroDigits, int>(nameof(Decimals), 3);
    public static readonly StyledProperty<int> IntegersProperty = AvaloniaProperty.Register<DroDigits, int>(nameof(Integers), 4);
    public static readonly StyledProperty<bool> ShowSignProperty = AvaloniaProperty.Register<DroDigits, bool>(nameof(ShowSign), true);
    public static readonly StyledProperty<double> DigitSizeProperty = AvaloniaProperty.Register<DroDigits, double>(nameof(DigitSize), 30);
    public static readonly StyledProperty<IBrush> ForegroundProperty = AvaloniaProperty.Register<DroDigits, IBrush>(nameof(Foreground), Ui.Brush(Ui.Fg));

    private readonly FormattedText?[] _glyphs = new FormattedText?[13];
    private double _glyphSize;
    private IBrush? _glyphBrush;
    private double _cell, _dot, _shown, _lastClock, _rate;
    private bool _first = true;

    static DroDigits()
    {
        AffectsMeasure<DroDigits>(DecimalsProperty, IntegersProperty, ShowSignProperty, DigitSizeProperty);
        AffectsRender<DroDigits>(ForegroundProperty);
    }

    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public int Decimals
    {
        get => GetValue(DecimalsProperty);
        set => SetValue(DecimalsProperty, value);
    }

    public int Integers
    {
        get => GetValue(IntegersProperty);
        set => SetValue(IntegersProperty, value);
    }

    public bool ShowSign
    {
        get => GetValue(ShowSignProperty);
        set => SetValue(ShowSignProperty, value);
    }

    public double DigitSize
    {
        get => GetValue(DigitSizeProperty);
        set => SetValue(DigitSizeProperty, value);
    }

    public IBrush Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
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
        double unit = Math.Pow(10, -Decimals);
        double target = Math.Round(Value / unit) * unit;
        if (_first)
        {
            _first = false;
            _shown = target;
            InvalidateVisual();
            return;
        }

        double d = target - _shown;
        if (d == 0)
        {
            _rate = 0;
            return;
        }

        double before = _shown;
        if (Math.Abs(d) < unit * 0.02) _shown = target;
        else _shown += d * (1 - Math.Exp(-dt * 13));
        // Least-count steps per second: digits turning faster than the eye can follow are shown without the roll.
        if (dt > 0) _rate += (Math.Abs(_shown - before) / unit / dt - _rate) * 0.35;
        InvalidateVisual();
    }

    private void Glyphs()
    {
        double size = DigitSize;
        var brush = Foreground;
        if (_glyphs[0] != null && size == _glyphSize && ReferenceEquals(brush, _glyphBrush)) return;
        _glyphSize = size;
        _glyphBrush = brush;
        var face = Ui.Mono(FontWeight.SemiBold);
        for (int i = 0; i < 10; i++) _glyphs[i] = Ui.Text(((char)('0' + i)).ToString(), face, size, brush);
        _glyphs[10] = Ui.Text("-", face, size, brush);
        _glyphs[11] = Ui.Text("+", face, size, brush);
        _glyphs[12] = Ui.Text(".", face, size, brush);
        _cell = _glyphs[0]!.WidthIncludingTrailingWhitespace;
        _dot = _cell * 0.62;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        Glyphs();
        int n = Integers + Decimals + (ShowSign ? 1 : 0);
        return new Size(n * _cell + (Decimals > 0 ? _dot : 0), DigitSize * 1.22);
    }

    public override void Render(DrawingContext context)
    {
        Glyphs();
        int dec = Decimals, ints = Integers;
        double h = DigitSize * 1.22, x = 0;
        double a = Math.Abs(_shown), scaled = a * Math.Pow(10, dec);
        if (ShowSign)
        {
            if (_shown < -1e-9) context.DrawText(_glyphs[10]!, new Point(0, 0));
            x += _cell;
        }

        double maxInt = Math.Pow(10, ints) - 1e-6;
        if (a > maxInt) scaled = maxInt * Math.Pow(10, dec);
        bool leading = true;
        using (context.PushClip(new Rect(0, 0, Bounds.Width, h)))
        {
            for (int pos = ints + dec - 1; pos >= 0; pos--)
            {
                if (pos == dec - 1)
                {
                    context.DrawText(_glyphs[12]!, new Point(x - _cell * 0.19, 0));
                    x += _dot;
                }

                double p10 = Math.Pow(10, pos);
                double q = scaled / p10;
                int digit = (int)(Math.Floor(q) % 10);
                double lower = scaled - Math.Floor(q) * p10;
                double frac = 0;
                if (_rate / p10 <= 4)
                {
                    // The roll occupies the last stretch before the digit changes, long enough to be seen.
                    double span = Math.Clamp(_rate * 0.22, 1, p10);
                    frac = Math.Clamp((lower - (p10 - span)) / span, 0, 1);
                    frac = Math.Clamp((frac - 0.4) / 0.6, 0, 1);
                    frac = frac * frac * (3 - 2 * frac);
                }

                bool isLead = leading && digit == 0 && pos > dec && frac < 1e-6;
                if (!isLead) leading = false;
                if (isLead)
                {
                    using (context.PushOpacity(0.16))
                        context.DrawText(_glyphs[0]!, new Point(x, 0));
                }
                else if (frac < 1e-4)
                {
                    context.DrawText(_glyphs[digit]!, new Point(x, 0));
                }
                else
                {
                    context.DrawText(_glyphs[digit]!, new Point(x, -frac * h));
                    context.DrawText(_glyphs[(digit + 1) % 10]!, new Point(x, (1 - frac) * h));
                }

                x += _cell;
            }
        }
    }
}

/// <summary>A row of discrete indicator segments, like an LED bar graph.</summary>
public sealed class SegmentBar : Control
{
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<SegmentBar, double>(nameof(Value));
    public static readonly StyledProperty<int> SegmentsProperty = AvaloniaProperty.Register<SegmentBar, int>(nameof(Segments), 24);
    public static readonly StyledProperty<bool> BipolarProperty = AvaloniaProperty.Register<SegmentBar, bool>(nameof(Bipolar));
    public static readonly StyledProperty<double> WarnAtProperty = AvaloniaProperty.Register<SegmentBar, double>(nameof(WarnAt), 2);
    public static readonly StyledProperty<double> AlarmAtProperty = AvaloniaProperty.Register<SegmentBar, double>(nameof(AlarmAt), 2);
    public static readonly StyledProperty<Color> OnColorProperty = AvaloniaProperty.Register<SegmentBar, Color>(nameof(OnColor), Color.FromUInt32(Ui.Ice));

    static SegmentBar()
    {
        AffectsRender<SegmentBar>(ValueProperty, SegmentsProperty, BipolarProperty, WarnAtProperty, AlarmAtProperty, OnColorProperty);
    }

    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public int Segments
    {
        get => GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    public bool Bipolar
    {
        get => GetValue(BipolarProperty);
        set => SetValue(BipolarProperty, value);
    }

    public double WarnAt
    {
        get => GetValue(WarnAtProperty);
        set => SetValue(WarnAtProperty, value);
    }

    public double AlarmAt
    {
        get => GetValue(AlarmAtProperty);
        set => SetValue(AlarmAtProperty, value);
    }

    public Color OnColor
    {
        get => GetValue(OnColorProperty);
        set => SetValue(OnColorProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        int n = Math.Max(2, Segments);
        double w = Bounds.Width, h = Bounds.Height;
        double gap = w / n > 5 ? 2 : 1;
        double sw = (w - gap * (n - 1)) / n;
        if (sw <= 0) return;
        double v = Value;
        uint on = OnColor.ToUInt32();
        var off = Ui.Brush(Ui.Graphite4);
        for (int i = 0; i < n; i++)
        {
            double f = (i + 0.5) / n;
            bool lit;
            if (Bipolar)
            {
                double c = f * 2 - 1;
                lit = v >= 0 ? c >= 0 && c <= v : c <= 0 && c >= v;
                if (Math.Abs(c) < 1.0 / n) lit = true;
            }
            else
            {
                lit = f <= v + 1e-9 && v > 0;
            }

            uint col = f >= AlarmAt ? Ui.Red : f >= WarnAt ? Ui.Amber : on;
            context.FillRectangle(lit ? Ui.Brush(col) : off, new Rect(i * (sw + gap), 0, sw, h));
        }
    }
}

/// <summary>Shows a measured deviation against its tolerance band.</summary>
public sealed class ToleranceBar : Control
{
    public static readonly StyledProperty<FeatureDef?> FeatureProperty = AvaloniaProperty.Register<ToleranceBar, FeatureDef?>(nameof(Feature));

    static ToleranceBar()
    {
        AffectsRender<ToleranceBar>(FeatureProperty);
    }

    public FeatureDef? Feature
    {
        get => GetValue(FeatureProperty);
        set => SetValue(FeatureProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var f = Feature;
        double w = Bounds.Width, h = Bounds.Height;
        if (f == null || w < 10) return;
        double span = Math.Max(Math.Abs(f.TolPlus), Math.Abs(f.TolMinus)) * 1.7;
        if (span <= 0) span = 0.01;
        double X(double dev) => w / 2 + Math.Clamp(dev / span, -1, 1) * (w / 2 - 4);
        double mid = h / 2;
        context.FillRectangle(Ui.Brush(Ui.Graphite1), new Rect(0, mid - 4, w, 8));
        double a = X(f.TolMinus), b = X(f.TolPlus);
        context.FillRectangle(Ui.Brush(Ui.Green, 0.35), new Rect(a, mid - 4, b - a, 8));
        context.DrawLine(Ui.Pen(Ui.Green, 1), new Point(a, mid - 6), new Point(a, mid + 6));
        context.DrawLine(Ui.Pen(Ui.Green, 1), new Point(b, mid - 6), new Point(b, mid + 6));
        context.DrawLine(Ui.Pen(Ui.Dim, 1), new Point(w / 2, mid - 7), new Point(w / 2, mid + 7));
        double m = X(f.Deviation);
        uint col = f.InTolerance ? Ui.Ice : Ui.Red;
        context.DrawGeometry(Ui.Brush(col), null,
            Ui.Polygon(new Point(m, mid - 1), new Point(m - 5, mid - 9), new Point(m + 5, mid - 9)));
        context.DrawLine(Ui.Pen(col, 1.5), new Point(m, mid - 4), new Point(m, mid + 6));
    }
}

/// <summary>A panel surface with a brushed metal texture and a bevelled edge.</summary>
public sealed class BrushedPanel : Decorator
{
    public static readonly StyledProperty<bool> DarkProperty = AvaloniaProperty.Register<BrushedPanel, bool>(nameof(Dark));

    private static readonly IBrush AluBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromUInt32(0xFFD6DADE), 0), new GradientStop(Color.FromUInt32(0xFFC2C7CC), 0.45),
            new GradientStop(Color.FromUInt32(0xFFA9AFB6), 1)
        }
    }.ToImmutable();

    private static readonly IBrush DarkBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromUInt32(0xFF2E3338), 0), new GradientStop(Color.FromUInt32(0xFF23272C), 0.5),
            new GradientStop(Color.FromUInt32(0xFF1B1E22), 1)
        }
    }.ToImmutable();

    static BrushedPanel()
    {
        AffectsRender<BrushedPanel>(DarkProperty);
    }

    public bool Dark
    {
        get => GetValue(DarkProperty);
        set => SetValue(DarkProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 1 || h < 1) return;
        bool dark = Dark;
        var rect = new Rect(0, 0, w, h);
        context.FillRectangle(dark ? DarkBrush : AluBrush, rect);
        using (context.PushClip(rect))
        {
            int rows = (int)(h / 1.5);
            for (int i = 0; i < rows; i++)
            {
                double r = Geo.Hash(i * 13 + (dark ? 7 : 3));
                double y = i * 1.5 + 0.5;
                double alpha = (dark ? 0.035 : 0.07) * (0.3 + r);
                uint col = Geo.Hash(i * 29 + 1) > 0.5 ? 0xFFFFFFu : 0x000000u;
                double x0 = Geo.Hash(i * 5 + 2) * w * 0.3, x1 = w - Geo.Hash(i * 7 + 4) * w * 0.3;
                context.DrawLine(Ui.Pen((col & 0xFFFFFF) | ((uint)(alpha * 255) << 24), 1), new Point(x0, y), new Point(x1, y));
            }
        }

        context.DrawLine(Ui.Pen(dark ? 0x30FFFFFFu : 0xB0FFFFFFu, 1), new Point(0, 0.5), new Point(w, 0.5));
        context.DrawLine(Ui.Pen(dark ? 0xB0000000u : 0x70000000u, 1), new Point(0, h - 0.5), new Point(w, h - 0.5));
    }
}
