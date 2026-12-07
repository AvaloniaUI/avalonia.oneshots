using System;
using Avalonia;
using Avalonia.Media;
using Quartermaster.Models;

namespace Quartermaster.Drawing;

/// <summary>Draws inside a pixel rectangle using 0..1 coordinates (v runs downward).</summary>
public readonly struct Sketch(DrawingContext dc, Rect r, IBrush fill, IPen pen, IPen thin)
{
    public Point P(double u, double v) => new(r.X + u * r.Width, r.Y + v * r.Height);
    public double S => Math.Min(r.Width, r.Height);

    public void Box(double u0, double v0, double u1, double v1, IBrush? f = null, double rad = 0) =>
        dc.DrawRectangle(f ?? fill, pen, new Rect(P(u0, v0), P(u1, v1)), rad * S, rad * S);

    public void Circ(double u, double v, double rr, IBrush? f = null, bool fine = false) =>
        dc.DrawEllipse(f, fine ? thin : pen, P(u, v), rr * S, rr * S);

    public void Ln(double u0, double v0, double u1, double v1) => dc.DrawLine(thin, P(u0, v0), P(u1, v1));

    public void Poly(IBrush? f, params double[] uv)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(P(uv[0], uv[1]), true);
            for (int i = 2; i < uv.Length; i += 2) c.LineTo(P(uv[i], uv[i + 1]));
            c.EndFigure(true);
        }
        dc.DrawGeometry(f, pen, g);
    }

    public void Curve(IPen p, double u0, double v0, double cu, double cv, double u1, double v1)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(P(u0, v0), false);
            c.QuadraticBezierTo(P(cu, cv), P(u1, v1));
            c.EndFigure(false);
        }
        dc.DrawGeometry(null, p, g);
    }

    public IBrush Fill => fill;
    public IPen Pen => pen;
}

