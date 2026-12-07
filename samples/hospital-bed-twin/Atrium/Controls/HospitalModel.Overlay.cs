using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Atrium.Models;
using Atrium.Rendering;

namespace Atrium.Controls;

public sealed partial class HospitalModel
{
    /// <summary>
    /// A walking route between two beds: out of the room, along the corridor to the lift core, up or down,
    /// and along the destination corridor. Each point carries its floor level and a height above that floor.
    /// </summary>
    public static List<(Point P, int Level, double Z)> Route(Bed from, Bed to)
    {
        var list = new List<(Point, int, double)>();
        int l0 = from.Floor.Level, l1 = to.Floor.Level;
        const double z = 0.35;
        void Add(Point p, int l) => list.Add((p, l, z));
        Add(from.Position, l0);
        Add(from.Room.DoorInside, l0);
        Add(from.Room.DoorPoint, l0);
        var corridorA = new Point(from.Room.DoorX, 13);
        Add(corridorA, l0);
        if (from.Room != to.Room || l0 != l1)
        {
            if (l0 != l1)
            {
                Add(new Point(38, 13), l0);
                Add(new Point(38, 4.2), l0);
                Add(new Point(38, 4.2), l1);
                Add(new Point(38, 13), l1);
            }
            Add(new Point(to.Room.DoorX, 13), l1);
        }
        Add(to.Room.DoorPoint, l1);
        Add(to.Room.DoorInside, l1);
        Add(to.Position, l1);
        return list;
    }

    List<Point> RouteScreen(Proj pr, Bed from, Bed to)
    {
        var pts = new List<Point>();
        foreach (var (p, l, z) in Route(from, to)) pts.Add(WorldToScreen(pr, p.X, p.Y, l, z));
        return pts;
    }

    static Point Along(List<Point> pts, double f)
    {
        double total = 0;
        for (int i = 1; i < pts.Count; i++) total += ((Vector)(pts[i] - pts[i - 1])).Length;
        double d = total * Math.Clamp(f, 0, 1);
        for (int i = 1; i < pts.Count; i++)
        {
            double seg = ((Vector)(pts[i] - pts[i - 1])).Length;
            if (d <= seg) return pts[i - 1] + (pts[i] - pts[i - 1]) * (seg < 1e-6 ? 0 : d / seg);
            d -= seg;
        }
        return pts[^1];
    }

