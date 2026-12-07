using System;
using Avalonia;
using Avalonia.Media;
using Quartermaster.Models;

namespace Quartermaster.Drawing;

public enum ArtMode { Profile, Silhouette, Ghost }

/// <summary>
/// A drawing surface in metres: x runs from the rear of the equipment to the front, y up from the ground.
/// Every illustration is drawn through it, so all equipment shares one scale and one shading style.
/// </summary>
public sealed class Art
{
    readonly DrawingContext _dc;
    readonly double _s, _ox, _oy;
    public readonly ArtMode Mode;
    public readonly IBrush Body, BodyDark, BodyLight, Dark, Metal, Sil;
    readonly IPen? _line, _thin;
    static readonly IBrush Hi = Ink.B("#30FFFFFF"), Lo = Ink.B("#26000000"), GhostFill = Ink.B("#144B5330");

    public Art(DrawingContext dc, double scale, double originX, double groundY, ArtMode mode, EquipCategory cat, IBrush? silhouette = null)
    {
        _dc = dc; _s = scale; _ox = originX; _oy = groundY; Mode = mode;
        var c = Ink.CatColor(cat);
        Body = Ink.B(c); BodyDark = Ink.B(Ink.Shade(c, .72)); BodyLight = Ink.B(Ink.Shade(c, 1.35));
        Dark = Ink.B("#3A3D33"); Metal = Ink.Steel; Sil = silhouette ?? Ink.Olive;
        _line = mode == ArtMode.Profile ? Ink.Pen(Ink.Charcoal, Math.Clamp(scale / 34, .7, 1.3)) : mode == ArtMode.Ghost ? Ink.Pen(Ink.OliveLight, 1, true) : null;
        _thin = mode == ArtMode.Profile ? Ink.Pen(Ink.B("#B023251F"), Math.Clamp(scale / 60, .5, .9)) : null;
    }

    public bool Detailed => Mode == ArtMode.Profile && _s > 13;
    public Point P(double x, double y) => new(_ox + x * _s, _oy - y * _s);

    IBrush? Fill(IBrush f) => Mode switch { ArtMode.Silhouette => Sil, ArtMode.Ghost => GhostFill, _ => f };

