using System;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using AtcSimulator.Simulation;
using AtcSimulator.ViewModels;

namespace AtcSimulator.Controls;

/// <summary>
/// Surface movement picture for the fictional hub airport: runways, taxiways, stands, vehicles and
/// aircraft, in metres. Shares pan and zoom behaviour with the en-route radar.
/// </summary>
public sealed class SurfaceControl : MapControlBase
{
    private static readonly Color Ground = Color.Parse("#1B2320");
    private static readonly Color Pavement = Color.Parse("#39424A");
    private static readonly Color RunwayCol = Color.Parse("#4A545D");

    public MainViewModel? Vm { get; set; }

    private int _hoverId = -1, _selectedId = -1;
    private double _selAt;

    public SurfaceControl()
    {
        HomeX = -150;
        HomeY = -40;
        HomeSpan = 5200;
        MinScale = 0.05;
        MaxScale = 5;
        BoundX = 3200;
        BoundY = 1700;
        Scale = TargetScale = 0.15;
        Cursor = CrossCursor;
    }

    private GroundAircraft? Hit(Point p)
    {
        var vm = Vm;
        if (vm == null) return null;
        GroundAircraft? best = null;
        var bestD = 16.0 * 16.0;
        foreach (var a in vm.Surface.Aircraft)
        {
            var s = ToScreen(a.Pos);
            var d = (s.X - p.X) * (s.X - p.X) + (s.Y - p.Y) * (s.Y - p.Y);
            if (d < bestD) { bestD = d; best = a; }
        }
        return best;
    }

    protected override void OnClick(Point p)
    {
        _selectedId = Hit(p)?.Id ?? -1;
        _selAt = Wall;
    }

    protected override void OnHover(Point p)
    {
        _hoverId = Hit(p)?.Id ?? -1;
        Cursor = _hoverId >= 0 ? HandCursor : CrossCursor;
    }

    private void Strip(DrawingContext ctx, Vec2 a, Vec2 b, double widthM, Color c, double alpha)
    {
        ctx.DrawLine(new Pen(B(c, alpha), Math.Max(1.5, widthM * Scale), lineCap: PenLineCap.Square), ToScreen(a), ToScreen(b));
    }

    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(B(Ground), new Rect(0, 0, W, H));
        var vm = Vm;
        if (vm == null || W < 4 || H < 4) return;
        var sim = vm.Surface;
        var bright = vm.Brightness;

        // Apron and pier.
        var a0 = ToScreen(new Vec2(-1060, 170));
        var a1 = ToScreen(new Vec2(1160, -270));
        ctx.FillRectangle(B(Pavement, 0.55 * bright), new Rect(a0, a1));
        ctx.DrawRectangle(null, P(Slate, 0.5 * bright, 1), new Rect(a0, a1));
        var p0 = ToScreen(new Vec2(-960, 4));
        var p1 = ToScreen(new Vec2(1040, -104));
        ctx.FillRectangle(B(GeoBlue, 0.2 * bright), new Rect(p0, p1));
        ctx.DrawRectangle(null, P(GeoBlue, 0.75 * bright, 1), new Rect(p0, p1));
        if (Scale > 0.12)
            DrawTextAt(ctx, "PIER A · TERMINAL", Cond, 11, GeoBlue, ToScreen(new Vec2(40, -50)), 0.9 * bright, 0.5, 0.5);

        // Taxiways, then runways on top.
        foreach (var t in sim.Taxiways) Strip(ctx, t.A, t.B, 23, Pavement, 0.9 * bright);
        Strip(ctx, new Vec2(-1700, 380), new Vec2(-1992, 380), 23, Pavement, 0.9 * bright);
        foreach (var t in sim.Taxiways)
            ctx.DrawLine(P(Mint, 0.38 * bright, 1), ToScreen(t.A), ToScreen(t.B));

