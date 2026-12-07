using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using TheatreOps.Models;

namespace TheatreOps.Controls;

/// <summary>
/// Technical line illustration of a device type, drawn in a 120 × 90 design box with one
/// cobalt stroke weight, cornflower fills and a single apricot accent per drawing.
/// </summary>
public sealed class EquipmentIllustration : Control
{
    public static readonly StyledProperty<EquipmentKind> KindProperty =
        AvaloniaProperty.Register<EquipmentIllustration, EquipmentKind>(nameof(Kind));

    public static readonly StyledProperty<IBrush?> AccentProperty =
        AvaloniaProperty.Register<EquipmentIllustration, IBrush?>(nameof(Accent));

    public EquipmentKind Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public IBrush? Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

    static EquipmentIllustration()
    {
        AffectsRender<EquipmentIllustration>(KindProperty, AccentProperty);
    }

    private const double W = 120;
    private const double H = 90;

    protected override Size MeasureOverride(Size availableSize)
    {
        var w = double.IsInfinity(availableSize.Width) ? 120 : availableSize.Width;
        var h = double.IsInfinity(availableSize.Height) ? w * H / W : availableSize.Height;
        return new Size(Math.Min(w, 120), Math.Min(h, 90));
    }

    public override void Render(DrawingContext dc)
    {
        var b = Bounds.Size;
        if (b.Width < 4 || b.Height < 4) return;
        var s = Math.Min(b.Width / W, b.Height / H);
        var ox = (b.Width - W * s) / 2;
        var oy = (b.Height - H * s) / 2;
        using var _ = dc.PushTransform(Matrix.CreateScale(s, s) * Matrix.CreateTranslation(ox, oy));

        var ink = Draw.Pen(Palette.Cobalt, 1.6);
        var thin = Draw.Pen(Palette.Cobalt, 0.9);
        var fill = Palette.Brush(Palette.Cornflower);
        var light = Palette.Brush(Palette.CornflowerLight);
        var accentBrush = Accent ?? Palette.ApricotBrush;
        var accent = new Pen(accentBrush, 1.6);
        var floor = Draw.Pen(Palette.Rule, 1);

        dc.DrawLine(floor, new Point(6, 84), new Point(114, 84));

        switch (Kind)
        {
            case EquipmentKind.SurgicalLight:
                dc.DrawLine(ink, new Point(60, 2), new Point(60, 14));
                dc.DrawLine(ink, new Point(60, 14), new Point(84, 26));
                dc.DrawLine(ink, new Point(84, 26), new Point(70, 40));
                dc.DrawEllipse(fill, ink, new Point(62, 50), 30, 10);
                dc.DrawEllipse(light, thin, new Point(62, 50), 20, 6);
                dc.DrawEllipse(accentBrush, null, new Point(62, 50), 6, 2.2);
                var beam = Palette.Brush(Palette.WithAlpha(Palette.Apricot, 0.18));
                dc.DrawGeometry(beam, null, Poly((44, 56), (80, 56), (92, 82), (32, 82)));
                break;

            case EquipmentKind.OperatingTable:
                dc.DrawRectangle(fill, ink, new Rect(14, 34, 92, 10), 2, 2);
                dc.DrawRectangle(light, thin, new Rect(18, 30, 30, 4));
                dc.DrawRectangle(light, thin, new Rect(52, 30, 50, 4));
                dc.DrawLine(ink, new Point(60, 44), new Point(60, 72));
                dc.DrawRectangle(fill, ink, new Rect(52, 52, 16, 20));
                dc.DrawRectangle(fill, ink, new Rect(34, 72, 52, 8), 2, 2);
                dc.DrawLine(accent, new Point(100, 39), new Point(110, 39));
                dc.DrawEllipse(Palette.PaperBrush, thin, new Point(40, 82), 2.5, 2.5);
                dc.DrawEllipse(Palette.PaperBrush, thin, new Point(80, 82), 2.5, 2.5);
                break;

            case EquipmentKind.Ultrasound:
                dc.DrawRectangle(fill, ink, new Rect(38, 46, 44, 18), 3, 3);
                dc.DrawRectangle(Palette.PaperBrush, ink, new Rect(40, 8, 40, 30), 2, 2);
                dc.DrawGeometry(null, accent, Fan(60, 32, 16));
                dc.DrawLine(ink, new Point(60, 38), new Point(60, 46));
                dc.DrawLine(ink, new Point(60, 64), new Point(60, 76));
                dc.DrawLine(ink, new Point(44, 78), new Point(76, 78));
                dc.DrawEllipse(Palette.PaperBrush, thin, new Point(46, 81), 2.5, 2.5);
                dc.DrawEllipse(Palette.PaperBrush, thin, new Point(74, 81), 2.5, 2.5);
                dc.DrawGeometry(null, thin, Curve((82, 52), (96, 56), (98, 70)));
                dc.DrawRectangle(light, thin, new Rect(95, 68, 7, 10), 2, 2);
                break;

            case EquipmentKind.EndoscopyTower:
                dc.DrawRectangle(light, ink, new Rect(36, 12, 48, 66));
                for (var i = 0; i < 4; i++)
                    dc.DrawRectangle(fill, thin, new Rect(40, 30 + i * 11, 40, 8));
                dc.DrawRectangle(Palette.PaperBrush, ink, new Rect(30, 2, 60, 22), 2, 2);
                dc.DrawLine(accent, new Point(36, 14), new Point(52, 10));
                dc.DrawLine(accent, new Point(52, 10), new Point(64, 16));
                dc.DrawGeometry(null, thin, Curve((84, 50), (104, 50), (100, 76)));
                dc.DrawEllipse(Palette.PaperBrush, thin, new Point(42, 81), 2.5, 2.5);
                dc.DrawEllipse(Palette.PaperBrush, thin, new Point(78, 81), 2.5, 2.5);
                break;

            case EquipmentKind.CArm:
                dc.DrawRectangle(fill, ink, new Rect(16, 60, 34, 18), 3, 3);
                dc.DrawLine(ink, new Point(33, 60), new Point(33, 46));
                dc.DrawGeometry(null, new Pen(Palette.CobaltBrush, 5), Arc(66, 46, 30));
                dc.DrawGeometry(null, new Pen(Palette.CornflowerBrush, 2.6), Arc(66, 46, 30));
                dc.DrawRectangle(Palette.PaperBrush, ink, new Rect(56, 8, 20, 10), 2, 2);
                dc.DrawRectangle(Palette.PaperBrush, ink, new Rect(58, 74, 16, 8), 2, 2);
                dc.DrawLine(new Pen(accentBrush, 1, new DashStyle(new double[] { 2, 2 }, 0)), new Point(66, 18), new Point(66, 74));
                dc.DrawEllipse(Palette.PaperBrush, thin, new Point(22, 81), 2.5, 2.5);
                dc.DrawEllipse(Palette.PaperBrush, thin, new Point(44, 81), 2.5, 2.5);
                break;

            case EquipmentKind.Microscope:
                dc.DrawRectangle(fill, ink, new Rect(14, 66, 30, 12), 3, 3);
                dc.DrawLine(ink, new Point(29, 66), new Point(29, 10));
                dc.DrawLine(ink, new Point(29, 12), new Point(76, 12));
                dc.DrawLine(ink, new Point(76, 12), new Point(88, 34));
                dc.DrawRectangle(fill, ink, new Rect(80, 34, 18, 22), 2, 2);
                dc.DrawLine(ink, new Point(98, 40), new Point(108, 32));
                dc.DrawEllipse(accentBrush, null, new Point(89, 58), 4, 2);
                dc.DrawEllipse(Palette.PaperBrush, thin, new Point(20, 81), 2.5, 2.5);
                dc.DrawEllipse(Palette.PaperBrush, thin, new Point(38, 81), 2.5, 2.5);
                break;

            case EquipmentKind.Robot:
                dc.DrawRectangle(fill, ink, new Rect(34, 58, 52, 20), 3, 3);
                dc.DrawLine(ink, new Point(60, 58), new Point(60, 12));
                dc.DrawLine(ink, new Point(44, 12), new Point(90, 12));
                foreach (var x in new[] { 46.0, 62, 78, 92 })
                {
                    dc.DrawLine(ink, new Point(Math.Min(x, 90), 12), new Point(x + 4, 30));
                    dc.DrawLine(thin, new Point(x + 4, 30), new Point(x - 2, 48));
                    dc.DrawEllipse(Palette.PaperBrush, thin, new Point(x + 4, 30), 2.2, 2.2);
                }
                dc.DrawLine(accent, new Point(58, 48), new Point(62, 54));
                dc.DrawEllipse(Palette.PaperBrush, thin, new Point(40, 81), 2.5, 2.5);
                dc.DrawEllipse(Palette.PaperBrush, thin, new Point(80, 81), 2.5, 2.5);
                break;

            case EquipmentKind.Electrosurgical:
                dc.DrawRectangle(light, ink, new Rect(40, 56, 40, 22));
                dc.DrawRectangle(Palette.PaperBrush, ink, new Rect(30, 26, 60, 28), 3, 3);
                dc.DrawRectangle(fill, thin, new Rect(36, 31, 26, 12), 1, 1);
                dc.DrawText(Draw.Text("40W", 7, Palette.Cobalt, FontWeight.SemiBold, true), new Point(40, 32));
                dc.DrawEllipse(accentBrush, null, new Point(72, 37), 3.5, 3.5);
                dc.DrawEllipse(null, thin, new Point(82, 37), 3.5, 3.5);
                dc.DrawGeometry(null, thin, Curve((90, 46), (106, 50), (104, 70)));
                dc.DrawLine(accent, new Point(104, 70), new Point(106, 78));
                break;

            case EquipmentKind.HeartLung:
                dc.DrawRectangle(light, ink, new Rect(18, 40, 84, 38), 3, 3);
                for (var i = 0; i < 4; i++)
                {
                    var cx = 32 + i * 19;
                    dc.DrawEllipse(Palette.PaperBrush, ink, new Point(cx, 56), 7, 7);
                    dc.DrawLine(thin, new Point(cx - 4, 56), new Point(cx + 4, 56));
                }
                dc.DrawRectangle(Palette.PaperBrush, ink, new Rect(36, 10, 48, 24), 2, 2);
                dc.DrawGeometry(null, accent, Ecg(40, 22, 40));
                dc.DrawLine(ink, new Point(60, 34), new Point(60, 40));
                dc.DrawRectangle(fill, thin, new Rect(24, 68, 72, 6));
                break;

            case EquipmentKind.Navigation:
                dc.DrawRectangle(fill, ink, new Rect(44, 64, 32, 14), 3, 3);
                dc.DrawLine(ink, new Point(60, 64), new Point(60, 34));
                dc.DrawRectangle(Palette.PaperBrush, ink, new Rect(30, 6, 60, 28), 3, 3);
                dc.DrawEllipse(accentBrush, null, new Point(42, 20), 3.5, 3.5);
                dc.DrawEllipse(accentBrush, null, new Point(78, 20), 3.5, 3.5);
                dc.DrawLine(new Pen(accentBrush, 0.8, new DashStyle(new double[] { 2, 2 }, 0)), new Point(42, 24), new Point(96, 70));
                dc.DrawLine(new Pen(accentBrush, 0.8, new DashStyle(new double[] { 2, 2 }, 0)), new Point(78, 24), new Point(96, 70));
                dc.DrawEllipse(light, ink, new Point(98, 72), 5, 5);
                break;

            case EquipmentKind.Anaesthesia:
                dc.DrawRectangle(light, ink, new Rect(30, 34, 56, 44), 3, 3);
                dc.DrawRectangle(Palette.PaperBrush, ink, new Rect(36, 6, 44, 26), 2, 2);
                dc.DrawGeometry(null, accent, Ecg(40, 18, 36));
                dc.DrawLine(thin, new Point(40, 26), new Point(76, 26));
                dc.DrawRectangle(fill, thin, new Rect(36, 42, 20, 14));
                dc.DrawEllipse(Palette.PaperBrush, thin, new Point(70, 49), 7, 7);
                dc.DrawGeometry(null, ink, Curve((86, 46), (104, 40), (106, 60)));
                dc.DrawEllipse(fill, thin, new Point(106, 64), 5, 4);
                for (var i = 0; i < 3; i++) dc.DrawRectangle(Palette.PaperBrush, thin, new Rect(18, 46 + i * 10, 10, 7), 1, 1);
                break;

            case EquipmentKind.Laser:
                dc.DrawRectangle(fill, ink, new Rect(22, 46, 50, 32), 3, 3);
                dc.DrawRectangle(Palette.PaperBrush, ink, new Rect(28, 52, 22, 12), 1, 1);
                dc.DrawLine(ink, new Point(60, 46), new Point(60, 22));
                dc.DrawLine(ink, new Point(60, 22), new Point(88, 22));
                dc.DrawLine(ink, new Point(88, 22), new Point(96, 40));
                dc.DrawRectangle(light, thin, new Rect(92, 40, 8, 12), 1, 1);
                dc.DrawLine(new Pen(accentBrush, 2), new Point(96, 52), new Point(102, 76));
                dc.DrawEllipse(accentBrush, null, new Point(102, 78), 2.5, 2.5);
                dc.DrawEllipse(accentBrush, null, new Point(62, 58), 3, 3);
                break;
        }
    }