    StreamGeometry Geo(double[] xy)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(P(xy[0], xy[1]), true);
        for (int i = 2; i < xy.Length; i += 2) c.LineTo(P(xy[i], xy[i + 1]));
        c.EndFigure(true);
        return g;
    }

    /// <summary>A shaded body panel: flat fill, a highlight band along the top and a shadow band along the bottom.</summary>
    public void Panel(IBrush f, params double[] xy)
    {
        var g = Geo(xy);
        _dc.DrawGeometry(Fill(f), null, g);
        if (Mode == ArtMode.Profile)
        {
            var b = g.Bounds;
            using (_dc.PushGeometryClip(g))
            {
                _dc.DrawRectangle(Hi, null, new Rect(b.X, b.Y, b.Width, b.Height * .16));
                _dc.DrawRectangle(Lo, null, new Rect(b.X, b.Bottom - b.Height * .22, b.Width, b.Height * .22));
            }
        }
        if (_line != null) _dc.DrawGeometry(null, _line, g);
    }

    public void Poly(IBrush f, params double[] xy) => _dc.DrawGeometry(Fill(f), _line, Geo(xy));

    public void Box(IBrush f, double x, double y, double w, double h, double r = 0)
    {
        var rect = new Rect(P(x, y + h), new Size(w * _s, h * _s));
        _dc.DrawRectangle(Fill(f), null, rect, r * _s, r * _s);
        if (Mode == ArtMode.Profile && h * _s > 7)
        {
            _dc.DrawRectangle(Hi, null, new Rect(rect.X, rect.Y, rect.Width, rect.Height * .16), r * _s, r * _s);
            _dc.DrawRectangle(Lo, null, new Rect(rect.X, rect.Bottom - rect.Height * .22, rect.Width, rect.Height * .22), r * _s, r * _s);
        }
        if (_line != null) _dc.DrawRectangle(null, _line, rect, r * _s, r * _s);
    }

    /// <summary>Fine detail, drawn only on full profiles large enough to show it.</summary>
    public void Line(double x1, double y1, double x2, double y2)
    {
        if (Detailed) _dc.DrawLine(_thin!, P(x1, y1), P(x2, y2));
    }

    public void Lines(double x, double y0, double y1, double step, int n)
    {
        for (int i = 0; i < n; i++) Line(x + i * step, y0, x + i * step, y1);
    }

    public void HLines(double x0, double x1, double y, double step, int n)
    {
        for (int i = 0; i < n; i++) Line(x0, y + i * step, x1, y + i * step);
    }

    public void Plate(IBrush? f, double x, double y, double w, double h)
    {
        if (Mode != ArtMode.Profile) return;
        _dc.DrawRectangle(f, _thin, new Rect(P(x, y + h), new Size(w * _s, h * _s)));
    }

    public void Glass(params double[] xy)
    {
        if (Mode != ArtMode.Profile) return;
        var g = Geo(xy);
        _dc.DrawGeometry(Ink.Glass, _line, g);
        var b = g.Bounds;
        if (Detailed)
            using (_dc.PushGeometryClip(g))
                _dc.DrawLine(Ink.Pen(Ink.B("#66FFFFFF"), _s * .07), new Point(b.X + b.Width * .25, b.Bottom), new Point(b.X + b.Width * .6, b.Y));
    }

    public void Circle(IBrush? f, double cx, double cy, double r, bool outline = true)
    {
        _dc.DrawEllipse(f == null ? null : Fill(f), outline ? _line : null, P(cx, cy), r * _s, r * _s);
    }

    /// <summary>A hydraulic ram or strut: a thick line with a bright core.</summary>
    public void Rod(double x1, double y1, double x2, double y2, double t = .13)
    {
        var b = Mode == ArtMode.Silhouette ? Sil : Mode == ArtMode.Ghost ? Ink.OliveLight : Ink.Charcoal;
        _dc.DrawLine(new Pen(b, Math.Max(1.2, t * _s), lineCap: PenLineCap.Round), P(x1, y1), P(x2, y2));
        if (Mode == ArtMode.Profile && t * _s > 3)
            _dc.DrawLine(new Pen(Ink.Steel, t * _s * .45, lineCap: PenLineCap.Round), P(x1, y1), P(x2, y2));
    }

    public void Wheel(double x, double r)
    {
        if (Mode == ArtMode.Silhouette) { _dc.DrawEllipse(Sil, null, P(x, r), r * _s, r * _s); return; }
        if (Mode == ArtMode.Ghost) { _dc.DrawEllipse(GhostFill, _line, P(x, r), r * _s, r * _s); _dc.DrawEllipse(null, _line, P(x, r), r * _s * .45, r * _s * .45); return; }
        _dc.DrawEllipse(Ink.Tyre, _line, P(x, r), r * _s, r * _s);
        _dc.DrawEllipse(Ink.B("#5C6052"), null, P(x, r), r * _s * .62, r * _s * .62);
        _dc.DrawEllipse(Metal, _thin, P(x, r), r * _s * .5, r * _s * .5);
        _dc.DrawEllipse(Ink.Tyre, null, P(x, r), r * _s * .16, r * _s * .16);
        if (!Detailed) return;
        for (int i = 0; i < 6; i++)
        {
            double a = i * Math.PI / 3;
            _dc.DrawEllipse(Ink.Tyre, null, P(x + Math.Cos(a) * r * .34, r + Math.Sin(a) * r * .34), r * _s * .045, r * _s * .045);
        }
        for (int i = 0; i < 20; i++)
        {
            double a = i * Math.PI / 10;
            _dc.DrawLine(_thin!, P(x + Math.Cos(a) * r * .9, r + Math.Sin(a) * r * .9), P(x + Math.Cos(a) * r, r + Math.Sin(a) * r));
        }
    }

    public void Shadow(double x0, double x1)
    {
        if (Mode == ArtMode.Profile)
            _dc.DrawEllipse(Ink.B("#22231F10"), null, P((x0 + x1) / 2, -.03), (x1 - x0) / 2 * _s * 1.03, .09 * _s);
    }
}

