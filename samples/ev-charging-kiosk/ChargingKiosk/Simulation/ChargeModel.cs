using System;
using System.Collections.Generic;

namespace ChargingKiosk.Simulation;

/// <summary>Hourly tariff built from an off-peak and a peak price and a fixed daily shape.</summary>
public sealed class TariffPlan
{
    // 0 = off-peak floor, 1 = peak ceiling. Morning and evening peaks, a midday solar dip.
    private static readonly double[] Shape =
    [
        0.05, 0.00, 0.00, 0.02, 0.06, 0.16, 0.38, 0.88, 1.00, 0.84, 0.52, 0.40,
        0.26, 0.20, 0.30, 0.46, 0.56, 0.94, 1.00, 0.98, 0.82, 0.50, 0.24, 0.10
    ];

    public double OffPeak { get; set; } = 0.29;
    public double Peak { get; set; } = 0.59;

    public double PriceAt(int hour) => OffPeak + (Peak - OffPeak) * Shape[((hour % 24) + 24) % 24];
    public double PriceAt(DateTime time) => PriceAt(time.Hour);
    public bool IsPeak(int hour) => Shape[((hour % 24) + 24) % 24] >= 0.7;
}

/// <summary>Everything that decides how much power flows at a given state of charge.</summary>
public sealed class ChargeModel
{
    public VehicleProfile Vehicle { get; set; } = VehicleProfile.All[2];
    public double CapacityKwh { get; set; } = 82;
    public double StationMaxKw { get; set; } = 300;
    public double ConnectorMaxKw { get; set; } = 300;
    public double AmbientC { get; set; } = 12;
    public TariffPlan Tariff { get; } = new();

    /// <summary>Cold or very hot packs accept less power.</summary>
    public double TempFactor
    {
        get
        {
            var t = AmbientC;
            if (t <= -10) return 0.5;
            if (t < 15) return 0.5 + 0.5 * (t + 10) / 25.0;
            if (t <= 30) return 1;
            if (t < 45) return 1 - 0.2 * (t - 30) / 15.0;
            return 0.8;
        }
    }

    public double CeilingKw => Math.Min(Math.Min(StationMaxKw, ConnectorMaxKw), Vehicle.PeakKw);

    public double PowerAt(double soc, double reduction = 1)
        => soc >= 1 ? 0 : CeilingKw * Vehicle.CurveFactor(soc) * TempFactor * reduction;

    public double RangeKm(double kwh) => kwh / Vehicle.KwhPer100Km * 100;
}

public readonly record struct ProjectionPoint(double Minutes, double PowerKw, double Soc, double Cost);

public sealed record Projection(double Minutes, double EnergyKwh, double Cost, double EndSoc, List<ProjectionPoint> Points)
{
    /// <summary>
    /// Steps the charge curve forward from a state of charge and a clock time until the target
    /// or the budget is reached, pricing each step at the tariff of the hour it falls in.
    /// </summary>
    public static Projection Run(ChargeModel model, double soc, DateTime clock, double targetSoc,
        double? budget = null, double costSoFar = 0, double reduction = 1, double stepSeconds = 15)
    {
        var points = new List<ProjectionPoint>(64);
        double minutes = 0, energy = 0, cost = costSoFar;
        targetSoc = Math.Min(targetSoc, 1);
        var guard = 0;
        var sinceSample = double.MaxValue;

        while (soc < targetSoc - 1e-6 && (budget is null || cost < budget.Value - 1e-6) && guard++ < 4000)
        {
            var power = model.PowerAt(soc, reduction);
            if (power < 0.4)
                break;

            if (sinceSample >= 60)
            {
                points.Add(new ProjectionPoint(minutes, power, soc, cost));
                sinceSample = 0;
            }

            var step = stepSeconds;
            var de = power * step / 3600.0;
            var need = (targetSoc - soc) * model.CapacityKwh;
            if (de > need)
            {
                step *= need / de;
                de = need;
            }

            var price = model.Tariff.PriceAt(clock);
            if (budget is not null && cost + de * price > budget.Value)
            {
                var allowed = Math.Max(0, (budget.Value - cost) / price);
                step *= allowed / de;
                de = allowed;
            }

            energy += de;
            cost += de * price;
            soc += de / model.CapacityKwh;
            minutes += step / 60.0;
            sinceSample += step;
            clock = clock.AddSeconds(step);
        }

        points.Add(new ProjectionPoint(minutes, model.PowerAt(Math.Min(soc, 0.999), reduction), soc, cost));
        return new Projection(minutes, energy, cost, soc, points);
    }
}