        foreach (var r in sim.Runways)
        {
            Strip(ctx, r.A, r.B, 46, RunwayCol, bright);
            ctx.DrawLine(P(Ivory, 0.55 * bright, 1, DashLong), ToScreen(r.A), ToScreen(r.B));
            var dir = r.B - r.A;
            var u = dir * (1 / dir.Length);
            DrawTextAt(ctx, r.Low, MonoMedium, 11, Ivory, ToScreen(r.A - u * 110), 0.9 * bright, 0.5, 0.5);
            DrawTextAt(ctx, r.High, MonoMedium, 11, Ivory, ToScreen(r.B + u * 110), 0.9 * bright, 0.5, 0.5);
            // Threshold bars.
            var n = new Vec2(-u.Y, u.X) * 23;
            ctx.DrawLine(P(Ivory, 0.8 * bright, 1.5), ToScreen(r.A + u * 40 + n), ToScreen(r.A + u * 40 - n));
            ctx.DrawLine(P(Ivory, 0.8 * bright, 1.5), ToScreen(r.B - u * 40 + n), ToScreen(r.B - u * 40 - n));
        }

        // Holding point for the departure runway.
        ctx.DrawLine(P(Ivory, 0.85 * bright, 1.5, DashFine), ToScreen(new Vec2(1960, -640)), ToScreen(new Vec2(2040, -640)));

        if (Scale > 0.1)
        {
            foreach (var (name, pos) in new[]
                     {
                         ("A", new Vec2(450, 410)), ("B", new Vec2(850, -450)), ("C", new Vec2(-1140, -350)), ("D", new Vec2(1240, -350)),
                         ("T", new Vec2(-1000, 150)), ("U", new Vec2(-1000, -250)), ("A", new Vec2(-1400, 410)), ("B", new Vec2(-950, -450)),
                     })
                DrawTextAt(ctx, name, MonoMedium, 10, Mint, ToScreen(pos), 0.6 * bright, 0.5, 0.5);
        }

        // Service road.
        for (var i = 1; i < sim.ServiceLoop.Count; i++)
            ctx.DrawLine(P(Slate, 0.45 * bright, 1, DashFine), ToScreen(sim.ServiceLoop[i - 1]), ToScreen(sim.ServiceLoop[i]));

        // Stands.
        foreach (var s in sim.Stands)
        {
            var sp = ToScreen(s.Pos);
            var lane = ToScreen(s.Lane.Pos);
            ctx.DrawLine(P(Mint, 0.22 * bright, 1), sp, lane);
            var half = 26 * Scale;
            ctx.DrawLine(P(Ivory, 0.5 * bright, 1), new Point(sp.X - half, sp.Y), new Point(sp.X + half, sp.Y));
            if (Scale > 0.16)
                DrawTextAt(ctx, s.Name, Mono, 9, Ivory, new Point(sp.X, sp.Y + (s.North ? 11 : -11)), 0.6 * bright, 0.5, 0.5);
        }

        // Vehicles.
        foreach (var v in sim.Vehicles)
        {
            var p = ToScreen(v.Pos);
            if (p.X < -20 || p.Y < -20 || p.X > W + 20 || p.Y > H + 20) continue;
            ctx.FillRectangle(B(GeoBlue), new Rect(p.X - 2, p.Y - 2, 4, 4));
            if (Scale > 0.45) DrawTextAt(ctx, v.Name, Mono, 8.5, GeoBlue, new Point(p.X + 5, p.Y - 5), 0.9);
        }

        // Aircraft.
        GroundAircraft? selected = null;
        foreach (var a in sim.Aircraft)
        {
            var p = ToScreen(a.Pos);
            if (p.X < -60 || p.Y < -60 || p.X > W + 60 || p.Y > H + 60) continue;
            var isSel = a.Id == _selectedId;
            if (isSel) selected = a;
            var moving = a.State != GroundState.Parked;
            var col = Mint;
            var alpha = moving ? 1.0 : 0.72;

            var f = Vec2.FromBearing(a.Hdg);
            var fx = new Vector(f.X, -f.Y);
            var wx = new Vector(-fx.Y, fx.X);
            var len = Math.Max(8, a.SpanM * 1.05 * Scale * 0.5);
            var span = Math.Max(6, a.SpanM * Scale * 0.5);
            var pen = P(col, alpha, isSel ? 1.8 : 1.3);
            ctx.DrawLine(pen, p - fx * len, p + fx * len);
            ctx.DrawLine(pen, p - wx * span - fx * (len * 0.25), p + fx * (len * 0.1));
            ctx.DrawLine(pen, p + wx * span - fx * (len * 0.25), p + fx * (len * 0.1));
            ctx.DrawLine(pen, p - fx * len - wx * (span * 0.38), p - fx * len + wx * (span * 0.38));

            if (isSel)
            {
                var e = Math.Min(1, (Wall - _selAt) / 0.28);
                var r = 15 + (1 - e) * 14;
                ctx.DrawRectangle(null, P(Ivory, 0.9, 1.2), new Rect(p.X - r, p.Y - r, r * 2, r * 2));
            }

            if (moving || isSel || a.Id == _hoverId || Scale > 0.3)
            {
                var lp = new Point(p.X + 14, p.Y - 20);
                ctx.DrawLine(P(Mint, 0.4, 1), new Point(p.X + 5, p.Y - 5), new Point(lp.X, lp.Y + 9));
                DrawTextAt(ctx, a.Callsign, MonoMedium, 10.5, Ivory, lp, moving || isSel ? 1 : 0.7);
                if (moving || isSel)
                    DrawTextAt(ctx, $"{a.TypeCode} {a.Speed * 1.944:00}", Mono, 9.5, Ivory, new Point(lp.X, lp.Y + 11), 0.75);
            }
        }