/// <summary>Side-profile illustrations for every equipment model, drawn entirely in code.</summary>
public static class EquipmentArt
{
    /// <summary>The shared frame, in metres, that every profile is scaled into so proportions stay consistent.</summary>
    public const double FrameW = 9.9, FrameH = 4.55;

    public static double DrawnHeight(EquipModel m) => m.Category == EquipCategory.Comms ? (m.Variant == 0 ? 4.45 : 3.4) : m.Height;

    public static void Draw(Art a, EquipModel m)
    {
        a.Shadow(.1, m.Length - .1);
        switch (m.Category)
        {
            case EquipCategory.Transport: Truck(a, m); break;
            case EquipCategory.Utility: Utility(a, m); break;
            case EquipCategory.Engineering: if (m.Variant == 0) Excavator(a); else Loader(a); break;
            case EquipCategory.Generator: Generator(a, m); break;
            case EquipCategory.Ambulance: Ambulance(a, m); break;
            case EquipCategory.Comms: if (m.Variant == 0) CommsVehicle(a, m); else SatTrailer(a); break;
            default: if (m.Variant == 0) Shelter(a); else Bowser(a); break;
        }
    }

    static void TruckCab(Art a, double L, double baseY, double top)
    {
        double c0 = L - 2.25;
        a.Box(a.Dark, L - .38, baseY - .42, .38, .32);
        a.Panel(a.Body, c0, baseY, L - .08, baseY, L - .05, baseY + .78, L - .3, top, c0, top);
        a.Glass(L - 1.2, baseY + .97, L - .13, baseY + .97, L - .29, top - .16, L - 1.2, top - .16);
        a.Glass(c0 + .2, baseY + 1.07, c0 + .68, baseY + 1.07, c0 + .68, top - .2, c0 + .2, top - .2);
        a.Line(L - 1.3, baseY + .06, L - 1.3, top - .08);
        a.Line(c0 + .82, baseY + .06, c0 + .82, top - .08);
        a.Plate(Ink.Charcoal, L - 1.24, baseY + .78, .16, .04);
        a.HLines(L - .32, L - .09, baseY + .18, .09, 5);
        a.Plate(Ink.Lamp, L - .3, baseY - .34, .2, .13);
        a.Box(a.Dark, L - 1.25, baseY - .24, .5, .1);
        a.Line(L - .1, baseY + 1.3, L + .04, baseY + 1.42);
        a.Plate(a.Dark, L, baseY + 1.3, .06, .32);
        a.Box(a.Metal, c0 - .2, baseY, .11, top - baseY + .08);
    }

