using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Etalon.Core;
using Etalon.ViewModels;

namespace Etalon.Controls;

/// <summary>
/// Physical-style rendering of the instrument bench: the reference source with segmented display
/// and rotary controls, the device under test in its fixture, the acquisition unit, and
/// animated connection indicators along the cables.
/// </summary>
public sealed class BenchCanvas : Control
{
    public static readonly StyledProperty<BenchSim?> BenchProperty =
        AvaloniaProperty.Register<BenchCanvas, BenchSim?>(nameof(Bench));

    public BenchSim? Bench { get => GetValue(BenchProperty); set => SetValue(BenchProperty, value); }

    private BenchSim? _sub;
    private bool _attached;
    private Matrix _toDesign = Matrix.Identity;
    private Layout _layout = Wide();
    private double _coarseAngle = -40, _fineAngle = 20;
    private double _coarseFlash, _fineFlash;
    private int _knob;              // 0 none, 1 coarse, 2 fine
    private double _lastAngle;
    private double _angleAcc;
    private string? _hoverButton;

    private sealed record Layout(Size Design, Rect Ref, Rect Display, Point Coarse, double CoarseR, Point Fine, double FineR,
        Rect Keys, Rect Fixture, Rect Glyph, Rect Daq, Point RefPort, Point FixturePort, Point SensorPort, Point DaqPort);

    static BenchCanvas() => AffectsRender<BenchCanvas>(BenchProperty);

