using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;

namespace PcbThermal.Models;

public sealed class Trace
{
    public Point[] Points { get; init; } = [];
    public double Width { get; init; }
    public bool Bottom { get; init; }
    public Rect Bounds { get; init; }
    public Geometry? Geometry { get; set; }
}

public readonly record struct Via(double X, double Y, double Pad, double Drill);

public readonly record struct MountingHole(double X, double Y, double Drill, double Pad);

public sealed class CopperPour
{
    public Rect Rect { get; init; }
    public double Radius { get; init; } = 0.6;
}

public sealed class SilkText
{
    public string Text { get; init; } = "";
    public double X { get; init; }
    public double Y { get; init; }
    public double Size { get; init; } = 1.2;
    public int Rotation { get; init; }
    public bool Bold { get; init; }
    /// <summary>-1 left, 0 centre, 1 right.</summary>
    public int Align { get; init; }
}

public sealed class SilkLine
{
    public Point A { get; init; }
    public Point B { get; init; }
    public double Width { get; init; } = 0.15;
}

/// <summary>One simulated operating condition.</summary>
public sealed class Conditions
{
    public double Ambient { get; set; } = 25;
    public double Airflow { get; set; } = 0.5;
    public double Load { get; set; } = 1.0;
    public int Heatsink { get; set; }

    public Conditions Clone() => new() { Ambient = Ambient, Airflow = Airflow, Load = Load, Heatsink = Heatsink };

    public static readonly string[] HeatsinkNames = ["None", "Low-profile", "Finned", "Finned + fan"];
}

public sealed class BoardDesign
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string ShortName { get; init; } = "";
    public string Summary { get; init; } = "";
    public string Stackup { get; init; } = "";

    public double Width { get; init; }
    public double Height { get; init; }
    public double CornerRadius { get; init; } = 2;

    public Color Mask { get; init; }
    public Color MaskCopper { get; init; }
    public Color MaskDeep { get; init; }
    public Color Substrate { get; init; }
    public Color Silk { get; init; } = Color.Parse("#E9EDF0");
    public Color Pad { get; init; }
    public Color PadHi { get; init; }

    public List<PcbComponent> Components { get; } = [];
    public List<Trace> Traces { get; } = [];
    public List<Via> Vias { get; } = [];
    public List<MountingHole> Holes { get; } = [];
    public List<CopperPour> Pours { get; } = [];
    public List<SilkText> SilkTexts { get; } = [];
    public List<SilkLine> SilkLines { get; } = [];
    public List<Rect> Keepouts { get; } = [];
    public List<Point[]> AntennaTraces { get; } = [];

    /// <summary>Gold edge fingers along the bottom edge (card-edge modules), or null.</summary>
    public Rect? EdgeFingers { get; init; }
    public double FingerPitch { get; init; } = 0.6;
    public double? KeyNotchX { get; init; }

    // Synthetic thermal characteristics.
    public double CellSize { get; init; } = 1.0;
    public double SheetConductance { get; init; } = 0.02;
    public double AreaHeatCapacity { get; init; } = 0.0033;
    public double SilkSize { get; init; } = 1.0;

    public Conditions DefaultA { get; init; } = new();
    public Conditions DefaultB { get; init; } = new();
    public string ConditionBNote { get; init; } = "";
    public double ScaleMin { get; init; } = 22;
    public double ScaleMax { get; init; } = 90;
    public string[] DefaultMonitors { get; init; } = [];

    public Rect Bounds => new(0, 0, Width, Height);
}
