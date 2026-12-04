using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;

namespace PcbThermal.Models;

/// <summary>Procedural helper that populates a <see cref="BoardDesign"/>: parts, traces, vias and silkscreen.</summary>
public sealed class BoardBuilder
{
    private readonly Random _rng;
    private readonly Dictionary<string, int> _counters = new();
    private readonly List<Rect> _blocked = [];

    public BoardBuilder(BoardDesign design, int seed)
    {
        D = design;
        _rng = new Random(seed);
        if (design.EdgeFingers is { } f) _blocked.Add(f.Inflate(0.6));
        foreach (var k in design.Keepouts) _blocked.Add(k);
    }

    public BoardDesign D { get; }

    private static readonly Dictionary<string, (double W, double H, double Theta)> Chips = new()
    {
        ["0402"] = (1.0, 0.5, 190),
        ["0603"] = (1.6, 0.8, 130),
        ["0805"] = (2.0, 1.25, 95),
        ["1206"] = (3.2, 1.6, 65),
        ["2512"] = (6.3, 3.2, 20),
    };

    // ---- placement -------------------------------------------------------------------------

    public bool IsFree(Rect r, double clearance = 0.22)
    {
        var q = r.Inflate(clearance);
        if (q.X < 0.6 || q.Y < 0.6 || q.Right > D.Width - 0.6 || q.Bottom > D.Height - 0.6) return false;
        foreach (var b in _blocked)
            if (b.Intersects(q)) return false;
        foreach (var c in D.Components)
            if (c.Bounds.Intersects(q)) return false;
        return true;
    }

    public bool PointFree(double x, double y, double r = 0.45) => IsFree(new Rect(x - r, y - r, 2 * r, 2 * r), 0);

    private string NextRef(string prefix)
    {
        _counters.TryGetValue(prefix, out int n);
        _counters[prefix] = ++n;
        return prefix + n;
    }

    private void NoteRef(string reference)
    {
        int i = 0;
        while (i < reference.Length && !char.IsDigit(reference[i])) i++;
        if (i == 0 || i >= reference.Length) return;
        if (!int.TryParse(reference[i..], out int n)) return;
        string prefix = reference[..i];
        _counters.TryGetValue(prefix, out int cur);
        if (n > cur) _counters[prefix] = n;
    }

    public PcbComponent Place(PcbComponent c)
    {
        NoteRef(c.Ref);
        c.Index = D.Components.Count;
        D.Components.Add(c);
        return c;
    }

    public PcbComponent Part(string reference, ComponentKind kind, PackageStyle style, string package, string marking,
        string description, double x, double y, double w, double h, int pins, double power, double thetaJb,
        int rot = 0, double tmax = 125, double height = 1.0)
        => Place(new PcbComponent
        {
            Ref = reference, Kind = kind, Style = style, Package = package, Marking = marking, Description = description,
            X = x, Y = y, W = w, H = h, Pins = pins, Power = power, ThetaJB = thetaJb, ThetaJA = thetaJb * 2.1 + 22,
            Rotation = rot, TMax = tmax, BodyHeight = height, Phase = _rng.NextDouble() * 6.28,
        });

    public PcbComponent? Chip(ComponentKind kind, string size, double x, double y, int rot, string value, double power = 0.004, bool force = false)
    {
        var (w, h, theta) = Chips[size];
        bool res = kind == ComponentKind.Resistor;
        var c = new PcbComponent
        {
            Kind = kind,
            Style = res ? PackageStyle.ChipResistor : PackageStyle.ChipCapacitor,
            Package = size, Marking = res ? value : "",
            Description = value + (res ? " resistor" : kind == ComponentKind.Inductor ? " ferrite bead" : " ceramic capacitor"),
            X = x, Y = y, W = w, H = h, Rotation = rot, Pins = 2, Power = power,
            ThetaJB = theta, ThetaJA = theta * 2 + 60, TMax = res ? 155 : 125, BodyHeight = h * 0.8,
            IdleFraction = 0.5, Ripple = 0.02, Phase = _rng.NextDouble() * 6.28,
        };
        if (!force && !IsFree(c.Bounds, 0.18)) return null;
        c.Ref = NextRef(res ? "R" : kind == ComponentKind.Inductor ? "FB" : "C");
        return Place(c);
    }

    public PcbComponent? Cap(double x, double y, string size = "0402", int rot = 0, string value = "100 nF", bool force = false)
        => Chip(ComponentKind.Capacitor, size, x, y, rot, value, 0.002, force);

    public PcbComponent? Res(double x, double y, string size = "0402", int rot = 0, string value = "10k", double power = 0.006, bool force = false)
        => Chip(ComponentKind.Resistor, size, x, y, rot, value, power, force);

