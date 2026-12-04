namespace SpatialGallery.Space;

/// <summary>Deterministic hashing, so any cell of the infinite space can be regenerated identically.</summary>
internal static class Hashing
{
    public static uint Combine(int a, int b, int c)
    {
        unchecked
        {
            var h = ((uint)a * 0x8DA6B343u) ^ ((uint)b * 0xD8163841u) ^ ((uint)c * 0xCB1AB31Fu);
            h ^= h >> 16;
            h *= 0x85EBCA6Bu;
            h ^= h >> 13;
            h *= 0xC2B2AE35u;
            h ^= h >> 16;
            return h;
        }
    }
}

/// <summary>A small xorshift generator seeded from a cell hash.</summary>
internal struct Rng
{
    private uint _state;

    public Rng(uint seed)
    {
        _state = seed == 0 ? 0x9E3779B9u : seed;
    }

    public uint NextUInt()
    {
        var x = _state;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        _state = x;
        return x;
    }

    /// <summary>A value in [0, 1).</summary>
    public double NextDouble() => (NextUInt() >> 8) * (1.0 / 16777216.0);

    public int Next(int exclusiveMax) => (int)(NextUInt() % (uint)exclusiveMax);

    public double Range(double min, double max) => min + (max - min) * NextDouble();

    /// <summary>A bell-shaped value in [-1, 1], centred on zero.</summary>
    public double Bell() => (NextDouble() + NextDouble() + NextDouble()) / 1.5 - 1.0;
}
