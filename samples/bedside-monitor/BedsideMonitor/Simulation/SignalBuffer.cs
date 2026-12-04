using System;

namespace BedsideMonitor.Simulation;

/// <summary>
/// Fixed-rate ring buffer addressed by absolute sample index, so readers
/// (sweep display, freeze-frame) never care where the write head wraps.
/// </summary>
public sealed class SignalBuffer
{
    private readonly float[] _data;

    public SignalBuffer(int capacity) => _data = new float[capacity];

    /// <summary>Total samples ever written. The newest sample is at Count - 1.</summary>
    public long Count { get; private set; }

    /// <summary>Oldest absolute index still held.</summary>
    public long First => Math.Max(0, Count - _data.Length);

    public float this[long index] => _data[(int)(index % _data.Length)];

    public void Add(float value)
    {
        _data[(int)(Count % _data.Length)] = value;
        Count++;
    }

    /// <summary>Copy taken when the user freezes the display; null while live.</summary>
    public SignalSnapshot? Frozen { get; private set; }

    public void Freeze(int maxSamples)
    {
        var end = Count;
        var first = Math.Max(First, end - maxSamples);
        var copy = new float[end - first];
        for (var i = first; i < end; i++)
            copy[i - first] = this[i];
        Frozen = new SignalSnapshot(copy, first);
    }

    public void Unfreeze() => Frozen = null;
}

public sealed class SignalSnapshot(float[] data, long first)
{
    public long First => first;
    public long End => first + data.Length;
    public float this[long index] => data[index - first];
}