        // Header and selected aircraft read-out.
        DrawTextAt(ctx, "QVAL VALMERE INTL · SURFACE MOVEMENT", MonoMedium, 11, Ivory, new Point(12, 46), 0.9);
        var active = 0;
        foreach (var a in sim.Aircraft)
            if (a.State != GroundState.Parked) active++;
        DrawTextAt(ctx, $"MOVING {active:00} · ON STAND {sim.Aircraft.Count - active:00} · VEHICLES {sim.Vehicles.Count:00} · ARR 27R · DEP 27L", Mono, 9.5, Ivory,
            new Point(12, 61), 0.6);

        if (selected != null)
        {
            var lines = new[]
            {
                selected.Callsign,
                $"TYPE   {selected.TypeCode}",
                $"STATE  {selected.StateText}",
                $"STAND  {selected.Stand?.Name ?? "-"}",
                $"SPEED  {selected.Speed * 1.944:0} KT",
            };
            var box = new Rect(12, 80, 168, lines.Length * 13 + 10);
            ctx.FillRectangle(B(Ground, 0.92), box);
            ctx.DrawRectangle(null, P(Slate, 0.8, 1), box);
            for (var i = 0; i < lines.Length; i++)
                DrawTextAt(ctx, lines[i], i == 0 ? MonoMedium : Mono, i == 0 ? 11 : 10, Ivory, new Point(box.X + 7, box.Y + 5 + i * 13), i == 0 ? 1 : 0.8);
        }

        // Scale bar, north marker and the standing notice.
        double[] nice = { 20, 50, 100, 200, 500, 1000, 2000 };
        var lenM = nice[0];
        foreach (var n in nice)
            if (n * Scale <= 150) lenM = n;
        var px = lenM * Scale;
        var x0 = 14.0;
        var y0 = H - 16;
        var sp2 = P(Ivory, 0.8, 1);
        ctx.DrawLine(sp2, new Point(x0, y0), new Point(x0 + px, y0));
        ctx.DrawLine(sp2, new Point(x0, y0 - 5), new Point(x0, y0));
        ctx.DrawLine(sp2, new Point(x0 + px, y0 - 5), new Point(x0 + px, y0));
        DrawTextAt(ctx, lenM >= 1000 ? $"{lenM / 1000:0} KM" : $"{lenM:0} M", Mono, 9.5, Ivory, new Point(x0 + px + 6, y0 - 11), 0.85);

        var np = new Point(W - 20, H - 36);
        ctx.DrawLine(sp2, new Point(np.X, np.Y + 9), new Point(np.X, np.Y - 9));
        ctx.DrawLine(sp2, new Point(np.X, np.Y - 9), new Point(np.X - 4, np.Y - 3));
        ctx.DrawLine(sp2, new Point(np.X, np.Y - 9), new Point(np.X + 4, np.Y - 3));
        DrawTextAt(ctx, "N", Mono, 9.5, Ivory, new Point(np.X, np.Y - 11), 0.85, 0.5, 1);

        var note = W > 620 ? "ILLUSTRATIVE SIMULATION · FICTIONAL AIRPORT · NOT FOR OPERATIONAL USE" : "SIMULATION · NOT FOR OPERATIONAL USE";
        DrawTextAt(ctx, note, Mono, 9, Ivory, new Point(W / 2, H - 38), 0.42, 0.5, 0);
    }
}
