using System;
using System.Collections.Generic;
using Avalonia;

namespace RefineryConsole.Models;

public enum EqType
{
    Tower, Stripper, Heater, Exchanger, Drum, Desalter, Reactor, Regenerator, Pump, Compressor,
    AirCooler, CoolingTower, Tank, Sphere, Flare, Boiler, Ejector
}

public enum EqState : byte { Running = 0, Standby = 1, Maintenance = 2, Tripped = 3 }

public enum TagKind { Temperature, Pressure, Flow, Level, Speed, Vibration, Current, Analysis }

public enum Severity { Advisory = 0, Warning = 1, Critical = 2 }

public enum Fluid { Crude, Naphtha, Gasoline, Kerosene, Diesel, Vgo, Residue, Gas, Lpg, Hydrogen, Water, Steam, Air, Catalyst, Slop }

/// <summary>A processing area of the fictional refinery. Also a remote I/O node for communication status.</summary>
public sealed class Area
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Rio { get; init; }
    public Rect Bounds { get; init; }
    public List<Equipment> Equipment { get; } = new();
    public Tag? KeyTag { get; set; }

    // Simulation state
    public double Load = 1, LoadTarget = 1;
    public bool CommFault;
    public byte[] CommHist = Array.Empty<byte>();
}

public sealed class MaintenanceRecord
{
    public required string Date { get; init; }
    public required string Order { get; init; }
    public required string Work { get; init; }
    public required string Status { get; init; }
}

public sealed class SpecItem
{
    public required string Key { get; init; }
    public required string Value { get; init; }
}

public sealed class TankInfo
{
    public required string Product { get; init; }
    public required Fluid Fluid { get; init; }
    public double Capacity { get; init; }
    public double Level;            // 0..1
    public double In, Out;          // m3/h
    public bool Filling = true;     // which tank of a pair receives rundown
    public bool Dispatching;
    public Tag LevelTag = null!, TempTag = null!, InTag = null!, OutTag = null!;
}

public sealed class Equipment
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required EqType Type { get; init; }
    public required Area Area { get; init; }
    public Rect Bounds { get; init; }
    public char LabelSide { get; init; } = 'R';
    public bool Major { get; init; }
    public List<Tag> Tags { get; } = new();
    public List<SpecItem> Specs { get; } = new();
    public List<MaintenanceRecord> Maintenance { get; } = new();
    public TankInfo? Tank { get; set; }

    // Simulation state
    public EqState State = EqState.Running;
    public EqState DefaultState = EqState.Running;
    public double RunFactor = 1;
    public double Health = 90, HealthBase = 90;
    public double RunHours;
    public byte[] StateHist = Array.Empty<byte>();

    public Point L(double f = 0.5) => new(Bounds.X, Bounds.Y + Bounds.Height * f);
    public Point R(double f = 0.5) => new(Bounds.Right, Bounds.Y + Bounds.Height * f);
    public Point T(double f = 0.5) => new(Bounds.X + Bounds.Width * f, Bounds.Y);
    public Point B(double f = 0.5) => new(Bounds.X + Bounds.Width * f, Bounds.Bottom);
}

/// <summary>A measurement point with its synthetic model parameters and a ring buffer of history.</summary>
public sealed class Tag
{
    public required string Id { get; init; }
    public required string Description { get; init; }
    public required string Unit { get; init; }
    public required TagKind Kind { get; init; }
    public required Equipment Eq { get; init; }
    public string Format { get; init; } = "0.0";
    public double Base { get; init; }
    public double Noise { get; init; }
    public double Gain { get; init; }
    public double Off { get; init; }
    public double Lag { get; init; } = 0.18;
    public double? Hi { get; init; }
    public double? HiHi { get; init; }
    public double? Lo { get; init; }
    public bool Derived { get; init; }
    public bool Hidden { get; init; }
    public Func<double>? Gate { get; set; }

    // Simulation state
    public double Value, Smooth, NoiseState, Bias;
    public bool Fault, Frozen;
    public bool Bad;
    public float[] Hist = Array.Empty<float>();
    public AlarmEvent? WarnAlarm, CritAlarm;

    public string Text(double v) => double.IsNaN(v) ? "-----" : v.ToString(Format, System.Globalization.CultureInfo.InvariantCulture);
}

public sealed class Pipe
{
    public required string Id { get; init; }
    public required Fluid Fluid { get; init; }
    public required Point[] Points { get; init; }
    public Tag? FlowTag { get; init; }
    public double Nominal { get; init; } = 1;
    public Equipment? From { get; init; }
    public Equipment? To { get; init; }
    public bool Minor { get; init; }
    public double[] Cum = Array.Empty<double>();
    public double Length;
    public Rect Bounds;
}

/// <summary>An off-page connector flag at the end of a line that leaves the drawing.</summary>
public sealed class OffPage
{
    public required Point At { get; init; }
    public required string Text { get; init; }
    public bool PointsRight { get; init; } = true;
}

public sealed class AlarmEvent
{
    public long Id { get; init; }
    public long Step { get; init; }
    public Severity Severity { get; init; }
    public required string Source { get; init; }
    public required string Message { get; init; }
    public Equipment? Equipment { get; init; }
    public Area? Area { get; init; }
    public bool Momentary { get; init; }
    public long ClearedStep = -1;
    public long AckedStep = -1;

    public bool ActiveAt(long step) => Step <= step && (ClearedStep < 0 || ClearedStep > step) && !Momentary;
    public bool AckedAt(long step) => Momentary || (AckedStep >= 0 && AckedStep <= step);
}

public sealed class Plant
{
    public Rect World { get; } = new(0, 0, 4400, 2210);
    public List<Area> Areas { get; } = new();
    public List<Equipment> Equipment { get; } = new();
    public List<Tag> Tags { get; } = new();
    public List<Pipe> Pipes { get; } = new();
    public List<OffPage> Connectors { get; } = new();
    public Dictionary<string, Equipment> Eq { get; } = new();
    public Dictionary<string, Tag> Tag { get; } = new();
}
