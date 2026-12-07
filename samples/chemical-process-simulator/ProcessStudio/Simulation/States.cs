using System.Collections.Generic;
using ProcessStudio.Model;

namespace ProcessStudio.Simulation;

public struct NodeState
{
    public int Id;
    public double Volume;
    public double Level;
    public double Temp;
    public double TempTop;
    public double TempBottom;
    public double Pressure;
    public double QIn;
    public double QOut;
    public double Supply;
    public double Dispatch;
    public double Phase;
    public double Phase2;
    public double Cake;
    public double TIn;
    public double TOut;
    public double Mixing;
    public double Heating;
    public double Active;
    public double Opening;
    public float R;
    public float G;
    public float B;
    public bool Backwash;
    public Comp6 C;
}

public struct PipeState
{
    public int Id;
    public double Flow;
    public double Temp;
    public double TempEnd;
    public double Phase;
    public float R;
    public float G;
    public float B;
    public Comp6 C;
}

public struct InstState
{
    public int Id;
    public double Value;
    public bool Lost;
}

/// <summary>Maps equipment, pipe and instrument ids to array positions for one version of the layout.</summary>
public sealed class Topology
{
    public int[] NodeIds = System.Array.Empty<int>();
    public int[] PipeIds = System.Array.Empty<int>();
    public int[] InstIds = System.Array.Empty<int>();
    public readonly Dictionary<int, int> NodeIdx = new();
    public readonly Dictionary<int, int> PipeIdx = new();
    public readonly Dictionary<int, int> InstIdx = new();
}

/// <summary>Everything the renderer needs for one moment of process time.</summary>
public sealed class Frame
{
    public double Time;
    public required Topology Topo;
    public required NodeState[] Nodes;
    public required PipeState[] Pipes;
    public required InstState[] Insts;

    public bool TryNode(int id, out NodeState s)
    {
        if (Topo.NodeIdx.TryGetValue(id, out var i))
        {
            s = Nodes[i];
            return true;
        }
        s = default;
        return false;
    }

    public bool TryPipe(int id, out PipeState s)
    {
        if (Topo.PipeIdx.TryGetValue(id, out var i))
        {
            s = Pipes[i];
            return true;
        }
        s = default;
        return false;
    }

    public bool TryInst(int id, out InstState s)
    {
        if (Topo.InstIdx.TryGetValue(id, out var i))
        {
            s = Insts[i];
            return true;
        }
        s = default;
        return false;
    }

    public Frame Copy() => new()
    {
        Time = Time, Topo = Topo, Nodes = (NodeState[])Nodes.Clone(), Pipes = (PipeState[])Pipes.Clone(),
        Insts = (InstState[])Insts.Clone(),
    };
}

public enum EventKind { Info, Warning, Fault, Edit, Scenario }

public sealed class SimEvent
{
    public required double Time { get; init; }
    public required string Text { get; init; }
    public string Tag { get; init; } = "";
    public EventKind Kind { get; init; }
}

public enum Scenario { Normal, FlowChange, Inactivity, TempFluctuation, SensorLoss }

/// <summary>A run of pipes from one vessel to the next, through any pumps, valves and exchangers.</summary>
public sealed class Chain
{
    public int FromNode;
    public string FromPort = "";
    public int ToNode = -1;
    public readonly List<int> Pipes = new();
    public readonly List<int> Through = new();
}