    static void Truck(Art a, EquipModel m)
    {
        double L = m.Length, c0 = L - 2.25;
        a.Box(a.Dark, .25, .72, L - .65, .24);
        a.Rod(.05, .78, .28, .78, .08);
        if (m.Variant == 0)
        {
            a.Box(a.BodyDark, .2, .98, c0 - .55, .86);
            a.Lines(.55, 1.02, 1.8, .55, 9);
            a.Panel(Ink.B("#8E9068"), .2, 1.84, c0 - .35, 1.84, c0 - .35, 2.96, c0 - .6, 3.13, .45, 3.13, .2, 2.96);
            a.Lines(.9, 1.88, 3.08, .72, 6);
            a.Line(.25, 2.3, c0 - .4, 2.3);
            a.Plate(Ink.White, 1.0, 1.2, .9, .34);
        }
        else if (m.Variant == 1)
        {
            a.Box(a.Dark, .2, .98, c0 - .5, .17);
            a.Panel(a.BodyLight, .45, 1.15, 6.5, 1.15, 6.5, 3.1, .45, 3.1);
            a.Lines(.7, 1.25, 3.0, .26, 22);
            a.Plate(Ink.White, 5.3, 1.35, .9, .34);
            a.Rod(6.55, 1.2, c0 - .35, 2.4, .12);
            a.Rod(c0 - .35, 2.4, c0 - .35, 1.1, .12);
        }
        else
        {
            a.Box(a.Body, .3, 1.02, c0 - .8, 1.6, .62);
            a.Lines(1.9, 1.06, 2.58, 1.75, 2);
            for (int i = 0; i < 3; i++) a.Box(a.Metal, 1.0 + i * 1.75, 2.62, .5, .12);
            a.Line(.55, 2.78, c0 - .9, 2.78);
            a.Lines(.5, 2.62, 2.78, .5, 9);
            a.Box(a.BodyDark, c0 - 1.3, .98, .75, .7);
            a.Plate(Ink.White, 2.3, 1.6, 1.0, .34);
            a.Line(.36, 1.1, .36, 2.5); a.Line(.5, 1.1, .5, 2.5); a.HLines(.36, .5, 1.25, .25, 5);
        }
        TruckCab(a, L, .98, m.Variant == 1 ? 2.86 : 2.8);
        a.Box(a.Metal, 3.35, .4, 1.0, .42, .1);
        a.Lines(3.6, .42, .8, .5, 2);
        a.Wheel(1.45, .56); a.Wheel(2.85, .56); a.Wheel(L - 1.4, .56);
        if (m.Variant == 1) a.Wheel(L - 3.1, .56);
    }

    static void Utility(Art a, EquipModel m)
    {
        double L = m.Length, rw = m.Variant == 0 ? .95 : 1.2;
        a.Circle(a.Dark, rw, .5, .55, false); a.Circle(a.Dark, L - .95, .5, .55, false);
        if (m.Variant == 0)
        {
            a.Panel(a.Body, .1, .52, L - .05, .52, L, .95, L - .1, 1.13, L - 1.35, 1.21, L - 1.85, 1.97, .25, 1.97, .1, 1.8);
            a.Glass(.42, 1.3, L - 3.85, 1.3, L - 3.85, 1.85, .42, 1.85);
            a.Glass(L - 3.72, 1.3, L - 2.85, 1.3, L - 2.85, 1.85, L - 3.72, 1.85);
            a.Line(.4, 2.04, L - 2.1, 2.04); a.Lines(.5, 1.97, 2.04, .55, 4);
            a.Circle(Ink.Tyre, .06, 1.22, .36);
            a.Circle(a.Metal, .06, 1.22, .16);
        }
        else
        {
            a.Panel(a.Body, .1, .52, L - .05, .52, L, .95, L - .1, 1.13, L - 1.35, 1.21, L - 1.85, 1.97, L - 3.35, 1.97, L - 3.4, 1.26, .1, 1.26);
            a.Glass(L - 3.25, 1.32, L - 2.85, 1.32, L - 2.85, 1.85, L - 3.25, 1.85);
            a.Box(a.BodyLight, .5, 1.26, .95, .46);
            a.Box(a.Metal, 1.55, 1.26, .5, .3);
            a.Rod(L - 3.5, 1.26, L - 3.6, 1.95, .06);
            a.Line(.15, 1.0, L - 3.45, 1.0);
        }
        a.Glass(L - 2.75, 1.3, L - 1.5, 1.3, L - 1.92, 1.86, L - 2.75, 1.86);
        a.Line(L - 2.8, .6, L - 2.8, 1.92);
        a.Line(L - 1.42, .6, L - 1.42, 1.22);
        a.Plate(Ink.Charcoal, L - 2.72, 1.14, .16, .04);
        a.HLines(.12, L - .08, .72, 0, 1);
        a.Box(a.Dark, L - .14, .42, .22, .2);
        a.Plate(Ink.Lamp, L - .2, .8, .16, .13);
        a.Line(L - 1.9, 1.97, L - 2.08, 2.85);
        a.Plate(a.Dark, L - 1.36, 1.3, .1, .16);
        a.Wheel(rw, .42); a.Wheel(L - .95, .42);
    }

