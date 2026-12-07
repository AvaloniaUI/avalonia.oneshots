using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using Atrium.Models;

namespace Atrium.Rendering;

/// <summary>One cached draw call: a merged geometry with its fill and a pen described in screen pixels.</summary>
public readonly record struct ArtOp(Geometry Geometry, IBrush? Fill, Color Pen, double PenPx);

/// <summary>
/// Collects projected polygons into one stream geometry per (fill, pen) pair, so a whole room or floor becomes
/// a handful of draw calls. Keys keep their first-use order, which is the painter's order.
/// </summary>
public sealed class Batch
{
    readonly List<(uint Fill, uint Pen, int Px, StreamGeometry G, StreamGeometryContext C)> _items = new();

    public StreamGeometryContext Ctx(Color fill, Color pen, double penPx)
    {
        uint f = fill.ToUInt32(), p = pen.ToUInt32();
        int px = (int)Math.Round(penPx * 100);
        for (int i = _items.Count - 1; i >= 0; i--)
        {
            var it = _items[i];
            if (it.Fill == f && it.Pen == p && it.Px == px) return it.C;
            // Only merge with the most recent run of the same style group to preserve painter's order.
            if (i < _items.Count - 6) break;
        }
        var g = new StreamGeometry();
        var c = g.Open();
        _items.Add((f, p, px, g, c));
        return c;
    }

    public void Close(List<ArtOp> into)
    {
        foreach (var it in _items)
        {
            it.C.Dispose();
            var fill = Color.FromUInt32(it.Fill);
            into.Add(new ArtOp(it.G, fill.A == 0 ? null : Palette.Brush(fill), Color.FromUInt32(it.Pen), it.Px / 100.0));
        }
        _items.Clear();
    }

    public void Box(Proj pr, Rect r, double z0, double z1, Color top, Color sideX, Color sideY, Color pen, double penPx = 0.6)
    {
        if (pr.CosP > 1e-4 && z1 > z0)
        {
            var gx = Ctx(sideX, pen, penPx);
            var gy = Ctx(sideY, pen, penPx);
            Geo.Sides(gx, gy, pr, r, z0, z1);
        }
        Geo.Top(Ctx(top, pen, penPx), pr, r, z1);
    }
}

/// <summary>A room split for painter's order: what lies behind its beds, and the walls in front of them.</summary>
public sealed class RoomArt
{
    public required Room Room { get; init; }
    public List<ArtOp> Under { get; } = new();
    public List<ArtOp> Over { get; } = new();
    public double Depth { get; init; }
}

/// <summary>The cached geometry of one floor for one camera angle, in unit space at floor height zero.</summary>
public sealed class FloorArt
{
    public const double WallLow = 0.85;
    public const double WallBack = 2.7;
    public const double WallFront = 0.4;
    public const double WallT = 0.14;

    public required Floor Floor { get; init; }
    public double Yaw { get; init; }
    public double Pitch { get; init; }
    public List<ArtOp> Base { get; } = new();
    public List<RoomArt> Rooms { get; } = new();
    /// <summary>A flattened version of all rooms (no per-room interleaving), for distant floors.</summary>
    public List<ArtOp> Flat { get; } = new();

    static readonly Color Line = Palette.WithAlpha(Palette.Ink, 0.55);
    static readonly Color FineLine = Palette.WithAlpha(Palette.Ink, 0.28);

    public bool Detailed { get; init; }

    public static FloorArt Build(Floor floor, Proj pr, double yaw, double pitch, bool detailed)
    {
        var art = new FloorArt { Floor = floor, Yaw = yaw, Pitch = pitch, Detailed = detailed };
        var b = new Batch();
        var foot = new Rect(0, 0, Hospital.Width, Hospital.Depth);
        // Slab edge in butter yellow, then the corridor surface over the whole plate.
        b.Box(pr, foot, -0.42, 0, Palette.Corridor, Palette.ButterDeep, Palette.Shade(Palette.Butter, 0.97), Palette.WithAlpha(Palette.Ink, 0.7), 0.9);
        // Wayfinding stripes along the corridor, one per wing in the department's deep colour.
        foreach (var ward in floor.Wards)
        {
            double x0 = ward.Wing == 0 ? 1.2 : Hospital.CoreRight + 0.6, x1 = ward.Wing == 0 ? Hospital.CoreLeft - 0.6 : Hospital.Width - 1.2;
            var c = Palette.WithAlpha(ward.Department.Deep, 0.8);
            Geo.Top(b.Ctx(c, Colors.Transparent, 0), pr, new Rect(x0, 12.7, x1 - x0, 0.22), 0.01);
            for (double x = x0 + 2; x < x1 - 1; x += 6)
            {
                var dir = ward.Wing == 0 ? -1 : 1;
                var p1 = pr.P(x, 13.35, 0.01); var p2 = pr.P(x + dir * 0.6, 13.6, 0.01); var p3 = pr.P(x, 13.85, 0.01);
                var g = b.Ctx(Colors.Transparent, Palette.WithAlpha(ward.Department.Deep, 0.55), 1.1);
                g.BeginFigure(p1, false); g.LineTo(p2); g.LineTo(p3); g.EndFigure(false);
            }
        }
        b.Close(art.Base);

        var flat = new Batch();
        foreach (var room in floor.Rooms.OrderBy(r => pr.Depth(r.Center.X, r.Center.Y)))
        {
            if (detailed)
            {
                var ra = new RoomArt { Room = room, Depth = pr.Depth(room.Center.X, room.Center.Y) };
                var under = new Batch();
                var over = new Batch();
                BuildRoom(room, pr, under, over);
                under.Close(ra.Under);
                over.Close(ra.Over);
                art.Rooms.Add(ra);
            }
            else BuildRoom(room, pr, flat, flat, simple: true);
        }
        flat.Close(art.Flat);
        return art;
    }

