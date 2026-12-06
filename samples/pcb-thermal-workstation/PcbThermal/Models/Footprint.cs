using System;
using System.Collections.Generic;

namespace PcbThermal.Models;

/// <summary>Lead geometry shared by the painter (which draws leads) and the builder (which fans traces out of them).</summary>
public static class Footprint
{
    public readonly record struct Pin(double X, double Y, int Dx, int Dy, double Width);

    public const double QfpLead = 1.0;
    public const double SoicLead = 1.0;
    public const double SotLead = 0.55;

    /// <summary>Lead tips in component-local coordinates (origin at the centre, before rotation).</summary>
    public static List<Pin> Pins(PcbComponent c)
    {
        var pins = new List<Pin>();
        double w = c.W, h = c.H;
        switch (c.Style)
        {
            case PackageStyle.Qfp:
            case PackageStyle.Qfn:
            {
                int n = Math.Max(2, c.Pins / 4);
                double inset = c.Style == PackageStyle.Qfp ? QfpLead : 0;
                double bw = w - 2 * inset, bh = h - 2 * inset;
                double margin = Math.Min(0.75, bw * 0.12);
                double px = (bw - 2 * margin) / (n - 1), py = (bh - 2 * margin) / (n - 1);
                double lw = Math.Min(0.32, Math.Min(px, py) * 0.55);
                for (int i = 0; i < n; i++)
                {
                    double ax = -bw / 2 + margin + i * px, ay = -bh / 2 + margin + i * py;
                    pins.Add(new Pin(ax, -h / 2, 0, -1, lw));
                    pins.Add(new Pin(ax, h / 2, 0, 1, lw));
                    pins.Add(new Pin(-w / 2, ay, -1, 0, lw));
                    pins.Add(new Pin(w / 2, ay, 1, 0, lw));
                }
                break;
            }
            case PackageStyle.Soic:
            {
                int n = Math.Max(2, c.Pins / 2);
                double margin = Math.Min(0.6, h * 0.12);
                double py = (h - 2 * margin) / (n - 1);
                double lw = Math.Min(0.42, py * 0.55);
                for (int i = 0; i < n; i++)
                {
                    double ay = -h / 2 + margin + i * py;
                    pins.Add(new Pin(-w / 2, ay, -1, 0, lw));
                    pins.Add(new Pin(w / 2, ay, 1, 0, lw));
                }
                break;
            }
            case PackageStyle.Sot23:
            {
                int left = (c.Pins + 1) / 2, right = c.Pins - left;
                AddColumn(pins, -w / 2, -1, left, h);
                AddColumn(pins, w / 2, 1, right, h);
                break;
            }
        }
        return pins;
    }

    private static void AddColumn(List<Pin> pins, double x, int dx, int n, double h)
    {
        if (n <= 0) return;
        double span = h - 1.0;
        for (int i = 0; i < n; i++)
        {
            double y = n == 1 ? 0 : -span / 2 + i * span / (n - 1);
            pins.Add(new Pin(x, y, dx, 0, 0.4));
        }
    }

    /// <summary>Rotates a local offset by the component rotation (clockwise in y-down board space).</summary>
    public static (double X, double Y) Rotate(double x, double y, int rotation) => ((rotation % 360 + 360) % 360) switch
    {
        90 => (-y, x),
        180 => (-x, -y),
        270 => (y, -x),
        _ => (x, y),
    };
}
