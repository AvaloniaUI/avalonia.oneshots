using System.Collections.Generic;
using SpatialGallery.Models;

namespace SpatialGallery.Space;

/// <summary>
/// What is known about a cell's cluster from its lattice index alone: where it is, which
/// collection it belongs to and how many photos it can hold. Cheap to compute, never stored.
/// </summary>
public readonly struct ClusterInfo
{
    private static readonly string[] s_nouns =
    [
        "Drift", "Reach", "Hollow", "Vault", "Shoal", "Bloom", "Verge", "Halo",
        "Cairn", "Arc", "Spire", "Basin", "Lumen", "Fold", "Strand", "Veil",
    ];

    private readonly int _noun;
    private readonly int _number;

    private ClusterInfo(int i, int j, int k, double x, double y, double z, int home, int capacity, uint seed,
        int noun, int number)
    {
        I = i;
        J = j;
        K = k;
        X = x;
        Y = y;
        Z = z;
        Home = home;
        Capacity = capacity;
        Seed = seed;
        _noun = noun;
        _number = number;
    }

    public int I { get; }

    public int J { get; }

    public int K { get; }

    public double X { get; }

    public double Y { get; }

    public double Z { get; }

    /// <summary>Index of the collection this cluster shows when no collection filter is set.</summary>
    public int Home { get; }

    public int Capacity { get; }

    public uint Seed { get; }

    public string Name => $"{s_nouns[_noun]} {_number}";

    public bool IsSameCell(ClusterInfo other) => I == other.I && J == other.J && K == other.K;

    public static ClusterInfo Describe(int i, int j, int k, int collectionCount)
    {
        var seed = Hashing.Combine(i, j, k);
        var rng = new Rng(seed);
        var x = (i + 0.5 + rng.Range(-0.06, 0.06)) * GallerySession.CellX;
        var y = (j + 0.5 + rng.Range(-0.06, 0.06)) * GallerySession.CellY;
        var z = (k + 0.5 + rng.Range(-0.03, 0.03)) * GallerySession.CellZ;
        var home = rng.Next(collectionCount);
        var capacity = 17 + rng.Next(10);
        var noun = rng.Next(s_nouns.Length);
        var number = 100 + rng.Next(900);
        return new ClusterInfo(i, j, k, x, y, z, home, capacity, seed, noun, number);
    }
}

/// <summary>A place in a cluster that a photo can occupy.</summary>
public readonly struct Slot
{
    public Slot(double dx, double dy, double dz, double size)
    {
        Dx = dx;
        Dy = dy;
        Dz = dz;
        Size = size;
    }

    public double Dx { get; }

    public double Dy { get; }

    public double Dz { get; }

    /// <summary>Length of the tile's longer side, in world units.</summary>
    public double Size { get; }
}

/// <summary>A photo placed in space.</summary>
public sealed class Tile
{
    public Tile(Photo photo, Cluster cluster, int index, double x, double y, double z, double width, double height,
        double born)
    {
        Photo = photo;
        Cluster = cluster;
        Index = index;
        X = x;
        Y = y;
        Z = z;
        Width = width;
        Height = height;
        Born = born;
    }

    public Photo Photo { get; }

    public Cluster Cluster { get; }

    public int Index { get; }

    public double X { get; }

    public double Y { get; }

    public double Z { get; }

    public double Width { get; }

    public double Height { get; }

    /// <summary>Session time at which the tile starts to appear.</summary>
    public double Born { get; }
}

/// <summary>A loaded chunk: one cell's cluster with its tiles placed.</summary>
public sealed class Cluster
{
    public Cluster(ClusterInfo info, Slot[] slots)
    {
        Info = info;
        Slots = slots;
    }

    public ClusterInfo Info { get; }

    public Slot[] Slots { get; }

    public List<Tile> Tiles { get; } = new();

    /// <summary>The filter version the tiles were placed for.</summary>
    public int FilterVersion { get; set; } = -1;

    /// <summary>The last frame this chunk was inside the view volume.</summary>
    public long LastTouched { get; set; }
}
