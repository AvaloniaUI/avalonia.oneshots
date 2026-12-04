using System;
using System.Collections.Generic;

namespace BedsideMonitor.Simulation;

/// <summary>
/// Synthesises the hours of monitoring that happened "before" the app was
/// opened, so the trend views and alarm history are populated from the start.
/// The same alarm rules are replayed over it to produce genuine past events.
/// </summary>
public static class HistorySeeder
{
    private readonly record struct Target(double Hr, double Spo2, double Sys, double Dia, double Rr, double Temp);

    public static List<VitalSnapshot> Build(DateTime start, int seconds, AlarmManager alarms, Random rng)
    {
        var list = new List<VitalSnapshot>(seconds + 4096);

        var admission = new Target(84, 96, 134, 86, 18, 37.5);
        var tachy = new Target(131, 95, 142, 90, 24, 37.6);
        var settling = new Target(80, 97, 128, 82, 16, 37.3);
        var desat = new Target(102, 86, 126, 82, 26, 37.3);
        var steady = new Target(76, 97.5, 124, 80, 15, 37.1);
        var hyper = new Target(88, 97, 172, 98, 17, 37.0);
        var stable = new Target(Scenario.Stable.Hr, Scenario.Stable.Spo2, Scenario.Stable.Sys,
            Scenario.Stable.Dia, Scenario.Stable.Rr, Scenario.Stable.Temp);

        double hr = admission.Hr, spo2 = admission.Spo2, sys = admission.Sys, dia = admission.Dia,
            rr = admission.Rr, temp = admission.Temp;
        double nHr = 0, nSpo2 = 0, nSys = 0, nDia = 0, nRr = 0, nTemp = 0;
        var total = seconds / 60.0;
        var unackedFor = 0;

        alarms.Log(start, AlarmPriority.None, LogKind.System, "MONITORING STARTED");

        for (var s = 0; s < seconds; s++)
        {
            // Episodes are placed as fractions of the session so any length works.
            var f = s / 60.0 / total;
            var target = f < 0.082 ? admission
                : f < 0.116 ? tachy
                : f < 0.410 ? settling
                : f < 0.437 ? desat
                : f < 0.731 ? steady
                : f < 0.761 ? hyper
                : stable;

            Lag(ref hr, target.Hr, 9);
            Lag(ref spo2, target.Spo2, 16);
            Lag(ref sys, target.Sys, 12);
            Lag(ref dia, target.Dia, 12);
            Lag(ref rr, target.Rr, 10);
            Lag(ref temp, target.Temp, 240);

            Ou(ref nHr, 1.3, 18);
            Ou(ref nSpo2, 0.35, 22);
            Ou(ref nSys, 2.0, 16);
            Ou(ref nDia, 1.3, 16);
            Ou(ref nRr, 0.5, 20);
            Ou(ref nTemp, 0.035, 150);

            var iSys = (int)Math.Round(sys + nSys);
            var iDia = (int)Math.Round(dia + nDia);
            var snapshot = new VitalSnapshot(
                start.AddSeconds(s),
                (int)Math.Round(hr + nHr),
                (int)Math.Clamp(Math.Round(spo2 + nSpo2), 50, 100),
                true,
                iSys,
                iDia,
                (int)Math.Round(iDia + (iSys - iDia) / 3.0),
                (int)Math.Round(rr + nRr),
                Math.Round((temp + nTemp) * 10) / 10,
                false,
                false);
            list.Add(snapshot);

            alarms.Evaluate(snapshot);
            if (alarms.AnyUnacknowledged)
            {
                // A fictional nurse acknowledges after about twenty seconds.
                if (++unackedFor >= 22)
                {
                    alarms.Acknowledge(snapshot.Time);
                    unackedFor = 0;
                }
            }
            else
            {
                unackedFor = 0;
            }
        }

        return list;

        static void Lag(ref double value, double target, double tau)
            => value += (target - value) * (1 - Math.Exp(-1.0 / tau));

        void Ou(ref double n, double sigma, double tau)
        {
            var u1 = 1.0 - rng.NextDouble();
            var u2 = rng.NextDouble();
            var g = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
            n += -n / tau + sigma * Math.Sqrt(2 / tau) * g;
        }
    }
}
