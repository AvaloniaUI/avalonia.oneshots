using System;
using System.Collections.Generic;

namespace AtcSimulator.Simulation;

public sealed class WeatherCell
{
    public double X0, Y0, Vx, Vy, Radius, Peak, Phase, Period, S1, S2, S3;
    public bool Storm;
    public int TopFl;
}

/// <summary>
/// Synthetic weather. Everything is a closed-form function of simulation time, so any past or
/// future moment can be evaluated directly — that is what the weather timeline and playback rely on.
/// </summary>
public sealed class WeatherModel
{
    private const double WrapX = 380, WrapY = 340;

    public List<WeatherCell> Cells { get; } = new();
    public double WindFrom { get; private set; } = 270;
    public double WindKt { get; private set; } = 20;

    public void Configure(double windFrom, double windKt, int rainCells, int stormCells, bool front, Random rng)
    {
        Cells.Clear();
        WindFrom = windFrom;
        WindKt = windKt;
        var drift = Vec2.FromBearing(windFrom + 180);

        if (front)
        {
            // A squall line: overlapping cells strung out across the flow, moving together.
            var across = Vec2.FromBearing(windFrom + 90);
            var start = new Vec2(-150, 30);
            var speed = 52 + rng.NextDouble() * 10;
            for (var i = 0; i < rainCells; i++)
            {
                var t = i - rainCells / 2.0;
                var p = start + across * (t * 34) + drift * (rng.NextDouble() * 24 - 12);
                Cells.Add(Make(p, drift * speed, 26 + rng.NextDouble() * 16, 0.55 + rng.NextDouble() * 0.3, false, rng));
            }
            for (var i = 0; i < stormCells; i++)
            {
                var t = (i + 0.5) / stormCells * rainCells - rainCells / 2.0;
                var p = start + across * (t * 34) + drift * (rng.NextDouble() * 16 - 4);
                Cells.Add(Make(p, drift * speed, 15 + rng.NextDouble() * 8, 0.86 + rng.NextDouble() * 0.14, true, rng));
            }
            return;
        }

        for (var i = 0; i < rainCells; i++)
        {
            var p = new Vec2(rng.NextDouble() * 560 - 280, rng.NextDouble() * 480 - 240);
            var v = Vec2.FromBearing(windFrom + 180 + rng.NextDouble() * 30 - 15, 38 + rng.NextDouble() * 22);
            Cells.Add(Make(p, v, 22 + rng.NextDouble() * 22, 0.35 + rng.NextDouble() * 0.35, false, rng));
        }
        for (var i = 0; i < stormCells; i++)
        {
            var p = new Vec2(rng.NextDouble() * 500 - 250, rng.NextDouble() * 420 - 210);
            var v = Vec2.FromBearing(windFrom + 180 + rng.NextDouble() * 20 - 10, 44 + rng.NextDouble() * 18);
            Cells.Add(Make(p, v, 14 + rng.NextDouble() * 8, 0.85 + rng.NextDouble() * 0.15, true, rng));
        }
    }

    private static WeatherCell Make(Vec2 p, Vec2 v, double radius, double peak, bool storm, Random rng) => new()
    {
        X0 = p.X, Y0 = p.Y, Vx = v.X, Vy = v.Y, Radius = radius, Peak = peak, Storm = storm,
        Phase = rng.NextDouble() * Math.PI * 2, Period = 2400 + rng.NextDouble() * 3000,
        S1 = rng.NextDouble() * 6.28, S2 = rng.NextDouble() * 6.28, S3 = rng.NextDouble() * 6.28,
        TopFl = storm ? 340 + rng.Next(0, 9) * 10 : 180 + rng.Next(0, 9) * 10,
    };

    private static double Wrap(double v, double half)
    {
        var span = half * 2;
        v = (v + half) % span;
        if (v < 0) v += span;
        return v - half;
    }

    public Vec2 CellPos(WeatherCell c, double t) =>
        new(Wrap(c.X0 + c.Vx * t / 3600.0, WrapX), Wrap(c.Y0 + c.Vy * t / 3600.0, WrapY));

    public double CellIntensity(WeatherCell c, double t) =>
        c.Peak * (0.62 + 0.38 * Math.Sin(2 * Math.PI * t / c.Period + c.Phase));

