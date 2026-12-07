using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Lumenscope.Engine;

namespace Lumenscope.Controls;

/// <summary>A stroked line icon from <see cref="Icons"/>, coloured by the inherited foreground.</summary>
public sealed class Glyph : Control
{
    public static readonly StyledProperty<string> KindProperty = AvaloniaProperty.Register<Glyph, string>(nameof(Kind), "info");
    public static readonly StyledProperty<Geometry?> DataProperty = AvaloniaProperty.Register<Glyph, Geometry?>(nameof(Data));
    public static readonly StyledProperty<double> StrokeThicknessProperty = AvaloniaProperty.Register<Glyph, double>(nameof(StrokeThickness), 1.6);
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<Glyph>();

    public string Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public Geometry? Data { get => GetValue(DataProperty); set => SetValue(DataProperty, value); }
    public double StrokeThickness { get => GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    static Glyph() => AffectsRender<Glyph>(KindProperty, DataProperty, StrokeThicknessProperty, ForegroundProperty);

    public Glyph() { Width = 18; Height = 18; }

    public override void Render(DrawingContext ctx)
    {
        var g = Data ?? Icons.Get(Kind);
        double s = Math.Min(Bounds.Width, Bounds.Height) / 24.0;
        using (ctx.PushTransform(Matrix.CreateScale(s, s) * Matrix.CreateTranslation((Bounds.Width - 24 * s) / 2, (Bounds.Height - 24 * s) / 2)))
            ctx.DrawGeometry(null, new Pen(Foreground ?? Ink.PlumBrush, StrokeThickness / s * (s > 0.9 ? 1 : 0.9), lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), g);
    }
}

/// <summary>Floating overview of the whole slide with the current field drawn on it. Drag the frame or click to travel.</summary>
public sealed class NavigatorView : Control
{
    public static readonly StyledProperty<Viewport?> ViewportProperty = AvaloniaProperty.Register<NavigatorView, Viewport?>(nameof(Viewport));
    public Viewport? Viewport { get => GetValue(ViewportProperty); set => SetValue(ViewportProperty, value); }

    WriteableBitmap? _image;
    string? _imageKey;
    bool _dragging;

    public NavigatorView() { ClipToBounds = true; Cursor = new Cursor(StandardCursorType.Hand); }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); Hook(Viewport, true); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); Hook(Viewport, false); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ViewportProperty && VisualRoot != null) { Hook(change.GetOldValue<Viewport?>(), false); Hook(change.GetNewValue<Viewport?>(), true); }
    }

    void Hook(Viewport? vp, bool on)
    {
        if (vp == null) return;
        if (on) vp.Changed += OnChanged; else vp.Changed -= OnChanged;
        InvalidateVisual();
    }

    void OnChanged(ViewportChange c) => InvalidateVisual();

    Rect ImageRect(Specimen s)
    {
        var b = Bounds.Size;
        double scale = Math.Min((b.Width - 8) / s.Width, (b.Height - 8) / s.Height);
        double w = s.Width * scale, h = s.Height * scale;
        return new Rect((b.Width - w) / 2, (b.Height - h) / 2, w, h);
    }

    public override void Render(DrawingContext ctx)
    {
        var vp = Viewport;
        if (vp == null) return;
        var s = vp.Specimen;
        var r = ImageRect(s);
        string key = $"{s.Id}:{vp.Profile.Kind}";
        if (_imageKey != key)
        {
            _imageKey = key;
            _image = Thumbnails.Overview(s, vp.Profile.Kind, 260, 190, bmp => { if (_imageKey == key) { _image = bmp; InvalidateVisual(); } });
        }
        if (_image != null) ctx.DrawImage(_image, new Rect(_image.Size), r);
        else
        {
            var t = Ink.Text("rendering overview…", Ink.Serif, 11, Ink.PlumSoftBrush, style: FontStyle.Italic);
            ctx.DrawText(t, new Point((Bounds.Width - t.Width) / 2, (Bounds.Height - t.Height) / 2));
        }
        // The field of view, possibly rotated.
        double k = r.Width / s.Width;
        var size = vp.ScreenSize;
        Point N(Point w) => new(r.X + w.X * k, r.Y + w.Y * k);
        var p0 = N(vp.ScreenToWorld(new Point(0, 0))); var p1 = N(vp.ScreenToWorld(new Point(size.Width, 0)));
        var p2 = N(vp.ScreenToWorld(new Point(size.Width, size.Height))); var p3 = N(vp.ScreenToWorld(new Point(0, size.Height)));
        var g = new StreamGeometry();
        using (var gc = g.Open()) { gc.BeginFigure(p0, true); gc.LineTo(p1); gc.LineTo(p2); gc.LineTo(p3); gc.EndFigure(true); }
        ctx.DrawGeometry(new SolidColorBrush(Color.FromArgb(40, 183, 110, 93)), new Pen(Ink.RoseBrush, 1.6), g);
        var c = N(new Point(vp.CenterX, vp.CenterY));
        // Ensure a tiny field stays visible at high power.
        if (Math.Abs(p1.X - p0.X) + Math.Abs(p3.Y - p0.Y) < 10)
        {
            ctx.DrawLine(new Pen(Ink.RoseBrush, 1.2), new Point(c.X - 8, c.Y), new Point(c.X + 8, c.Y));
            ctx.DrawLine(new Pen(Ink.RoseBrush, 1.2), new Point(c.X, c.Y - 8), new Point(c.X, c.Y + 8));
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Viewport == null) return;
        _dragging = true;
        e.Pointer.Capture(this);
        MoveTo(e.GetPosition(this), animate: true);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging) MoveTo(e.GetPosition(this), animate: false);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
    }

    void MoveTo(Point p, bool animate)
    {
        var vp = Viewport!;
        var r = ImageRect(vp.Specimen);
        double k = vp.Specimen.Width / r.Width;
        double x = (p.X - r.X) * k, y = (p.Y - r.Y) * k;
        if (animate) vp.FlyTo(x, y, vp.Magnification, duration: 0.45);
        else { vp.StopMotion(); vp.Set(x, y, vp.UmPerPx, vp.Rotation); }
    }
}