    public BenchCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BenchProperty) Resub();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); _attached = true; Resub(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); _attached = false; Resub(); }

    private void Resub()
    {
        var t = _attached ? Bench : null;
        if (t == _sub) return;
        if (_sub != null) _sub.Ticked -= InvalidateVisual;
        _sub = t;
        if (_sub != null) _sub.Ticked += InvalidateVisual;
    }

    private static Layout Wide() => new(
        new Size(1000, 360),
        Ref: new Rect(14, 24, 400, 300), Display: new Rect(36, 74, 236, 86),
        Coarse: new Point(336, 128), CoarseR: 42, Fine: new Point(336, 244), FineR: 27,
        Keys: new Rect(36, 182, 236, 30),
        Fixture: new Rect(482, 52, 210, 282), Glyph: new Rect(507, 60, 160, 160),
        Daq: new Rect(744, 56, 242, 210),
        RefPort: new Point(270, 296), FixturePort: new Point(482, 300), SensorPort: new Point(640, 92), DaqPort: new Point(744, 214));

    private static Layout Tall() => new(
        new Size(520, 700),
        Ref: new Rect(14, 14, 492, 300), Display: new Rect(36, 64, 300, 86),
        Coarse: new Point(424, 118), CoarseR: 44, Fine: new Point(424, 238), FineR: 28,
        Keys: new Rect(36, 174, 300, 30),
        Fixture: new Rect(18, 372, 214, 300), Glyph: new Rect(45, 384, 160, 160),
        Daq: new Rect(268, 400, 238, 210),
        RefPort: new Point(240, 288), FixturePort: new Point(124, 372), SensorPort: new Point(176, 418), DaqPort: new Point(268, 560));

    protected override Size MeasureOverride(Size availableSize)
    {
        var w = double.IsInfinity(availableSize.Width) ? 1000 : availableSize.Width;
        // Wide layout keeps the bench's landscape proportions; narrow views switch to the stacked layout.
        var h = w < 700 ? Math.Min(w * 700 / 520, 760) : Math.Clamp(w * 360 / 1000, 300, 430);
        return new Size(w, h);
    }

    public override void Render(DrawingContext dc)
    {
        var b = Bench;
        if (b == null || Bounds.Width < 50) return;
        _layout = Bounds.Width < 700 ? Tall() : Wide();
        var L = _layout;
        var scale = Math.Min(Bounds.Width / L.Design.Width, Bounds.Height / L.Design.Height);
        var ox = (Bounds.Width - L.Design.Width * scale) / 2;
        var oy = (Bounds.Height - L.Design.Height * scale) / 2;
        var m = Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(ox, oy);
        _toDesign = m.Invert();
        _coarseFlash = Math.Max(0, _coarseFlash - 0.08);
        _fineFlash = Math.Max(0, _fineFlash - 0.08);

        using (dc.PushTransform(m))
        {
            DrawBenchTop(dc, L);
            DrawCables(dc, L, b);
            DrawReference(dc, L, b);
            DrawFixture(dc, L, b);
            DrawDaq(dc, L, b);
        }
    }

    // ----- Bench surface -----

    private static void DrawBenchTop(DrawingContext dc, Layout L)
    {
        var r = new Rect(L.Design);
        dc.DrawRectangle(Palette.B(Palette.MintLight, 0.5), null, r);
        var hair = Palette.P(Palette.WithA(Palette.RuleDark, 40), 0.5);
        for (var x = 0.0; x < r.Width; x += 20) dc.DrawLine(hair, new Point(x, r.Height - 6), new Point(x, r.Height - (x % 100 == 0 ? 16 : 10)));
        dc.DrawLine(Palette.P(Palette.RuleDark, 0.8), new Point(0, r.Height - 6), new Point(r.Width, r.Height - 6));
        for (var x = 0.0; x < r.Width; x += 100)
            Palette.DrawText(dc, (x / 10).ToString("F0", Palette.Inv), Palette.Mono, 7, Palette.Ink3, new Point(x + 2, r.Height - 17));
    }

    private static IBrush Brushed(Rect r) => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#F2F4F1"), 0),
            new GradientStop(Color.Parse("#E2E7E3"), 0.55),
            new GradientStop(Color.Parse("#D3DAD5"), 1),
        }
    };

    private static void Screw(DrawingContext dc, Point p)
    {
        dc.DrawEllipse(SensorBrush(Palette.Steel2), Palette.P(Palette.Steel4, 0.6), p, 4, 4);
        dc.DrawLine(Palette.P(Palette.Steel4, 0.9), p + new Point(-2.6, 1.2), p + new Point(2.6, -1.2));
    }

    private static IBrush SensorBrush(Color c) => new RadialGradientBrush
    {
        GradientOrigin = new RelativePoint(0.35, 0.3, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Palette.Mix(c, Colors.White, 0.6), 0), new GradientStop(c, 0.7), new GradientStop(Palette.Mix(c, Colors.Black, 0.3), 1) }
    };

    // ----- Reference instrument -----

    private void DrawReference(DrawingContext dc, Layout L, BenchSim b)
    {
        var r = L.Ref;
        dc.DrawRectangle(Palette.B(Colors.Black, 0.10), null, r.Translate(new Vector(2, 4)), 3, 3);
        dc.DrawRectangle(Palette.B(Palette.Graphite), null, r, 3, 3);
        var face = r.Deflate(6);
        dc.DrawRectangle(Brushed(face), Palette.P(Palette.Steel3, 0.6), face, 1.5, 1.5);
        // Fine brushing lines.
        var brush = Palette.P(Palette.WithA(Colors.White, 60), 0.4);
        for (var y = face.Top + 2; y < face.Bottom; y += 2.2) dc.DrawLine(brush, new Point(face.Left + 2, y), new Point(face.Right - 2, y));
        foreach (var p in new[] { face.TopLeft + new Point(9, 9), face.TopRight + new Point(-9, 9), face.BottomLeft + new Point(9, -9), face.BottomRight + new Point(-9, -9) }) Screw(dc, p);

        var title = b.Spec.Reference.Split(" with ")[0];
        Palette.Engrave(dc, "HALDENWYL  PRÄZISION", Palette.SansSemi, 9, new Point(face.Left + 22, face.Top + 10), 0, 0, Palette.Graphite);
        Palette.Engrave(dc, title.ToUpperInvariant(), Palette.Sans, 8.5, new Point(face.Left + 22, face.Top + 23));
        Palette.Engrave(dc, "REFERENCE SOURCE", Palette.SerifItalic, 9, new Point(face.Right - 22, face.Top + 10), 1, 0, Palette.Burgundy);

        // Display window.
        var d = L.Display;
        dc.DrawRectangle(Palette.B(Palette.Steel4), null, d.Inflate(4), 2, 2);
        dc.DrawRectangle(Palette.B(Palette.Lcd), null, d);
        var digits = Fixed(b.Spec, b.RefOut, 8);
        SevenSeg.Draw(dc, digits, new Rect(d.X + 10, d.Y + 14, d.Width - 52, 42), Palette.LcdOn, Palette.LcdOff);
        Palette.DrawText(dc, b.Spec.Unit, Palette.SansSemi, 13, Palette.LcdOn, new Point(d.Right - 8, d.Y + 18), 1, 0);
        Palette.DrawText(dc, "REF", Palette.MonoMedium, 8, Palette.Mix(Palette.LcdOn, Palette.Lcd, 0.2), new Point(d.Right - 8, d.Y + 38), 1, 0);
        var setText = "SET " + b.Spec.Format(b.Setpoint);
        Palette.DrawText(dc, setText, Palette.Mono, 9, Palette.Mix(Palette.LcdOn, Palette.Lcd, 0.35), new Point(d.X + 10, d.Bottom - 16));
        var ramp = Math.Abs(b.Setpoint - b.RefOut) > b.Spec.Span * 1e-4;
        Palette.DrawText(dc, ramp ? "▶ RAMP" : "■ HOLD", Palette.MonoMedium, 9, ramp ? Palette.Mix(Palette.LcdOn, Palette.Burgundy, 0.1) : Palette.Mix(Palette.LcdOn, Palette.Lcd, 0.35), new Point(d.Right - 8, d.Bottom - 16), 1, 0);
        dc.DrawRectangle(Palette.B(Colors.White, 0.05), null, new Rect(d.X, d.Y, d.Width, d.Height * 0.42));

        // Soft keys.
        var keys = new[] { ("−", "down"), ("+", "up"), ("0 %", "0"), ("50 %", "50"), ("100 %", "100"), (b.FineMode ? "FINE" : "COARSE", "mode") };
        var kw = (L.Keys.Width - 5 * 6) / keys.Length;
        for (var i = 0; i < keys.Length; i++)
        {
            var kr = new Rect(L.Keys.X + i * (kw + 6), L.Keys.Y, kw, L.Keys.Height);
            var hover = _hoverButton == keys[i].Item2;
            dc.DrawRectangle(Palette.B(Colors.Black, 0.18), null, kr.Translate(new Vector(0, 1.5)), 2, 2);
            dc.DrawRectangle(new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(hover ? Color.Parse("#FFFFFF") : Color.Parse("#F7F8F6"), 0), new GradientStop(Color.Parse("#D5DBD7"), 1) }
            }, Palette.P(Palette.Steel3, 0.7), kr, 2, 2);
            var active = keys[i].Item2 == "mode" && b.FineMode;
            Palette.DrawText(dc, keys[i].Item1, Palette.SansSemi, 9.5, active ? Palette.Burgundy : Palette.Graphite, kr.Center, 0.5, 0.5);
        }
        Palette.Engrave(dc, "SETPOINT", Palette.Sans, 7.5, new Point(L.Keys.X, L.Keys.Bottom + 6));
        Palette.Engrave(dc, "PRESET", Palette.Sans, 7.5, new Point(L.Keys.X + 2 * (kw + 6), L.Keys.Bottom + 6));

        // Status lamps.
        var ly = L.Keys.Bottom + 34;
        Lamp(dc, new Point(L.Keys.X + 6, ly), true, Palette.Ok, "OUTPUT");
        Lamp(dc, new Point(L.Keys.X + 76, ly), !ramp, Palette.Ok, "STABLE");
        Lamp(dc, new Point(L.Keys.X + 146, ly), ramp, Palette.Burgundy, "SLEW");
        Lamp(dc, new Point(L.Keys.X + 206, ly), ((int)(b.Now * 2)) % 2 == 0, Palette.Warn, "LINK");

        // Knobs.
        Knob(dc, L.Coarse, L.CoarseR, _coarseAngle, "COARSE", _coarseFlash, 20);
        Knob(dc, L.Fine, L.FineR, _fineAngle, "FINE", _fineFlash, 40);

        // Output terminals.
        var post = L.RefPort;
        Terminal(dc, post + new Point(-26, 0), Palette.Fail, "HI");
        Terminal(dc, post, Palette.Graphite, "LO");
        Terminal(dc, post + new Point(26, 0), Palette.Ok, "GND");
        Palette.Engrave(dc, "OUTPUT", Palette.Sans, 7.5, post + new Point(-40, -24));
    }

    private static string Fixed(SensorSpec spec, double v, int width)
    {
        var s = spec.Format(v);
        if (s.Replace(".", "").Length > width)
            s = v.ToString("F" + Math.Max(0, spec.Decimals - (s.Replace(".", "").Length - width)), Palette.Inv);
        return s.PadLeft(width + (s.Contains('.') ? 1 : 0));
    }

    private static void Lamp(DrawingContext dc, Point p, bool on, Color c, string label)
    {
        dc.DrawEllipse(Palette.B(Palette.Steel4), null, p, 5, 5);
        dc.DrawEllipse(on ? SensorBrush(c) : Palette.B(Palette.Mix(c, Palette.Steel3, 0.75)), null, p, 3.6, 3.6);
        if (on) dc.DrawEllipse(Palette.B(c, 0.18), null, p, 8, 8);
        Palette.Engrave(dc, label, Palette.Sans, 7.5, p + new Point(9, 0), 0, 0.5);
    }

    private static void Terminal(DrawingContext dc, Point p, Color c, string label)
    {
        dc.DrawEllipse(Palette.B(Palette.Steel4), null, p, 9, 9);
        dc.DrawEllipse(SensorBrush(c), Palette.P(Palette.Graphite, 0.6), p, 7, 7);
        dc.DrawEllipse(SensorBrush(Palette.Steel2), null, p, 2.6, 2.6);
        Palette.Engrave(dc, label, Palette.SansMedium, 7, p + new Point(0, 11), 0.5, 0);
    }

    private static void Knob(DrawingContext dc, Point c, double r, double angle, string label, double flash, int divisions)
    {
        // Engraved dial.
        var tick = Palette.P(Palette.Ink2, 0.7);
        for (var i = 0; i <= divisions; i++)
        {
            var a = (-225 + 270.0 * i / divisions) * Math.PI / 180;
            var len = i % 5 == 0 ? 7 : 3.5;
            var p0 = c + new Point(Math.Cos(a) * (r + 5), Math.Sin(a) * (r + 5));
            var p1 = c + new Point(Math.Cos(a) * (r + 5 + len), Math.Sin(a) * (r + 5 + len));
            dc.DrawLine(tick, p0, p1);
            if (i % (divisions / 4) == 0)
                Palette.DrawText(dc, (i * 10 / divisions).ToString(Palette.Inv), Palette.Mono, 7, Palette.Ink3, c + new Point(Math.Cos(a) * (r + 18), Math.Sin(a) * (r + 18)), 0.5, 0.5);
        }
        Palette.Engrave(dc, label, Palette.SansSemi, 8, c + new Point(0, r + 21), 0.5, 0);

        // Skirt with knurling.
        dc.DrawEllipse(Palette.B(Colors.Black, 0.22), null, c + new Point(1.5, 3), r + 1, r + 1);
        dc.DrawEllipse(Palette.B(Palette.Graphite), null, c, r, r);
        var knurl = Palette.P(Palette.WithA(Colors.White, 50), 0.8);
        var n = (int)(r * 1.6);
        for (var i = 0; i < n; i++)
        {
            var a = angle * Math.PI / 180 + i * 2 * Math.PI / n;
            dc.DrawLine(knurl, c + new Point(Math.Cos(a) * (r - 5), Math.Sin(a) * (r - 5)), c + new Point(Math.Cos(a) * (r - 0.8), Math.Sin(a) * (r - 0.8)));
        }
        // Cap.
        var cap = new RadialGradientBrush
        {
            GradientOrigin = new RelativePoint(0.35, 0.28, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.Parse("#F4F6F4"), 0), new GradientStop(Color.Parse("#C3CAC6"), 0.65), new GradientStop(Color.Parse("#8B948F"), 1) }
        };
        dc.DrawEllipse(cap, Palette.P(Palette.Steel4, 0.8), c, r - 6, r - 6);
        // Concentric machining rings.
        for (var rr = r - 9; rr > 4; rr -= 3) dc.DrawEllipse(null, Palette.P(Palette.WithA(Colors.White, 45), 0.4), c, rr, rr);
        // Index line.
        var ia = angle * Math.PI / 180 - Math.PI / 2;
        var idx = Palette.P(Palette.Mix(Palette.Burgundy, Colors.White, flash * 0.5), 2.2 + flash, null, PenLineCap.Round);
        dc.DrawLine(idx, c + new Point(Math.Cos(ia) * (r * 0.25), Math.Sin(ia) * (r * 0.25)), c + new Point(Math.Cos(ia) * (r - 8), Math.Sin(ia) * (r - 8)));
        if (flash > 0) dc.DrawEllipse(null, Palette.P(Palette.WithA(Palette.Burgundy, (byte)(140 * flash)), 1.2), c, r + 2, r + 2);
    }

    // ----- Fixture and device under test -----

    private static void DrawFixture(DrawingContext dc, Layout L, BenchSim b)
    {
        var r = L.Fixture;
        var block = new Rect(r.X, r.Y + 140, r.Width, r.Height - 140);
        dc.DrawRectangle(Palette.B(Colors.Black, 0.1), null, block.Translate(new Vector(2, 4)), 3, 3);
        dc.DrawRectangle(Brushed(block), Palette.P(Palette.Steel3, 0.8), block, 3, 3);
        var well = new Rect(r.Center.X - 26, block.Y - 4, 52, 34);
        dc.DrawRectangle(Palette.B(Palette.Steel4), Palette.P(Palette.Graphite, 0.8), well, 2, 2);
        Palette.Engrave(dc, b.Spec.Fixture.ToUpperInvariant(), Palette.Sans, 7.5, new Point(r.Center.X, block.Y + 40), 0.5, 0);
        Palette.Engrave(dc, "DEVICE UNDER TEST", Palette.SerifItalic, 9, new Point(r.Center.X, block.Y + 56), 0.5, 0, Palette.Burgundy);

        // Settling indicator on the fixture: a fine bar graph of |target − lagged|.
        var bar = new Rect(block.X + 18, block.Bottom - 30, block.Width - 36, 8);
        dc.DrawRectangle(Palette.B(Palette.Lcd), null, bar);
        var lit = (int)Math.Round((1 - b.Activity) * 24);
        for (var i = 0; i < 24; i++)
        {
            var seg = new Rect(bar.X + 2 + i * (bar.Width - 4) / 24, bar.Y + 2, (bar.Width - 4) / 24 - 1.5, 4);
            dc.DrawRectangle(Palette.B(i < lit ? (b.Settled ? Palette.Ok : Palette.Warn) : Palette.LcdOff), null, seg);
        }
        Palette.Engrave(dc, b.Settled ? "THERMAL / MECHANICAL EQUILIBRIUM" : "APPROACHING EQUILIBRIUM", Palette.Sans, 7, new Point(bar.Center.X, bar.Bottom + 4), 0.5, 0);

        // Device.
        SensorGlyph.Draw(dc, b.Spec.Kind, L.Glyph, b.Spec.Color, true);
        Palette.DrawText(dc, b.Spec.Code, Palette.SerifMedium, 12, Palette.Graphite, new Point(L.Glyph.X + 50, L.Glyph.Top + 2), 1, 0);
        Palette.DrawText(dc, "S/N " + b.Spec.Serial, Palette.Mono, 7.5, Palette.Ink3, new Point(L.Glyph.X + 50, L.Glyph.Top + 18), 1, 0);
    }

    // ----- Acquisition unit -----

    private static void DrawDaq(DrawingContext dc, Layout L, BenchSim b)
    {
        var r = L.Daq;
        dc.DrawRectangle(Palette.B(Colors.Black, 0.10), null, r.Translate(new Vector(2, 4)), 3, 3);
        dc.DrawRectangle(Palette.B(Color.Parse("#2A302D")), null, r, 3, 3);
        var face = r.Deflate(5);
        dc.DrawRectangle(Brushed(face), Palette.P(Palette.Steel3, 0.6), face, 1.5, 1.5);
        Screw(dc, face.TopLeft + new Point(8, 8));
        Screw(dc, face.TopRight + new Point(-8, 8));
        Palette.Engrave(dc, "ETALON  DAQ-8", Palette.SansSemi, 9, new Point(face.X + 20, face.Y + 7), 0, 0, Palette.Graphite);
        Palette.Engrave(dc, "CH 3 · " + b.Spec.Principle.ToUpperInvariant(), Palette.Sans, 7.5, new Point(face.X + 20, face.Y + 20));

        var d = new Rect(face.X + 12, face.Y + 38, face.Width - 24, 64);
        dc.DrawRectangle(Palette.B(Palette.Steel4), null, d.Inflate(3), 2, 2);
        dc.DrawRectangle(Palette.B(Palette.Lcd), null, d);
        SevenSeg.Draw(dc, Fixed(b.Spec, b.Reading, 7), new Rect(d.X + 8, d.Y + 10, d.Width - 46, 32), Palette.LcdOn, Palette.LcdOff);
        Palette.DrawText(dc, b.Spec.Unit, Palette.SansSemi, 11, Palette.LcdOn, new Point(d.Right - 6, d.Y + 12), 1, 0);
        Palette.DrawText(dc, $"RAW {b.RawText} {b.Spec.RawUnit}", Palette.Mono, 8.5, Palette.Mix(Palette.LcdOn, Palette.Lcd, 0.35), new Point(d.X + 8, d.Bottom - 14));
        Palette.DrawText(dc, b.Branch == Direction.Up ? "▲" : "▼", Palette.Mono, 9, Palette.Mix(Palette.LcdOn, Palette.Lcd, 0.2), new Point(d.Right - 6, d.Bottom - 14), 1, 0);
        dc.DrawRectangle(Palette.B(Colors.White, 0.05), null, new Rect(d.X, d.Y, d.Width, d.Height * 0.4));

        var y = d.Bottom + 12;
        Row(dc, face.X + 14, face.Right - 14, y, "ERROR  y − x", b.ErrorText + " " + b.Spec.Unit, Math.Abs(b.Error) > b.Session.Tolerance * 4 ? Palette.Fail : Palette.Graphite);
        Row(dc, face.X + 14, face.Right - 14, y + 16, "DRIFT  (×" + BenchSim.DriftTimeLapse.ToString("F0", Palette.Inv) + " time-lapse)", b.DriftText, Palette.Graphite);
        Row(dc, face.X + 14, face.Right - 14, y + 32, "RESPONSE", b.Settled ? "STABLE" : "SETTLING", b.Settled ? Palette.Ok : Palette.Burgundy);
        Lamp(dc, new Point(face.X + 18, face.Bottom - 14), b.NoiseOn, Palette.Ok, "NOISE");
        Lamp(dc, new Point(face.X + 74, face.Bottom - 14), b.DelayOn, Palette.Ok, "LAG");
        Lamp(dc, new Point(face.X + 118, face.Bottom - 14), b.DriftOn, Palette.Ok, "DRIFT");
        Lamp(dc, new Point(face.X + 170, face.Bottom - 14), b.HysteresisOn, Palette.Ok, "HYST");
    }

    private static void Row(DrawingContext dc, double x0, double x1, double y, string label, string value, Color c)
    {
        Palette.Engrave(dc, label, Palette.Sans, 7.5, new Point(x0, y));
        Palette.DrawText(dc, value, Palette.MonoMedium, 9, c, new Point(x1, y - 1), 1, 0);
        dc.DrawLine(Palette.P(Palette.WithA(Palette.RuleDark, 60), 0.5), new Point(x0, y + 13), new Point(x1, y + 13));
    }

    // ----- Cables and connection indicators -----

    private static void DrawCables(DrawingContext dc, Layout L, BenchSim b)
    {
        var a = L.RefPort;
        var f = L.FixturePort;
        var p1 = new[] { a, a + new Point(0, 40), f + new Point(-60, 40), f + new Point(-10, 0) };
        var s = L.SensorPort;
        var q = L.DaqPort;
        var p2 = new[] { s, s + new Point(40, -30), q + new Point(-70, 0), q };
        var tall = L.Design.Width < 700;
        if (tall)
        {
            p1 = [a, a + new Point(0, 30), f + new Point(0, -50), f + new Point(0, -6)];
            p2 = [s, s + new Point(40, -10), q + new Point(-50, 0), q];
        }
        Cable(dc, p1, Palette.Graphite, b, 0);
        Cable(dc, p2, b.Spec.Color, b, 0.5);
    }

    private static Point Bez(Point[] p, double t)
    {
        var u = 1 - t;
        return new Point(
            u * u * u * p[0].X + 3 * u * u * t * p[1].X + 3 * u * t * t * p[2].X + t * t * t * p[3].X,
            u * u * u * p[0].Y + 3 * u * u * t * p[1].Y + 3 * u * t * t * p[2].Y + t * t * t * p[3].Y);
    }

    private static void Cable(DrawingContext dc, Point[] p, Color c, BenchSim b, double phase)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(p[0], false);
            g.CubicBezierTo(p[1], p[2], p[3]);
            g.EndFigure(false);
        }
        dc.DrawGeometry(null, Palette.P(Palette.WithA(Colors.Black, 40), 6, null, PenLineCap.Round), geo);
        dc.DrawGeometry(null, Palette.P(c, 4.2, null, PenLineCap.Round), geo);
        dc.DrawGeometry(null, Palette.P(Palette.WithA(Colors.White, 60), 1, null, PenLineCap.Round), geo);

        // Signal pulses travel faster while the system is moving.
        var speed = 0.18 + 0.9 * b.Activity;
        var col = b.Settled ? Palette.Mix(Palette.Ok, Colors.White, 0.25) : Palette.Mix(Palette.Burgundy, Colors.White, 0.2);
        const int n = 5;
        for (var i = 0; i < n; i++)
        {
            var t = (b.Now * speed + phase + (double)i / n) % 1;
            var pt = Bez(p, t);
            dc.DrawEllipse(Palette.B(col, 0.35), null, pt, 5, 5);
            dc.DrawEllipse(Palette.B(col), null, pt, 2.4, 2.4);
        }
        dc.DrawEllipse(Palette.B(Palette.Steel4), null, p[3], 4.5, 4.5);
    }

    // ----- Interaction -----

    private Point ToDesign(Point p) => _toDesign.Transform(p);

    private string? HitButton(Point d)
    {
        var L = _layout;
        if (L == null) return null;
        var keys = new[] { "down", "up", "0", "50", "100", "mode" };
        var kw = (L.Keys.Width - 5 * 6) / keys.Length;
        for (var i = 0; i < keys.Length; i++)
            if (new Rect(L.Keys.X + i * (kw + 6), L.Keys.Y, kw, L.Keys.Height).Contains(d)) return keys[i];
        return null;
    }

    private int HitKnob(Point d)
    {
        var L = _layout;
        if (L == null) return 0;
        if (Dist(d, L.Coarse) < L.CoarseR + 4) return 1;
        if (Dist(d, L.Fine) < L.FineR + 4) return 2;
        return 0;
    }

    private static double Dist(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private double AngleAt(Point d, int knob)
    {
        var c = knob == 1 ? _layout.Coarse : _layout.Fine;
        return Math.Atan2(d.Y - c.Y, d.X - c.X) * 180 / Math.PI;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var b = Bench;
        if (b == null) return;
        var d = ToDesign(e.GetPosition(this));
        var btn = HitButton(d);
        if (btn != null)
        {
            switch (btn)
            {
                case "down": b.Turn(-1, b.FineMode); Kick(b.FineMode ? 2 : 1, -1); break;
                case "up": b.Turn(1, b.FineMode); Kick(b.FineMode ? 2 : 1, 1); break;
                case "mode": b.FineMode = !b.FineMode; break;
                default: b.Setpoint = b.Spec.Min + b.Spec.Span * double.Parse(btn, Palette.Inv) / 100; break;
            }
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        _knob = HitKnob(d);
        if (_knob != 0)
        {
            _lastAngle = AngleAt(d, _knob);
            _angleAcc = 0;
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    private void Kick(int knob, int detents)
    {
        var step = knob == 1 ? 7.5 : 5;
        if (knob == 1) { _coarseAngle += detents * step; _coarseFlash = 1; }
        else { _fineAngle += detents * step; _fineFlash = 1; }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var b = Bench;
        if (b == null) return;
        var d = ToDesign(e.GetPosition(this));
        if (_knob != 0)
        {
            var a = AngleAt(d, _knob);
            var delta = a - _lastAngle;
            if (delta > 180) delta -= 360;
            if (delta < -180) delta += 360;
            _lastAngle = a;
            _angleAcc += delta;
            var step = _knob == 1 ? 7.5 : 5;
            var detents = (int)(_angleAcc / step);
            if (detents != 0)
            {
                _angleAcc -= detents * step;
                b.Turn(detents, _knob == 2);
                Kick(_knob, detents);
            }
            InvalidateVisual();
            return;
        }
        var hover = HitButton(d);
        var knob = HitKnob(d);
        if (hover != _hoverButton) { _hoverButton = hover; InvalidateVisual(); }
        Cursor = new Cursor(hover != null ? StandardCursorType.Hand : knob != 0 ? StandardCursorType.SizeAll : StandardCursorType.Arrow);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _knob = 0;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var b = Bench;
        if (b == null) return;
        var knob = HitKnob(ToDesign(e.GetPosition(this)));
        if (knob == 0) return;
        var detents = e.Delta.Y > 0 ? 1 : -1;
        b.Turn(detents, knob == 2);
        Kick(knob, detents);
        InvalidateVisual();
        e.Handled = true;
    }
}

/// <summary>Seven-segment numeral renderer with faintly visible unlit segments.</summary>
public static class SevenSeg
{
    // Segments: a b c d e f g
    private static readonly Dictionary<char, string> Map = new()
    {
        ['0'] = "abcdef", ['1'] = "bc", ['2'] = "abged", ['3'] = "abgcd", ['4'] = "fgbc", ['5'] = "afgcd",
        ['6'] = "afgedc", ['7'] = "abc", ['8'] = "abcdefg", ['9'] = "abcdfg", ['-'] = "g", ['−'] = "g", [' '] = ""
    };

    public static void Draw(DrawingContext dc, string text, Rect r, Color on, Color off)
    {
        var cells = text.Count(c => c != '.');
        if (cells == 0) return;
        var cw = r.Width / cells;
        var h = r.Height;
        var w = Math.Min(cw * 0.68, h * 0.55);
        var t = Math.Max(1.5, w * 0.17);
        var x = r.X;
        var onB = Palette.B(on);
        var offB = Palette.B(off);
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch == '.') continue;
            var lit = Map.TryGetValue(ch, out var segs) ? segs : "";
            var ox = x + (cw - w) / 2;
            DigitSegments(dc, ox, r.Y, w, h, t, lit, onB, offB);
            if (i + 1 < text.Length && text[i + 1] == '.')
                dc.DrawRectangle(onB, null, new Rect(x + cw - t * 0.5, r.Bottom - t, t, t));
            x += cw;
        }
    }

    private static void DigitSegments(DrawingContext dc, double x, double y, double w, double h, double t, string lit, IBrush on, IBrush off)
    {
        var sk = w * 0.12; // italic skew
        Point P(double px, double py) => new(x + px + sk * (1 - py / h), y + py);
        var hh = h / 2;
        var segs = new Dictionary<char, Point[]>
        {
            ['a'] = [P(t, 0), P(w - t, 0), P(w - t * 1.5, t), P(t * 1.5, t)],
            ['d'] = [P(t * 1.5, h - t), P(w - t * 1.5, h - t), P(w - t, h), P(t, h)],
            ['g'] = [P(t, hh), P(t * 1.5, hh - t / 2), P(w - t * 1.5, hh - t / 2), P(w - t, hh), P(w - t * 1.5, hh + t / 2), P(t * 1.5, hh + t / 2)],
            ['f'] = [P(0, t * 0.8), P(t, t * 1.6), P(t, hh - t * 0.7), P(0, hh - t * 0.2)],
            ['b'] = [P(w, t * 0.8), P(w, hh - t * 0.2), P(w - t, hh - t * 0.7), P(w - t, t * 1.6)],
            ['e'] = [P(0, hh + t * 0.2), P(t, hh + t * 0.7), P(t, h - t * 1.6), P(0, h - t * 0.8)],
            ['c'] = [P(w, hh + t * 0.2), P(w, h - t * 0.8), P(w - t, h - t * 1.6), P(w - t, hh + t * 0.7)],
        };
        foreach (var (k, pts) in segs)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(pts[0], true);
                for (var i = 1; i < pts.Length; i++) c.LineTo(pts[i]);
                c.EndFigure(true);
            }
            dc.DrawGeometry(lit.Contains(k) ? on : off, null, g);
        }
    }
}

