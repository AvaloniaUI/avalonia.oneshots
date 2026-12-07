using System;
using System.Collections.Generic;
using Avalonia;

namespace ProcessStudio.Model;

/// <summary>
/// Automatic orthogonal pipe routing: an A* search on a 10-unit grid that steers around equipment,
/// prefers few bends and avoids running on top of pipes that are already routed.
/// </summary>
public static class Router
{
    private const int Step = 10;
    private const int Stub = 20;
    private static readonly int[] Dx = { 1, 0, -1, 0 };
    private static readonly int[] Dy = { 0, 1, 0, -1 };

    public static void RouteAll(Flowsheet fs)
    {
        var occupied = new HashSet<long>();
        foreach (var p in fs.Pipes)
        {
            p.Route = Route(fs, p, occupied);
            Mark(p.Route, occupied);
        }
    }

    /// <summary>Routes one new pipe around every pipe already drawn.</summary>
    public static void RouteOne(Flowsheet fs, Pipe pipe)
    {
        var occupied = new HashSet<long>();
        foreach (var p in fs.Pipes)
        {
            if (p != pipe) Mark(p.Route, occupied);
        }
        pipe.Route = Route(fs, pipe, occupied);
    }

    /// <summary>Re-routes only the pipes touching the given nodes, keeping the others as they are.</summary>
    public static void RouteTouching(Flowsheet fs, ICollection<int> nodeIds)
    {
        var occupied = new HashSet<long>();
        foreach (var p in fs.Pipes)
        {
            if (!nodeIds.Contains(p.From) && !nodeIds.Contains(p.To)) Mark(p.Route, occupied);
        }
        foreach (var p in fs.Pipes)
        {
            if (nodeIds.Contains(p.From) || nodeIds.Contains(p.To))
            {
                p.Route = Route(fs, p, occupied);
                Mark(p.Route, occupied);
            }
        }
    }

    public static PortDir Opposite(PortDir d) => d switch
    {
        PortDir.Left => PortDir.Right,
        PortDir.Right => PortDir.Left,
        PortDir.Up => PortDir.Down,
        _ => PortDir.Up,
    };

    public static Vector DirVector(PortDir d) => d switch
    {
        PortDir.Left => new Vector(-1, 0),
        PortDir.Right => new Vector(1, 0),
        PortDir.Up => new Vector(0, -1),
        _ => new Vector(0, 1),
    };

    private static int DirIndex(Vector v) => v.X > 0 ? 0 : v.Y > 0 ? 1 : v.X < 0 ? 2 : 3;

    private static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;

