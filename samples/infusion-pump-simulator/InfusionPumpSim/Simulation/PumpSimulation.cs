using System;
using System.Collections.Generic;
using System.Globalization;

namespace InfusionPumpSim.Simulation;

/// <summary>
/// The whole simulated device: two channels, power, alarms, an event log and sampled history.
/// It is self-contained and deterministic apart from small sensor noise. It controls no hardware.
/// </summary>
public sealed class PumpSimulation
{
    public const double SampleSeconds = 60;
    private const int MaxHistory = 720;
    private const int MaxEvents = 400;

    private readonly Random _rng = new(20261204);
    private double _sampleAcc;

    public ChannelSim[] Channels { get; private set; } = Array.Empty<ChannelSim>();
    public bool Running;
    public double Time;
    public double Speed = 60;
    public bool Mains = true;
    public double Battery = 100;
    public bool FastDrain;
    public ScenarioKind Scenario = ScenarioKind.Normal;
    public double ControllerTemp = 34;
    public double MainsVoltage = 230;
    public double Load = 12;

    public List<Alarm> Alarms { get; } = new();
    public List<SessionEvent> Events { get; } = new();
    public List<HistorySample> History { get; } = new();

    /// <summary>Incremented whenever the event log changes.</summary>
    public int EventsRevision;
    /// <summary>Incremented whenever a history sample is added.</summary>
    public int HistoryRevision;
    /// <summary>Incremented whenever an alarm is raised, so the UI can sound a tone.</summary>
    public int AlarmRaisedCount;

    public PumpSimulation() => Reset();

    public static string ScenarioTitle(ScenarioKind kind) => kind switch
    {
        ScenarioKind.EmptyReservoir => "Empty reservoir",
        ScenarioKind.Obstruction => "Tubing obstruction",
        ScenarioKind.LowBattery => "Low battery",
        ScenarioKind.SensorDisconnect => "Sensor disconnection",
        _ => "Normal operation",
    };

    public void Reset()
    {
        var a = new ChannelSim
        {
            Index = 0, Name = "A", FluidId = "FX-210 Carrier", Capacity = 500, Remaining = 500,
            ProfileName = DemoProfiles.All[2].Name, Segments = DemoProfiles.All[2].Build(),
        };
        var b = new ChannelSim
        {
            Index = 1, Name = "B", FluidId = "NV-34 Lumen", Capacity = 250, Remaining = 250,
            ProfileName = DemoProfiles.All[1].Name, Segments = DemoProfiles.All[1].Build(),
        };
        Channels = new[] { a, b };
        Running = false;
        Time = 0;
        Mains = true;
        Battery = 100;
        FastDrain = false;
        Scenario = ScenarioKind.Normal;
        ControllerTemp = 34;
        _sampleAcc = 0;
        Alarms.Clear();
        Events.Clear();
        History.Clear();
        Log(Severity.Info, "Session opened in simulation mode", -1, "controller");
        AddSample();
        HistoryRevision++;
    }

    /// <summary>Runs the model forward without real time passing, to give a new session some history.</summary>
    public void Warmup(double simSeconds)
    {
        if (!Running) ToggleRun();
        int steps = (int)(simSeconds / 5);
        for (int i = 0; i < steps; i++) StepOnce(5, 5 / Speed);
    }

    public void Advance(double realDt)
    {
        double simDt = realDt * Speed;
        int n = Math.Max(1, (int)Math.Ceiling(simDt / 5.0));
        for (int i = 0; i < n; i++) StepOnce(simDt / n, realDt / n);
    }

    private void StepOnce(double dt, double realDt)
    {
        Time += dt;
        int active = 0;
        foreach (var ch in Channels)
        {
            int prevStage = ch.Stage;
            bool wasComplete = ch.Complete;
            bool wasDelivering = ch.IsDelivering(Running);
            ch.Step(dt, realDt, Running, _rng);
            bool delivering = ch.IsDelivering(Running);
            if (delivering) active++;
            if (wasDelivering && delivering && ch.Stage != prevStage)
                Log(Severity.Info,
                    $"Channel {ch.Name} entered stage {ch.Stage + 1} of {ch.Segments.Count} at {Num(ch.Segments[ch.Stage].Rate)} mL/h",
                    ch.Index, Key("drive", ch));
            if (!wasComplete && ch.Complete)
                Log(Severity.Info, $"Channel {ch.Name} profile complete, {Num(ch.Delivered)} mL delivered", ch.Index, Key("drive", ch));
        }

        if (Mains)
            Battery = Math.Min(100, Battery + realDt * 2.5);
        else if (FastDrain)
            Battery = Math.Max(3, Battery - realDt * 1.1);
        else
            Battery = Math.Max(3, Battery - dt / 3600.0 * 9);

        double tempGoal = 32.5 + active * 3.2 + (Mains ? 1.4 : 0);
        ControllerTemp += (tempGoal - ControllerTemp) * (1 - Math.Exp(-dt / 600.0));
        MainsVoltage = Mains ? 230 + (_rng.NextDouble() - 0.5) * 2.4 : 0;
        Load = 9 + active * 14 + Alarms.Count * 3 + (_rng.NextDouble() - 0.5) * 2;

        Evaluate();

        _sampleAcc += dt;
        while (_sampleAcc >= SampleSeconds)
        {
            _sampleAcc -= SampleSeconds;
            AddSample();
            HistoryRevision++;
        }
    }