    /// <summary>Rings a part with decoupling capacitors wherever the board is free.</summary>
    public int Decouple(PcbComponent ic, int count, string size = "0402", double gap = 0.55)
    {
        var (cw, ch, _) = Chips[size];
        var b = ic.Bounds;
        var slots = new List<(double X, double Y, int Rot)>();
        double step = cw + 0.55;
        int nx = Math.Max(1, (int)((b.Width - 0.6) / step)), ny = Math.Max(1, (int)((b.Height - 0.6) / step));
        for (int i = 0; i < Math.Max(nx, ny); i++)
        {
            if (i < nx)
            {
                double x = b.Center.X + (i - (nx - 1) / 2.0) * step;
                slots.Add((x, b.Y - gap - ch / 2, 0));
                slots.Add((x, b.Bottom + gap + ch / 2, 0));
            }
            if (i < ny)
            {
                double y = b.Center.Y + (i - (ny - 1) / 2.0) * step;
                slots.Add((b.X - gap - ch / 2, y, 90));
                slots.Add((b.Right + gap + ch / 2, y, 90));
            }
        }
        int placed = 0;
        foreach (var s in slots)
        {
            if (placed >= count) break;
            string v = placed % 4 == 3 ? "1 µF" : placed % 7 == 5 ? "10 nF" : "100 nF";
            if (Cap(s.X, s.Y, size, s.Rot, v) != null) placed++;
        }
        return placed;
    }

    /// <summary>Fills a region with a tidy grid of small passives, skipping occupied slots.</summary>
    public int Fill(Rect region, int count, double resistorShare = 0.45, string size = "0402", bool vertical = false)
    {
        var (cw, ch, _) = Chips[size];
        double sx = (vertical ? ch : cw) + 0.62, sy = (vertical ? cw : ch) + 0.62;
        int placed = 0;
        string[] rv = ["10k", "4k7", "100R", "22R", "1k", "47k", "0R", "33R"];
        string[] cv = ["100 nF", "1 µF", "10 nF", "22 pF", "4.7 µF"];
        for (double y = region.Y + sy / 2; y < region.Bottom && placed < count; y += sy)
        for (double x = region.X + sx / 2; x < region.Right && placed < count; x += sx)
        {
            if (_rng.NextDouble() < 0.12) continue;
            bool res = _rng.NextDouble() < resistorShare;
            var c = res
                ? Res(x, y, size, vertical ? 90 : 0, rv[_rng.Next(rv.Length)], 0.004 + _rng.NextDouble() * 0.01)
                : Cap(x, y, size, vertical ? 90 : 0, cv[_rng.Next(cv.Length)]);
            if (c != null) placed++;
        }
        return placed;
    }

    // ---- copper ----------------------------------------------------------------------------

    public void Hole(double x, double y, double drill, double pad)
    {
        D.Holes.Add(new MountingHole(x, y, drill, pad));
        _blocked.Add(new Rect(x - pad / 2, y - pad / 2, pad, pad).Inflate(0.3));
    }

    public void Pour(double x, double y, double w, double h, double radius = 0.7)
        => D.Pours.Add(new CopperPour { Rect = new Rect(x, y, w, h), Radius = radius });

