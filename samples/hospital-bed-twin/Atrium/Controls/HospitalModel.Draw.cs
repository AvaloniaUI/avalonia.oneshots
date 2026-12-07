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
    readonly Dictionary<int, FloorArt> _art = new();
    readonly Dictionary<Bed, BedArt> _beds = new();
    (double Yaw, double Pitch) _bedKey = (double.NaN, double.NaN);
    List<ArtOp>? _ground;
    (double, double) _groundKey = (double.NaN, double.NaN);

    static readonly (double X, double Y, double R)[] Trees = BuildTrees();

    static (double, double, double)[] BuildTrees()
    {
        var list = new List<(double, double, double)>();
        var rng = new Rng(77);
        for (int i = 0; i < 15; i++) list.Add((3 + i * 5.0 + rng.Range(-1, 1), 30.5 + rng.Range(-0.6, 1.4), rng.Range(1.3, 1.9)));
        for (int i = 0; i < 9; i++) list.Add((9 + i * 7.2 + rng.Range(-1, 1), 39.5 + rng.Range(-1, 1), rng.Range(1.5, 2.1)));
        for (int i = 0; i < 5; i++) list.Add((-8 + rng.Range(-1, 1), 2 + i * 6.0, rng.Range(1.3, 1.8)));
        for (int i = 0; i < 4; i++) list.Add((86 + rng.Range(-1, 1), 4 + i * 7.0, rng.Range(1.3, 1.8)));
        for (int i = 0; i < 6; i++) list.Add((48 + i * 5.5, -9.5 + rng.Range(-0.5, 0.5), rng.Range(1.2, 1.6)));
        return list.ToArray();
    }

    static readonly Color Scrubs1 = Color.Parse("#5C7FBF"), Scrubs2 = Color.Parse("#4FA08A"), Scrubs3 = Color.Parse("#B9617E"), Visitor = Color.Parse("#B08A5A");

    public override void Render(DrawingContext dc)
    {
        var bounds = new Rect(Bounds.Size);
        dc.FillRectangle(Palette.Brush(Palette.Paper), bounds);
        DrawPaperGrid(dc, bounds);
        var sim = Simulation;
        if (sim is null) return;

        long now = Environment.TickCount64;
        // While the camera turns, the angle is quantised so cached geometry is reused between frames.
        double yaw = _cameraMoving ? Math.Round(_yaw * 2) / 2 : _yaw;
        double pitch = _cameraMoving ? Math.Round(_pitch * 2) / 2 : _pitch;
        var pr = new Proj(yaw, pitch);
        if (_bedKey != (yaw, pitch)) { _beds.Clear(); _bedKey = (yaw, pitch); }
        int focus = EffectiveFocus;
        var h = sim.Hospital;

        if (_fa[0] > 0.03) DrawGround(dc, pr, now, sim, near: false);
        for (int i = 0; i < 7; i++)
        {
            if (_fa[i] < 0.02) continue;
            DrawFloor(dc, pr, h.Floors[i], now, focus);
            if (i == 0 && _fa[0] > 0.03) DrawGround(dc, pr, now, sim, near: true);
            if (focus < 0 && i < 6) DrawLiftShaft(dc, pr, i, now);
        }

        DrawRoutes(dc, pr, sim, now);
        DrawSelection(dc, pr, now);
        if (ShowLabels) DrawLabels(dc, pr, sim, focus);
        if (IsInteractive) DrawCompass(dc, pr);
    }

    void DrawPaperGrid(DrawingContext dc, Rect bounds)
    {
        var pen = Palette.Pen(Palette.WithAlpha(Palette.Ink, 0.035), 1);
        const double step = 32;
        for (double x = step; x < bounds.Width; x += step) dc.DrawLine(pen, new Point(x + 0.5, 0), new Point(x + 0.5, bounds.Height));
        for (double y = step; y < bounds.Height; y += step) dc.DrawLine(pen, new Point(0, y + 0.5), new Point(bounds.Width, y + 0.5));
    }

    // ------------------------------------------------------------------ ground

    void DrawGround(DrawingContext dc, Proj pr, long now, Simulation sim, bool near)
    {
        double alpha = Math.Clamp(_fa[0], 0, 1) * (EffectiveFocus > 0 ? 0.6 : 1);
        if (PlanView && EffectiveFocus != 0) return;
        using var op = alpha < 0.999 ? dc.PushOpacity(alpha) : default(DrawingContext.PushedState?);
        const double gz = -0.45;
        using (dc.PushTransform(FloorMatrix(pr, _fz[0])))
        {
            double px = 1 / _zoom;
            if (!near)
            {
                if (_ground is null || _groundKey != (pr.Cos, pr.SinP))
                {
                    _ground = BuildGround(pr, gz);
                    _groundKey = (pr.Cos, pr.SinP);
                }
                foreach (var o in _ground) dc.DrawGeometry(o.Fill, o.PenPx > 0 ? Palette.Pen(o.Pen, o.PenPx * px) : null, o.Geometry);

                // Clouds drift slowly across the site.
                double t = now / 1000.0;
                for (int i = 0; i < 3; i++)
                {
                    double cx = ((t * 0.6 + i * 41) % 130) - 25, cy = -6 + i * 17;
                    var c = pr.P(cx, cy, gz);
                    dc.DrawEllipse(Palette.Brush(Palette.Ink, 0.035), null, c, 9 + i * 2, (9 + i * 2) * Math.Max(0.25, pr.SinP) * 0.7);
                }

                // The building's shadow, cast by the sun at the simulated time of day.
                var sun = SunVector(sim.Now);
                if (sun.Length > 0.01)
                {
                    double height = (EffectiveFocus < 0 ? 6 * Storey + 3 : 4) * 0.55;
                    var s = sun * height;
                    var pts = new List<Point>();
                    foreach (var (x, y) in new[] { (0.0, 0.0), (Hospital.Width, 0.0), (Hospital.Width, Hospital.Depth), (0.0, Hospital.Depth) })
                    { pts.Add(new Point(x, y)); pts.Add(new Point(x + s.X, y + s.Y)); }
                    var hull = Hull(pts);
                    var g = new StreamGeometry();
                    using (var ctx = g.Open()) Geo.Poly(ctx, hull.Select(p => pr.P(p, gz + 0.01)).ToArray());
                    dc.DrawGeometry(Palette.Brush(Palette.Ink, 0.07), null, g);
                }
            }

            // Trees: far ones before the building, near ones after the ground floor.
            double centreDepth = pr.Depth(Hospital.Width / 2, Hospital.Depth / 2);
            foreach (var (x, y, r) in Trees.OrderBy(tr => pr.Depth(tr.X, tr.Y)))
            {
                bool isNear = pr.Depth(x, y) > centreDepth;
                if (isNear != near) continue;
                var baseP = pr.P(x, y, gz);
                var top = pr.P(x, y, gz + 2.0 + r * 0.6);
                double sway = Math.Sin(now / 1500.0 + x) * 0.06;
                dc.DrawEllipse(Palette.Brush(Palette.TreeDeep, 0.35), null, baseP + new Vector(r * 0.4, 0), r, r * Math.Max(0.2, pr.SinP));
                if (pr.CosP > 0.05) dc.DrawLine(Palette.Pen(Color.Parse("#9A7B5C"), Math.Max(0.22, 1.2 * px)), baseP, top);
                var crown = top + new Vector(sway, 0);
                dc.DrawEllipse(Palette.Brush(Palette.TreeDeep), Palette.Pen(Palette.WithAlpha(Palette.Ink, 0.35), 0.6 * px), crown, r, r);
                dc.DrawEllipse(Palette.Brush(Palette.Tree), null, crown + new Vector(-r * 0.22, -r * 0.25), r * 0.66, r * 0.62);
            }
        }
    }

    static Vector SunVector(DateTime t)
    {
        double hour = t.Hour + t.Minute / 60.0;
        if (hour < 6.5 || hour > 18.5) return new Vector(0.3, 0.15); // street lights: a faint short shadow
        double a = (hour - 6.5) / 12 * Math.PI; // east to west
        return new Vector(-Math.Cos(a), 0.55 + 0.3 * Math.Sin(a)) * (1.4 - Math.Sin(a));
    }

    static List<Point> Hull(List<Point> pts)
    {
        pts = pts.OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        static double Cross(Point o, Point a, Point b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        var lower = new List<Point>();
        foreach (var p in pts) { while (lower.Count >= 2 && Cross(lower[^2], lower[^1], p) <= 0) lower.RemoveAt(lower.Count - 1); lower.Add(p); }
        var upper = new List<Point>();
        for (int i = pts.Count - 1; i >= 0; i--) { var p = pts[i]; while (upper.Count >= 2 && Cross(upper[^2], upper[^1], p) <= 0) upper.RemoveAt(upper.Count - 1); upper.Add(p); }
        lower.RemoveAt(lower.Count - 1); upper.RemoveAt(upper.Count - 1);
        lower.AddRange(upper);
        return lower;
    }

    static List<ArtOp> BuildGround(Proj pr, double z)
    {
        var b = new Batch();
        var none = Colors.Transparent;
        var edge = Palette.WithAlpha(Palette.Ink, 0.25);
        Geo.Top(b.Ctx(Palette.Lawn, edge, 0.8), pr, new Rect(-16, -16, 108, 64), z);
        // North forecourt and drop-off road (the main entrance is on the north side by reception).
        Geo.Top(b.Ctx(Color.Parse("#E4DED0"), edge, 0.6), pr, new Rect(-16, -14.5, 108, 6.5), z + 0.005);
        Geo.Top(b.Ctx(Palette.Path, edge, 0.6), pr, new Rect(-2, -8, 80, 6.6), z + 0.01);
        var dash = b.Ctx(none, Palette.WithAlpha(Color.Parse("#FFFFFF"), 0.9), 1.2);
        for (double x = -14; x < 90; x += 4) Geo.Line(dash, pr.P(x, -11.25, z + 0.01), pr.P(x + 2, -11.25, z + 0.01));
        // Entrance canopy outline and crossing.
        var zebra = b.Ctx(Color.Parse("#FBF8EF"), none, 0);
        for (double x = 6; x < 13; x += 1.2) Geo.Top(zebra, pr, new Rect(x, -14.3, 0.6, 6.2), z + 0.012);
        // South garden: a looping path, a pond and benches.
        Geo.Top(b.Ctx(Palette.Path, edge, 0.6), pr, new Rect(-2, 27.4, 80, 1.8), z + 0.01);
        Geo.Top(b.Ctx(Palette.Path, edge, 0.6), pr, new Rect(36.5, 27.4, 3, 9.5), z + 0.01);
        Geo.Top(b.Ctx(Palette.Path, edge, 0.6), pr, new Rect(4, 35.5, 70, 1.6), z + 0.01);
        var pond = new List<Point>();
        for (int i = 0; i < 24; i++) { double a = i / 24.0 * Math.PI * 2; pond.Add(pr.P(24 + Math.Cos(a) * 5, 32.3 + Math.Sin(a) * 1.9, z + 0.012)); }
        Geo.Poly(b.Ctx(Palette.WithAlpha(Palette.Glass, 0.9), Palette.WithAlpha(Palette.Ink, 0.3), 0.6), pond.ToArray());
        // East car park bays.
        Geo.Top(b.Ctx(Color.Parse("#E4DED0"), edge, 0.6), pr, new Rect(79, -6, 12, 34), z + 0.005);
        var bay = b.Ctx(none, Palette.WithAlpha(Colors.White, 0.95), 0.9);
        for (double y = -5; y < 27; y += 2.6) { Geo.Line(bay, pr.P(79.5, y, z + 0.01), pr.P(84, y, z + 0.01)); Geo.Line(bay, pr.P(86, y, z + 0.01), pr.P(90.5, y, z + 0.01)); }
        // West ambulance bay.
        Geo.Top(b.Ctx(Color.Parse("#E4DED0"), edge, 0.6), pr, new Rect(-15, 4, 12, 18), z + 0.005);
        var amb = b.Ctx(none, Palette.WithAlpha(Color.Parse("#D8901A"), 0.7), 1.1);
        Geo.Line(amb, pr.P(-14, 8, z + 0.01), pr.P(-4, 8, z + 0.01));
        Geo.Line(amb, pr.P(-14, 18, z + 0.01), pr.P(-4, 18, z + 0.01));
        var ops = new List<ArtOp>();
        b.Close(ops);
        return ops;
    }

    // ------------------------------------------------------------------ floors

    FloorArt Art(Floor f, Proj pr, double yaw, double pitch, bool detailed)
    {
        if (_art.TryGetValue(f.Level, out var a) && a.Yaw == yaw && a.Pitch == pitch && a.Detailed == detailed) return a;
        // Keep the detailed art for the other mode around: switching back and forth is common.
        a = FloorArt.Build(f, pr, yaw, pitch, detailed);
        _art[f.Level] = a;
        return a;
    }

    BedArt BedArtOf(Bed b, Proj pr)
    {
        if (!_beds.TryGetValue(b, out var a)) _beds[b] = a = BedArt.Build(b, pr);
        return a;
    }

    Rect FloorScreenBounds(Proj pr, int level)
    {
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var z in new[] { -0.5, 3.0 })
            foreach (var (x, y) in new[] { (0.0, 0.0), (Hospital.Width, 0.0), (0.0, Hospital.Depth), (Hospital.Width, Hospital.Depth) })
            {
                var p = WorldToScreen(pr, x, y, level, z);
                minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X); minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y);
            }
        return new Rect(minX, minY, maxX - minX, maxY - minY);
    }

    void DrawFloor(DrawingContext dc, Proj pr, Floor floor, long now, int focus)
    {
        int i = floor.Level;
        var sb = FloorScreenBounds(pr, i);
        if (!sb.Intersects(new Rect(Bounds.Size).Inflate(20))) return;
        double alpha = Math.Clamp(_fa[i], 0, 1);
        bool isFocus = focus == i;
        // Level of detail: rooms with furniture and interleaved beds only for floors that are large on screen.
        bool detailed = !(_cameraMoving && _dragMode == DragMode.Rotate) && alpha > 0.5 && (isFocus ? _zoom >= 7 : focus < 0 && _zoom >= 13);
        int bedDetail = !detailed ? 0 : _zoom >= 15 ? 2 : 1;
        double px = 1 / _zoom;
        long t = now;

        using var op = alpha < 0.999 ? dc.PushOpacity(alpha) : default(DrawingContext.PushedState?);
        using var tr = dc.PushTransform(FloorMatrix(pr, _fz[i]));
        var art = Art(floor, pr, _bedKey.Yaw, _bedKey.Pitch, detailed);
        foreach (var o in art.Base) Draw(dc, o, px);

        var dept = HighlightDepartment;
        var view = new Rect(Bounds.Size).Inflate(30);
        if (detailed)
        {
            var bedsByRoom = new Dictionary<Room, List<BedArt>>();
            foreach (var ra in art.Rooms)
            {
                foreach (var o in ra.Under) Draw(dc, o, px);
                if (dept is not null && ra.Room.Department == dept) RoomTint(dc, pr, ra.Room, Palette.WithAlpha(dept.Deep, 0.2));
                if (ra.Room.HasBeds)
                {
                    foreach (var b in ra.Room.Beds.OrderBy(b => pr.Depth(b.Position.X, b.Position.Y)))
                    {
                        var ba = BedArtOf(b, pr);
                        if (!view.Contains(ToScreenAt(ba.Center, i, pr))) continue;
                        BedPainter.Draw(dc, ba, _zoom, bedDetail, t, pr.CosP, false);
                    }
                }
                foreach (var o in ra.Over) Draw(dc, o, px);
                if (dept is not null && ra.Room.Department != dept) RoomTint(dc, pr, ra.Room, Palette.WithAlpha(Palette.Paper, 0.45));
            }
        }
        else
        {
            foreach (var o in art.Flat) Draw(dc, o, px);
            if (dept is not null)
                foreach (var r in floor.Rooms)
                    RoomTint(dc, pr, r, r.Department == dept ? Palette.WithAlpha(dept.Deep, 0.28) : Palette.WithAlpha(Palette.Paper, 0.5));
            DrawBedsBatched(dc, pr, floor, t);
        }

        // Highlighted beds: a pulsing halo on the floor around each.
        if (HighlightBeds is { Count: > 0 } hb)
        {
            double pulse = 0.5 + 0.5 * Math.Sin(t / 300.0);
            var pen = Palette.Pen(Palette.WithAlpha(Palette.MarkerOf(BedStatus.Available), 0.5 + 0.5 * pulse), 2.2 * px);
            foreach (var b in floor.Beds)
                if (hb.Contains(b)) Ring(dc, pr, b.Position, b.Length / 2 + 0.35 + pulse * 0.25, 0.05, pen);
        }
        if (_dropTarget is { } dt && dt.Floor == floor)
            Ring(dc, pr, dt.Position, dt.Length / 2 + 0.6, 0.06, Palette.Pen(Palette.MarkerOf(BedStatus.Reserved), 3 * px));
        if (_hoverBed is { } hv && hv.Floor == floor && IsInteractive)
        {
            var ba = BedArtOf(hv, pr);
            dc.DrawGeometry(null, Palette.Pen(Palette.Ink, 1.6 * px), ba.Mattress);
        }
        if (SelectedRoom is { } sr && sr.Floor == floor)
        {
            var g = new StreamGeometry();
            using (var c = g.Open()) Geo.Top(c, pr, sr.Bounds.Deflate(0.05), 0.04);
            dc.DrawGeometry(null, Palette.Pen(Palette.Ink, 2.0 * px, 3), g);
        }

        if (_zoom >= 6 && alpha > 0.5) DrawWalkers(dc, pr, floor, t, px);
    }

    Point ToScreenAt(Point unitAtFloor, int level, Proj pr) => ToScreen(new Point(unitAtFloor.X, unitAtFloor.Y - _fz[level] * pr.CosP));

    static void Draw(DrawingContext dc, in ArtOp o, double px) =>
        dc.DrawGeometry(o.Fill, o.PenPx > 0 && o.Pen.A > 0 ? Palette.Pen(o.Pen, o.PenPx * px) : null, o.Geometry);

    static void RoomTint(DrawingContext dc, Proj pr, Room r, Color c)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open()) Geo.Top(ctx, pr, r.Bounds, 0.03);
        dc.DrawGeometry(Palette.Brush(c), null, g);
    }

    static void Ring(DrawingContext dc, Proj pr, Point c, double r, double z, IPen pen)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            for (int k = 0; k <= 28; k++)
            {
                double a = k / 28.0 * Math.PI * 2;
                var p = pr.P(c.X + Math.Cos(a) * r, c.Y + Math.Sin(a) * r, z);
                if (k == 0) ctx.BeginFigure(p, false); else ctx.LineTo(p);
            }
            ctx.EndFigure(true);
        }
        dc.DrawGeometry(null, pen, g);
    }

    /// <summary>Distant floors: each bed is one bedding-coloured tile, merged per status, plus a marker dot.</summary>
    void DrawBedsBatched(DrawingContext dc, Proj pr, Floor floor, long now)
    {
        var groups = new StreamGeometry[6];
        var ctxs = new StreamGeometryContext?[6];
        double px = 1 / _zoom;
        var outline = Palette.Pen(Palette.WithAlpha(Palette.Ink, 0.55), 0.6 * px);
        foreach (var b in floor.Beds)
        {
            double t = BedPainter.ChangeProgress(b, now);
            var (a, bb, c, d) = Geo.Corners(b.Position, b.HeadDir, b.Length - 0.1, b.Width - 0.08);
            const double z = 0.5;
            if (t < 1)
            {
                var g = new StreamGeometry();
                using (var ctx = g.Open()) Geo.Poly(ctx, pr.P(a, z), pr.P(bb, z), pr.P(c, z), pr.P(d, z));
                dc.DrawGeometry(Palette.Brush(BedPainter.Bedding(b, t)), Palette.Pen(Palette.MarkerOf(b.Status), 1.6 * px), g);
                continue;
            }
            int s = (int)b.Status;
            if (ctxs[s] is null) { groups[s] = new StreamGeometry(); ctxs[s] = groups[s].Open(); }
            Geo.Poly(ctxs[s]!, pr.P(a, z), pr.P(bb, z), pr.P(c, z), pr.P(d, z));
        }
        for (int s = 0; s < 6; s++)
        {
            if (ctxs[s] is null) continue;
            ctxs[s]!.Dispose();
            var st = (BedStatus)s;
            var fill = st == BedStatus.Available ? Color.Parse("#FFFFFF") : Palette.BeddingOf(st);
            dc.DrawGeometry(Palette.Brush(fill), outline, groups[s]);
        }
        if (_zoom >= 3.5)
        {
            double r = Math.Max(0.16, 1.5 * px);
            foreach (var b in floor.Beds)
            {
                var m = b.Position + b.HeadDir * (b.Length / 2 - 0.15) + new Vector(-b.HeadDir.Y, b.HeadDir.X) * (b.Width / 2 + 0.2);
                dc.DrawEllipse(Palette.Brush(Palette.MarkerOf(b.Status)), null, pr.P(m, 0.9), r, r);
            }
        }
    }

    /// <summary>Staff and visitors walking the corridor: positions depend only on time, so every view agrees.</summary>
    void DrawWalkers(DrawingContext dc, Proj pr, Floor floor, long now, double px)
    {
        double t = now / 1000.0;
        int n = 5;
        for (int k = 0; k < n; k++)
        {
            int seed = floor.Level * 17 + k * 5;
            double speed = 0.9 + (seed % 7) * 0.12;
            double span = 68;
            double pos = (t * speed + seed * 9.3) % (span * 2);
            bool back = pos > span;
            double x = 4 + (back ? span * 2 - pos : pos);
            if (x > Hospital.CoreLeft - 0.3 && x < Hospital.CoreRight + 0.3 && k % 2 == 0) x = Hospital.CoreLeft - 0.3; // pause at the lifts
            double y = back ? 12.2 : 13.8;
            var col = (seed % 4) switch { 0 => Scrubs1, 1 => Scrubs2, 2 => Scrubs3, _ => Visitor };
            double bob = Math.Abs(Math.Sin(t * 6 + seed)) * 0.06;
            var feet = pr.P(x, y, 0.05);
            var body = pr.P(x, y, 1.15 + bob);
            var head = pr.P(x, y, 1.62 + bob);
            dc.DrawEllipse(Palette.Brush(Palette.Ink, 0.12), null, feet, 0.32, 0.32 * Math.Max(0.3, pr.SinP));
            dc.DrawLine(Palette.Pen(col, Math.Max(0.38, 2.4 * px)), feet, body);
            dc.DrawEllipse(Palette.Brush(Color.Parse("#E7C3A2")), Palette.Pen(Palette.WithAlpha(Palette.Ink, 0.5), 0.5 * px), head, 0.17, 0.17);
        }
    }

    // ------------------------------------------------------------------ lifts

    internal static double LiftLevel(int lift, double t)
    {
        double tau = t / 6.5 + lift * 2.37;
        long k = (long)Math.Floor(tau);
        double frac = tau - k;
        int a = (int)((Stable.Hash($"lift{lift}:{k}") & 0x7fffffff) % 7);
        int b = (int)((Stable.Hash($"lift{lift}:{k + 1}") & 0x7fffffff) % 7);
        if (frac < 0.55) return a;
        double s = (frac - 0.55) / 0.45;
        s = s * s * (3 - 2 * s);
        return a + (b - a) * s;
    }

    static readonly Rect[] LiftBoxes = [new Rect(35.4, 0.5, 2.4, 2.6), new Rect(38.2, 0.5, 2.4, 2.6)];

    void DrawLiftShaft(DrawingContext dc, Proj pr, int i, long now)
    {
        double a = Math.Min(_fa[i], _fa[i + 1]);
        if (a < 0.3 || pr.CosP < 0.05) return;
        double px = 1 / _zoom;
        var pen = Palette.Pen(Palette.WithAlpha(Palette.Ink, 0.28 * a), 0.8 * px);
        using var tr = dc.PushTransform(FloorMatrix(pr, 0));
        double z0 = _fz[i] + 2.4, z1 = _fz[i + 1] - 0.42;
        foreach (var box in LiftBoxes)
        {
            foreach (var (x, y) in new[] { (box.Left, box.Top), (box.Right, box.Top), (box.Left, box.Bottom), (box.Right, box.Bottom) })
                dc.DrawLine(pen, pr.P(x, y, z0), pr.P(x, y, z1));
        }
        double t = now / 1000.0;
        for (int l = 0; l < 2; l++)
        {
            double lv = LiftLevel(l, t);
            if (lv < i || lv >= i + 1 || lv - i < 0.02) continue;
            double z = _fz[i] + (_fz[i + 1] - _fz[i]) * (lv - i);
            var box = LiftBoxes[l].Deflate(0.15);
            var b = new Batch();
            b.Box(pr, box, z, z + 2.3, Palette.Butter, Palette.ButterDeep, Palette.Shade(Palette.Butter, 0.93), Palette.WithAlpha(Palette.Ink, 0.7), 0.8);
            var ops = new List<ArtOp>();
            b.Close(ops);
            foreach (var o in ops) Draw(dc, o, px);
        }
    }
}