    private void AddSample()
    {
        var a = Channels[0];
        var b = Channels[1];
        History.Add(new HistorySample
        {
            Time = Time,
            RateA = a.RateShown, RateB = b.RateShown,
            VolA = a.Delivered, VolB = b.Delivered,
            PresA = a.PressureShown, PresB = b.PressureShown,
            RemA = a.Remaining, RemB = b.Remaining,
            Battery = Battery, Temp = ControllerTemp, Volts = MainsVoltage, Load = Load,
        });
        if (History.Count > MaxHistory) History.RemoveRange(0, 120);
    }

    private void Evaluate()
    {
        foreach (var ch in Channels)
        {
            string n = ch.Name;
            if (ch.Remaining <= 0.0005 && !ch.EmptyLatched && !ch.Complete)
            {
                ch.Remaining = 0;
                ch.EmptyLatched = true;
            }

            bool low = !ch.EmptyLatched && !ch.Complete && ch.Remaining <= ch.Capacity * 0.06;
            SetAlarm(AlarmKind.ReservoirLow, ch.Index, low, Severity.Warning, "Reservoir nearly empty",
                $"Channel {n} reservoir is almost empty. Have a replacement reservoir ready.",
                "Fit new reservoir", Key("res", ch));
            SetAlarm(AlarmKind.ReservoirEmpty, ch.Index, ch.EmptyLatched, Severity.Critical, "Reservoir empty",
                $"Channel {n} has stopped because no fluid remains in its reservoir.",
                "Fit new reservoir", Key("res", ch));

            if (!ch.OcclusionLatched && ch.Pressure >= ch.PressureLimit) ch.OcclusionLatched = true;
            bool rising = !ch.OcclusionLatched && ch.Pressure >= ch.PressureWarn;
            SetAlarm(AlarmKind.PressureRising, ch.Index, rising, Severity.Warning, "Line pressure rising",
                $"Channel {n} line pressure has passed {Num(ch.PressureWarn)} kPa. Check the tubing for a kink.",
                "Clear line", Key("sens", ch));
            SetAlarm(AlarmKind.Occlusion, ch.Index, ch.OcclusionLatched, Severity.Critical, "Tubing obstruction",
                $"Channel {n} reached its {Num(ch.PressureLimit)} kPa limit. Delivery is held until the line is cleared.",
                "Clear line", Key("sens", ch));

            SetAlarm(AlarmKind.SensorLost, ch.Index, !ch.SensorConnected, Severity.Critical, "Sensor disconnected",
                $"The channel {n} flow sensor is not responding. Delivery is held until it is reconnected.",
                "Reconnect sensor", Key("sens", ch));
        }

        bool critical = !Mains && Battery < 8;
        bool lowBattery = !Mains && Battery < 20 && !critical;
        SetAlarm(AlarmKind.BatteryLow, -1, lowBattery, Severity.Warning, "Battery low",
            "The device is running on its battery and the charge is low. Connect mains power.",
            "Connect mains", "battery");
        SetAlarm(AlarmKind.BatteryCritical, -1, critical, Severity.Critical, "Battery critical",
            "Battery charge is below 8%. Connect mains power now to keep the session running.",
            "Connect mains", "battery");
    }

    private void SetAlarm(AlarmKind kind, int channel, bool active, Severity severity,
        string title, string detail, string action, string subsystem)
    {
        Alarm? existing = null;
        foreach (var al in Alarms)
            if (al.Kind == kind && al.Channel == channel) { existing = al; break; }

        if (active && existing == null)
        {
            Alarms.Add(new Alarm
            {
                Kind = kind, Channel = channel, Severity = severity, Title = title, Detail = detail,
                Action = action, Subsystem = subsystem, RaisedAt = Time,
            });
            AlarmRaisedCount++;
            Log(severity, (severity == Severity.Critical ? "Alarm: " : "Warning: ") + title + Where(channel), channel, subsystem);
        }
        else if (!active && existing != null)
        {
            Alarms.Remove(existing);
            Log(Severity.Info, "Cleared: " + title + Where(channel), channel, subsystem);
        }
    }