    private static void Mark(List<Point> route, HashSet<long> occupied)
    {
        for (var i = 0; i + 1 < route.Count; i++)
        {
            var a = route[i];
            var b = route[i + 1];
            var steps = (int)Math.Round(Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)) / Step);
            for (var s = 0; s <= steps; s++)
            {
                var t = steps == 0 ? 0 : (double)s / steps;
                var x = (int)Math.Round((a.X + (b.X - a.X) * t) / Step);
                var y = (int)Math.Round((a.Y + (b.Y - a.Y) * t) / Step);
                occupied.Add(Key(x, y));
            }
        }
    }

    public static List<Point> Route(Flowsheet fs, Pipe pipe, HashSet<long>? occupied = null)
    {
        var a = fs.FindNode(pipe.From);
        var b = fs.FindNode(pipe.To);
        var pa = a?.Port(pipe.FromPort);
        var pb = b?.Port(pipe.ToPort);
        if (a == null || b == null || pa == null || pb == null) return new List<Point>();
        return Route(fs, a.PortPoint(pa), pa.Dir, b.PortPoint(pb), pb.Dir, occupied, a.Id, b.Id);
    }

    /// <summary>Routes from a start port to an end port. Both directions point out of their equipment.</summary>
    public static List<Point> Route(Flowsheet fs, Point s, PortDir sDir, Point e, PortDir eDir,
        HashSet<long>? occupied, int fromId = -1, int toId = -1)
    {
        var sv = DirVector(sDir);
        var ev = DirVector(eDir);
        var s1 = s + sv * Stub;
        var e1 = e + ev * Stub;

        var minX = Math.Min(s1.X, e1.X) - 260;
        var minY = Math.Min(s1.Y, e1.Y) - 260;
        var maxX = Math.Max(s1.X, e1.X) + 260;
        var maxY = Math.Max(s1.Y, e1.Y) + 260;
        var ox = (int)Math.Floor(minX / Step);
        var oy = (int)Math.Floor(minY / Step);
        var w = (int)Math.Ceiling(maxX / Step) - ox + 1;
        var h = (int)Math.Ceiling(maxY / Step) - oy + 1;
        if (w <= 2 || h <= 2 || w * h > 200_000) return Fallback(s, s1, e1, e);

        var blocked = new bool[w * h];
        foreach (var n in fs.Nodes)
        {
            var r = n.Bounds.Inflate(9);
            var x0 = Math.Max(0, (int)Math.Ceiling(r.X / Step) - ox);
            var y0 = Math.Max(0, (int)Math.Ceiling(r.Y / Step) - oy);
            var x1 = Math.Min(w - 1, (int)Math.Floor(r.Right / Step) - ox);
            var y1 = Math.Min(h - 1, (int)Math.Floor(r.Bottom / Step) - oy);
            for (var y = y0; y <= y1; y++)
            {
                for (var x = x0; x <= x1; x++) blocked[y * w + x] = true;
            }
        }

        var sx = (int)Math.Round(s1.X / Step) - ox;
        var sy = (int)Math.Round(s1.Y / Step) - oy;
        var ex = (int)Math.Round(e1.X / Step) - ox;
        var ey = (int)Math.Round(e1.Y / Step) - oy;
        if (sx < 0 || sy < 0 || ex < 0 || ey < 0 || sx >= w || ex >= w || sy >= h || ey >= h) return Fallback(s, s1, e1, e);
        blocked[sy * w + sx] = false;
        blocked[ey * w + ex] = false;

        var startDir = DirIndex(sv);
        var goalArrive = DirIndex(-ev);
        var states = w * h * 4;
        var g = new int[states];
        Array.Fill(g, int.MaxValue);
        var parent = new int[states];
        var closed = new bool[states];
        var open = new PriorityQueue<int, int>();
        var st = (sy * w + sx) * 4 + startDir;
        g[st] = 0;
        parent[st] = -1;
        open.Enqueue(st, Heuristic(sx, sy, ex, ey));
        var goal = -1;
        var expansions = 0;
        var sinceGoal = 0;

        while (open.Count > 0 && expansions < 120_000)
        {
            var cur = open.Dequeue();
            if (closed[cur]) continue;
            closed[cur] = true;
            expansions++;
            if (goal >= 0 && ++sinceGoal > 3000) break;
            var cell = cur >> 2;
            var dir = cur & 3;
            var cx = cell % w;
            var cy = cell / w;
            if (cx == ex && cy == ey)
            {
                goal = cur;
                if (dir == goalArrive) break;
                continue;
            }

            for (var nd = 0; nd < 4; nd++)
            {
                if (nd == ((dir + 2) & 3)) continue;
                var nx = cx + Dx[nd];
                var ny = cy + Dy[nd];
                if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                var ncell = ny * w + nx;
                if (blocked[ncell]) continue;
                var cost = 10;
                if (nd != dir) cost += 45;
                if (occupied != null && occupied.Contains(Key(nx + ox, ny + oy))) cost += 28;
                if (nx == ex && ny == ey && nd != goalArrive) cost += 45;
                var ns = ncell * 4 + nd;
                var ng = g[cur] + cost;
                if (ng >= g[ns]) continue;
                g[ns] = ng;
                parent[ns] = cur;
                open.Enqueue(ns, ng + Heuristic(nx, ny, ex, ey));
            }
        }

        if (goal < 0) return Fallback(s, s1, e1, e);

        // Prefer the cheapest arrival at the goal cell among the four directions.
        var best = goal;
        var gcell = goal >> 2;
        for (var d = 0; d < 4; d++)
        {
            var cand = gcell * 4 + d;
            if (g[cand] == int.MaxValue) continue;
            var extra = d == goalArrive ? 0 : 45;
            var bestExtra = (best & 3) == goalArrive ? 0 : 45;
            if (g[cand] + extra < g[best] + bestExtra) best = cand;
        }

        var cells = new List<Point>();
        for (var c = best; c >= 0; c = parent[c])
        {
            var cl = c >> 2;
            cells.Add(new Point(((cl % w) + ox) * Step, ((cl / w) + oy) * Step));
            if (parent[c] == -1) break;
        }
        cells.Reverse();

        var pts = new List<Point> { s };
        pts.AddRange(cells);
        pts.Add(e);
        return Simplify(pts);
    }

    private static int Heuristic(int x, int y, int ex, int ey) => (Math.Abs(x - ex) + Math.Abs(y - ey)) * 10;

    private static List<Point> Fallback(Point s, Point s1, Point e1, Point e)
    {
        var mid = (s1.X + e1.X) / 2;
        mid = Math.Round(mid / Step) * Step;
        return Simplify(new List<Point> { s, s1, new(mid, s1.Y), new(mid, e1.Y), e1, e });
    }

    public static List<Point> Simplify(List<Point> pts)
    {
        var res = new List<Point>();
        foreach (var p in pts)
        {
            if (res.Count > 0 && Math.Abs(res[^1].X - p.X) < 0.01 && Math.Abs(res[^1].Y - p.Y) < 0.01) continue;
            if (res.Count >= 2)
            {
                var a = res[^2];
                var b = res[^1];
                var colX = Math.Abs(a.X - b.X) < 0.01 && Math.Abs(b.X - p.X) < 0.01;
                var colY = Math.Abs(a.Y - b.Y) < 0.01 && Math.Abs(b.Y - p.Y) < 0.01;
                if (colX || colY)
                {
                    res[^1] = p;
                    continue;
                }
            }
            res.Add(p);
        }
        return res;
    }

    public static double Length(List<Point> route)
    {
        double len = 0;
        for (var i = 0; i + 1 < route.Count; i++) len += ((Vector)(route[i + 1] - route[i])).Length;
        return len;
    }

    /// <summary>Point and unit direction at a distance along the route.</summary>
    public static (Point P, Vector Dir) At(List<Point> route, double dist)
    {
        for (var i = 0; i + 1 < route.Count; i++)
        {
            Vector seg = route[i + 1] - route[i];
            var l = seg.Length;
            if (l <= 0) continue;
            if (dist <= l) return (route[i] + seg * (dist / l), seg / l);
            dist -= l;
        }
        if (route.Count >= 2)
        {
            Vector seg = route[^1] - route[^2];
            var l = Math.Max(seg.Length, 0.001);
            return (route[^1], seg / l);
        }
        return (route.Count > 0 ? route[0] : default, new Vector(1, 0));
    }

    public static double DistanceTo(List<Point> route, Point p)
    {
        var best = double.MaxValue;
        for (var i = 0; i + 1 < route.Count; i++)
        {
            var a = route[i];
            var b = route[i + 1];
            Vector ab = b - a;
            var l2 = ab.X * ab.X + ab.Y * ab.Y;
            var t = l2 <= 0 ? 0 : Math.Clamp(((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / l2, 0, 1);
            var q = a + ab * t;
            best = Math.Min(best, ((Vector)(p - q)).Length);
        }
        return best;
    }
}