    static void Excavator(Art a)
    {
        a.Box(a.Dark, .5, 0, 3.8, .86, .42);
        for (int i = 0; i < 6; i++) a.Circle(a.Metal, 1.0 + i * .56, .26, .19);
        a.Circle(a.Metal, .93, .47, .3); a.Circle(a.Metal, 3.87, .47, .3);
        a.Lines(.9, .78, .86, .22, 14);
        a.Box(a.Dark, 1.6, .86, 1.6, .18);
        a.Box(a.BodyDark, .38, 1.04, .6, .98, .15);
        a.Panel(a.Body, .7, 1.04, 3.95, 1.04, 3.95, 1.76, 2.75, 1.76, 2.75, 2.12, .9, 2.12, .7, 1.92);
        a.HLines(1.05, 1.9, 1.3, .09, 6);
        a.Plate(Ink.White, 2.0, 1.25, .6, .26);
        a.Box(a.Metal, 1.25, 2.12, .12, .46);
        a.Rod(4.0, 1.2, 5.05, 2.3, .16);
        a.Panel(a.Body, 4.0, 1.35, 5.55, 2.78, 7.0, 2.35, 7.06, 2.62, 5.5, 3.2, 3.55, 1.78);
        a.Rod(5.85, 3.02, 6.92, 2.78, .13);
        a.Panel(a.Body, 6.84, 2.72, 7.2, 2.6, 6.96, .9, 6.7, .95);
        a.Rod(7.1, 2.2, 7.0, 1.15, .11);
        a.Poly(a.BodyDark, 6.97, 1.0, 6.6, .95, 6.1, .62, 6.2, .2, 6.75, .15, 7.02, .5);
        a.Lines(6.22, .14, .26, .14, 4);
        a.Panel(a.Body, 2.75, 1.2, 4.0, 1.2, 4.0, 2.86, 3.85, 3.0, 2.75, 3.0);
        a.Glass(2.9, 1.78, 3.9, 1.78, 3.9, 2.86, 2.9, 2.86);
        a.Line(3.4, 1.78, 3.4, 2.86);
        a.Circle(a.Metal, 3.78, 1.52, .2);
    }

    static void Loader(Art a)
    {
        a.Box(a.BodyDark, .22, .78, .5, .62, .08);
        a.Panel(a.Body, .35, 1.0, 2.9, 1.0, 2.9, 2.06, .9, 2.06, .35, 1.72);
        a.HLines(.75, 1.75, 1.3, .1, 6);
        a.Plate(Ink.White, 1.95, 1.25, .6, .26);
        a.Box(a.Metal, 1.25, 2.06, .12, .5);
        a.Box(a.BodyDark, 3.85, .9, 1.55, .78);
        a.Circle(a.Metal, 3.55, 1.15, .16);
        a.Panel(a.Body, 2.6, 1.25, 3.9, 1.25, 3.9, 3.1, 3.75, 3.26, 2.6, 3.26);
        a.Glass(2.75, 2.0, 3.8, 2.0, 3.8, 3.1, 2.75, 3.1);
        a.Line(3.25, 2.0, 3.25, 3.1);
        a.Lines(2.45, 1.3, 2.9, .0, 1); a.HLines(2.38, 2.6, 1.4, .3, 5);
        a.Rod(4.5, 1.25, 5.65, 1.4, .15);
        a.Panel(a.Body, 4.2, 1.9, 4.62, 2.12, 6.22, 1.12, 6.26, .8, 5.9, .75, 4.3, 1.6);
        a.Rod(5.2, 1.9, 6.35, 1.3, .1);
        a.Poly(a.BodyDark, 6.1, .2, 7.26, .25, 7.1, .5, 6.78, 1.36, 6.15, 1.3, 6.3, .7);
        a.Lines(6.4, .2, .3, .2, 4);
        a.Wheel(1.75, .78); a.Wheel(4.55, .78);
    }