/// <summary>Mechanical subsystems as drawn on cutaway and exploded diagrams.</summary>
public static class ComponentArt
{
    public static void Draw(DrawingContext dc, SubKind kind, Rect r, IBrush fill, IPen pen, IPen thin)
    {
        var k = new Sketch(dc, r, fill, pen, thin);
        IBrush dark = Ink.B("#5A5E50"), metal = Ink.Steel;
        switch (kind)
        {
            case SubKind.Engine:
                k.Box(.04, .4, .8, 1);
                k.Box(.1, .1, .72, .42);
                for (int i = 1; i < 7; i++) k.Ln(.1 + i * .089, .14, .1 + i * .089, .38);
                k.Ln(.04, .84, .8, .84);
                k.Circ(.86, .72, .15, metal); k.Circ(.86, .72, .05, dark, true);
                k.Circ(.88, .34, .09, metal);
                k.Ln(.86, .57, .88, .43);
                break;
            case SubKind.Transmission:
                k.Poly(fill, .96, .08, .96, .92, .62, .92, .3, .72, .06, .66, .06, .34, .3, .28, .62, .08);
                k.Ln(.62, .1, .62, .9); k.Ln(.3, .3, .3, .7);
                k.Circ(.07, .5, .11, metal); k.Circ(.8, .5, .17, null, true);
                break;
            case SubKind.Cooling:
                k.Box(.04, .03, .96, .97);
                for (int i = 1; i < 8; i++) k.Ln(.04 + i * .115, .06, .04 + i * .115, .94);
                k.Circ(.5, .5, .36, Ink.B("#66F6F1DF")); k.Ln(.5, .2, .5, .8); k.Ln(.22, .5, .78, .5); k.Circ(.5, .5, .08, dark, true);
                break;
            case SubKind.Electrical:
                k.Box(.04, .3, .96, 1);
                k.Box(.16, .14, .32, .3, metal); k.Box(.68, .14, .84, .3, metal);
                k.Ln(.35, .34, .35, .96); k.Ln(.65, .34, .65, .96);
                k.Ln(.19, .62, .29, .62); k.Ln(.24, .54, .24, .7); k.Ln(.71, .62, .81, .62);
                break;
            case SubKind.Axle:
                k.Curve(pen, .16, .22, .5, .56, .84, .22); k.Curve(thin, .2, .3, .5, .6, .8, .3);
                k.Box(.06, .56, .94, .72);
                k.Circ(.5, .64, .22, fill); k.Circ(.5, .64, .08, dark, true);
                k.Circ(.1, .64, .2, metal); k.Circ(.9, .64, .2, metal);
                break;
            case SubKind.Brakes:
                k.Circ(.48, .54, .44, metal); k.Circ(.48, .54, .34, null, true); k.Circ(.48, .54, .15, fill);
                for (int i = 0; i < 5; i++) k.Circ(.48 + Math.Cos(i * 1.257) * .25 * k.S / r.Width, .54 + Math.Sin(i * 1.257) * .25 * k.S / r.Height, .035, dark, true);
                k.Box(.58, .04, .96, .42, fill, .06);
                k.Ln(.64, .14, .9, .14);
                break;
            case SubKind.Fuel:
                k.Box(.03, .16, .97, .96, null, .2);
                k.Ln(.3, .17, .3, .95); k.Ln(.7, .17, .7, .95);
                k.Box(.42, .03, .58, .16, metal);
                k.Ln(.08, .56, .92, .56);
                break;
            case SubKind.Hydraulics:
                k.Box(.1, .28, .62, .72);
                k.Box(.62, .42, .9, .58, metal);
                k.Circ(.07, .5, .11, metal); k.Circ(.93, .5, .09, metal);
                k.Box(.2, .14, .28, .28, dark); k.Box(.48, .14, .56, .28, dark);
                k.Ln(.14, .34, .58, .34);
                break;
            case SubKind.Tracks:
                k.Box(.02, .2, .98, .96, dark, .38);
                k.Box(.08, .32, .92, .84, Ink.Paper, .26);
                for (int i = 0; i < 5; i++) k.Circ(.24 + i * .13, .72, .09, metal, true);
                k.Circ(.14, .58, .17, metal); k.Circ(.86, .58, .17, metal);
                break;
            case SubKind.Alternator:
                k.Box(.08, .14, .84, .9, null, .14);
                for (int i = 1; i < 7; i++) k.Ln(.2 + i * .08, .18, .2 + i * .08, .86);
                k.Box(.84, .44, .98, .6, metal);
                k.Ln(.2, .14, .2, .9);
                k.Circ(.14, .52, .08, dark, true);
                break;
            case SubKind.Panel:
                k.Box(.04, .04, .96, .96);
                k.Circ(.28, .34, .17, Ink.White); k.Circ(.68, .34, .17, Ink.White);
                k.Ln(.28, .34, .36, .24); k.Ln(.68, .34, .6, .26);
                for (int i = 0; i < 4; i++) k.Box(.14 + i * .2, .68, .24 + i * .2, .84, dark);
                break;
            case SubKind.Mast:
                k.Box(.22, .56, .78, 1); k.Box(.31, .26, .69, .56); k.Box(.4, 0, .6, .26);
                k.Ln(.22, .62, .78, .62); k.Ln(.31, .32, .69, .32);
                break;
            case SubKind.Rack:
                k.Box(.06, .03, .94, .97);
                for (int i = 1; i < 6; i++) { k.Ln(.06, .03 + i * .157, .94, .03 + i * .157); k.Circ(.84, .03 + i * .157 - .08, .03, Ink.Orange, true); }
                k.Box(.14, .08, .5, .14, dark);
                break;
            case SubKind.Dish:
                k.Poly(fill, .04, .08, .14, .46, .34, .64, .5, .68, .66, .64, .86, .46, .96, .08, .82, .36, .66, .5, .5, .54, .34, .5, .18, .36);
                k.Ln(.5, .54, .5, .1); k.Circ(.5, .1, .06, metal);
                k.Box(.44, .68, .56, 1, metal);
                break;
            case SubKind.Hvac:
                k.Box(.04, .06, .96, .94);
                k.Circ(.34, .5, .3, Ink.B("#66F6F1DF")); k.Ln(.34, .24, .34, .76); k.Ln(.1, .5, .58, .5); k.Circ(.34, .5, .07, dark, true);
                for (int i = 0; i < 5; i++) k.Ln(.66, .2 + i * .15, .9, .2 + i * .15);
                break;
            case SubKind.Medical:
                k.Box(.04, .22, .96, .34); k.Box(.04, .64, .96, .76);
                k.Box(.08, .12, .24, .22, Ink.White); k.Box(.08, .54, .24, .64, Ink.White);
                k.Ln(.14, .34, .14, .5); k.Ln(.86, .34, .86, .5); k.Ln(.14, .76, .14, .94); k.Ln(.86, .76, .86, .94);
                break;
            case SubKind.Frame:
                k.Box(.04, .08, .96, .92);
                k.Box(.12, .22, .88, .78, Ink.Paper);
                k.Ln(.12, .22, .88, .78); k.Ln(.12, .78, .88, .22);
                break;
            default:
                k.Box(.44, .04, .66, .32, metal);
                k.Circ(.36, .58, .36, fill); k.Circ(.36, .58, .13, dark, true);
                k.Box(.66, .36, .97, .82);
                for (int i = 1; i < 4; i++) k.Ln(.66 + i * .078, .4, .66 + i * .078, .78);
                break;
        }
    }
}