/// <summary>A knurled rotary fine-focus knob. Turning it one full revolution moves the focal plane by 4 µm.</summary>
public sealed class FocusKnob : Control
{
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<FocusKnob, double>(nameof(Value), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);
    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, Math.Clamp(value, -4, 4)); }

    static FocusKnob() => AffectsRender<FocusKnob>(ValueProperty);

    double _lastAngle; bool _drag;

    public FocusKnob() { Width = 150; Height = 150; Cursor = new Cursor(StandardCursorType.Hand); }

    public override void Render(DrawingContext ctx)
    {
        var c = new Point(Bounds.Width / 2, Bounds.Height / 2);
        double R = Math.Min(Bounds.Width, Bounds.Height) / 2 - 8;
        // Dial ring with micrometre ticks.
        ctx.DrawEllipse(new SolidColorBrush(Ink.Paper), new Pen(new SolidColorBrush(Ink.WithAlpha(Ink.PlumSoft, 0.35)), 1), c, R + 6, R + 6);
        for (int i = 0; i < 40; i++)
        {
            double a = i * Math.PI * 2 / 40 - Math.PI / 2;
            double l = i % 10 == 0 ? 7 : i % 5 == 0 ? 5 : 3;
            ctx.DrawLine(new Pen(Ink.PlumSoftBrush, i % 10 == 0 ? 1.4 : 0.8),
                new Point(c.X + Math.Cos(a) * (R + 5), c.Y + Math.Sin(a) * (R + 5)),
                new Point(c.X + Math.Cos(a) * (R + 5 - l), c.Y + Math.Sin(a) * (R + 5 - l)));
        }
        // Knob body: rose-gold radial gradient with knurling that turns with the value.
        double turn = Value / 4.0 * Math.PI * 2;
        double kr = R - 9;
        var body = new RadialGradientBrush
        {
            GradientOrigin = new RelativePoint(0.35, 0.3, RelativeUnit.Relative),
            Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.Parse("#F1D3C6"), 0), new GradientStop(Color.Parse("#C98D7A"), 0.55), new GradientStop(Color.Parse("#8F5446"), 1) }
        };
        ctx.DrawEllipse(body, new Pen(new SolidColorBrush(Color.Parse("#6F3E35")), 1), c, kr, kr);
        var knurl = new Pen(new SolidColorBrush(Color.FromArgb(90, 70, 30, 25)), 1);
        for (int i = 0; i < 48; i++)
        {
            double a = turn + i * Math.PI * 2 / 48;
            ctx.DrawLine(knurl, new Point(c.X + Math.Cos(a) * (kr - 7), c.Y + Math.Sin(a) * (kr - 7)), new Point(c.X + Math.Cos(a) * (kr - 1), c.Y + Math.Sin(a) * (kr - 1)));
        }
        ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), null, new Point(c.X - kr * 0.25, c.Y - kr * 0.3), kr * 0.45, kr * 0.3);
        double ia = turn - Math.PI / 2;
        ctx.DrawEllipse(new SolidColorBrush(Ink.Plum), null, new Point(c.X + Math.Cos(ia) * (kr - 14), c.Y + Math.Sin(ia) * (kr - 14)), 3.2, 3.2);
        var t = Ink.Text($"{Value:+0.00;−0.00;0.00} µm", Ink.Mono, 12, Ink.PlumBrush, FontWeight.Medium);
        var tr = new Rect(c.X - t.Width / 2 - 6, c.Y - t.Height / 2 - 2, t.Width + 12, t.Height + 4);
        ctx.DrawRectangle(Ink.PaperGlass, null, tr, 3, 3);
        ctx.DrawText(t, new Point(tr.X + 6, tr.Y + 2));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _drag = true; _lastAngle = AngleOf(e.GetPosition(this));
        e.Pointer.Capture(this); e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_drag) return;
        double a = AngleOf(e.GetPosition(this));
        double d = Viewport.NormaliseAngle(a - _lastAngle);
        _lastAngle = a;
        Value += d / (Math.PI * 2) * 4;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); _drag = false; e.Pointer.Capture(null); }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        Value += e.Delta.Y * 0.1;
        e.Handled = true;
    }

    double AngleOf(Point p) => Math.Atan2(p.Y - Bounds.Height / 2, p.X - Bounds.Width / 2);
}

