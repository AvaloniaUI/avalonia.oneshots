using System.Collections.Generic;
using System.Linq;

namespace InfusionPumpSim.Simulation;

public enum Severity { Info = 0, Warning = 1, Critical = 2 }

public enum ScenarioKind { Normal, EmptyReservoir, Obstruction, LowBattery, SensorDisconnect }

public enum AlarmKind { ReservoirLow, ReservoirEmpty, PressureRising, Occlusion, BatteryLow, BatteryCritical, SensorLost }

public enum ChannelStatus { Standby, Running, Paused, Held, Complete, Fault }

/// <summary>One stage of an illustrative delivery profile: a duration and an abstract flow rate.</summary>
public sealed class ProfileSegment
{
    public double Minutes;
    public double Rate;

    public ProfileSegment(double minutes, double rate)
    {
        Minutes = minutes;
        Rate = rate;
    }

    public ProfileSegment Clone() => new(Minutes, Rate);
}

public sealed class DemoProfile
{
    public string Name { get; }
    public string Kind { get; }
    public string Blurb { get; }
    private readonly ProfileSegment[] _segments;

    public DemoProfile(string name, string kind, string blurb, params ProfileSegment[] segments)
    {
        Name = name;
        Kind = kind;
        Blurb = blurb;
        _segments = segments;
    }

    public List<ProfileSegment> Build() => _segments.Select(s => s.Clone()).ToList();
}

/// <summary>Demonstration profiles. The numbers are arbitrary simulation parameters, not dosing guidance.</summary>
public static class DemoProfiles
{
    public static readonly DemoProfile[] All =
    {
        new("Steady 60", "Constant rate", "One stage at a fixed rate",
            new ProfileSegment(240, 60)),
        new("Pulse 30/20", "Intermittent", "Delivery bursts separated by rests",
            new ProfileSegment(30, 90), new ProfileSegment(20, 0),
            new ProfileSegment(30, 90), new ProfileSegment(20, 0),
            new ProfileSegment(30, 90), new ProfileSegment(20, 0),
            new ProfileSegment(30, 90)),
        new("Ramp 5", "Multi-stage", "Rises to a plateau, then eases off",
            new ProfileSegment(20, 25), new ProfileSegment(40, 60),
            new ProfileSegment(90, 110), new ProfileSegment(40, 60),
            new ProfileSegment(30, 20)),
        new("Taper 4", "Multi-stage", "Starts high and steps down",
            new ProfileSegment(60, 120), new ProfileSegment(60, 80),
            new ProfileSegment(60, 40), new ProfileSegment(60, 15)),
    };
}

public sealed class Alarm
{
    public AlarmKind Kind;
    public Severity Severity;
    /// <summary>Channel index, or -1 for a device-level alarm.</summary>
    public int Channel;
    public string Title = "";
    public string Detail = "";
    public string Action = "";
    public string Subsystem = "";
    public double RaisedAt;
    public bool Acknowledged;
}

public sealed class SessionEvent
{
    public double Time;
    public Severity Severity;
    public string Text = "";
    public int Channel = -1;
    public string Subsystem = "";
}

public sealed class HistorySample
{
    public double Time;
    public double RateA, RateB;
    public double VolA, VolB;
    public double PresA, PresB;
    public double RemA, RemB;
    public double Battery, Temp, Volts, Load;
}
