using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Media;

namespace ProcessStudio.Model;

public enum EqType { Feed, Storage, Mixer, Reactor, Exchanger, Column, Pump, Filter, Valve }

public enum PortDir { Left, Right, Up, Down }

/// <summary>Animated behaviour drawn inside a vessel.</summary>
public enum Effect { Plain, Bubbles, Particles, Droplets, Vortex }

public enum ColumnInternals { Trays, Packing }

/// <summary>A connection point on an equipment outline. Offsets are multiples of 10 so every port sits on the routing grid.</summary>
public sealed record PortDef(string Name, int Dx, int Dy, PortDir Dir, bool IsOutlet);

/// <summary>Up to six material fractions, stored inline so states copy by value.</summary>
[InlineArray(6)]
public struct Comp6
{
    private float _e0;
}

public sealed class Material
{
    public required string Name { get; init; }
    public required Color Color { get; init; }
    /// <summary>0 = heavy, stays in a column sump; 1 = light, leaves overhead.</summary>
    public double Light { get; init; } = 0.5;
    /// <summary>1 = retained by filters.</summary>
    public double Solid { get; init; }
}

public sealed class EqInfo
{
    public required EqType Type { get; init; }
    public required string Title { get; init; }
    public required string Prefix { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required PortDef[] Ports { get; init; }
    public required string Blurb { get; init; }
    /// <summary>Holds a volume; pass-through equipment (pumps, valves, exchangers) does not.</summary>
    public bool IsVessel { get; init; } = true;
    public double Capacity { get; init; } = 8;
    public double NominalFlow { get; init; } = 16;
    public bool HasMixing { get; init; }
    public bool HasHeating { get; init; }
}

public static class EqCatalog
{
    public static readonly EqInfo[] All =
    {
        new()
        {
            Type = EqType.Feed, Title = "Supply day tank", Prefix = "TK", Width = 100, Height = 140,
            Ports = new[] { new PortDef("N2", 100, 120, PortDir.Right, true) },
            Blurb = "Receives incoming raw material from off-sheet supply and buffers it for the process.",
            Capacity = 7, NominalFlow = 15,
        },
        new()
        {
            Type = EqType.Storage, Title = "Storage vessel", Prefix = "TK", Width = 140, Height = 180,
            Ports = new[]
            {
                new PortDef("N1", 0, 30, PortDir.Left, false), new PortDef("N3", 70, 0, PortDir.Up, false),
                new PortDef("N2", 140, 160, PortDir.Right, true),
            },
            Blurb = "Holds finished or intermediate material. Releases a batch for dispatch when nearly full.",
            Capacity = 14, NominalFlow = 14, HasHeating = true,
        },
        new()
        {
            Type = EqType.Mixer, Title = "Mixing vessel", Prefix = "MX", Width = 120, Height = 180,
            Ports = new[]
            {
                new PortDef("N1", 0, 40, PortDir.Left, false), new PortDef("N3", 40, 0, PortDir.Up, false),
                new PortDef("N4", 80, 0, PortDir.Up, false), new PortDef("N2", 120, 160, PortDir.Right, true),
            },
            Blurb = "Agitated open vessel with baffles. Blends incoming streams into one homogeneous stream.",
            Capacity = 6, NominalFlow = 18, HasMixing = true, HasHeating = true,
        },
        new()
        {
            Type = EqType.Reactor, Title = "Jacketed reactor", Prefix = "R", Width = 140, Height = 200,
            Ports = new[]
            {
                new PortDef("N1", 0, 50, PortDir.Left, false), new PortDef("N3", 50, 0, PortDir.Up, false),
                new PortDef("N4", 90, 0, PortDir.Up, false), new PortDef("N2", 140, 180, PortDir.Right, true),
            },
            Blurb = "Closed vessel with a heating jacket, twin impellers and a gas sparger ring.",
            Capacity = 7, NominalFlow = 17, HasMixing = true, HasHeating = true,
        },
        new()
        {
            Type = EqType.Exchanger, Title = "Shell-and-tube exchanger", Prefix = "E", Width = 180, Height = 60,
            Ports = new[] { new PortDef("N1", 0, 30, PortDir.Left, false), new PortDef("N2", 180, 30, PortDir.Right, true) },
            Blurb = "Moves the process stream towards its set-point temperature using a utility medium on the shell side.",
            IsVessel = false, HasHeating = true,
        },
        new()
        {
            Type = EqType.Column, Title = "Separation column", Prefix = "C", Width = 80, Height = 300,
            Ports = new[]
            {
                new PortDef("N1", 0, 160, PortDir.Left, false), new PortDef("N2", 80, 30, PortDir.Right, true),
                new PortDef("N3", 80, 280, PortDir.Right, true),
            },
            Blurb = "Splits the feed by an illustrative lightness property: light material overhead, heavy material from the sump.",
            Capacity = 5, NominalFlow = 18, HasHeating = true,
        },
        new()
        {
            Type = EqType.Pump, Title = "Centrifugal pump", Prefix = "P", Width = 60, Height = 60,
            Ports = new[] { new PortDef("N1", 0, 40, PortDir.Left, false), new PortDef("N2", 60, 20, PortDir.Right, true) },
            Blurb = "Drives flow from the vessel upstream. Speed scales the delivered flow.",
            IsVessel = false, HasMixing = true,
        },
        new()
        {
            Type = EqType.Filter, Title = "Media filter", Prefix = "F", Width = 80, Height = 140,
            Ports = new[]
            {
                new PortDef("N1", 0, 30, PortDir.Left, false), new PortDef("N2", 80, 120, PortDir.Right, true),
                new PortDef("N3", 40, 140, PortDir.Down, true),
            },
            Blurb = "Retains solid material in a growing cake. Backwashes to the waste outlet when the cake is full.",
            Capacity = 3, NominalFlow = 18,
        },
        new()
        {
            Type = EqType.Valve, Title = "Control valve", Prefix = "V", Width = 40, Height = 20,
            Ports = new[] { new PortDef("N1", 0, 10, PortDir.Left, false), new PortDef("N2", 40, 10, PortDir.Right, true) },
            Blurb = "Throttles the line. Opening scales the flow through it.",
            IsVessel = false,
        },
    };