    /// <summary>Boundary radius in a given direction. <paramref name="wobble"/> is wall-clock seconds, for the animated edge.</summary>
    public double CellRadius(WeatherCell c, double theta, double t, double wobble) =>
        c.Radius * (1 + 0.2 * Math.Sin(3 * theta + c.S1 + t / 900.0 + wobble * 0.22)
                      + 0.12 * Math.Sin(5 * theta + c.S2 - t / 700.0 - wobble * 0.31)
                      + 0.07 * Math.Sin(9 * theta + c.S3 + wobble * 0.47));

    /// <summary>Wind vector in knots, pointing the way the air is moving.</summary>
    public Vec2 WindAt(Vec2 p, double t)
    {
        var dir = WindFrom + 180 + 18 * Math.Sin(p.X / 95.0 + t / 2600.0) + 10 * Math.Cos(p.Y / 70.0 - t / 1900.0);
        var spd = WindKt * (1 + 0.28 * Math.Sin(p.Y / 80.0 - t / 2100.0) + 0.14 * Math.Cos(p.X / 60.0));
        var w = Vec2.FromBearing(dir, spd);
        foreach (var c in Cells)
        {
            if (!c.Storm) continue;
            var d = p - CellPos(c, t);
            var len = d.Length;
            var reach = c.Radius * 3;
            if (len < 1 || len > reach) continue;
            // Cyclonic inflow around convective cells.
            var k = CellIntensity(c, t) * 26 * (1 - len / reach);
            w += new Vec2(-d.Y / len, d.X / len) * k;
        }
        return w;
    }

    /// <summary>Precipitation intensity 0..1 at a point.</summary>
    public double PrecipAt(Vec2 p, double t)
    {
        var best = 0.0;
        foreach (var c in Cells)
        {
            var d = Vec2.Dist(p, CellPos(c, t));
            if (d >= c.Radius) continue;
            var v = CellIntensity(c, t) * (1 - d / c.Radius * 0.8);
            if (v > best) best = v;
        }
        return best;
    }

    public WeatherCell? StormNear(Vec2 p, double t, double margin)
    {
        foreach (var c in Cells)
        {
            if (!c.Storm || CellIntensity(c, t) < 0.55) continue;
            if (Vec2.Dist(p, CellPos(c, t)) < c.Radius * 0.6 + margin) return c;
        }
        return null;
    }

    public (int Storms, int Rain, int MaxTopFl, double CoveragePct) Summary(double t)
    {
        int storms = 0, rain = 0, top = 0;
        double area = 0;
        foreach (var c in Cells)
        {
            var i = CellIntensity(c, t);
            var pos = CellPos(c, t);
            if (Math.Abs(pos.X) > World.Extent || Math.Abs(pos.Y) > World.Extent) continue;
            if (c.Storm && i > 0.55) { storms++; top = Math.Max(top, c.TopFl); }
            else if (i > 0.2) { rain++; top = Math.Max(top, c.TopFl - 60); }
            area += Math.PI * c.Radius * c.Radius * Math.Min(1, i + 0.3);
        }
        return (storms, rain, top, Math.Min(100, area / (4 * World.Extent * World.Extent) * 100));
    }

    public static string Turbulence(double precip) =>
        precip > 0.8 ? "SEV" : precip > 0.55 ? "MOD" : precip > 0.25 ? "LGT" : "NIL";

    /// <summary>A METAR-styled line for an airport. Purely synthetic.</summary>
    public string Report(Airport a, double t, TimeSpan clock)
    {
        var w = WindAt(a.Pos, t) * 0.45;
        var from = (int)(Math.Round(Geo.Norm360(Geo.Bearing(new Vec2(0, 0), w) + 180) / 10) * 10);
        if (from == 0) from = 360;
        var p = PrecipAt(a.Pos, t);
        var storm = StormNear(a.Pos, t, 6) != null;
        var vis = storm ? "3000" : p > 0.5 ? "5000" : p > 0.2 ? "8000" : "9999";
        var wx = storm ? " TSRA" : p > 0.5 ? " RA" : p > 0.2 ? " -RA" : "";
        var cloud = storm ? "BKN012CB" : p > 0.3 ? "BKN018" : p > 0.05 ? "SCT030" : "FEW045";
        var temp = 13 - a.ElevFt / 500 - (int)(p * 4);
        var qnh = 1016 - (int)(p * 9) - (int)(WindKt / 8);
        return $"{a.Code} {clock.Hours:00}{clock.Minutes / 10 * 10:00}Z {from:000}{Math.Max(2, (int)w.Length):00}KT {vis}{wx} {cloud} {temp:00}/{temp - 4:00} Q{qnh}";
    }
}