    public static void BuildRoom(Room room, Proj pr, Batch under, Batch over, bool simple = false)
    {
        var r = room.Bounds;
        var floorColor = Palette.RoomFloor(room);
        Geo.Top(under.Ctx(floorColor, FineLine, 0.6), pr, r, 0.02);

        // Walls: each room draws its own four, inset into its footprint.
        var walls = new (Rect Box, Vector N, bool Perimeter)[]
        {
            (new Rect(r.X, r.Y, r.Width, WallT), new Vector(0, -1), r.Y <= 0.01),
            (new Rect(r.X, r.Bottom - WallT, r.Width, WallT), new Vector(0, 1), r.Bottom >= Hospital.Depth - 0.01),
            (new Rect(r.X, r.Y, WallT, r.Height), new Vector(-1, 0), r.X <= 0.01),
            (new Rect(r.Right - WallT, r.Y, WallT, r.Height), new Vector(1, 0), r.Right >= Hospital.Width - 0.01),
        };
        bool corridorTop = !room.North; // south rooms open on to the corridor at their top edge
        foreach (var (box, n, perimeter) in walls)
        {
            bool back = !pr.Faces(n);
            double h = perimeter ? (back ? WallBack : WallFront) : WallLow;
            if (simple) h = perimeter ? (back ? 1.6 : WallFront) : 0.6;
            var batch = back ? under : over;
            bool isCorridorWall = (n.Y < 0 && corridorTop) || (n.Y > 0 && !corridorTop);
            if (isCorridorWall && room.Kind != RoomKind.LiftCore)
            {
                double d0 = room.DoorX - 0.6, d1 = room.DoorX + 0.6;
                if (d0 > box.Left) WallBox(batch, pr, new Rect(box.Left, box.Top, d0 - box.Left, box.Height), h, n);
                if (d1 < box.Right) WallBox(batch, pr, new Rect(d1, box.Top, box.Right - d1, box.Height), h, n);
            }
            else WallBox(batch, pr, box, h, n);

            // Window band on tall perimeter walls.
            if (perimeter && back && !simple && pr.CosP > 0.05)
            {
                var g = batch.Ctx(Palette.WithAlpha(Palette.Glass, 0.85), Palette.WithAlpha(Palette.Ink, 0.35), 0.5);
                bool alongX = Math.Abs(n.Y) > 0.5;
                double len = alongX ? box.Width : box.Height;
                for (double s = 0.6; s + 1.4 < len; s += 2.0)
                {
                    double a0 = s, a1 = s + 1.4;
                    Point q0, q1;
                    if (alongX)
                    {
                        double y = n.Y < 0 ? box.Bottom + 0.01 : box.Top - 0.01;
                        q0 = new Point(box.X + a0, y); q1 = new Point(box.X + a1, y);
                    }
                    else
                    {
                        double x = n.X < 0 ? box.Right + 0.01 : box.Left - 0.01;
                        q0 = new Point(x, box.Y + a0); q1 = new Point(x, box.Y + a1);
                    }
                    Geo.Poly(g, pr.P(q0, 0.95), pr.P(q1, 0.95), pr.P(q1, 2.25), pr.P(q0, 2.25));
                }
            }
        }

        if (simple)
        {
            foreach (var f in room.Fixtures)
                if (f.Role is FixtureRole.Desk or FixtureRole.Lift or FixtureRole.Counter or FixtureRole.Plant)
                    Fixture(under, pr, f, true);
            return;
        }
        foreach (var f in room.Fixtures.OrderBy(f => pr.Depth(f.Box.Center.X, f.Box.Center.Y)))
            Fixture(under, pr, f, false);
    }