    public static EqInfo Get(EqType t) => All[(int)t];
}

public enum InstKind { TT, PT, LT, FT }

public sealed class Instrument
{
    public int Id { get; set; }
    public InstKind Kind { get; set; }
    public int NodeId { get; set; }
    public int Dx { get; set; }
    public int Dy { get; set; }
    public string Tag { get; set; } = "";
    public bool ForcedLost { get; set; }

    public Instrument Clone() => (Instrument)MemberwiseClone();

    public static string Quantity(InstKind k) => k switch
    {
        InstKind.TT => "Temperature",
        InstKind.PT => "Pressure",
        InstKind.LT => "Volume",
        _ => "Flow",
    };

    public static string Unit(InstKind k) => k switch
    {
        InstKind.TT => "°C",
        InstKind.PT => "kPa",
        InstKind.LT => "m³",
        _ => "m³/h",
    };
}

public sealed class Node
{
    public int Id { get; set; }
    public EqType Type { get; set; }
    public string Tag { get; set; } = "";
    public string Name { get; set; } = "";
    public string Stage { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    /// <summary>Where the measurement callout sits, relative to the top-left corner.</summary>
    public int AnnDx { get; set; }
    public int AnnDy { get; set; }
    public double Mixing { get; set; } = 0.5;
    public double Heating { get; set; }
    public double Feed { get; set; } = 0.6;
    public double Opening { get; set; } = 1;
    public double Setpoint { get; set; } = 25;
    public bool Active { get; set; } = true;
    public double InitialLevel { get; set; } = 0.5;
    public double InitialTemp { get; set; } = 18;
    public Effect Fx { get; set; } = Effect.Plain;
    public ColumnInternals Internals { get; set; } = ColumnInternals.Trays;
    public float[] FeedComp { get; set; } = Array.Empty<float>();
    public double FeedTemp { get; set; } = 16;

    public EqInfo Info => EqCatalog.Get(Type);
    public double W => Info.Width;
    public double H => Info.Height;
    public Rect Bounds => new(X, Y, W, H);
    public Point Center => new(X + W / 2, Y + H / 2);

    public Point PortPoint(PortDef p) => new(X + p.Dx, Y + p.Dy);

    public PortDef? Port(string name) => Info.Ports.FirstOrDefault(p => p.Name == name);

    public Node Clone()
    {
        var n = (Node)MemberwiseClone();
        n.FeedComp = (float[])FeedComp.Clone();
        return n;
    }
}

public sealed class Pipe
{
    public int Id { get; set; }
    public int From { get; set; }
    public string FromPort { get; set; } = "N2";
    public int To { get; set; }
    public string ToPort { get; set; } = "N1";
    public string LineNo { get; set; } = "";
    /// <summary>Computed orthogonal route, including both port points.</summary>
    public List<Point> Route { get; set; } = new();

