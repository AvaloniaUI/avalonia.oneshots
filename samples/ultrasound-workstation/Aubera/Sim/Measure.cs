using System;
using System.Collections.Generic;
using Avalonia;

namespace Aubera.Sim;

public enum MeasureKind { Distance, Ellipse, Trace, Angle, Text }

/// <summary>
/// A caliper measurement or text annotation. Points are in image-plane centimetres
/// (x lateral, y depth), so a measurement is independent of zoom and display size.
/// </summary>
public sealed class Measure
{
    public MeasureKind Kind;
    public string Label = "", Text = "";
    public readonly List<Point> Pts = new();
    public bool Open;      // freehand trace still being drawn

    public Measure Clone()
    {
        var m = new Measure { Kind = Kind, Label = Label, Text = Text, Open = Open };
        m.Pts.AddRange(Pts);
        return m;
    }

    public static double Dist(Point a, Point b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>Ellipse from its major axis (points 0, 1) and a minor-axis handle (point 2).</summary>
    public void EllipseAxes(out Point c, out double a, out double b, out double angle)
    {
        c = new Point((Pts[0].X + Pts[1].X) / 2, (Pts[0].Y + Pts[1].Y) / 2);
        a = Dist(Pts[0], Pts[1]) / 2;
        angle = Math.Atan2(Pts[1].Y - Pts[0].Y, Pts[1].X - Pts[0].X);
        double nx = -Math.Sin(angle), ny = Math.Cos(angle);
        b = Pts.Count > 2 ? Math.Abs((Pts[2].X - c.X) * nx + (Pts[2].Y - c.Y) * ny) : a * 0.6;
    }

    public double Length => Pts.Count >= 2 ? Dist(Pts[0], Pts[1]) : 0;

    public double Perimeter
    {
        get
        {
            if (Kind == MeasureKind.Ellipse && Pts.Count >= 2)
            {
                EllipseAxes(out _, out var a, out var b, out _);
                if (a + b <= 0) return 0;
                double h = (a - b) * (a - b) / ((a + b) * (a + b));
                return Math.PI * (a + b) * (1 + 3 * h / (10 + Math.Sqrt(4 - 3 * h)));   // Ramanujan
            }
            if (Kind == MeasureKind.Trace && Pts.Count >= 2)
            {
                double s = 0;
                for (int i = 0; i < Pts.Count; i++) s += Dist(Pts[i], Pts[(i + 1) % Pts.Count]);
                return s;
            }
            return 0;
        }
    }

    public double Area
    {
        get
        {
            if (Kind == MeasureKind.Ellipse && Pts.Count >= 2)
            {
                EllipseAxes(out _, out var a, out var b, out _);
                return Math.PI * a * b;
            }
            if (Kind == MeasureKind.Trace && Pts.Count >= 3)
            {
                double s = 0;
                for (int i = 0; i < Pts.Count; i++)
                {
                    var p = Pts[i]; var q = Pts[(i + 1) % Pts.Count];
                    s += p.X * q.Y - q.X * p.Y;
                }
                return Math.Abs(s) / 2;
            }
            return 0;
        }
    }

    /// <summary>Angle at the vertex (point 0) between the two arms, in degrees.</summary>
    public double AngleDeg
    {
        get
        {
            if (Pts.Count < 3) return 0;
            double ax = Pts[1].X - Pts[0].X, ay = Pts[1].Y - Pts[0].Y, bx = Pts[2].X - Pts[0].X, by = Pts[2].Y - Pts[0].Y;
            double la = Math.Sqrt(ax * ax + ay * ay), lb = Math.Sqrt(bx * bx + by * by);
            if (la < 1e-6 || lb < 1e-6) return 0;
            return Math.Acos(Math.Clamp((ax * bx + ay * by) / (la * lb), -1, 1)) * 180 / Math.PI;
        }
    }

    public string KindName => Kind switch
    {
        MeasureKind.Distance => "Distance",
        MeasureKind.Ellipse => "Ellipse",
        MeasureKind.Trace => "Trace",
        MeasureKind.Angle => "Angle",
        _ => "Note",
    };

    /// <summary>Short live readout drawn beside the measurement.</summary>
    public string ShortValue => Kind switch
    {
        MeasureKind.Distance => Skin.F(Length, "0.00") + " cm",
        MeasureKind.Ellipse or MeasureKind.Trace => Skin.F(Area, "0.00") + " cm²",
        MeasureKind.Angle => Skin.F(AngleDeg, "0.0") + "°",
        _ => Text,
    };

    /// <summary>Full readout for result tables.</summary>
    public string FullValue => Kind switch
    {
        MeasureKind.Distance => Skin.F(Length, "0.00") + " cm",
        MeasureKind.Ellipse or MeasureKind.Trace => "C " + Skin.F(Perimeter, "0.00") + " cm   A " + Skin.F(Area, "0.00") + " cm²",
        MeasureKind.Angle => Skin.F(AngleDeg, "0.0") + "°",
        _ => Text,
    };
}