    static void WallBox(Batch b, Proj pr, Rect box, double h, Vector n)
    {
        if (box.Width <= 0.01 || box.Height <= 0.01) return;
        b.Box(pr, box, 0, h, Palette.Butter, Palette.Shade(Palette.ButterPale, 0.94), Palette.ButterPale, Line, 0.6);
    }

    public static (Color Top, Color Side) FixtureColors(FixtureRole role) => role switch
    {
        FixtureRole.Furniture => (Color.Parse("#EAD9BB"), Color.Parse("#D5C2A0")),
        FixtureRole.Cabinet => (Color.Parse("#E3D8C1"), Color.Parse("#CBBD9F")),
        FixtureRole.Equipment => (Color.Parse("#D3DCE7"), Color.Parse("#AAB7C8")),
        FixtureRole.Bathroom => (Color.Parse("#E2EEF0"), Color.Parse("#BFD3D8")),
        FixtureRole.Plant => (Palette.Tree, Palette.TreeDeep),
        FixtureRole.Desk => (Color.Parse("#F1DDA4"), Color.Parse("#D9BE77")),
        FixtureRole.Soft => (Color.Parse("#EDCDBA"), Color.Parse("#D6AE97")),
        FixtureRole.Glass => (Palette.WithAlpha(Palette.Glass, 0.75), Palette.WithAlpha(Palette.Glass, 0.55)),
        FixtureRole.Lift => (Color.Parse("#DCE0EA"), Color.Parse("#B9C0D0")),
        FixtureRole.Stair => (Color.Parse("#E9E2D0"), Color.Parse("#D3CAB2")),
        FixtureRole.Counter => (Color.Parse("#EEDDB2"), Color.Parse("#D2BC86")),
        _ => (Palette.Facility, Palette.Shade(Palette.Facility, 0.85)),
    };

    static void Fixture(Batch b, Proj pr, Fixture f, bool simple)
    {
        var (top, side) = FixtureColors(f.Role);
        double h = simple ? Math.Min(f.Height, 0.9) : f.Height;
        if (f.Role == FixtureRole.Plant && !simple)
        {
            // A pot and a canopy.
            var c = f.Box.Center;
            var pot = new Rect(c.X - 0.18, c.Y - 0.18, 0.36, 0.36);
            b.Box(pr, pot, 0, 0.45, Color.Parse("#D9B48F"), Color.Parse("#BE936B"), Color.Parse("#C9A27C"), Line, 0.5);
            var canopy = f.Box.Deflate(0.08);
            b.Box(pr, canopy, 0.5, h, Palette.Tree, Palette.TreeDeep, Palette.Shade(Palette.Tree, 0.92), Palette.WithAlpha(Palette.TreeDeep, 0.9), 0.5);
            return;
        }
        b.Box(pr, f.Box, 0, h, top, Palette.Shade(side, 0.94), side, Line, 0.55);
        if (f.Role == FixtureRole.Stair && !simple)
        {
            var g = b.Ctx(Colors.Transparent, FineLine, 0.5);
            for (double x = f.Box.Left + 0.4; x < f.Box.Right; x += 0.4)
                Geo.Line(g, pr.P(x, f.Box.Top, h), pr.P(x, f.Box.Bottom, h));
        }
        else if (f.Role == FixtureRole.Desk && !simple)
        {
            // Monitors on the nursing desks.
            var g = b.Ctx(Color.Parse("#3A4668"), Line, 0.4);
            var c = f.Box.Center;
            for (int i = -1; i <= 1; i += 2)
            {
                var m = new Rect(c.X + i * 0.6 - 0.25, c.Y - 0.05, 0.5, 0.1);
                Geo.Poly(g, pr.P(m.Left, c.Y, h), pr.P(m.Right, c.Y, h), pr.P(m.Right, c.Y, h + 0.4), pr.P(m.Left, c.Y, h + 0.4));
            }
        }
        else if (f.Role == FixtureRole.Lift && !simple)
        {
            var g = b.Ctx(Colors.Transparent, Line, 0.6);
            var c = f.Box.Center;
            Geo.Line(g, pr.P(c.X, f.Box.Top + 0.2, h), pr.P(c.X, f.Box.Bottom - 0.2, h));
        }
    }
}

