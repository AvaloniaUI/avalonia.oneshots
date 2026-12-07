using System;
using System.Collections.Generic;

namespace Taktwerk.Sim;

public sealed class AnomalySpan
{
    public AnomalyDef Def { get; init; } = null!;
    public int OpIndex { get; init; }
    public double T0 { get; init; }
    public double T1 { get; init; }
    public double Peak { get; init; }
    public Vec3 Pos { get; init; }
}

/// <summary>
/// Synthetic process data for a whole programme, derived from the material each move removes.
/// Because it is a pure function of programme time, scrubbing the timeline can read any moment.
/// </summary>
public sealed class Telemetry
{
    public const double Dt = 0.25;

    public int N { get; }
    public float[] Load { get; }
    public float[] Power { get; }
    public float[] Vib { get; }
    public float[] Temp { get; }
    public float[] Feed { get; }
    public float[] Rpm { get; }
    public AnomalySpan[] Spans { get; }

    public Telemetry(ProjectDef p, Programme prog)
    {
        N = (int)Math.Ceiling(prog.Total / Dt) + 2;
        Load = new float[N];
        Power = new float[N];
        Vib = new float[N];
        Temp = new float[N];
        Feed = new float[N];
        Rpm = new float[N];

        var vol = new double[N];
        var feedAcc = new double[N];
        var cutTime = new double[N];
        var rpmAcc = new double[N];
        var stick = new float[N];
        var tap = new bool[N];

        double curRpm = 0;
        int lastOp = -1;
        var moves = prog.Moves;
        for (int i = 0; i < moves.Length; i++)
        {
            ref readonly var m = ref moves[i];
            var op = prog.Ops[m.Op];
            if (m.Op != lastOp)
            {
                lastOp = m.Op;
                curRpm = 0;
            }

            if (m.Kind == MoveKind.ToolChange) curRpm = 0;
            else if (m.Kind == MoveKind.Dwell && op.Rpm > 0) curRpm = op.Rpm;

            double dur = m.T1 - m.T0;
            int k0 = (int)(m.T0 / Dt), k1 = Math.Min(N - 1, (int)(m.T1 / Dt));
            for (int k = k0; k <= k1; k++)
            {
                double ov = Math.Min(m.T1, (k + 1) * Dt) - Math.Max(m.T0, k * Dt);
                if (ov <= 0) continue;
                rpmAcc[k] += curRpm * ov;
                stick[k] = (float)op.Tool.Stickout;
                if (!m.IsCutting) continue;
                vol[k] += m.Removed * ov / dur;
                feedAcc[k] += m.Feed * ov;
                cutTime[k] += ov;
                if (op.Tool.Kind == ToolKind.Tap) tap[k] = true;
            }
        }

        var spans = new List<AnomalySpan>();
        foreach (var a in p.Anomalies)
        {
            Operation? op = null;
            foreach (var o in prog.Ops)
                if (o.Number == a.OpNumber)
                    op = o;
            if (op == null) continue;
            double tc = op.T0 + a.Frac * op.Duration;
            double half = Math.Min(a.Duration, op.Duration * 0.4) / 2;
            var mv = moves[prog.FindMove(tc)];
            double f = mv.T1 > mv.T0 ? (tc - mv.T0) / (mv.T1 - mv.T0) : 0;
            spans.Add(new AnomalySpan
            {
                Def = a, OpIndex = op.Index, T0 = tc - half, T1 = tc + half, Peak = tc,
                Pos = Vec3.Lerp(mv.A, mv.B, Math.Clamp(f, 0, 1))
            });
        }

        Spans = spans.ToArray();

        double load = 0, rpm = 0, temp = 24, feed = 0;
        for (int k = 0; k < N; k++)
        {
            double t = k * Dt;
            double rpmT = rpmAcc[k] / Dt;
            rpm += (rpmT - rpm) * 0.22;
            if (rpm < 1) rpm = 0;
            bool on = rpmT > 50;

            double target = 0;
            if (on)
            {
                target = 6 + 62 * Math.Sqrt(vol[k] / Dt / 2000) * p.LoadFactor;
                if (tap[k]) target = 41;
            }

            double feedT = feedAcc[k] / Dt;
            double extraVib = 0, extraTemp = 0;
            foreach (var s in Spans)
            {
                if (t < s.T0 || t > s.T1) continue;
                double e = Math.Sin(Math.PI * (t - s.T0) / (s.T1 - s.T0));
                e *= e;
                switch (s.Def.Kind)
                {
                    case AnomalyKind.LoadSpike:
                        target += s.Def.Magnitude * e;
                        extraVib += 0.5 * e;
                        break;
                    case AnomalyKind.Chatter:
                        extraVib += s.Def.Magnitude * e * (0.8 + 0.4 * Geo.Hash(k * 7 + 3));
                        target += 5 * e;
                        break;
                    case AnomalyKind.ThermalDrift:
                        extraTemp += s.Def.Magnitude * e;
                        break;
                    case AnomalyKind.FeedDrop:
                        feedT *= 1 - (1 - s.Def.Magnitude) * e;
                        target *= 1 - 0.35 * e;
                        break;
                }
            }

            target = Math.Clamp(target, 0, 118);
            load += (target - load) * 0.34;
            feed += (feedT - feed) * 0.5;
            double noise = on ? (Geo.Hash(k * 3 + p.Seed * 977) - 0.5) * 3.2 : 0;
            double l = Math.Clamp(load + noise, 0, 120);

            double tempT = 24 + 0.42 * l + 1.4 * rpm / 1000;
            temp += (tempT - temp) * (Dt / 150);

            Load[k] = (float)l;
            Rpm[k] = (float)rpm;
            Feed[k] = (float)Math.Max(0, feed);
            Temp[k] = (float)(temp + extraTemp + (Geo.Hash(k * 5 + 11) - 0.5) * 0.12);
            Power[k] = (float)(0.9 * rpm / 12000 + l / 100 * 18.5);
            Vib[k] = (float)(on
                ? 0.22 + 0.034 * l + stick[k] / 100 * 0.35 + extraVib + (Geo.Hash(k * 11 + 5) - 0.5) * 0.22
                : 0.04 + Geo.Hash(k * 11 + 5) * 0.03);
        }
    }

    public static double At(float[] a, double t)
    {
        double f = t / Dt;
        if (f <= 0) return a[0];
        int k = (int)f;
        if (k >= a.Length - 1) return a[^1];
        return a[k] + (a[k + 1] - a[k]) * (f - k);
    }

    public AnomalySpan? SpanAt(double t)
    {
        foreach (var s in Spans)
            if (t >= s.T0 && t <= s.T1)
                return s;
        return null;
    }
}