    private static StreamGeometry Poly(params (double X, double Y)[] pts)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(new Point(pts[0].X, pts[0].Y), true);
        for (var i = 1; i < pts.Length; i++) c.LineTo(new Point(pts[i].X, pts[i].Y));
        c.EndFigure(true);
        return g;
    }

    private static StreamGeometry Curve((double X, double Y) a, (double X, double Y) ctrl, (double X, double Y) b)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(new Point(a.X, a.Y), false);
        c.QuadraticBezierTo(new Point(ctrl.X, ctrl.Y), new Point(b.X, b.Y));
        c.EndFigure(false);
        return g;
    }

    private static StreamGeometry Arc(double cx, double cy, double r)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(new Point(cx, cy - r), false);
        c.ArcTo(new Point(cx, cy + r), new Size(r, r), 0, false, SweepDirection.Clockwise);
        c.EndFigure(false);
        return g;
    }

    private static StreamGeometry Fan(double cx, double cy, double r)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(new Point(cx, cy), true);
        c.LineTo(new Point(cx - r * 0.8, cy - r * 0.9));
        c.ArcTo(new Point(cx + r * 0.8, cy - r * 0.9), new Size(r * 1.2, r * 1.2), 0, false, SweepDirection.Clockwise);
        c.EndFigure(true);
        return g;
    }

    private static StreamGeometry Ecg(double x, double y, double w)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(new Point(x, y), false);
        c.LineTo(new Point(x + w * 0.3, y));
        c.LineTo(new Point(x + w * 0.38, y - 7));
        c.LineTo(new Point(x + w * 0.46, y + 5));
        c.LineTo(new Point(x + w * 0.54, y));
        c.LineTo(new Point(x + w, y));
        c.EndFigure(false);
        return g;
    }
}
