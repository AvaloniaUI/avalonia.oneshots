using System;
using System.Collections.Generic;

namespace InfusionPumpSim.Simulation;

/// <summary>
/// One infusion channel: a reservoir, a delivery profile and a simple first-order flow and pressure model.
/// Nothing here models a real fluid or a real pump; the parameters are abstract.
/// </summary>
public sealed class ChannelSim
{
    public const double MaxRate = 200;
    public const int MaxSegments = 8;

    public int Index;
    public string Name = "";
    public string FluidId = "";
    public string ProfileName = "";

    public double Capacity;
    public double Remaining;
    public double Delivered;

    public List<ProfileSegment> Segments = new();

    /// <summary>Seconds of profile time already delivered.</summary>
    public double Elapsed;
    public int Stage;
    public double TargetRate;
    public double Rate;
    public double RateShown;
    public double Pressure = 38;
    public double PressureShown = 38;
    public double PressureLimit = 120;

    public double Obstruction;
    public bool ObstructionActive;
    public bool SensorConnected = true;
    public bool Held;
    public bool EmptyLatched;
    public bool OcclusionLatched;

    public bool Faulted => EmptyLatched || OcclusionLatched || !SensorConnected;
    public double PressureWarn => PressureLimit * 0.75;

    public double TotalSeconds
    {
        get
        {
            double t = 0;
            foreach (var s in Segments) t += s.Minutes;
            return t * 60;
        }
    }

    public bool Complete => Elapsed >= TotalSeconds - 1e-6;

    public bool IsDelivering(bool pumpRunning) =>
        pumpRunning && !Held && !Faulted && !Complete && Remaining > 0;

    public ChannelStatus Status(bool pumpRunning)
    {
        if (Faulted) return ChannelStatus.Fault;
        if (Complete) return ChannelStatus.Complete;
        if (Held) return ChannelStatus.Held;
        if (pumpRunning) return ChannelStatus.Running;
        return Elapsed > 0 ? ChannelStatus.Paused : ChannelStatus.Standby;
    }

    public double RateAt(double seconds, out int stage)
    {
        double t = 0;
        for (int i = 0; i < Segments.Count; i++)
        {
            t += Segments[i].Minutes * 60;
            if (seconds < t)
            {
                stage = i;
                return Segments[i].Rate;
            }
        }
        stage = Math.Max(0, Segments.Count - 1);
        return 0;
    }

    public double PlannedVolume()
    {
        double v = 0;
        foreach (var s in Segments) v += s.Rate * s.Minutes / 60.0;
        return v;
    }

    /// <summary>Seconds until the profile ends or the reservoir runs dry, whichever comes first.</summary>
    public double SecondsToFinish()
    {
        double start = 0, secs = 0, vol = Remaining;
        foreach (var s in Segments)
        {
            double end = start + s.Minutes * 60;
            if (Elapsed < end)
            {
                double span = end - Math.Max(Elapsed, start);
                double v = s.Rate * span / 3600.0;
                if (s.Rate > 0 && v >= vol) return secs + vol / s.Rate * 3600.0;
                vol -= v;
                secs += span;
            }
            start = end;
        }
        return secs;
    }

    public void Step(double dt, double realDt, bool pumpRunning, Random rng)
    {
        bool delivering = IsDelivering(pumpRunning);
        double target = RateAt(Elapsed, out int stage);
        Stage = stage;
        if (!delivering) target = 0;
        TargetRate = target;

        // Fault ramps run in real time so they can be watched at any simulation speed.
        Obstruction = ObstructionActive
            ? Math.Min(1, Obstruction + realDt / 11.0)
            : Math.Max(0, Obstruction - realDt / 1.5);

        double flowFactor = 1 - 0.55 * Obstruction;
        Rate += (target * flowFactor - Rate) * (1 - Math.Exp(-dt / 18.0));
        if (target <= 0 && Rate < 0.05) Rate = 0;

        if (delivering)
        {
            Elapsed += dt;
            double v = Math.Min(Remaining, Rate * dt / 3600.0);
            Remaining -= v;
            Delivered += v;
        }

        double push = delivering || OcclusionLatched ? 1 : 0.12;
        double goal = 36 + 0.2 * Rate + Obstruction * 105 * push;
        if (OcclusionLatched) goal = Math.Min(goal, PressureLimit + 5);
        Pressure += (goal - Pressure) * (1 - Math.Exp(-realDt / 0.6));

        RateShown = Rate > 0.5 ? Rate * (1 + (rng.NextDouble() - 0.5) * 0.012) : Rate;
        PressureShown = Pressure + (rng.NextDouble() - 0.5) * 1.6;
    }
}