    public Pipe Clone() => new()
    {
        Id = Id, From = From, FromPort = FromPort, To = To, ToPort = ToPort, LineNo = LineNo,
        Route = new List<Point>(Route),
    };
}

/// <summary>An immutable copy of everything the editor can change, used for undo and redo.</summary>
public sealed class LayoutSnapshot
{
    public required List<Node> Nodes { get; init; }
    public required List<Pipe> Pipes { get; init; }
    public required List<Instrument> Instruments { get; init; }
    public required int NextId { get; init; }
}

public sealed class Flowsheet
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public required string Drawing { get; init; }
    public required string Description { get; init; }
    public required Material[] Materials { get; init; }
    public required Color Accent { get; init; }
    public Size Sheet { get; init; } = new(2000, 1160);
    public List<Node> Nodes { get; } = new();
    public List<Pipe> Pipes { get; } = new();
    public List<Instrument> Instruments { get; } = new();
    public int NextId { get; set; } = 1;
    /// <summary>Scripted perturbations used to build the synthetic history before the session starts.</summary>
    public List<(double Minute, string Action, string Target)> HistoryScript { get; } = new();

    public Node? FindNode(int id)
    {
        foreach (var n in Nodes)
        {
            if (n.Id == id) return n;
        }
        return null;
    }

    public Pipe? FindPipe(int id)
    {
        foreach (var p in Pipes)
        {
            if (p.Id == id) return p;
        }
        return null;
    }

    public Instrument? FindInstrument(int id)
    {
        foreach (var i in Instruments)
        {
            if (i.Id == id) return i;
        }
        return null;
    }

    public Node? FindByTag(string tag) => Nodes.FirstOrDefault(n => n.Tag == tag);

    public Pipe? PipeAt(int nodeId, string port) =>
        Pipes.FirstOrDefault(p => (p.From == nodeId && p.FromPort == port) || (p.To == nodeId && p.ToPort == port));

    public LayoutSnapshot Snapshot() => new()
    {
        Nodes = Nodes.Select(n => n.Clone()).ToList(),
        Pipes = Pipes.Select(p => p.Clone()).ToList(),
        Instruments = Instruments.Select(i => i.Clone()).ToList(),
        NextId = NextId,
    };

    public void Restore(LayoutSnapshot s)
    {
        Nodes.Clear();
        Nodes.AddRange(s.Nodes.Select(n => n.Clone()));
        Pipes.Clear();
        Pipes.AddRange(s.Pipes.Select(p => p.Clone()));
        Instruments.Clear();
        Instruments.AddRange(s.Instruments.Select(i => i.Clone()));
        NextId = s.NextId;
    }

    public string NextTag(string prefix)
    {
        var used = new HashSet<string>(Nodes.Select(n => n.Tag).Concat(Instruments.Select(i => i.Tag)));
        for (var k = 501; k < 999; k++)
        {
            var t = $"{prefix}-{k}";
            if (!used.Contains(t)) return t;
        }
        return $"{prefix}-{NextId}";
    }

    public Rect ContentBounds()
    {
        if (Nodes.Count == 0) return new Rect(0, 0, Sheet.Width, Sheet.Height);
        var r = Nodes[0].Bounds;
        foreach (var n in Nodes) r = r.Union(n.Bounds);
        foreach (var p in Pipes)
        {
            foreach (var pt in p.Route) r = r.Union(new Rect(pt, new Size(1, 1)));
        }
        return r;
    }
}