/// <summary>Technical illustrations for the spare-parts catalogue.</summary>
public static class PartArt
{
    public static void Draw(DrawingContext dc, PartKind kind, Rect r)
    {
        IBrush fill = Ink.B("#C9C29E"), dark = Ink.B("#4A4D42"), metal = Ink.Steel, lo = Ink.B("#22000000");
        var pen = Ink.Pen(Ink.Charcoal, 1.1);
        var thin = Ink.Pen(Ink.B("#A023251F"), .8);
        double side = Math.Min(r.Width, r.Height);
        r = new Rect(r.Center.X - side / 2, r.Center.Y - side / 2, side, side);
        var k = new Sketch(dc, r, fill, pen, thin);
        switch (kind)
        {
            case PartKind.Filter:
                k.Box(.26, .16, .74, .92, Ink.B("#B8A45A"), .04);
                for (int i = 1; i < 9; i++) k.Ln(.26 + i * .053, .3, .26 + i * .053, .86);
                k.Box(.22, .08, .78, .22, metal, .03);
                k.Box(.74 - .09, .16, .74, .92, lo);
                k.Circ(.5, .15, .07, dark);
                break;
            case PartKind.Belt:
                dc.DrawLine(new Pen(dark, side * .06, lineCap: PenLineCap.Round), k.P(.25, .28), k.P(.76, .36));
                dc.DrawLine(new Pen(dark, side * .06, lineCap: PenLineCap.Round), k.P(.25, .72), k.P(.76, .64));
                dc.DrawEllipse(null, new Pen(dark, side * .06), k.P(.26, .5), side * .22, side * .22);
                dc.DrawEllipse(null, new Pen(dark, side * .06), k.P(.76, .5), side * .14, side * .14);
                k.Circ(.26, .5, .16, metal); k.Circ(.26, .5, .04, dark);
                k.Circ(.76, .5, .09, metal); k.Circ(.76, .5, .03, dark);
                break;
            case PartKind.Battery:
                k.Box(.12, .3, .88, .88, Ink.B("#5E6B62"), .03);
                k.Box(.12, .3, .88, .42, dark);
                k.Box(.22, .18, .36, .3, metal); k.Box(.64, .18, .78, .3, metal);
                k.Box(.2, .54, .8, .74, Ink.White);
                k.Ln(.26, .64, .36, .64); k.Ln(.31, .58, .31, .7); k.Ln(.64, .64, .74, .64);
                break;
            case PartKind.BrakePad:
                k.Poly(metal, .12, .28, .88, .28, .96, .52, .04, .52);
                k.Poly(dark, .08, .52, .92, .52, .84, .76, .16, .76);
                k.Ln(.5, .52, .5, .76);
                k.Circ(.2, .4, .04, Ink.Paper); k.Circ(.8, .4, .04, Ink.Paper);
                break;
            case PartKind.Bearing:
                k.Circ(.5, .5, .4, metal); k.Circ(.5, .5, .3, Ink.Paper); k.Circ(.5, .5, .2, metal); k.Circ(.5, .5, .11, Ink.Paper);
                for (int i = 0; i < 9; i++) k.Circ(.5 + Math.Cos(i * .698) * .25, .5 + Math.Sin(i * .698) * .25, .045, dark, true);
                break;
            case PartKind.Hose:
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(k.P(.14, .78), false);
                    c.CubicBezierTo(k.P(.2, .2), k.P(.7, .9), k.P(.86, .24));
                    c.EndFigure(false);
                }
                dc.DrawGeometry(null, new Pen(Ink.Charcoal, side * .15, lineCap: PenLineCap.Flat), g);
                dc.DrawGeometry(null, new Pen(dark, side * .11), g);
                dc.DrawGeometry(null, new Pen(Ink.B("#40FFFFFF"), side * .03), g);
                k.Box(.06, .7, .22, .88, metal); k.Box(.78, .14, .94, .32, metal);
                break;
            }
            case PartKind.Tyre:
                k.Circ(.5, .5, .43, Ink.Tyre); k.Circ(.5, .5, .25, metal); k.Circ(.5, .5, .08, dark);
                for (int i = 0; i < 24; i++)
                {
                    double a = i * Math.PI / 12;
                    dc.DrawLine(Ink.Pen(Ink.B("#80F6F1DF"), 1), k.P(.5 + Math.Cos(a) * .35, .5 + Math.Sin(a) * .35), k.P(.5 + Math.Cos(a + .12) * .43, .5 + Math.Sin(a + .12) * .43));
                }
                for (int i = 0; i < 6; i++) k.Circ(.5 + Math.Cos(i * 1.047) * .16, .5 + Math.Sin(i * 1.047) * .16, .025, dark, true);
                break;
            case PartKind.Injector:
                k.Box(.3, .06, .7, .2, metal);
                k.Box(.4, .2, .6, .62);
                k.Poly(metal, .42, .62, .58, .62, .53, .84, .5, .96, .47, .84);
                k.Box(.6, .28, .82, .38, dark);
                k.Ln(.4, .34, .6, .34); k.Ln(.4, .48, .6, .48);
                break;
            case PartKind.Lamp:
                k.Box(.16, .2, .84, .8, dark, .1);
                k.Circ(.5, .5, .24, Ink.Lamp); k.Circ(.5, .5, .12, Ink.White, true);
                k.Ln(.5, .26, .5, .74); k.Ln(.26, .5, .74, .5);
                k.Box(.4, .8, .6, .9, metal);
                break;
            case PartKind.Gasket:
                k.Box(.1, .24, .9, .76, Ink.B("#7C8A83"), .08);
                for (int i = 0; i < 4; i++) k.Circ(.24 + i * .175, .5, .07, Ink.Paper);
                foreach (var (u, v) in new[] { (.15, .3), (.85, .3), (.15, .7), (.85, .7), (.5, .29), (.5, .71) }) k.Circ(u, v, .022, dark, true);
                break;
            case PartKind.Pump:
                ComponentArt.Draw(dc, SubKind.Pump, r.Deflate(side * .1), fill, pen, thin);
                break;
            case PartKind.Fuse:
                k.Box(.24, .16, .76, .56, Ink.B("#C2551B"), .04);
                k.Box(.3, .56, .4, .9, metal); k.Box(.6, .56, .7, .9, metal);
                k.Curve(pen, .35, .5, .5, .2, .65, .5);
                k.Box(.36, .22, .64, .3, Ink.White);
                break;
            case PartKind.Cable:
                dc.DrawEllipse(null, new Pen(dark, side * .05), k.P(.46, .5), side * .32, side * .26);
                dc.DrawEllipse(null, new Pen(dark, side * .05), k.P(.46, .5), side * .24, side * .18);
                dc.DrawEllipse(null, new Pen(dark, side * .05), k.P(.46, .5), side * .16, side * .1);
                k.Box(.72, .66, .94, .8, metal); k.Box(.8, .2, .94, .34, metal);
                k.Ln(.72, .73, .62, .7);
                break;
            default:
                dc.DrawEllipse(null, new Pen(dark, side * .07), k.P(.42, .46), side * .3, side * .3);
                dc.DrawEllipse(null, new Pen(Ink.B("#C2551B"), side * .05), k.P(.66, .66), side * .17, side * .17);
                dc.DrawEllipse(null, new Pen(dark, side * .035), k.P(.42, .46), side * .14, side * .14);
                break;
        }
    }
}