    static void Polyline(DrawingContext dc, List<Point> pts, IPen pen)
    {
        if (pts.Count < 2) return;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(pts[0], false);
            for (int i = 1; i < pts.Count; i++) c.LineTo(pts[i]);
            c.EndFigure(false);
        }
        dc.DrawGeometry(null, pen, g);
    }

    static IPen Ants(Color c, double thickness, long now) =>
        new ImmutablePen(c.ToUInt32(), thickness, new ImmutableDashStyle([0.05, 2.4], -(now / 90.0) % 2.45), PenLineCap.Round, PenLineJoin.Round);

    bool RouteVisible(Bed a, Bed b) => _fa[a.Floor.Level] > 0.05 || _fa[b.Floor.Level] > 0.05;

    void DrawRoutes(DrawingContext dc, Proj pr, Simulation sim, long now)
    {
        double w = Math.Clamp(_zoom * 0.22, 2.2, 4.2);
        foreach (var t in sim.Transfers)
        {
            if (t.State is not (TransferState.Reserved or TransferState.InTransit)) continue;
            if (!RouteVisible(t.From, t.To)) continue;
            var pts = RouteScreen(pr, t.From, t.To);
            Polyline(dc, pts, Palette.Pen(Palette.WithAlpha(Colors.White, 0.85), w + 3));
            Polyline(dc, pts, Ants(Palette.Ink, w, now));
            var dest = pts[^1];
            double pulse = 0.5 + 0.5 * Math.Sin(now / 260.0);
            dc.DrawEllipse(null, Palette.Pen(Palette.MarkerOf(BedStatus.Reserved), 2), dest, 7 + pulse * 4, 7 + pulse * 4);
            var token = t.State == TransferState.InTransit ? Along(pts, t.Progress) : pts[0];
            Token(dc, token, t.Patient.Initials, t.State == TransferState.InTransit);
        }
        if (PreviewRoute is { } pv && RouteVisible(pv.From, pv.To))
        {
            var pts = RouteScreen(pr, pv.From, pv.To);
            Polyline(dc, pts, Palette.Pen(Palette.WithAlpha(Colors.White, 0.85), w + 3));
            Polyline(dc, pts, Ants(Color.Parse("#C47E10"), w, now));
            double f = (now % 3200) / 3200.0;
            dc.DrawEllipse(Palette.Brush(Color.Parse("#C47E10")), Palette.Pen(Colors.White, 1.5), Along(pts, f), 4.5, 4.5);
        }
        if (_dragMode == DragMode.Transfer && _dragFrom is { } from)
        {
            if (_dropTarget is { } to)
            {
                var pts = RouteScreen(pr, from, to);
                Polyline(dc, pts, Ants(Color.Parse("#C47E10"), w, now));
            }
            else
            {
                var a = RouteScreen(pr, from, from)[0];
                dc.DrawLine(Ants(Palette.Ink, w, now), a, _pointer);
            }
            Token(dc, _pointer + new Vector(14, -14), from.Patient?.Initials ?? "", true);
        }
    }

    static void Token(DrawingContext dc, Point at, string initials, bool moving)
    {
        dc.DrawEllipse(Palette.Brush(Palette.Ink, 0.18), null, at + new Vector(1.5, 2.5), 11, 11);
        dc.DrawEllipse(Palette.Brush(moving ? Palette.Ink : Palette.Paper), Palette.Pen(moving ? Colors.White : Palette.Ink, 2), at, 11, 11);
        Text.Draw(dc, initials, Palette.FiraSemi, 9.5, moving ? Colors.White : Palette.Ink, at, 0.5, 0.5);
    }

    // ------------------------------------------------------------------ selection

    void DrawSelection(DrawingContext dc, Proj pr, long now)
    {
        if (SelectedBed is not { } bed || _fa[bed.Floor.Level] < 0.3) return;
        int l = bed.Floor.Level;
        var (a, b, c, d) = Geo.Corners(bed.Position, bed.HeadDir, bed.Length + 0.3, bed.Width + 0.6);
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var p in new[] { a, b, c, d })
            foreach (var z in new[] { 0.0, 1.2 })
            {
                var s = WorldToScreen(pr, p.X, p.Y, l, z);
                minX = Math.Min(minX, s.X); maxX = Math.Max(maxX, s.X); minY = Math.Min(minY, s.Y); maxY = Math.Max(maxY, s.Y);
            }
        var r = new Rect(minX - 4, minY - 4, maxX - minX + 8, maxY - minY + 8);
        if (r.Width < 18) r = r.Inflate((18 - r.Width) / 2);
        var pen = Palette.Pen(Palette.Ink, 1.6);
        double k = Math.Min(8, r.Width / 3);
        // Corner ticks, like a drafting selection.
        foreach (var (cx, cy, sx, sy) in new[] { (r.Left, r.Top, 1, 1), (r.Right, r.Top, -1, 1), (r.Left, r.Bottom, 1, -1), (r.Right, r.Bottom, -1, -1) })
        {
            dc.DrawLine(pen, new Point(cx, cy), new Point(cx + sx * k, cy));
            dc.DrawLine(pen, new Point(cx, cy), new Point(cx, cy + sy * k));
        }
        if (!ShowLabels) return;
        // Callout: a leader line up to a tag with the bed code and status.
        var anchor = new Point(r.Center.X, r.Top);
        var tagAt = new Point(anchor.X + 18, anchor.Y - 34);
        dc.DrawLine(Palette.Pen(Palette.Ink, 1), anchor, tagAt + new Vector(0, 10));
        dc.DrawEllipse(Palette.Brush(Palette.Ink), null, anchor, 2.2, 2.2);
        var code = Text.Get(bed.Code, Palette.JostSemi, 12, Palette.Ink);
        var status = Text.Get(StatusText.Of(bed.Status).ToUpperInvariant(), Palette.FiraMedium, 9, Palette.MarkerOf(bed.Status));
        double tw = Math.Max(code.Width, status.Width) + 18;
        var tag = new Rect(tagAt.X, tagAt.Y - 12, tw, 30);
        dc.DrawRectangle(Palette.Brush(Palette.Ink, 0.12), null, tag.Translate(new Vector(2, 2)));
        dc.DrawRectangle(Palette.Brush(Palette.Paper), Palette.Pen(Palette.Ink, 1), tag);
        dc.DrawRectangle(Palette.Brush(Palette.MarkerOf(bed.Status)), null, new Rect(tag.X, tag.Y, 4, tag.Height));
        dc.DrawText(code, new Point(tag.X + 10, tag.Y + 1));
        dc.DrawText(status, new Point(tag.X + 10, tag.Y + 16));
    }

    // ------------------------------------------------------------------ labels

    void DrawLabels(DrawingContext dc, Proj pr, Simulation sim, int focus)
    {
        var h = sim.Hospital;
        var view = new Rect(Bounds.Size);
        if (focus < 0)
        {
            bool roomy = Bounds.Width > 640;
            for (int i = 0; i < 7; i++)
            {
                if (_fa[i] < 0.4) continue;
                var f = h.Floors[i];
                // Anchor at the slab corner furthest left on screen.
                Point best = default; double bx = double.MaxValue;
                foreach (var (x, y) in new[] { (0.0, 0.0), (Hospital.Width, 0.0), (0.0, Hospital.Depth), (Hospital.Width, Hospital.Depth) })
                {
                    var s = WorldToScreen(pr, x, y, i, -0.2);
                    if (s.X < bx) { bx = s.X; best = s; }
                }
                var occ = sim.Occupancy(f.Beds);
                if (roomy && best.X > 120)
                {
                    var num = Text.Get(f.Numeral, Palette.JostLight, 30, Palette.Ink);
                    dc.DrawText(num, new Point(best.X - 14 - num.Width, best.Y - num.Height + 4));
                    Text.Draw(dc, f.Title.ToUpperInvariant(), Palette.FiraMedium, 9, Palette.Ink2, new Point(best.X - 14, best.Y + 6), 1, 0);
                    Text.Draw(dc, $"{occ:P0} occupied", Palette.Fira, 9, Palette.Ink3, new Point(best.X - 14, best.Y + 18), 1, 0);
                    dc.DrawLine(Palette.Pen(Palette.WithAlpha(Palette.Ink, 0.4), 0.8), new Point(best.X - 10, best.Y + 1), new Point(best.X - 2, best.Y + 1));
                }
                else
                {
                    var at = new Point(Math.Max(6, best.X + 4), best.Y - 8);
                    var num = Text.Get(f.Numeral, Palette.JostMedium, 16, Palette.Ink);
                    dc.DrawRectangle(Palette.Brush(Palette.Paper, 0.85), null, new Rect(at.X - 3, at.Y - num.Height + 2, num.Width + 6, num.Height));
                    dc.DrawText(num, new Point(at.X, at.Y - num.Height + 2));
                }
            }
            return;
        }

        var floor = h.Floors[focus];
        // Ward names float above the back wall of each wing.
        foreach (var w in floor.Wards)
        {
            double x0 = w.Rooms.Min(r => r.Bounds.Left), x1 = w.Rooms.Max(r => r.Bounds.Right);
            var p = WorldToScreen(pr, (x0 + x1) / 2, pr.Faces(new Vector(0, -1)) ? Hospital.Depth : 0, focus, PlanView ? 0 : 3.6);
            if (PlanView) p += new Vector(0, -16);
            if (!view.Inflate(-10).Contains(p)) continue;
            var name = Text.Get(w.Name.ToUpperInvariant(), Palette.JostMedium, 12.5, w.Department.Deep);
            var sub = Text.Get($"{w.Department.Name} · {w.Beds.Count} beds{(w.IsClosed ? " · CLOSED" : "")}", Palette.Fira, 9.5, Palette.Ink2);
            double tw = Math.Max(name.Width, sub.Width);
            var box = new Rect(p.X - tw / 2 - 10, p.Y - 30, tw + 20, 32);
            dc.DrawRectangle(Palette.Brush(Palette.Paper, 0.9), Palette.Pen(Palette.WithAlpha(w.Department.Deep, 0.5), 1), box);
            dc.DrawRectangle(Palette.Brush(w.Department.Tint), null, new Rect(box.X, box.Bottom - 3, box.Width, 3));
            dc.DrawText(name, new Point(p.X - name.Width / 2, box.Y + 2));
            dc.DrawText(sub, new Point(p.X - sub.Width / 2, box.Y + 16));
        }

        // Room codes and facility names once rooms are big enough to carry them.
        if (_zoom >= 13 && _fa[focus] > 0.6)
        {
            foreach (var r in floor.Rooms)
            {
                var c = WorldToScreen(pr, r.Center.X, r.North ? r.Bounds.Bottom - 1.6 : r.Bounds.Top + 1.6, focus, 0.05);
                if (!view.Contains(c)) continue;
                if (r.HasBeds)
                {
                    if (_zoom >= 20) Text.Draw(dc, r.Code, Palette.FiraMedium, 9, Palette.Ink2, c, 0.5, 0.5);
                }
                else if (r.Kind is not (RoomKind.LiftCore))
                {
                    var c2 = WorldToScreen(pr, r.Center.X, r.Center.Y, focus, 0.05);
                    Text.Draw(dc, r.Name, Palette.Fira, 9, Palette.Ink3, c2, 0.5, 0.5);
                }
            }
        }

        // Status badges above beds when zoomed in close.
        if (_zoom >= 26 && _fa[focus] > 0.8)
        {
            foreach (var b in floor.Beds)
            {
                var s = WorldToScreen(pr, b.Position.X, b.Position.Y, focus, 1.9);
                if (!view.Contains(s)) continue;
                BedPainter.DrawBadge(dc, s, b.Status, 15);
            }
        }

        if (PlanView) DrawScaleBar(dc);
    }

    void DrawScaleBar(DrawingContext dc)
    {
        double len = 10 * _zoom;
        var o = new Point(Bounds.Width - len - 24, Bounds.Height - 28);
        var pen = Palette.Pen(Palette.Ink, 1.2);
        dc.DrawLine(pen, o, o + new Vector(len, 0));
        for (int i = 0; i <= 2; i++) dc.DrawLine(pen, o + new Vector(len * i / 2, -4), o + new Vector(len * i / 2, 4));
        dc.DrawRectangle(Palette.Brush(Palette.Ink), null, new Rect(o.X, o.Y - 2, len / 2, 2));
        Text.Draw(dc, "0", Palette.Fira, 9, Palette.Ink2, o + new Vector(0, -6), 0.5, 1);
        Text.Draw(dc, "10 m", Palette.Fira, 9, Palette.Ink2, o + new Vector(len, -6), 0.5, 1);
    }

    void DrawCompass(DrawingContext dc, Proj pr)
    {
        var c = new Point(30, Bounds.Height - 34);
        var north = pr.P(0, -1, 0) - pr.P(0, 0, 0);
        double len = Math.Sqrt(north.X * north.X + north.Y * north.Y);
        if (len < 1e-6) return;
        var n = new Vector(north.X / len, north.Y / len);
        var perp = new Vector(-n.Y, n.X);
        dc.DrawEllipse(Palette.Brush(Palette.Paper, 0.9), Palette.Pen(Palette.WithAlpha(Palette.Ink, 0.5), 1), c, 16, 16);
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(c + n * 12, true);
            ctx.LineTo(c + perp * 4.5);
            ctx.LineTo(c - n * 4);
            ctx.LineTo(c - perp * 4.5);
            ctx.EndFigure(true);
        }
        dc.DrawGeometry(Palette.Brush(Palette.Ink), null, g);
        Text.Draw(dc, "N", Palette.JostSemi, 9, Palette.Ink, c + n * 22, 0.5, 0.5);
    }
}