    private string Where(int channel) => channel >= 0 ? $" (channel {Channels[channel].Name})" : "";
    private static string Key(string prefix, ChannelSim ch) => prefix + ch.Name;
    private static string Num(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    public void Log(Severity severity, string text, int channel, string subsystem)
    {
        Events.Add(new SessionEvent { Time = Time, Severity = severity, Text = text, Channel = channel, Subsystem = subsystem });
        if (Events.Count > MaxEvents) Events.RemoveRange(0, 50);
        EventsRevision++;
    }

    public void ToggleRun()
    {
        Running = !Running;
        Log(Severity.Info, Running ? "Delivery started" : "Delivery paused", -1, "controller");
    }

    public void ToggleHold(ChannelSim ch)
    {
        ch.Held = !ch.Held;
        Log(ch.Held ? Severity.Warning : Severity.Info,
            ch.Held ? $"Channel {ch.Name} line clamp closed, delivery held" : $"Channel {ch.Name} line clamp opened",
            ch.Index, Key("drive", ch));
    }

    public void ToggleMains()
    {
        Mains = !Mains;
        if (Mains) FastDrain = false;
        Log(Mains ? Severity.Info : Severity.Warning, Mains ? "Mains power connected" : "Mains power removed, running on battery", -1, "mains");
    }

    public void RestartProfile(ChannelSim ch)
    {
        ch.Elapsed = 0;
        Log(Severity.Info, $"Channel {ch.Name} profile restarted", ch.Index, Key("drive", ch));
    }

    public void Refill(ChannelSim ch)
    {
        ch.Remaining = ch.Capacity;
        ch.EmptyLatched = false;
        Log(Severity.Info, $"Channel {ch.Name} reservoir replaced, {Num(ch.Capacity)} mL", ch.Index, Key("res", ch));
    }

    public void Acknowledge(Alarm alarm)
    {
        if (alarm.Acknowledged) return;
        alarm.Acknowledged = true;
        Log(Severity.Info, "Acknowledged: " + alarm.Title + Where(alarm.Channel), alarm.Channel, alarm.Subsystem);
    }

    /// <summary>Applies the corrective action offered by an alarm.</summary>
    public void Resolve(Alarm alarm)
    {
        var ch = alarm.Channel >= 0 ? Channels[alarm.Channel] : null;
        switch (alarm.Kind)
        {
            case AlarmKind.ReservoirLow:
            case AlarmKind.ReservoirEmpty:
                if (ch != null) Refill(ch);
                if (Scenario == ScenarioKind.EmptyReservoir) Scenario = ScenarioKind.Normal;
                break;
            case AlarmKind.PressureRising:
            case AlarmKind.Occlusion:
                if (ch != null)
                {
                    ch.ObstructionActive = false;
                    ch.Obstruction = 0;
                    ch.OcclusionLatched = false;
                    Log(Severity.Info, $"Channel {ch.Name} line cleared", ch.Index, Key("sens", ch));
                }
                if (Scenario == ScenarioKind.Obstruction) Scenario = ScenarioKind.Normal;
                break;
            case AlarmKind.BatteryLow:
            case AlarmKind.BatteryCritical:
                if (!Mains) ToggleMains();
                if (Scenario == ScenarioKind.LowBattery) Scenario = ScenarioKind.Normal;
                break;
            case AlarmKind.SensorLost:
                if (ch != null)
                {
                    ch.SensorConnected = true;
                    Log(Severity.Info, $"Channel {ch.Name} flow sensor reconnected", ch.Index, Key("sens", ch));
                }
                if (Scenario == ScenarioKind.SensorDisconnect) Scenario = ScenarioKind.Normal;
                break;
        }
        Evaluate();
    }

    public void ApplyScenario(ScenarioKind kind)
    {
        // Return to a healthy device first, then introduce the one fault that was asked for.
        foreach (var ch in Channels)
        {
            ch.ObstructionActive = false;
            ch.Obstruction = 0;
            ch.OcclusionLatched = false;
            ch.SensorConnected = true;
            if (ch.EmptyLatched || ch.Remaining <= ch.Capacity * 0.06)
            {
                ch.Remaining = ch.Capacity;
                ch.EmptyLatched = false;
            }
        }
        Mains = true;
        FastDrain = false;
        Scenario = kind;
        Log(kind == ScenarioKind.Normal ? Severity.Info : Severity.Warning,
            "Scenario selected: " + ScenarioTitle(kind), -1, "controller");

        var a = Channels[0];
        var b = Channels[1];
        switch (kind)
        {
            case ScenarioKind.EmptyReservoir:
                double rate = Math.Max(a.Rate, 40);
                a.Remaining = Math.Min(a.Remaining, rate / 3600.0 * Speed * 9 + 0.05);
                break;
            case ScenarioKind.Obstruction:
                b.ObstructionActive = true;
                break;
            case ScenarioKind.LowBattery:
                Mains = false;
                FastDrain = true;
                Battery = Math.Min(Battery, 21);
                break;
            case ScenarioKind.SensorDisconnect:
                a.SensorConnected = false;
                break;
        }
        Evaluate();
    }
}