/// <summary>
/// A side-on view of the section's thickness: nuclei sit at different depths, and the current focal plane is a
/// line that can be dragged up and down. Structures near the plane are drawn crisp, the rest blurred.
/// </summary>
public sealed class FocalPlaneView : Control
{
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<FocalPlaneView, double>(nameof(Value), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);
    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, Math.Clamp(value, -4, 4)); }

    static FocalPlaneView() => AffectsRender<FocalPlaneView>(ValueProperty);

    bool _drag;

    public FocalPlaneView() { Width = 92; Height = 220; Cursor = new Cursor(StandardCursorType.SizeNorthSouth); }

    double YFor(double v) => 14 + (4 - v) / 8 * (Bounds.Height - 28);
    double ValueFor(double y) => 4 - (y - 14) / (Bounds.Height - 28) * 8;

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width;
        var slab = new Rect(18, YFor(2.5), w - 36, YFor(-2.5) - YFor(2.5));
        ctx.DrawRectangle(new SolidColorBrush(Color.Parse("#F3E4E6")), new Pen(new SolidColorBrush(Ink.WithAlpha(Ink.PlumSoft, 0.4)), 1), slab, 3, 3);
        // Nuclei at fixed pseudo-random depths through the section.
        var rng = new Random(5);
        for (int i = 0; i < 26; i++)
        {
            double z = rng.NextDouble() * 4.6 - 2.3, x = slab.X + 6 + rng.NextDouble() * (slab.Width - 12);
            double blur = Math.Min(1, Math.Abs(z - Value) / 2.5);
            var col = Color.FromArgb((byte)(220 - blur * 150), 92, 52, 120);
            ctx.DrawEllipse(new SolidColorBrush(col), blur > 0.3 ? new Pen(new SolidColorBrush(Color.FromArgb(60, 92, 52, 120)), 2 + blur * 3) : null,
                new Point(x, YFor(z)), 3 + blur, 2.2 + blur);
        }
        for (int v = -4; v <= 4; v++)
        {
            double y = YFor(v);
            ctx.DrawLine(new Pen(Ink.PlumSoftBrush, v == 0 ? 1.2 : 0.7), new Point(4, y), new Point(v % 2 == 0 ? 13 : 9, y));
            if (v % 2 == 0)
            {
                var t = Ink.Text($"{v:+0;−0;0}", Ink.Mono, 9, Ink.PlumSoftBrush);
                ctx.DrawText(t, new Point(w - t.Width - 2, y - t.Height / 2));
            }
        }
        double py = YFor(Value);
        ctx.DrawLine(new Pen(Ink.RoseBrush, 1.8), new Point(14, py), new Point(w - 14, py));
        var g = new StreamGeometry();
        using (var gc = g.Open()) { gc.BeginFigure(new Point(14, py - 6), true); gc.LineTo(new Point(22, py)); gc.LineTo(new Point(14, py + 6)); gc.EndFigure(true); }
        ctx.DrawGeometry(Ink.RoseBrush, null, g);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _drag = true; e.Pointer.Capture(this);
        Value = ValueFor(e.GetPosition(this).Y);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_drag) Value = ValueFor(e.GetPosition(this).Y);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); _drag = false; e.Pointer.Capture(null); }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e) { base.OnPointerWheelChanged(e); Value += e.Delta.Y * 0.1; e.Handled = true; }
}