/// <summary>Strip chart of the last forty seconds on the bench: reference input and sensor reading.</summary>
public sealed class BenchTrace : Control
{
    public static readonly StyledProperty<BenchSim?> BenchProperty =
        AvaloniaProperty.Register<BenchTrace, BenchSim?>(nameof(Bench));

    public BenchSim? Bench { get => GetValue(BenchProperty); set => SetValue(BenchProperty, value); }

    private BenchSim? _sub;
    private bool _attached;
    private double _lo = double.NaN, _hi = double.NaN;

    public BenchTrace() { ClipToBounds = true; }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BenchProperty) { _lo = _hi = double.NaN; Resub(); }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); _attached = true; Resub(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); _attached = false; Resub(); }

    private void Resub()
    {
        var t = _attached ? Bench : null;
        if (t == _sub) return;
        if (_sub != null) _sub.Ticked -= InvalidateVisual;
        _sub = t;
        if (_sub != null) _sub.Ticked += InvalidateVisual;
    }

    public override void Render(DrawingContext dc)
    {
        var b = Bench;
        dc.DrawRectangle(Palette.PaperBrush, null, new Rect(Bounds.Size));
        if (b == null || b.History.Count < 2 || Bounds.Width < 80) return;
        var hist = b.History;
        var now = hist[^1].T;
        var lo = Math.Min(hist.Min(h => h.Ref), hist.Min(h => h.Reading));
        var hi = Math.Max(hist.Max(h => h.Ref), hist.Max(h => h.Reading));
        var pad = Math.Max((hi - lo) * 0.15, b.Spec.Span * 0.002 + b.Session.Repeatability * 4);
        lo -= pad; hi += pad;
        // Ease the vertical range so the trace does not jump.
        if (double.IsNaN(_lo)) { _lo = lo; _hi = hi; }
        _lo += (lo - _lo) * 0.12;
        _hi += (hi - _hi) * 0.12;
        _lo = Math.Min(_lo, lo); _hi = Math.Max(_hi, hi);

        var f = new Frame(new Rect(58, 22, Bounds.Width - 72, Bounds.Height - 46), -40, 0, _lo, _hi);
        var (xs, ys) = PlotKit.DrawPaper(dc, f, 8, 4);
        using (dc.PushClip(f.R))
        {
            Line(dc, f, hist, now, h => h.Ref, Palette.P(Palette.Graphite, 1, new DashStyle([5, 3], 0)));
            Line(dc, f, hist, now, h => h.Reading, Palette.P(Palette.Burgundy, 1.3));
        }
        PlotKit.DrawAxes(dc, f, xs, ys, xf: v => (v == 0 ? "now" : PlotKit.FormatTick(v, 0) + " s"), fontSize: 9);
        PlotKit.Label(dc, $"LIVE RESPONSE · last 40 s · [{b.Spec.Unit}]", new Point(f.R.Left, 5));
        var lx = f.R.Right - 230;
        dc.DrawLine(Palette.P(Palette.Graphite, 1, new DashStyle([5, 3], 0)), new Point(lx, 11), new Point(lx + 18, 11));
        Palette.DrawText(dc, "reference input", Palette.Sans, 9.5, Palette.Ink2, new Point(lx + 22, 4));
        dc.DrawLine(Palette.P(Palette.Burgundy, 1.3), new Point(lx + 110, 11), new Point(lx + 128, 11));
        Palette.DrawText(dc, "sensor reading", Palette.Sans, 9.5, Palette.Ink2, new Point(lx + 132, 4));
    }

    private static void Line(DrawingContext dc, Frame f, List<BenchSample> hist, double now, Func<BenchSample, double> sel, IPen pen)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(f.P(hist[0].T - now, sel(hist[0])), false);
            for (var i = 1; i < hist.Count; i++) g.LineTo(f.P(hist[i].T - now, sel(hist[i])));
            g.EndFigure(false);
        }
        dc.DrawGeometry(null, pen, geo);
    }
}