    static void Trailer(Art a, double frameEnd, double L, double y)
    {
        a.Box(a.Dark, .35, y, frameEnd - .35, .14);
        a.Poly(a.Dark, frameEnd, y, L - .12, y - .06, L - .12, y + .05, frameEnd, y + .14);
        a.Circle(null, L - .06, y, .07);
        a.Rod(frameEnd + .35, y, frameEnd + .35, .2, .06);
        a.Circle(a.Dark, frameEnd + .35, .12, .12);
        a.Rod(.5, y, .5, .06, .06);
        a.Box(a.Dark, .38, 0, .24, .05);
    }

    static void Generator(Art a, EquipModel m)
    {
        bool big = m.Variant == 1;
        double L = m.Length, end = big ? 4.95 : 3.5, top = big ? 2.5 : 2.1;
        Trailer(a, end + .05, L, .58);
        if (big) a.Box(a.BodyDark, .35, .72, end - .35, .3);
        a.Panel(a.Body, .35, big ? 1.02 : .72, end, big ? 1.02 : .72, end, top - .15, end - .15, top, .5, top, .35, top - .15);
        double by = big ? 1.25 : 1.0;
        a.Plate(a.BodyDark, .55, by, big ? 1.4 : .9, .8);
        a.HLines(.6, big ? 1.9 : 1.4, by + .08, .09, 8);
        a.Line(big ? 2.2 : 1.7, by - .2, big ? 2.2 : 1.7, top - .1);
        a.Line(big ? 3.6 : 2.6, by - .2, big ? 3.6 : 2.6, top - .1);
        a.Glass(end - .75, by + .35, end - .2, by + .35, end - .2, by + .85, end - .75, by + .85);
        a.Plate(Ink.White, big ? 2.5 : 1.95, by - .12, .42, .2);
        a.Plate(Ink.Charcoal, big ? 3.4 : 2.45, by + .3, .05, .2);
        a.Box(a.Metal, .8, top, .14, .26);
        if (big) a.Box(a.Metal, 1.2, top, .14, .26);
        a.Circle(null, big ? 2.7 : 1.9, top + .1, .09);
        a.Plate(Ink.Orange, .37, by - .25, .08, .16);
        if (big) { a.Wheel(1.9, .38); a.Wheel(2.76, .38); } else a.Wheel(1.85, .36);
    }

    static void Ambulance(Art a, EquipModel m)
    {
        double L = m.Length, c0 = L - 2.15;
        a.Box(a.Dark, .2, .6, L - .45, .16);
        a.Circle(a.Dark, 1.25, .55, .6, false); a.Circle(a.Dark, L - 1.15, .55, .6, false);
        a.Panel(a.Body, .15, .76, c0 - .05, .76, c0 - .05, 2.75, c0 - .3, 2.9, .3, 2.9, .15, 2.75);
        a.Panel(Ink.Cat(EquipCategory.Utility), c0, .76, L - .05, .76, L, 1.15, L - .12, 1.3, L - .95, 1.42, L - 1.4, 2.2, c0, 2.2);
        a.Glass(c0 + .25, 1.5, L - 1.05, 1.5, L - 1.45, 2.1, c0 + .25, 2.1);
        a.Line(c0 + .15, .85, c0 + .15, 2.15); a.Line(L - 1.0, .85, L - 1.0, 1.4);
        a.Plate(Ink.Charcoal, c0 + .3, 1.34, .16, .04);
        a.Box(a.Dark, L - .14, .62, .22, .2);
        a.Plate(Ink.Lamp, L - .22, 1.0, .16, .13);
        double ex = (c0 - .05 + .15) / 2 - .42;
        a.Plate(Ink.White, ex, 1.5, .84, .84);
        a.Plate(Ink.B("#3E7A4A"), ex + .3, 1.6, .24, .64);
        a.Plate(Ink.B("#3E7A4A"), ex + .1, 1.8, .64, .24);
        a.Glass(c0 - 1.25, 1.95, c0 - .45, 1.95, c0 - .45, 2.4, c0 - 1.25, 2.4);
        a.Plate(Ink.Cat(EquipCategory.Utility), .15, 1.05, c0 - .2, .14);
        a.Line(.9, .8, .9, 2.8);
        a.Box(Ink.B("#5E7480"), c0 - .95, 2.9, .6, .13);
        a.Box(a.Metal, .9, 2.9, .5, .1);
        a.Box(a.Dark, .0, .45, .26, .1);
        a.Wheel(1.25, .46); a.Wheel(L - 1.15, .46);
    }