/// <summary>An illustrated glass slide: frosted printed label, handwritten note, coverslip and the stained section itself.</summary>
public sealed class SlideView : Control
{
    public static readonly StyledProperty<Specimen?> SpecimenProperty = AvaloniaProperty.Register<SlideView, Specimen?>(nameof(Specimen));
    public static readonly StyledProperty<bool> IsSelectedProperty = AvaloniaProperty.Register<SlideView, bool>(nameof(IsSelected));
    public Specimen? Specimen { get => GetValue(SpecimenProperty); set => SetValue(SpecimenProperty, value); }
    public bool IsSelected { get => GetValue(IsSelectedProperty); set => SetValue(IsSelectedProperty, value); }

    static SlideView() => AffectsRender<SlideView>(SpecimenProperty, IsSelectedProperty);

    WriteableBitmap? _image; string? _key;

    protected override Size MeasureOverride(Size available)
    {
        double w = double.IsInfinity(available.Width) ? 330 : Math.Min(available.Width, 380);
        return new Size(w, w / 3 + 14);
    }

    public override void Render(DrawingContext ctx)
    {
        var s = Specimen;
        if (s == null || Bounds.Width < 60) return;
        double w = Bounds.Width, h = w / 3;
        var glass = new Rect(0, 6, w, h);
        // Shadow, glass body and bevel.
        ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(IsSelected ? (byte)70 : (byte)38, 59, 31, 58)), null, glass.Translate(new Vector(2, 4)), 4, 4);
        var body = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.Parse("#F7FBFA"), 0), new GradientStop(Color.Parse("#E8F0EE"), 0.5), new GradientStop(Color.Parse("#F4F8F6"), 1) }
        };
        ctx.DrawRectangle(body, new Pen(new SolidColorBrush(IsSelected ? Ink.RoseGold : Color.Parse("#BFCBC9")), IsSelected ? 2 : 1), glass, 4, 4);

        // Frosted label.
        double lw = h * 0.95;
        var label = new Rect(glass.X + 5, glass.Y + 5, lw, h - 10);
        ctx.DrawRectangle(new SolidColorBrush(Color.Parse(s.LabelHex)), null, label, 2, 2);
        ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(205, 252, 248, 242)), null, label.Deflate(new Thickness(0, h * 0.2, 0, 0)), 1, 1);
        double fs = Math.Clamp(h / 10, 7, 11);
        var brand = Ink.Text("LUMENSCOPE", Ink.Mono, fs * 0.82, Brushes.White, FontWeight.Medium);
        ctx.DrawText(brand, new Point(label.X + 4, label.Y + (h * 0.2 - brand.Height) / 2));
        var acc = Ink.Text(s.Accession, Ink.Mono, fs, Ink.PlumBrush, FontWeight.Medium);
        ctx.DrawText(acc, new Point(label.X + 4, label.Y + h * 0.2 + 3));
        var blk = Ink.Text($"{s.Block} · H&E", Ink.Mono, fs * 0.85, Ink.PlumSoftBrush);
        ctx.DrawText(blk, new Point(label.X + 4, label.Y + h * 0.2 + 3 + acc.Height));
        var note = Ink.Text(s.Latin, Ink.Hand, fs * 1.45, new SolidColorBrush(Color.Parse("#2E3A6B")));
        note.MaxTextWidth = Math.Max(1, label.Width - 8); note.MaxLineCount = 2;
        ctx.DrawText(note, new Point(label.X + 4, label.Bottom - note.Height - 3));

        // Coverslip.
        var cover = new Rect(label.Right + 8, glass.Y + 4, w - label.Width - 22, h - 8);
        ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), new Pen(new SolidColorBrush(Color.FromArgb(70, 120, 150, 150)), 0.8), cover, 1, 1);

        // The section.
        string key = s.Id;
        if (_key != key)
        {
            _key = key;
            _image = Thumbnails.Overview(s, StainKind.HE, 240, 120, bmp => { if (_key == key) { _image = bmp; InvalidateVisual(); } });
        }
        if (_image != null)
        {
            var area = cover.Deflate(6);
            double sc = Math.Min(area.Width / _image.Size.Width, area.Height / _image.Size.Height);
            var dr = new Rect(area.Center.X - _image.Size.Width * sc / 2, area.Center.Y - _image.Size.Height * sc / 2, _image.Size.Width * sc, _image.Size.Height * sc);
            ctx.DrawImage(_image, dr);
        }
        else
        {
            var t = Ink.Text("cutting section…", Ink.Serif, 11, Ink.PlumSoftBrush, style: FontStyle.Italic);
            ctx.DrawText(t, new Point(cover.Center.X - t.Width / 2, cover.Center.Y - t.Height / 2));
        }
        // Glass highlight.
        var sheen = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.3), new GradientStop(Color.FromArgb(70, 255, 255, 255), 0.45), new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.6) }
        };
        ctx.DrawRectangle(sheen, null, glass, 4, 4);
    }
}
