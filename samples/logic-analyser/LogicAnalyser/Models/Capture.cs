using System;

namespace LogicAnalyser.Models;

/// <summary>
/// One digital channel, stored as the list of sample indices at which the level toggles.
/// An edge at sample <c>s</c> means sample <c>s</c> already carries the new level.
/// </summary>
public sealed class ChannelData
{
    public static readonly ChannelData Empty = new(false, Array.Empty<int>());

    public readonly bool Initial;
    public readonly int[] Edges;

    public ChannelData(bool initial, int[] edges)
    {
        Initial = initial;
        Edges = edges;
    }

    /// <summary>Index of the first edge at or after <paramref name="sample"/>.</summary>
    public int LowerBound(int sample, int from = 0)
    {
        int lo = from, hi = Edges.Length;
        if (lo > hi) lo = hi;
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            if (Edges[mid] < sample) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    /// <summary>Level just before the edge with the given index (or after the last edge).</summary>
    public bool LevelBefore(int edgeIndex) => Initial ^ ((edgeIndex & 1) != 0);

    public bool LevelAt(int sample) => LevelBefore(LowerBound(sample + 1));
}

public sealed class Capture
{
    public const int ChannelCount = 16;

    public double SampleRate = 1e6;
    public int SampleCount = 1000;
    public int TriggerSample;
    public bool Triggered;
    public ChannelData[] Channels = new ChannelData[ChannelCount];

    public Capture()
    {
        for (int i = 0; i < ChannelCount; i++) Channels[i] = ChannelData.Empty;
    }

    public double Duration => SampleCount / SampleRate;

    /// <summary>Time in seconds relative to the trigger point.</summary>
    public double TimeOf(double sample) => (sample - TriggerSample) / SampleRate;

    public double SampleOf(double time) => time * SampleRate + TriggerSample;
}
