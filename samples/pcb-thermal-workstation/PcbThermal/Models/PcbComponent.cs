using Avalonia;

namespace PcbThermal.Models;

public enum ComponentKind
{
    IntegratedCircuit,
    Regulator,
    Transistor,
    Sensor,
    Inductor,
    Capacitor,
    Resistor,
    Diode,
    Crystal,
    Connector,
    Switch,
}

public enum PackageStyle
{
    Qfp,
    Qfn,
    Bga,
    BgaLidded,
    Soic,
    Sot23,
    Sot223,
    Dpak,
    ChipResistor,
    ChipCapacitor,
    Electrolytic,
    Tantalum,
    PowerInductor,
    Led,
    Diode,
    Crystal,
    Header,
    UsbC,
    TerminalBlock,
    WireToBoard,
    ShieldedModule,
    TactSwitch,
    SensorLga,
    CoaxRf,
}

/// <summary>One placed part: geometry for drawing and hit testing plus its synthetic thermal properties.</summary>
public sealed class PcbComponent
{
    public int Index { get; set; }
    public string Ref { get; set; } = "";
    public ComponentKind Kind { get; set; }
    public PackageStyle Style { get; set; }
    public string Package { get; set; } = "";
    public string Description { get; set; } = "";
    public string Marking { get; set; } = "";

    /// <summary>Centre of the footprint in board millimetres (origin top-left, y down).</summary>
    public double X { get; set; }
    public double Y { get; set; }

    /// <summary>Overall footprint (leads included) before rotation.</summary>
    public double W { get; set; }
    public double H { get; set; }
    public int Rotation { get; set; }
    public int Pins { get; set; }

    /// <summary>Dissipation at 100 % load, in watts.</summary>
    public double Power { get; set; }
    public double IdleFraction { get; set; } = 0.25;
    public double Ripple { get; set; } = 0.04;
    public double Period { get; set; } = 24;
    public double Phase { get; set; }
    public bool Burst { get; set; }

    /// <summary>User trim applied on top of the global load (inspector slider).</summary>
    public double PowerTrim { get; set; } = 1.0;

    /// <summary>Junction-to-board and junction-to-ambient resistance, °C/W.</summary>
    public double ThetaJB { get; set; } = 60;
    public double ThetaJA { get; set; } = 120;
    public double TMax { get; set; } = 125;
    public double BodyHeight { get; set; } = 0.8;
    public bool HeatsinkCapable { get; set; }

    // Silkscreen designator placement, resolved when the board is finished.
    public Point LabelPos { get; set; }
    public int LabelRotation { get; set; }
    public bool LabelVisible { get; set; }

    public double BoundsW => Rotation % 180 == 0 ? W : H;
    public double BoundsH => Rotation % 180 == 0 ? H : W;
    public Rect Bounds => new(X - BoundsW / 2, Y - BoundsH / 2, BoundsW, BoundsH);
    public double Area => W * H;

    public static string GroupName(ComponentKind kind) => kind switch
    {
        ComponentKind.IntegratedCircuit => "Integrated circuits",
        ComponentKind.Regulator => "Voltage regulators",
        ComponentKind.Transistor => "Power transistors",
        ComponentKind.Sensor => "Sensors",
        ComponentKind.Inductor => "Inductors",
        ComponentKind.Capacitor => "Capacitors",
        ComponentKind.Resistor => "Resistors",
        ComponentKind.Diode => "Diodes & LEDs",
        ComponentKind.Crystal => "Crystals",
        ComponentKind.Connector => "Connectors",
        _ => "Switches",
    };

    public static string KindName(ComponentKind kind) => kind switch
    {
        ComponentKind.IntegratedCircuit => "Integrated circuit",
        ComponentKind.Regulator => "Voltage regulator",
        ComponentKind.Transistor => "Power transistor",
        ComponentKind.Sensor => "Sensor",
        ComponentKind.Inductor => "Inductor",
        ComponentKind.Capacitor => "Capacitor",
        ComponentKind.Resistor => "Resistor",
        ComponentKind.Diode => "Diode / LED",
        ComponentKind.Crystal => "Crystal",
        ComponentKind.Connector => "Connector",
        _ => "Switch",
    };
}