/// <summary>The cached geometry of one bed (frame, mattress, blanket, pillow, headboard) for one camera angle.</summary>
public sealed class BedArt
{
    public required Bed Bed { get; init; }
    public required Geometry FrameX { get; init; }
    public required Geometry FrameY { get; init; }
    public required Geometry Mattress { get; init; }
    public required Geometry Blanket { get; init; }
    public required Geometry Pillow { get; init; }
    public required Geometry HeadSides { get; init; }
    public required Geometry HeadTop { get; init; }
    public required Point Marker { get; init; }
    public required Point HeadSpot { get; init; }
    public required Point Top { get; init; }
    public required Point Center { get; init; }
    public double Depth { get; init; }

    public const double FrameH = 0.42;
    public const double MattressH = 0.56;
    public const double MarkerH = 1.15;

    public static BedArt Build(Bed bed, Proj pr)
    {
        var h = bed.HeadDir;
        var perp = new Vector(-h.Y, h.X);
        double len = bed.Length, wid = bed.Width;
        var c = bed.Position;
        var (a, b, cc, d) = Geo.Corners(c, h, len, wid);

        var fx = new StreamGeometry();
        var fy = new StreamGeometry();
        using (var gx = fx.Open())
        using (var gy = fy.Open())
        {
            if (pr.CosP > 1e-3)
            {
                // Long sides shaded one tone, short ends the other. Only faces towards the viewer matter; a bed
                // is convex, so drawing every face front-to-back by depth would also work, but this is cheaper.
                var faces = new (Point, Point, bool)[] { (a, b, false), (b, cc, true), (cc, d, false), (d, a, true) };
                foreach (var (p, q, longSide) in faces)
                {
                    var e = q - p; var outward = new Vector(e.Y, -e.X);
                    var mid = new Point((p.X + q.X) / 2, (p.Y + q.Y) / 2);
                    if (Vector.Dot(outward, mid - c) < 0) outward = -outward;
                    if (!pr.Faces(outward)) continue;
                    Geo.Poly(longSide ? gy : gx, pr.P(p, 0.08), pr.P(q, 0.08), pr.P(q, MattressH), pr.P(p, MattressH));
                }
            }
        }

        Geometry Quad(Point p0, Point p1, Point p2, Point p3, double z)
        {
            var g = new StreamGeometry();
            using var ctx = g.Open();
            Geo.Poly(ctx, pr.P(p0, z), pr.P(p1, z), pr.P(p2, z), pr.P(p3, z));
            return g;
        }

        var (ma, mb, mc, md) = Geo.Corners(c, h, len - 0.12, wid - 0.1);
        var mattress = Quad(ma, mb, mc, md, MattressH);
        // Blanket: from the foot to about 62 % of the length, slightly proud of the mattress.
        double bl = (len - 0.12) * 0.64;
        var bc = c - h * ((len - 0.12) / 2 - bl / 2);
        var (ba, bb, bcx, bd) = Geo.Corners(bc, h, bl, wid - 0.02);
        var blanket = Quad(ba, bb, bcx, bd, MattressH + 0.05);
        var pc = c + h * ((len - 0.12) / 2 - 0.3);
        var (pa, pb, pcx, pd) = Geo.Corners(pc, h, 0.38, wid * 0.66);
        var pillow = Quad(pa, pb, pcx, pd, MattressH + 0.07);

        // Headboard: a thin slab at the head end.
        var hc = c + h * (len / 2 - 0.04);
        var (ha, hb, hcx, hd) = Geo.Corners(hc, h, 0.08, wid + 0.04);
        double hh = bed.Kind == BedKind.Cot ? 0.95 : 0.98;
        var hs = new StreamGeometry();
        using (var g = hs.Open())
        {
            var faces = new (Point, Point)[] { (ha, hb), (hb, hcx), (hcx, hd), (hd, ha) };
            foreach (var (p, q) in faces)
            {
                var e = q - p; var outward = new Vector(e.Y, -e.X);
                var mid = new Point((p.X + q.X) / 2, (p.Y + q.Y) / 2);
                if (Vector.Dot(outward, mid - hc) < 0) outward = -outward;
                if (!pr.Faces(outward) || pr.CosP < 1e-3) continue;
                Geo.Poly(g, pr.P(p, 0.1), pr.P(q, 0.1), pr.P(q, hh), pr.P(p, hh));
            }
        }
        var htop = Quad(ha, hb, hcx, hd, hh);

        var marker = c + h * (len / 2 - 0.05) + perp * (wid / 2 + 0.28);
        return new BedArt
        {
            Bed = bed, FrameX = fx, FrameY = fy, Mattress = mattress, Blanket = blanket, Pillow = pillow,
            HeadSides = hs, HeadTop = htop,
            Marker = pr.P(marker, MarkerH),
            HeadSpot = pr.P(pc, MattressH + 0.2),
            Top = pr.P(c, 1.6),
            Center = pr.P(c, MattressH),
            Depth = pr.Depth(c.X, c.Y),
        };
    }
}