    static void CommsVehicle(Art a, EquipModel m)
    {
        double L = m.Length, c0 = L - 2.1;
        a.Box(a.Dark, .2, .66, L - .5, .2);
        a.Box(a.Dark, L - .36, .5, .36, .3);
        a.Panel(a.BodyLight, .25, .88, c0 - .2, .88, c0 - .2, 2.76, .25, 2.76);
        a.Line(1.6, .95, 1.6, 2.7); a.Line(2.55, .95, 2.55, 2.7);
        a.Plate(Ink.Charcoal, 2.4, 1.75, .05, .2);
        a.Plate(a.BodyDark, .45, 1.2, .7, .5); a.HLines(.5, 1.1, 1.28, .08, 5);
        a.Plate(Ink.White, 3.0, 1.2, .7, .5);
        for (int i = 0; i < 4; i++) a.Circle(a.Metal, 3.15 + i * .14, 1.45, .04, false);
        a.Panel(a.Body, c0, .88, L - .06, .88, L - .04, 1.6, L - .3, 2.5, c0, 2.5);
        a.Glass(L - 1.15, 1.75, L - .16, 1.75, L - .33, 2.38, L - 1.15, 2.38);
        a.Line(L - 1.25, .95, L - 1.25, 2.45);
        a.Plate(Ink.Lamp, L - .28, .56, .18, .12);
        a.Box(a.Metal, c0 - 1.2, 2.76, .9, .3);
        a.Box(a.Metal, .45, 2.76, .18, .95);
        a.Box(a.Metal, .49, 3.71, .1, .55);
        a.Rod(.25, 4.18, .83, 4.18, .04); a.Rod(.3, 4.3, .78, 4.3, .04); a.Rod(.54, 4.26, .54, 4.42, .03);
        a.Box(a.Metal, 2.3, 2.76, .1, .3);
        a.Poly(a.BodyLight, 1.9, 3.5, 2.0, 3.2, 2.35, 3.05, 2.7, 3.2, 2.8, 3.5, 2.35, 3.3);
        a.Rod(2.35, 3.3, 2.35, 3.62, .03);
        a.Wheel(1.3, .5); a.Wheel(L - 1.3, .5);
    }

    static void SatTrailer(Art a)
    {
        Trailer(a, 3.4, 4.7, .58);
        a.Panel(a.Body, .5, .72, 3.3, .72, 3.3, 1.5, .5, 1.5);
        a.Line(1.4, .78, 1.4, 1.45); a.Line(2.3, .78, 2.3, 1.45);
        a.Plate(Ink.White, 1.55, .95, .55, .26);
        a.Circle(a.Dark, 2.82, 1.1, .28); a.Circle(a.Metal, 2.82, 1.1, .1);
        a.Box(a.Metal, 1.72, 1.5, .26, .62);
        a.Rod(1.9, 2.25, 2.72, 3.02, .05); a.Rod(1.55, 2.6, 2.72, 3.02, .04);
        a.Box(a.Metal, 2.66, 2.96, .2, .14);
        a.Panel(a.BodyLight, 1.0, 3.3, 1.02, 2.72, 1.3, 2.25, 1.8, 1.98, 2.42, 1.96, 2.2, 2.2, 1.78, 2.42, 1.48, 2.8, 1.3, 3.34);
        a.Rod(3.1, .58, 3.1, .06, .06);
        a.Wheel(1.8, .36);
    }