    public void Trace(double width, bool bottom, params Point[] pts)
    {
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        foreach (var p in pts)
        {
            x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y);
            x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y);
        }
        D.Traces.Add(new Trace
        {
            Points = pts, Width = width, Bottom = bottom,
            Bounds = new Rect(x0, y0, x1 - x0, y1 - y0).Inflate(width),
        });
    }

    private static Point[] RoutePoints(double x1, double y1, double x2, double y2, double t, double shift)
    {
        double dx = x2 - x1, dy = y2 - y1, ax = Math.Abs(dx), ay = Math.Abs(dy);
        int sx = Math.Sign(dx), sy = Math.Sign(dy);
        if (ax < 1e-6 || ay < 1e-6) return [new Point(x1, y1), new Point(x2, y2)];
        double d = Math.Min(ax, ay);
        if (ax >= ay)
        {
            double xa = x1 + sx * (ax - d) * t + shift;
            return [new Point(x1, y1), new Point(xa, y1), new Point(xa + sx * d, y2), new Point(x2, y2)];
        }
        double ya = y1 + sy * (ay - d) * t + shift;
        return [new Point(x1, y1), new Point(x1, ya), new Point(x2, ya + sy * d), new Point(x2, y2)];
    }

    /// <summary>A PCB-style connection: orthogonal runs joined by one 45° segment.</summary>
    public void Route(double x1, double y1, double x2, double y2, double width = 0.2, double t = 0.5, bool bottom = false)
        => Trace(width, bottom, RoutePoints(x1, y1, x2, y2, t, 0));

    /// <summary>Parallel traces that keep their spacing through the 45° bend.</summary>
    public void Bus(double x1, double y1, double x2, double y2, int n, double pitch = 0.4, double width = 0.15, double t = 0.5, bool bottom = false)
    {
        double dx = x2 - x1, dy = y2 - y1;
        int sx = Math.Sign(dx), sy = Math.Sign(dy);
        bool horizontal = Math.Abs(dx) >= Math.Abs(dy);
        for (int i = 0; i < n; i++)
        {
            double o = (i - (n - 1) / 2.0) * pitch;
            double shift = -0.4142 * o * sx * sy;
            var pts = horizontal
                ? RoutePoints(x1, y1 + o, x2, y2 + o, t, shift)
                : RoutePoints(x1 + o, y1, x2 + o, y2, t, shift);
            Trace(width, bottom, pts);
        }
    }

    public void Via(double x, double y, double pad = 0.6, double drill = 0.3) => D.Vias.Add(new Via(x, y, pad, drill));

    public bool TryVia(double x, double y, double pad = 0.6, double drill = 0.3)
    {
        if (!PointFree(x, y, pad / 2 + 0.1)) return false;
        Via(x, y, pad, drill);
        return true;
    }

    /// <summary>Short stubs out of a part's leads, ending in vias: the classic fan-out pattern.</summary>
    public void Fanout(PcbComponent c, double length = 1.3, int every = 2, double width = 0.15)
    {
        var pins = Footprint.Pins(c);
        for (int i = 0; i < pins.Count; i++)
        {
            if ((i / 4 + i) % every != 0) continue;
            var p = pins[i];
            double len = length + ((i / 4) % 2) * 0.75;
            var (sx, sy) = Footprint.Rotate(p.X, p.Y, c.Rotation);
            var (ex, ey) = Footprint.Rotate(p.X + p.Dx * len, p.Y + p.Dy * len, c.Rotation);
            double wx = c.X + ex, wy = c.Y + ey;
            if (!PointFree(wx, wy, 0.4)) continue;
            Trace(width, false, new Point(c.X + sx, c.Y + sy), new Point(wx, wy));
            Via(wx, wy, 0.55, 0.25);
        }
    }

    /// <summary>Stitching vias around the perimeter of a rectangle.</summary>
    public void Stitch(Rect r, double pitch, double pad = 0.6)
    {
        for (double x = r.X; x <= r.Right + 0.01; x += pitch)
        {
            TryVia(x, r.Y, pad);
            TryVia(x, r.Bottom, pad);
        }
        for (double y = r.Y + pitch; y < r.Bottom - 0.01; y += pitch)
        {
            TryVia(r.X, y, pad);
            TryVia(r.Right, y, pad);
        }
    }

    public void ViaField(Rect r, double pitch, double pad = 0.7, double drill = 0.35)
    {
        for (double y = r.Y; y <= r.Bottom + 0.01; y += pitch)
        for (double x = r.X; x <= r.Right + 0.01; x += pitch)
            TryVia(x, y, pad, drill);
    }

    // ---- silkscreen ------------------------------------------------------------------------

    public void Silk(string text, double x, double y, double size = 1.2, int rot = 0, bool bold = false, int align = 0)
    {
        D.SilkTexts.Add(new SilkText { Text = text, X = x, Y = y, Size = size, Rotation = rot, Bold = bold, Align = align });
        double tw = text.Length * size * 0.62, th = size;
        double left = align < 0 ? x : align > 0 ? x - tw : x - tw / 2;
        var r = rot % 180 == 0
            ? new Rect(left, y - th / 2, tw, th)
            : new Rect(x - th / 2, y - tw / 2, th, tw);
        _blocked.Add(r.Inflate(0.15));
    }

    public void SilkLine(double x1, double y1, double x2, double y2, double width = 0.15)
        => D.SilkLines.Add(new SilkLine { A = new Point(x1, y1), B = new Point(x2, y2), Width = width });

    /// <summary>Finds room for each reference designator next to its part; drops it where the board is too dense.</summary>
    public BoardDesign Finish()
    {
        double s = D.SilkSize;
        var taken = new List<Rect>(_blocked);
        foreach (var c in D.Components.OrderByDescending(c => c.Area))
        {
            double tw = c.Ref.Length * s * 0.62, th = s * 0.95;
            var b = c.Bounds;
            var options = new (double X, double Y, int Rot)[]
            {
                (b.Center.X, b.Y - 0.28 - th / 2, 0),
                (b.Center.X, b.Bottom + 0.28 + th / 2, 0),
                (b.Right + 0.32 + tw / 2, b.Center.Y, 0),
                (b.X - 0.32 - tw / 2, b.Center.Y, 0),
                (b.X - 0.3 - th / 2, b.Center.Y, 270),
                (b.Right + 0.3 + th / 2, b.Center.Y, 270),
            };
            foreach (var o in options)
            {
                var r = o.Rot == 0
                    ? new Rect(o.X - tw / 2, o.Y - th / 2, tw, th)
                    : new Rect(o.X - th / 2, o.Y - tw / 2, th, tw);
                if (r.X < 0.5 || r.Y < 0.5 || r.Right > D.Width - 0.5 || r.Bottom > D.Height - 0.5) continue;
                bool clash = false;
                foreach (var t in taken)
                    if (t.Intersects(r)) { clash = true; break; }
                if (!clash)
                    foreach (var other in D.Components)
                        if (!ReferenceEquals(other, c) && other.Bounds.Intersects(r)) { clash = true; break; }
                if (clash) continue;
                c.LabelPos = new Point(o.X, o.Y);
                c.LabelRotation = o.Rot;
                c.LabelVisible = true;
                taken.Add(r.Inflate(0.08));
                break;
            }
        }
        return D;
    }
}