public enum SessionState
{
    Idle,
    Charging,
    Interrupted,
    Disconnected,
    Finished
}

/// <summary>A live charging session, advanced in simulated seconds.</summary>
public sealed class ChargingSession
{
    private double _sampleClock = double.MaxValue;

    public ChargingSession(ChargeModel model, double startSoc, double targetSoc, double? budget, DateTime startClock)
    {
        Model = model;
        StartSoc = Soc = startSoc;
        TargetSoc = targetSoc;
        Budget = budget;
        StartClock = startClock;
    }

    public ChargeModel Model { get; }
    public double StartSoc { get; }
    public double Soc { get; private set; }
    public double TargetSoc { get; }
    public double? Budget { get; }
    public DateTime StartClock { get; }
    public double EnergyKwh { get; private set; }
    public double Cost { get; private set; }
    public double ElapsedSeconds { get; private set; }
    public double PowerKw { get; private set; }
    public double PeakKw { get; private set; }
    public double Reduction { get; private set; } = 1;
    public double ReductionSecondsLeft { get; private set; }
    public SessionState State { get; private set; } = SessionState.Idle;
    public List<(double Minutes, double Kw)> Samples { get; } = new(256);

    public bool IsReduced => Reduction < 0.999;

    public void Start() => State = SessionState.Charging;
    public void Interrupt() { if (State == SessionState.Charging) State = SessionState.Interrupted; }
    public void Disconnect() { if (State is SessionState.Charging or SessionState.Interrupted) State = SessionState.Disconnected; }
    public void Resume() { if (State is SessionState.Interrupted or SessionState.Disconnected) State = SessionState.Charging; }
    public void Finish() => State = SessionState.Finished;

    public void ReducePower(double factor, double simSeconds)
    {
        Reduction = factor;
        ReductionSecondsLeft = simSeconds;
    }

    public void RestorePower()
    {
        Reduction = 1;
        ReductionSecondsLeft = 0;
    }

    /// <summary>Advances the session. Returns true when it reached its target or budget in this call.</summary>
    public bool Advance(double simSeconds, DateTime clock)
    {
        var finished = false;
        while (simSeconds > 1e-9 && !finished)
        {
            var step = Math.Min(simSeconds, 4);
            simSeconds -= step;

            if (ReductionSecondsLeft > 0)
            {
                ReductionSecondsLeft -= step;
                if (ReductionSecondsLeft <= 0)
                    RestorePower();
            }

            var target = State == SessionState.Charging ? Model.PowerAt(Soc, Reduction) : 0;
            // The charger ramps towards the requested power rather than jumping.
            var tau = State == SessionState.Charging ? 7.0 : 1.5;
            PowerKw += (target - PowerKw) * (1 - Math.Exp(-step / tau));
            if (PowerKw < 0.05) PowerKw = 0;

            if (State == SessionState.Charging)
            {
                ElapsedSeconds += step;
                var de = PowerKw * step / 3600.0;
                var need = (TargetSoc - Soc) * Model.CapacityKwh;
                if (de >= need)
                {
                    de = Math.Max(0, need);
                    finished = true;
                }

                var price = Model.Tariff.PriceAt(clock);
                if (Budget is not null && Cost + de * price >= Budget.Value)
                {
                    de = Math.Max(0, (Budget.Value - Cost) / price);
                    finished = true;
                }

                EnergyKwh += de;
                Cost += de * price;
                Soc = Math.Min(1, Soc + de / Model.CapacityKwh);
                PeakKw = Math.Max(PeakKw, PowerKw);
                if (Soc >= 0.9999) finished = true;

                _sampleClock += step;
                if (_sampleClock >= 20)
                {
                    Samples.Add((ElapsedSeconds / 60.0, PowerKw));
                    _sampleClock = 0;
                }
            }

            clock = clock.AddSeconds(step);
        }

        if (finished)
        {
            Samples.Add((ElapsedSeconds / 60.0, PowerKw));
            State = SessionState.Finished;
        }

        return finished;
    }
}