    static void Shelter(Art a)
    {
        foreach (double x in new[] { .3, 5.76 }) { a.Rod(x, .32, x, .05, .09); a.Box(a.Dark, x - .16, 0, .32, .06); }
        a.Panel(a.Body, 0, .3, 6.06, .3, 6.06, 2.89, 0, 2.89);
        a.Lines(.3, .4, 2.8, .22, 15);
        a.Plate(a.BodyLight, 3.8, .4, .95, 2.05);
        a.Glass(3.95, 1.6, 4.6, 1.6, 4.6, 2.2, 3.95, 2.2);
        a.Plate(Ink.Charcoal, 3.86, 1.3, .05, .22);
        a.Box(a.Dark, 3.75, 0, 1.05, .1); a.Box(a.Dark, 3.85, .12, .85, .08);
        a.Box(a.Metal, 5.1, 1.5, .82, .92);
        a.Circle(a.Dark, 5.51, 1.96, .3); a.Circle(a.Metal, 5.51, 1.96, .08);
        a.Plate(Ink.White, 5.2, .6, .34, .36);
        a.Plate(Ink.Lamp, 4.05, 2.55, .45, .1);
        foreach (var (x, y) in new[] { (0.0, .3), (5.88, .3), (0.0, 2.73), (5.88, 2.73) }) a.Plate(a.Dark, x, y, .18, .16);
        a.Plate(Ink.White, .5, 2.3, 1.2, .34);
    }

    static void Bowser(Art a)
    {
        Trailer(a, 4.3, 5.3, .6);
        a.Box(a.Body, .45, .78, 3.75, 1.32, .6);
        a.Lines(1.5, .82, 2.06, 1.3, 2);
        a.Box(a.Metal, 2.0, 2.1, .5, .12);
        a.Box(a.BodyDark, 3.5, .78, .62, .75);
        a.Circle(a.Metal, 3.8, 1.15, .18);
        a.Plate(Ink.White, 1.75, 1.25, .9, .34);
        a.Rod(.42, .95, .2, .95, .07);
        a.Wheel(1.9, .36); a.Wheel(2.72, .36);
    }

    /// <summary>Points worth annotating on a profile: fraction of length, fraction of height, label.</summary>
    public static (double X, double Y, string Label)[] Callouts(EquipModel m) => m.Category switch
    {
        EquipCategory.Transport => new[] { (.86, .78, "CAB · 2+1 CREW"), (.34, m.Variant == 2 ? .62 : .8, m.Variant == 0 ? "CARGO TILT" : m.Variant == 1 ? "FLATRACK LOAD" : "TANK · 3 COMPT"), (.25, .17, "REAR BOGIE") },
        EquipCategory.Utility => new[] { (.8, .56, "ENGINE BAY"), (.45, .88, m.Variant == 0 ? "HARDTOP BODY" : "CREW CAB"), (.2, .22, "REAR AXLE") },
        EquipCategory.Engineering => m.Variant == 0
            ? new[] { (.72, .98, "BOOM"), (.44, .82, "OPERATOR CAB"), (.3, .12, "UNDERCARRIAGE") }
            : new[] { (.93, .22, "BUCKET 2.4 M3"), (.45, .9, "OPERATOR CAB"), (.2, .5, "ENGINE HOOD") },
        EquipCategory.Generator => new[] { (.25, .62, "COOLING LOUVRES"), (m.Variant == 1 ? .78 : .7, .62, "CONTROL PANEL"), (.42, .14, "RUNNING GEAR") },
        EquipCategory.Ambulance => new[] { (.3, .72, "CASUALTY COMPARTMENT"), (.86, .58, "CAB"), (.45, .98, "BEACON") },
        EquipCategory.Comms => m.Variant == 0
            ? new[] { (.08, .9, "MAST · STOWED"), (.36, .74, "ANTENNA"), (.3, .42, "EQUIPMENT SHELTER") }
            : new[] { (.33, .82, "REFLECTOR 2.4 M"), (.58, .88, "FEED"), (.4, .3, "EQUIPMENT BAY") },
        _ => m.Variant == 0
            ? new[] { (.72, .5, "PERSONNEL DOOR"), (.9, .7, "CLIMATE UNIT"), (.25, .55, "SANDWICH PANEL") }
            : new[] { (.4, .62, "POTABLE TANK"), (.72, .45, "PUMP CABINET"), (.44, .14, "TANDEM AXLE") },
    };
}
