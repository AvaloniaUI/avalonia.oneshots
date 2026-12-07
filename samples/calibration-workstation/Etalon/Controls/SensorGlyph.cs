using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Etalon.Core;

namespace Etalon.Controls;

/// <summary>Technical illustration of a device under test, drawn in a 100 × 100 unit box.</summary>
public sealed class SensorGlyph : Control
{
    public static readonly StyledProperty<SensorKind> KindProperty =
        AvaloniaProperty.Register<SensorGlyph, SensorKind>(nameof(Kind));
    public static readonly StyledProperty<Color> AccentProperty =
        AvaloniaProperty.Register<SensorGlyph, Color>(nameof(Accent), Palette.Burgundy);
    public static readonly StyledProperty<bool> DetailedProperty =
        AvaloniaProperty.Register<SensorGlyph, bool>(nameof(Detailed));

    public SensorKind Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public Color Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public bool Detailed { get => GetValue(DetailedProperty); set => SetValue(DetailedProperty, value); }

    static SensorGlyph() => AffectsRender<SensorGlyph>(KindProperty, AccentProperty, DetailedProperty);

    public override void Render(DrawingContext dc) => Draw(dc, Kind, new Rect(Bounds.Size), Accent, Detailed);

    private static IBrush MetalH(double lightness = 0) => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Palette.Mix(Palette.Steel3, Colors.White, lightness), 0),
            new GradientStop(Palette.Mix(Palette.Steel1, Colors.White, lightness), 0.32),
            new GradientStop(Palette.Mix(Palette.Steel2, Colors.White, lightness), 0.62),
            new GradientStop(Palette.Mix(Palette.Steel4, Colors.White, lightness), 1),
        }
    };

    private static IBrush MetalV() => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Palette.Steel1, 0),
            new GradientStop(Palette.Steel2, 0.5),
            new GradientStop(Palette.Steel3, 1),
        }
    };

    private static IBrush Tint(Color c) => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Palette.Mix(c, Colors.Black, 0.25), 0),
            new GradientStop(Palette.Mix(c, Colors.White, 0.35), 0.35),
            new GradientStop(c, 0.7),
            new GradientStop(Palette.Mix(c, Colors.Black, 0.35), 1),
        }
    };

    public static void Draw(DrawingContext dc, SensorKind kind, Rect r, Color accent, bool detailed)
    {
        var size = Math.Min(r.Width, r.Height);
        if (size < 4) return;
        var s = size / 100;
        var m = Matrix.CreateScale(s, s) * Matrix.CreateTranslation(r.X + (r.Width - size) / 2, r.Y + (r.Height - size) / 2);
        using (dc.PushTransform(m))
        {
            var line = Palette.P(Palette.Graphite, Math.Max(0.6, 0.9 / s * 0.9));
            var thin = Palette.P(Palette.Ink2, Math.Max(0.35, 0.5 / s * 0.9));
            switch (kind)
            {
                case SensorKind.Prt: Prt(dc, accent, detailed, line, thin); break;
                case SensorKind.Pressure: Pressure(dc, accent, detailed, line, thin); break;
                case SensorKind.LoadCell: LoadCell(dc, accent, detailed, line, thin); break;
                case SensorKind.Humidity: Humidity(dc, accent, detailed, line, thin); break;
                case SensorKind.Optical: Optical(dc, accent, detailed, line, thin); break;
                default: Encoder(dc, accent, detailed, line, thin); break;
            }
        }
    }

    private static Geometry Path(string data) => Geometry.Parse(data);

    private static void Prt(DrawingContext dc, Color a, bool d, IPen line, IPen thin)
    {
        // Cable leaving the head.
        dc.DrawGeometry(null, Palette.P(a, 4.2, null, PenLineCap.Round), Path("M 58,17 C 74,12 82,24 92,10"));
        // Connection head.
        dc.DrawRectangle(MetalH(), line, new Rect(30, 6, 28, 24), 3, 3);
        dc.DrawRectangle(Tint(a), line, new Rect(30, 14, 28, 5));
        // Hex transition and neck.
        dc.DrawGeometry(MetalH(0.1), line, Path("M 36,30 L 52,30 L 50,37 L 38,37 Z"));
        // Sheath.
        dc.DrawGeometry(MetalH(0.2), line, Path("M 41.5,37 L 46.5,37 L 46.5,90 Q 44,96 41.5,90 Z"));
        if (d)
        {
            dc.DrawLine(thin, new Point(43, 40), new Point(43, 88));
            for (var y = 7.5; y < 13; y += 1.6) dc.DrawLine(thin, new Point(32, y), new Point(56, y));
            Palette.Engrave(dc, "Pt100", Palette.SansSemi, 5.2, new Point(44, 21.5), 0.5, 0);
            dc.DrawRectangle(Palette.B(a, 0.25), null, new Rect(41.5, 78, 5, 12));
            Palette.DrawText(dc, "φ 6 mm", Palette.Mono, 4, Palette.Ink3, new Point(50, 70));
            dc.DrawLine(thin, new Point(48.5, 72), new Point(46.8, 72));
        }
    }

    private static void Pressure(DrawingContext dc, Color a, bool d, IPen line, IPen thin)
    {
        dc.DrawGeometry(null, Palette.P(a, 4, null, PenLineCap.Round), Path("M 50,8 C 50,2 66,4 72,0"));
        // Connector.
        dc.DrawRectangle(Palette.B(Palette.Graphite), line, new Rect(42, 8, 16, 10), 2, 2);
        dc.DrawRectangle(MetalH(), line, new Rect(38, 17, 24, 6));
        // Body.
        dc.DrawRectangle(MetalH(), line, new Rect(32, 23, 36, 42), 2, 2);
        dc.DrawRectangle(Tint(a), line, new Rect(32, 30, 36, 6));
        // Hex.
        dc.DrawGeometry(MetalH(0.1), line, Path("M 28,65 L 72,65 L 70,77 L 30,77 Z"));
        dc.DrawLine(thin, new Point(43, 65), new Point(43, 77));
        dc.DrawLine(thin, new Point(57, 65), new Point(57, 77));
        // Thread.
        dc.DrawRectangle(MetalH(0.15), line, new Rect(41, 77, 18, 15));
        for (var y = 79.0; y < 92; y += 2.4) dc.DrawLine(thin, new Point(41, y), new Point(59, y + 1.2));
        dc.DrawRectangle(MetalH(0.2), line, new Rect(46, 92, 8, 5));
        if (d)
        {
            Palette.Engrave(dc, "PT-40", Palette.SansSemi, 6, new Point(50, 42), 0.5, 0);
            Palette.Engrave(dc, "0–16 bar", Palette.Sans, 4.6, new Point(50, 50), 0.5, 0);
            Palette.Engrave(dc, "4–20 mA", Palette.Sans, 4.6, new Point(50, 56.5), 0.5, 0);
            Palette.DrawText(dc, "G¼", Palette.Mono, 4.2, Palette.Ink3, new Point(62, 82));
        }
    }

    private static void LoadCell(DrawingContext dc, Color a, bool d, IPen line, IPen thin)
    {
        // Rod ends.
        dc.DrawRectangle(MetalH(), line, new Rect(45, 2, 10, 14));
        dc.DrawRectangle(MetalH(), line, new Rect(45, 84, 10, 14));
        if (d) for (var y = 4.0; y < 15; y += 2.2) { dc.DrawLine(thin, new Point(45, y), new Point(55, y + 1)); dc.DrawLine(thin, new Point(45, y + 82), new Point(55, y + 83)); }
        // S-beam body with two slots.
        var body = Path("M 22,16 L 78,16 L 78,84 L 22,84 Z M 22,34 L 66,34 Q 70,34 70,38 L 70,44 Q 70,48 66,48 L 22,48 Z M 78,52 L 34,52 Q 30,52 30,56 L 30,62 Q 30,66 34,66 L 78,66 Z");
        dc.DrawGeometry(Tint(Palette.Mix(a, Palette.Steel2, 0.55)), line, body);
        // Gauge zone.
        dc.DrawRectangle(Palette.B(Palette.Lcd, 0.85), thin, new Rect(40, 48.5, 20, 3));
        if (d)
        {
            for (var x = 42.0; x < 58; x += 2) dc.DrawLine(Palette.P(Palette.LcdOn, 0.3), new Point(x, 49), new Point(x, 51));
            Palette.Engrave(dc, "LC-5K", Palette.SansSemi, 6, new Point(50, 21.5), 0.5, 0, Colors.White);
            Palette.DrawText(dc, "5 kN", Palette.SansMedium, 5, Colors.White, new Point(50, 70.5), 0.5, 0);
            dc.DrawEllipse(Palette.B(Palette.Graphite), null, new Point(28, 25), 1.6, 1.6);
            dc.DrawEllipse(Palette.B(Palette.Graphite), null, new Point(72, 75), 1.6, 1.6);
        }
        dc.DrawGeometry(null, Palette.P(Palette.Graphite, 3.4, null, PenLineCap.Round), Path("M 78,40 C 88,40 90,30 98,28"));
    }

    private static void Humidity(DrawingContext dc, Color a, bool d, IPen line, IPen thin)
    {
        dc.DrawGeometry(null, Palette.P(Palette.Graphite, 3.6, null, PenLineCap.Round), Path("M 50,4 C 50,0 62,0 64,0"));
        // Grip.
        dc.DrawRectangle(Palette.B(Palette.Graphite), line, new Rect(40, 4, 20, 26), 4, 4);
        if (d) for (var y = 8.0; y < 28; y += 3) dc.DrawLine(Palette.P(Palette.Ink3, 0.6), new Point(42, y), new Point(58, y));
        dc.DrawRectangle(Tint(a), line, new Rect(40, 30, 20, 5));
        // Tube.
        dc.DrawRectangle(MetalH(0.1), line, new Rect(44, 35, 12, 42));
        // Sintered filter cap.
        dc.DrawRectangle(Palette.B(Palette.Mix(Palette.Steel2, Palette.Paper, 0.4)), line, new Rect(42.5, 77, 15, 19), 2, 2);
        if (d)
        {
            for (var y = 79.0; y < 95; y += 2.2)
                for (var x = 44.5 + (y % 4.4 < 2.2 ? 0 : 1.1); x < 57; x += 2.2)
                    dc.DrawEllipse(Palette.B(Palette.Steel3), null, new Point(x, y), 0.45, 0.45);
            Palette.DrawText(dc, "HS-90", Palette.SansSemi, 5, Colors.White, new Point(50, 16), 0.5, 0.5);
            Palette.DrawText(dc, "PTFE", Palette.Mono, 4, Palette.Ink3, new Point(60, 84));
        }
    }

    private static void Optical(DrawingContext dc, Color a, bool d, IPen line, IPen thin)
    {
        // Board.
        var board = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.Parse("#2E4A3E"), 0), new GradientStop(Color.Parse("#1D3229"), 1) }
        };
        dc.DrawRectangle(board, line, new Rect(14, 22, 72, 62), 2, 2);
        dc.DrawEllipse(Palette.B(Palette.Steel2), thin, new Point(20, 28), 2.6, 2.6);
        dc.DrawEllipse(Palette.B(Palette.Steel2), thin, new Point(80, 28), 2.6, 2.6);
        dc.DrawEllipse(Palette.B(Palette.Steel2), thin, new Point(20, 78), 2.6, 2.6);
        dc.DrawEllipse(Palette.B(Palette.Steel2), thin, new Point(80, 78), 2.6, 2.6);
        // Housing ring and dome.
        dc.DrawEllipse(MetalV(), line, new Point(50, 50), 20, 20);
        var dome = new RadialGradientBrush
        {
            GradientOrigin = new RelativePoint(0.35, 0.3, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Colors.White, 0),
                new GradientStop(Palette.Mix(a, Colors.White, 0.45), 0.35),
                new GradientStop(Palette.Mix(a, Colors.Black, 0.2), 1),
            }
        };
        dc.DrawEllipse(dome, line, new Point(50, 50), 14, 14);
        dc.DrawEllipse(Palette.B(Colors.White, 0.7), null, new Point(45, 44), 3.4, 2.2);
        // Pins.
        for (var i = 0; i < 4; i++) dc.DrawRectangle(MetalH(), thin, new Rect(32 + i * 10, 84, 3, 12));
        if (d)
        {
            dc.DrawRectangle(Palette.B(Palette.Graphite), null, new Rect(24, 68, 10, 5));
            dc.DrawRectangle(Palette.B(Palette.Mix(Palette.Warn, Colors.White, 0.4)), null, new Rect(68, 68, 7, 4));
            dc.DrawRectangle(Palette.B(Palette.Graphite), null, new Rect(66, 32, 9, 6));
            Palette.DrawText(dc, "OL-2K", Palette.MonoMedium, 4.6, Palette.B(Colors.White, 0.85), new Point(50, 25), 0.5, 0);
            dc.DrawLine(Palette.P(Palette.Mix(Palette.Warn, Colors.White, 0.3), 0.6), new Point(36, 70), new Point(62, 70));
        }
    }

    private static void Encoder(DrawingContext dc, Color a, bool d, IPen line, IPen thin)
    {
        // Flange.
        dc.DrawGeometry(MetalV(), line, Path("M 50,10 L 86,72 L 14,72 Z"));
        dc.DrawEllipse(Palette.B(Palette.Steel4), thin, new Point(50, 18), 2.4, 2.4);
        dc.DrawEllipse(Palette.B(Palette.Steel4), thin, new Point(78, 67), 2.4, 2.4);
        dc.DrawEllipse(Palette.B(Palette.Steel4), thin, new Point(22, 67), 2.4, 2.4);
        // Housing.
        dc.DrawEllipse(MetalH(), line, new Point(50, 52), 27, 27);
        // Window with code disc.
        dc.DrawEllipse(Palette.B(Palette.Lcd), line, new Point(50, 52), 20, 20);
        var tracks = d ? 3 : 1;
        for (var t = 0; t < tracks; t++)
        {
            var r0 = 18 - t * 3.2;
            var n = d ? 64 >> t : 24;
            for (var i = 0; i < n; i++)
            {
                if (i % 2 == 1) continue;
                var ang = i * 2 * Math.PI / n;
                var p0 = new Point(50 + Math.Cos(ang) * (r0 - 2.2), 52 + Math.Sin(ang) * (r0 - 2.2));
                var p1 = new Point(50 + Math.Cos(ang) * r0, 52 + Math.Sin(ang) * r0);
                dc.DrawLine(Palette.P(Palette.Mix(a, Colors.White, 0.55), d ? 0.9 : 1.4), p0, p1);
            }
        }
        // Shaft.
        dc.DrawEllipse(MetalH(0.2), line, new Point(50, 52), 5, 5);
        dc.DrawLine(line, new Point(50, 47.5), new Point(50, 56.5));
        // Cable gland.
        dc.DrawRectangle(Tint(a), line, new Rect(72, 76, 14, 8), 1, 1);
        dc.DrawGeometry(null, Palette.P(Palette.Graphite, 3.4, null, PenLineCap.Round), Path("M 86,80 C 94,80 94,92 99,94"));
        if (d)
        {
            Palette.DrawText(dc, "RE-14", Palette.SansSemi, 5, Palette.Ink2, new Point(50, 86), 0.5, 0);
            Palette.DrawText(dc, "2¹⁴", Palette.Mono, 4.4, Palette.Ink3, new Point(26, 80));
        }
    }
}
